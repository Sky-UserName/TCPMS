using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TCPMS.Api.Contracts;
using TCPMS.Api.Domain;
using TCPMS.Api.Infrastructure;
using TCPMS.Api.Services;

namespace TCPMS.Api;

/// <summary>
/// 单商户商城接口。
/// 约定：
/// 1) 商品与分类公开可读，地址 / 订单必须登录（Miniapp 策略）；
/// 2) 金额一律用「分」在服务端计算，前端只做展示；
/// 3) 商城订单号以 SPM 开头，支付回调按前缀路由，避免与住宿单（TCP…）串单。
/// </summary>
public static class MallEndpoints
{
    private const int PaymentWindowMinutes = 30;
    private const int FreeShippingThresholdCents = 9900;
    private const int DefaultFreightCents = 1200;

    private static readonly Dictionary<string, string> StatusLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        [MallOrderStatuses.PendingPayment] = "待付款",
        [MallOrderStatuses.PendingShipment] = "待发货",
        [MallOrderStatuses.PendingReceipt] = "待收货",
        [MallOrderStatuses.Completed] = "已完成",
        [MallOrderStatuses.Cancelled] = "已取消",
        [MallOrderStatuses.Refunding] = "售后中",
        [MallOrderStatuses.Refunded] = "已退款"
    };

    public static void MapMallEndpoints(this IEndpointRouteBuilder api)
    {
        var catalog = api.MapGroup("/mall").WithTags("商城");

        catalog.MapGet("/home", async (AppDbContext db, CancellationToken cancellationToken) =>
        {
            var categories = await LoadCategoriesAsync(db, cancellationToken);
            var products = await LoadProductsAsync(db, null, null, "default", 1, 8, cancellationToken);
            var banners = products.Take(3).Select(x => x.CoverImage).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
            return Results.Ok(new { banners, categories, products });
        });

        catalog.MapGet("/categories", async (AppDbContext db, CancellationToken cancellationToken) =>
            Results.Ok(await LoadCategoriesAsync(db, cancellationToken)));

        catalog.MapGet("/products", async (
            string? categoryId,
            string? keyword,
            string? sort,
            int? page,
            int? pageSize,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var result = await LoadProductsAsync(
                db,
                categoryId,
                keyword,
                sort ?? "default",
                page ?? 1,
                Math.Clamp(pageSize ?? 20, 1, 50),
                cancellationToken);
            return Results.Ok(result);
        });

        catalog.MapGet("/products/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var product = await db.Products
                .AsNoTracking()
                .Include(x => x.Skus)
                .SingleOrDefaultAsync(x => x.Id == id && x.Status == ProductStatuses.Active, cancellationToken);
            if (product is null)
            {
                return Results.NotFound(new ApiError("product_not_found", "商品不存在或已下架"));
            }

            var skus = product.Skus
                .Where(x => x.IsEnabled)
                .OrderBy(x => x.SortOrder)
                .Select(x => new
                {
                    id = x.Id,
                    name = x.Name,
                    price = ToYuan(x.PriceCents),
                    originalPrice = x.OriginalPriceCents is null ? (decimal?)null : ToYuan(x.OriginalPriceCents.Value),
                    stock = x.Stock,
                    soldOut = x.Stock <= 0
                })
                .ToList();

            var images = ParseImages(product);
            return Results.Ok(new
            {
                id = product.Id,
                name = product.Name,
                subtitle = product.Subtitle,
                coverImage = product.CoverImageUrl,
                images = images.Count > 0 ? images : new List<string> { product.CoverImageUrl ?? string.Empty },
                detailHtml = product.DetailHtml ?? string.Empty,
                price = ToYuan(product.PriceCents),
                originalPrice = product.OriginalPriceCents is null ? (decimal?)null : ToYuan(product.OriginalPriceCents.Value),
                stock = product.Stock,
                sales = product.SalesCount,
                skus
            });
        });

        // ---------- 收货地址 ----------
        var user = api.MapGroup("/mall").WithTags("商城").RequireAuthorization("Miniapp");

        user.MapGet("/addresses", async (
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();
            var list = await db.UserAddresses
                .AsNoTracking()
                .Where(x => x.WxUserId == userId.Value)
                .OrderByDescending(x => x.IsDefault)
                .ThenByDescending(x => x.UpdatedAt)
                .ToListAsync(cancellationToken);
            return Results.Ok(list.Select(ToAddressResponse));
        });

        user.MapPost("/addresses", async (
            AddressSaveRequest request,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();

            var receiver = (request.ReceiverName ?? string.Empty).Trim();
            var phone = (request.Phone ?? string.Empty).Trim();
            var detail = (request.Detail ?? string.Empty).Trim();
            if (receiver.Length == 0) return Results.BadRequest(new ApiError("validation_error", "请填写收货人"));
            if (!IsPhone(phone)) return Results.BadRequest(new ApiError("validation_error", "请填写正确的手机号"));
            if (detail.Length == 0) return Results.BadRequest(new ApiError("validation_error", "请填写详细地址"));

            var addresses = await db.UserAddresses
                .Where(x => x.WxUserId == userId.Value)
                .ToListAsync(cancellationToken);

            var address = request.Id is { } id
                ? addresses.FirstOrDefault(x => x.Id == id)
                : null;
            if (request.Id is not null && address is null)
            {
                return Results.NotFound(new ApiError("address_not_found", "地址不存在"));
            }

            if (address is null)
            {
                address = new UserAddress
                {
                    Id = Guid.NewGuid(),
                    WxUserId = userId.Value,
                    CreatedAt = DateTime.UtcNow
                };
                db.UserAddresses.Add(address);
                addresses.Add(address);
            }

            address.ReceiverName = receiver;
            address.Phone = phone;
            address.Province = (request.Province ?? string.Empty).Trim();
            address.City = (request.City ?? string.Empty).Trim();
            address.District = (request.District ?? string.Empty).Trim();
            address.Detail = detail;
            address.UpdatedAt = DateTime.UtcNow;

            // 第一条地址自动设为默认；显式勾选默认时把其他地址的默认标记清掉。
            var shouldBeDefault = request.IsDefault || addresses.Count == 1;
            if (shouldBeDefault)
            {
                foreach (var item in addresses)
                {
                    item.IsDefault = item.Id == address.Id;
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(ToAddressResponse(address));
        });

        user.MapPost("/addresses/{id:guid}/default", async (
            Guid id,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();
            var addresses = await db.UserAddresses
                .Where(x => x.WxUserId == userId.Value)
                .ToListAsync(cancellationToken);
            var target = addresses.FirstOrDefault(x => x.Id == id);
            if (target is null) return Results.NotFound(new ApiError("address_not_found", "地址不存在"));
            foreach (var item in addresses)
            {
                item.IsDefault = item.Id == id;
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });

        user.MapDelete("/addresses/{id:guid}", async (
            Guid id,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();
            var address = await db.UserAddresses
                .SingleOrDefaultAsync(x => x.Id == id && x.WxUserId == userId.Value, cancellationToken);
            if (address is null) return Results.NotFound(new ApiError("address_not_found", "地址不存在"));

            db.UserAddresses.Remove(address);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });

        // ---------- 订单 ----------
        user.MapPost("/orders", async (
            MallOrderCreateRequest request,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();

            var items = request.Items ?? new List<MallOrderItemRequest>();
            if (items.Count == 0)
            {
                return Results.BadRequest(new ApiError("validation_error", "请先选择商品"));
            }
            if (items.Any(x => x.Quantity <= 0 || x.Quantity > 99))
            {
                return Results.BadRequest(new ApiError("validation_error", "购买数量不正确"));
            }

            var address = await db.UserAddresses
                .AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == request.AddressId && x.WxUserId == userId.Value, cancellationToken);
            if (address is null)
            {
                return Results.BadRequest(new ApiError("address_required", "请选择收货地址"));
            }

            var skuIds = items.Select(x => x.SkuId).Distinct().ToList();
            var skus = await db.ProductSkus
                .Include(x => x.Product)
                .Where(x => skuIds.Contains(x.Id))
                .ToListAsync(cancellationToken);

            var order = new MallOrder
            {
                Id = Guid.NewGuid(),
                OrderNumber = MallOrderNumbers.Create(),
                WxUserId = userId.Value,
                Status = MallOrderStatuses.PendingPayment,
                PaymentStatus = "Unpaid",
                ReceiverName = address.ReceiverName,
                ReceiverPhone = address.Phone,
                Province = address.Province,
                City = address.City,
                District = address.District,
                Detail = address.Detail,
                Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
                PaymentExpiresAt = DateTime.UtcNow.AddMinutes(PaymentWindowMinutes),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            var productAmountCents = 0;
            var itemCount = 0;
            foreach (var line in items)
            {
                var sku = skus.FirstOrDefault(x => x.Id == line.SkuId);
                if (sku?.Product is null || !sku.IsEnabled || sku.Product.Status != ProductStatuses.Active)
                {
                    return Results.BadRequest(new ApiError("sku_unavailable", "商品已下架，请重新选择"));
                }
                if (sku.Stock < line.Quantity)
                {
                    return Results.BadRequest(new ApiError("sku_stock_shortage", $"「{sku.Product.Name}」库存不足"));
                }

                var lineTotal = sku.PriceCents * line.Quantity;
                productAmountCents += lineTotal;
                itemCount += line.Quantity;
                order.Items.Add(new MallOrderItem
                {
                    Id = Guid.NewGuid(),
                    OrderId = order.Id,
                    ProductId = sku.ProductId,
                    SkuId = sku.Id,
                    ProductName = sku.Product.Name,
                    SkuName = sku.Name,
                    CoverImageUrl = sku.Product.CoverImageUrl,
                    UnitPriceCents = sku.PriceCents,
                    Quantity = line.Quantity,
                    TotalCents = lineTotal
                });

                // 下单即锁库存，未支付超时或取消时再还回去。
                sku.Stock -= line.Quantity;
                sku.Product.Stock = Math.Max(0, sku.Product.Stock - line.Quantity);
            }

            var freightCents = productAmountCents >= FreeShippingThresholdCents ? 0 : DefaultFreightCents;
            order.ProductAmountCents = productAmountCents;
            order.FreightCents = freightCents;
            order.TotalAmountCents = productAmountCents + freightCents;
            order.ItemCount = itemCount;

            db.MallOrders.Add(order);
            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                id = order.Id,
                orderNumber = order.OrderNumber,
                totalAmount = ToYuan(order.TotalAmountCents),
                freight = ToYuan(order.FreightCents),
                paymentExpiresAt = order.PaymentExpiresAt
            });
        });

        user.MapGet("/orders", async (
            string? status,
            int? page,
            int? pageSize,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();

            var query = db.MallOrders
                .AsNoTracking()
                .Include(x => x.Items)
                .Where(x => x.WxUserId == userId.Value);

            var normalized = (status ?? "all").Trim();
            if (!string.Equals(normalized, "all", StringComparison.OrdinalIgnoreCase))
            {
                query = normalized.ToLowerInvariant() switch
                {
                    "pendingpayment" => query.Where(x => x.Status == MallOrderStatuses.PendingPayment),
                    "pendingshipment" => query.Where(x => x.Status == MallOrderStatuses.PendingShipment),
                    "pendingreceipt" => query.Where(x => x.Status == MallOrderStatuses.PendingReceipt),
                    "completed" => query.Where(x => x.Status == MallOrderStatuses.Completed),
                    "aftersale" => query.Where(x => x.Status == MallOrderStatuses.Refunding || x.Status == MallOrderStatuses.Refunded),
                    _ => query
                };
            }

            var pageNumber = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 20, 1, 50);
            var total = await query.CountAsync(cancellationToken);
            var orders = await query
                .OrderByDescending(x => x.CreatedAt)
                .Skip((pageNumber - 1) * size)
                .Take(size)
                .ToListAsync(cancellationToken);

            // 顺手把已超时的待付款单关掉，避免列表里一直挂着「待付款」。
            var expired = orders
                .Where(x => x.Status == MallOrderStatuses.PendingPayment && x.PaymentExpiresAt <= DateTime.UtcNow)
                .ToList();
            if (expired.Count > 0)
            {
                foreach (var item in expired)
                {
                    await CloseOrderAsync(db, item, "支付超时自动关闭", cancellationToken);
                }
                await db.SaveChangesAsync(cancellationToken);
            }

            return Results.Ok(new
            {
                total,
                page = pageNumber,
                pageSize = size,
                items = orders.Select(ToOrderResponse)
            });
        });

        user.MapGet("/orders/{id:guid}", async (
            Guid id,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();
            var order = await db.MallOrders
                .AsNoTracking()
                .Include(x => x.Items)
                .SingleOrDefaultAsync(x => x.Id == id && x.WxUserId == userId.Value, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            return Results.Ok(ToOrderResponse(order));
        });

        user.MapPost("/orders/{id:guid}/cancel", async (
            Guid id,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();
            var order = await db.MallOrders
                .Include(x => x.Items)
                .SingleOrDefaultAsync(x => x.Id == id && x.WxUserId == userId.Value, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            if (order.Status != MallOrderStatuses.PendingPayment)
            {
                return Results.BadRequest(new ApiError("order_not_cancelable", "当前状态不能取消，请申请售后"));
            }

            await CloseOrderAsync(db, order, "用户取消", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });

        user.MapPost("/orders/{id:guid}/confirm", async (
            Guid id,
            AppDbContext db,
            ClaimsPrincipal principal,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();
            var order = await db.MallOrders
                .SingleOrDefaultAsync(x => x.Id == id && x.WxUserId == userId.Value, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            if (order.Status != MallOrderStatuses.PendingReceipt)
            {
                return Results.BadRequest(new ApiError("order_not_confirmable", "当前状态不能确认收货"));
            }

            order.Status = MallOrderStatuses.Completed;
            order.ReceivedAt = DateTime.UtcNow;
            order.CompletedAt = DateTime.UtcNow;
            order.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });

        // 本地联调专用：没有公网回调、微信支付也没配好时，用它把订单推进到「待发货」。
        // 仅在 Development 环境开放，生产直接被 404。
        user.MapPost("/orders/{id:guid}/mock-pay", async (
            Guid id,
            AppDbContext db,
            ClaimsPrincipal principal,
            IHostEnvironment environment,
            CancellationToken cancellationToken) =>
        {
            if (!environment.IsDevelopment())
            {
                return Results.StatusCode(StatusCodes.Status404NotFound);
            }

            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();
            var order = await db.MallOrders
                .Include(x => x.Items)
                .SingleOrDefaultAsync(x => x.Id == id && x.WxUserId == userId.Value, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            if (order.Status != MallOrderStatuses.PendingPayment)
            {
                return Results.BadRequest(new ApiError("order_not_payable", "订单当前不可支付"));
            }

            await MallPaymentService.MarkOrderPaidAsync(
                db,
                order,
                $"MOCK{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                null,
                cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true, status = order.Status });
        });

        user.MapPost("/orders/{id:guid}/pay", async (
            Guid id,
            HttpRequest httpRequest,
            AppDbContext db,
            ClaimsPrincipal principal,
            WeChatPayService weChatPayService,
            ILoggerFactory loggerFactory,
            CancellationToken cancellationToken) =>
        {
            var logger = loggerFactory.CreateLogger("MallPay");
            var userId = GetUserId(principal);
            if (userId is null) return Results.Unauthorized();

            var order = await db.MallOrders
                .SingleOrDefaultAsync(x => x.Id == id && x.WxUserId == userId.Value, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            if (order.Status != MallOrderStatuses.PendingPayment)
            {
                return Results.BadRequest(new ApiError("order_not_payable", "订单当前不可支付"));
            }
            if (order.PaymentExpiresAt <= DateTime.UtcNow)
            {
                return Results.BadRequest(new ApiError("order_payment_expired", "订单支付时间已过，请重新下单"));
            }

            var openId = principal.FindFirst("openid")?.Value;
            var loginCode = await ReadPayLoginCodeAsync(httpRequest, cancellationToken);
            if (!string.IsNullOrWhiteSpace(loginCode))
            {
                try
                {
                    var session = await weChatPayService.ExchangeCodeAsync(loginCode, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(session.OpenId))
                    {
                        openId = session.OpenId;
                    }
                }
                catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
                                           ex is InvalidOperationException or HttpRequestException or TaskCanceledException)
                {
                    logger.LogWarning(ex, "商城支付换取 openid 失败，回退到登录态里的 openid");
                }
            }

            if (string.IsNullOrWhiteSpace(openId))
            {
                return Results.BadRequest(new ApiError("wechat_openid_missing", "当前登录态缺少微信用户标识，请重新登录"));
            }

            try
            {
                var payment = await weChatPayService.CreateJsapiPaymentAsync(
                    order.OrderNumber,
                    order.TotalAmountCents,
                    "CNY",
                    $"择居商城-{order.OrderNumber}",
                    openId,
                    cancellationToken);
                return Results.Ok(payment);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Json(
                    new ApiError("wechat_pay_not_configured", ex.Message),
                    statusCode: StatusCodes.Status503ServiceUnavailable);
            }
            catch (WeChatPayApiException ex)
            {
                logger.LogWarning(ex, "商城支付下单失败");
                return Results.Json(new ApiError("wechat_pay_failed", ex.Message), statusCode: 502);
            }
        });
    }

    private static async Task CloseOrderAsync(
        AppDbContext db,
        MallOrder order,
        string reason,
        CancellationToken cancellationToken)
    {
        order.Status = MallOrderStatuses.Cancelled;
        order.CancellationReason = reason;
        order.CancelledAt = DateTime.UtcNow;
        order.UpdatedAt = DateTime.UtcNow;

        // 取消/超时关闭时把锁住的库存还回去。
        var skuIds = order.Items.Select(x => x.SkuId).ToList();
        if (skuIds.Count == 0)
        {
            return;
        }

        var skus = await db.ProductSkus
            .Include(x => x.Product)
            .Where(x => skuIds.Contains(x.Id))
            .ToListAsync(cancellationToken);
        foreach (var item in order.Items)
        {
            var sku = skus.FirstOrDefault(x => x.Id == item.SkuId);
            if (sku is null) continue;
            sku.Stock += item.Quantity;
            if (sku.Product is not null)
            {
                sku.Product.Stock += item.Quantity;
            }
        }
    }

    private static async Task<List<object>> LoadCategoriesAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var categories = await db.ProductCategories
            .AsNoTracking()
            .Where(x => x.IsEnabled)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        return categories.Select(x => (object)new
        {
            id = x.Id,
            name = x.Name
        }).ToList();
    }

    private static async Task<List<ProductCardResponse>> LoadProductsAsync(
        AppDbContext db,
        string? categoryId,
        string? keyword,
        string sort,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        var query = db.Products
            .AsNoTracking()
            .Where(x => x.Status == ProductStatuses.Active);

        if (Guid.TryParse(categoryId, out var parsedCategory))
        {
            query = query.Where(x => x.CategoryId == parsedCategory);
        }
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var text = keyword.Trim();
            query = query.Where(x => x.Name.Contains(text));
        }

        query = sort.ToLowerInvariant() switch
        {
            "sales" => query.OrderByDescending(x => x.SalesCount).ThenBy(x => x.SortOrder),
            "priceasc" => query.OrderBy(x => x.PriceCents).ThenBy(x => x.SortOrder),
            "pricedesc" => query.OrderByDescending(x => x.PriceCents).ThenBy(x => x.SortOrder),
            _ => query.OrderBy(x => x.SortOrder).ThenByDescending(x => x.CreatedAt)
        };

        var products = await query
            .Skip((Math.Max(1, page) - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return products.Select(ToProductCard).ToList();
    }

    private static ProductCardResponse ToProductCard(Product product) => new(
        product.Id,
        product.Name,
        product.Subtitle,
        product.CoverImageUrl,
        ToYuan(product.PriceCents),
        product.OriginalPriceCents is null ? null : ToYuan(product.OriginalPriceCents.Value),
        product.Stock,
        product.SalesCount,
        product.Stock <= 0);

    private static List<string> ParseImages(Product product)
    {
        if (string.IsNullOrWhiteSpace(product.ImagesJson))
        {
            return new List<string>();
        }
        try
        {
            return JsonSerializer.Deserialize<List<string>>(product.ImagesJson) ?? new List<string>();
        }
        catch (JsonException)
        {
            return new List<string>();
        }
    }

    private static object ToAddressResponse(UserAddress address) => new
    {
        id = address.Id,
        receiverName = address.ReceiverName,
        phone = address.Phone,
        province = address.Province,
        city = address.City,
        district = address.District,
        detail = address.Detail,
        fullAddress = string.Concat(address.Province, address.City, address.District, address.Detail),
        isDefault = address.IsDefault
    };

    private static object ToOrderResponse(MallOrder order)
    {
        var label = StatusLabels.TryGetValue(order.Status, out var value) ? value : order.Status;
        return new
        {
            id = order.Id,
            orderNumber = order.OrderNumber,
            status = order.Status,
            statusLabel = label,
            paymentStatus = order.PaymentStatus,
            productAmount = ToYuan(order.ProductAmountCents),
            freight = ToYuan(order.FreightCents),
            totalAmount = ToYuan(order.TotalAmountCents),
            itemCount = order.ItemCount,
            receiverName = order.ReceiverName,
            receiverPhone = order.ReceiverPhone,
            fullAddress = string.Concat(order.Province, order.City, order.District, order.Detail),
            note = order.Note,
            expressCompany = order.ExpressCompany,
            expressNumber = order.ExpressNumber,
            paymentExpiresAt = order.PaymentExpiresAt,
            paidAt = order.PaidAt,
            shippedAt = order.ShippedAt,
            receivedAt = order.ReceivedAt,
            completedAt = order.CompletedAt,
            createdAt = order.CreatedAt,
            items = order.Items
                .OrderBy(x => x.ProductName)
                .Select(x => new
                {
                    productId = x.ProductId,
                    skuId = x.SkuId,
                    name = x.ProductName,
                    skuName = x.SkuName,
                    coverImage = x.CoverImageUrl,
                    price = ToYuan(x.UnitPriceCents),
                    quantity = x.Quantity,
                    total = ToYuan(x.TotalCents)
                })
        };
    }

    private static decimal ToYuan(int cents) => Math.Round(cents / 100m, 2);

    private static bool IsPhone(string value) =>
        value.Length == 11 && value[0] == '1' && value.Skip(1).All(char.IsDigit);

    private static Guid? GetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static async Task<string?> ReadPayLoginCodeAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
        {
            return null;
        }
        try
        {
            using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }
            // 前端沿用住宿订单的支付入参（code），这里同时兼容旧的 loginCode 命名。
            foreach (var name in new[] { "code", "loginCode" })
            {
                if (document.RootElement.TryGetProperty(name, out var code) &&
                    code.ValueKind == JsonValueKind.String)
                {
                    return code.GetString();
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }
        return null;
    }
}

public sealed record ProductCardResponse(
    Guid Id,
    string Name,
    string? Subtitle,
    string? CoverImage,
    decimal Price,
    decimal? OriginalPrice,
    int Stock,
    int Sales,
    bool SoldOut);

public sealed record MallOrderItemRequest(Guid SkuId, int Quantity);

public sealed record MallOrderCreateRequest(
    Guid AddressId,
    List<MallOrderItemRequest>? Items,
    string? Note = null,
    string? Source = null);

public sealed record AddressSaveRequest(
    Guid? Id,
    string ReceiverName,
    string Phone,
    string? Province = null,
    string? City = null,
    string? District = null,
    string? Detail = null,
    bool IsDefault = false);
