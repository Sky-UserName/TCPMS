using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TCPMS.Api.Contracts;
using TCPMS.Api.Domain;
using TCPMS.Api.Infrastructure;

namespace TCPMS.Api;

/// <summary>
/// 商城后台：分类、商品维护与订单处理。
/// 没有发货接口，商城订单会永远停在「待发货」，所以它属于 P0 而不是 P1。
/// </summary>
public static class MallAdminEndpoints
{
    private static readonly Dictionary<string, string> OrderStatusLabels = new(StringComparer.OrdinalIgnoreCase)
    {
        [MallOrderStatuses.PendingPayment] = "待付款",
        [MallOrderStatuses.PendingShipment] = "待发货",
        [MallOrderStatuses.PendingReceipt] = "待收货",
        [MallOrderStatuses.Completed] = "已完成",
        [MallOrderStatuses.Cancelled] = "已取消",
        [MallOrderStatuses.Refunding] = "售后中",
        [MallOrderStatuses.Refunded] = "已退款"
    };

    public static void MapMallAdminEndpoints(this IEndpointRouteBuilder admin)
    {
        var mall = admin.MapGroup("/mall").WithTags("商城管理");

        MapCategories(mall);
        MapProducts(mall);
        MapOrders(mall);
    }

    // ---------------- 分类 ----------------
    private static void MapCategories(RouteGroupBuilder mall)
    {
        mall.MapGet("/categories", async (AppDbContext db, CancellationToken cancellationToken) =>
        {
            var categories = await db.ProductCategories
                .AsNoTracking()
                .Include(x => x.Products)
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.CreatedAt)
                .ToListAsync(cancellationToken);

            return Results.Ok(categories.Select(x => new
            {
                id = x.Id,
                name = x.Name,
                sortOrder = x.SortOrder,
                isEnabled = x.IsEnabled,
                productCount = x.Products.Count,
                createdAt = x.CreatedAt
            }));
        });

        mall.MapPost("/categories", async (
            MallCategorySaveRequest request,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length == 0)
            {
                return Results.BadRequest(new ApiError("validation_error", "请填写分类名称"));
            }

            ProductCategory? category = null;
            if (request.Id is { } id)
            {
                category = await db.ProductCategories.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
                if (category is null) return Results.NotFound(new ApiError("category_not_found", "分类不存在"));
            }

            var duplicated = await db.ProductCategories
                .AnyAsync(x => x.Name == name && (category == null || x.Id != category.Id), cancellationToken);
            if (duplicated)
            {
                return Results.BadRequest(new ApiError("duplicated_category", "分类名称已存在"));
            }

            if (category is null)
            {
                category = new ProductCategory
                {
                    Id = Guid.NewGuid(),
                    CreatedAt = DateTime.UtcNow
                };
                db.ProductCategories.Add(category);
            }

            category.Name = name;
            category.SortOrder = request.SortOrder;
            category.IsEnabled = request.IsEnabled;

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { id = category.Id, name = category.Name });
        });

        mall.MapDelete("/categories/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var category = await db.ProductCategories
                .Include(x => x.Products)
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (category is null) return Results.NotFound(new ApiError("category_not_found", "分类不存在"));
            if (category.Products.Count > 0)
            {
                return Results.BadRequest(new ApiError("category_in_use", "该分类下还有商品，请先移走或删除商品"));
            }

            db.ProductCategories.Remove(category);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });
    }

    // ---------------- 商品 ----------------
    private static void MapProducts(RouteGroupBuilder mall)
    {
        mall.MapGet("/products", async (
            string? keyword,
            string? status,
            Guid? categoryId,
            string? stockState,
            int? page,
            int? pageSize,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var query = db.Products
                .AsNoTracking()
                .Include(x => x.Skus)
                .Include(x => x.Category)
                .AsQueryable();

            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var text = keyword.Trim();
                query = query.Where(x => x.Name.Contains(text));
            }
            if (!string.IsNullOrWhiteSpace(status))
            {
                query = query.Where(x => x.Status == status);
            }
            if (categoryId is { } category)
            {
                query = query.Where(x => x.CategoryId == category);
            }
            // 库存预警：低库存 ≤10，售罄 =0，与功能表的「库存预警」口径一致。
            if (string.Equals(stockState, "low", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.Stock > 0 && x.Stock <= 10);
            }
            else if (string.Equals(stockState, "soldOut", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x => x.Stock <= 0);
            }

            var pageNumber = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 20, 1, 100);
            var total = await query.CountAsync(cancellationToken);
            var products = await query
                .OrderBy(x => x.SortOrder)
                .ThenByDescending(x => x.CreatedAt)
                .Skip((pageNumber - 1) * size)
                .Take(size)
                .ToListAsync(cancellationToken);

            return Results.Ok(new
            {
                total,
                page = pageNumber,
                pageSize = size,
                items = products.Select(ToProductRow)
            });
        });

        mall.MapGet("/products/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var product = await db.Products
                .AsNoTracking()
                .Include(x => x.Skus)
                .Include(x => x.Category)
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            return product is null
                ? Results.NotFound(new ApiError("product_not_found", "商品不存在"))
                : Results.Ok(ToProductRow(product));
        });

        mall.MapPost("/products", async (
            MallProductSaveRequest request,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Name))
            {
                return Results.BadRequest(new ApiError("validation_error", "请填写商品名称"));
            }
            var skus = (request.Skus ?? new List<MallProductSkuRequest>())
                .Where(x => !string.IsNullOrWhiteSpace(x.Name))
                .ToList();
            if (skus.Count == 0)
            {
                return Results.BadRequest(new ApiError("validation_error", "至少需要一个规格"));
            }
            if (skus.Any(x => x.Price <= 0))
            {
                return Results.BadRequest(new ApiError("validation_error", "规格价格必须大于 0"));
            }
            if (!await db.ProductCategories.AnyAsync(x => x.Id == request.CategoryId, cancellationToken))
            {
                return Results.BadRequest(new ApiError("category_not_found", "请选择有效的商品分类"));
            }

            Product? product = null;
            if (request.Id is { } id)
            {
                product = await db.Products
                    .Include(x => x.Skus)
                    .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
                if (product is null) return Results.NotFound(new ApiError("product_not_found", "商品不存在"));
            }

            if (product is null)
            {
                product = new Product
                {
                    Id = Guid.NewGuid(),
                    CreatedAt = DateTime.UtcNow
                };
                db.Products.Add(product);
            }

            product.CategoryId = request.CategoryId;
            product.Name = request.Name.Trim();
            product.Subtitle = request.Subtitle?.Trim();
            product.CoverImageUrl = request.CoverImage;
            if (!string.IsNullOrWhiteSpace(request.ImagesJson))
            {
                product.ImagesJson = request.ImagesJson;
            }
            product.DetailHtml = SanitizeDetailHtml(request.DetailHtml);
            product.Status = string.IsNullOrWhiteSpace(request.Status) ? ProductStatuses.Active : request.Status;
            product.SortOrder = request.SortOrder;
            product.UpdatedAt = DateTime.UtcNow;

            // 规格：带 id 的更新，不带的追加；请求里没出现的旧规格停用而不是删除，
            // 历史订单的商品快照已经落在 MallOrderItems 里，这里只是不再对外展示。
            var existing = product.Skus.ToList();
            foreach (var item in skus)
            {
                var target = item.Id is { } skuId ? existing.FirstOrDefault(x => x.Id == skuId) : null;
                if (target is null)
                {
                    target = new ProductSku
                    {
                        Id = Guid.NewGuid(),
                        ProductId = product.Id
                    };
                    product.Skus.Add(target);
                }
                target.Name = item.Name.Trim();
                target.PriceCents = ToCents(item.Price);
                target.OriginalPriceCents = item.OriginalPrice is null ? null : ToCents(item.OriginalPrice.Value);
                target.Stock = Math.Max(0, item.Stock);
                target.SortOrder = skus.IndexOf(item);
                target.IsEnabled = item.IsEnabled;
            }

            var keptIds = skus.Where(x => x.Id is not null).Select(x => x.Id!.Value).ToHashSet();
            foreach (var stale in existing.Where(x => !keptIds.Contains(x.Id)))
            {
                stale.IsEnabled = false;
            }

            var activeSkus = product.Skus.Where(x => x.IsEnabled).ToList();
            if (activeSkus.Count > 0)
            {
                product.PriceCents = activeSkus.Min(x => x.PriceCents);
                product.OriginalPriceCents = activeSkus
                    .Where(x => x.OriginalPriceCents != null)
                    .Select(x => x.OriginalPriceCents)
                    .OrderByDescending(x => x)
                    .FirstOrDefault();
            }
            product.Stock = product.Skus.Sum(x => Math.Max(0, x.Stock));

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { id = product.Id, name = product.Name });
        });

        mall.MapPost("/products/{id:guid}/status", async (
            Guid id,
            MallProductStatusRequest request,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var product = await db.Products.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (product is null) return Results.NotFound(new ApiError("product_not_found", "商品不存在"));
            if (!IsValidProductStatus(request.Status))
            {
                return Results.BadRequest(new ApiError("validation_error", "状态不合法"));
            }
            product.Status = request.Status;
            product.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });

        // 批量上下架：列表页勾选后一次改完，避免逐条点。
        mall.MapPost("/products/batch-status", async (
            MallProductBatchStatusRequest request,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            if (!IsValidProductStatus(request.Status))
            {
                return Results.BadRequest(new ApiError("validation_error", "状态不合法"));
            }
            var ids = (request.Ids ?? new List<Guid>()).Distinct().ToList();
            if (ids.Count == 0)
            {
                return Results.BadRequest(new ApiError("validation_error", "请先选择商品"));
            }

            var products = await db.Products.Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken);
            foreach (var product in products)
            {
                product.Status = request.Status;
                product.UpdatedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { updated = products.Count });
        });

        // 复制商品：快速按同一套规格建一条草稿。
        mall.MapPost("/products/{id:guid}/copy", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var source = await db.Products
                .AsNoTracking()
                .Include(x => x.Skus)
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (source is null) return Results.NotFound(new ApiError("product_not_found", "商品不存在"));

            var copy = new Product
            {
                Id = Guid.NewGuid(),
                CategoryId = source.CategoryId,
                Name = $"{source.Name}（副本）",
                Subtitle = source.Subtitle,
                CoverImageUrl = source.CoverImageUrl,
                ImagesJson = source.ImagesJson,
                DetailHtml = source.DetailHtml,
                PriceCents = source.PriceCents,
                OriginalPriceCents = source.OriginalPriceCents,
                Stock = source.Stock,
                SalesCount = 0,
                Status = ProductStatuses.Draft,
                SortOrder = source.SortOrder,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            foreach (var sku in source.Skus.OrderBy(x => x.SortOrder))
            {
                copy.Skus.Add(new ProductSku
                {
                    Id = Guid.NewGuid(),
                    ProductId = copy.Id,
                    Name = sku.Name,
                    PriceCents = sku.PriceCents,
                    OriginalPriceCents = sku.OriginalPriceCents,
                    Stock = sku.Stock,
                    SalesCount = 0,
                    SortOrder = sku.SortOrder,
                    IsEnabled = sku.IsEnabled
                });
            }
            db.Products.Add(copy);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { id = copy.Id, name = copy.Name });
        });

        // 删除商品：有订单的商品只允许下架，避免历史订单变成孤儿数据。
        mall.MapDelete("/products/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var product = await db.Products
                .Include(x => x.Skus)
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (product is null) return Results.NotFound(new ApiError("product_not_found", "商品不存在"));

            var used = await db.MallOrderItems.AnyAsync(x => x.ProductId == id, cancellationToken);
            if (used)
            {
                return Results.BadRequest(new ApiError(
                    "product_in_use",
                    "该商品已有订单记录，只能下架不能删除"));
            }

            db.Products.Remove(product);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });
    }

    // ---------------- 订单 ----------------
    private static void MapOrders(RouteGroupBuilder mall)
    {
        mall.MapGet("/orders", async (
            string? status,
            string? keyword,
            DateTime? from,
            DateTime? to,
            int? page,
            int? pageSize,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var query = BuildOrderQuery(db, status, keyword, from, to);
            var pageNumber = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 20, 1, 100);
            var total = await query.CountAsync(cancellationToken);
            var orders = await query
                .OrderByDescending(x => x.CreatedAt)
                .Skip((pageNumber - 1) * size)
                .Take(size)
                .ToListAsync(cancellationToken);

            return Results.Ok(new
            {
                total,
                page = pageNumber,
                pageSize = size,
                items = orders.Select(ToOrderRow)
            });
        });

        // 导出要放在 /orders/{id:guid} 之前，否则 export 会被当成 id 解析。
        mall.MapGet("/orders/export", async (
            string? status,
            string? keyword,
            DateTime? from,
            DateTime? to,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var query = BuildOrderQuery(db, status, keyword, from, to);
            var orders = await query
                .OrderByDescending(x => x.CreatedAt)
                .Take(5000)
                .ToListAsync(cancellationToken);

            var builder = new StringBuilder();
            builder.AppendLine("订单号,状态,支付状态,收货人,手机号,收货地址,商品件数,商品金额,运费,实付金额,快递公司,运单号,下单时间,支付时间,发货时间");
            foreach (var order in orders)
            {
                var label = OrderStatusLabels.TryGetValue(order.Status, out var value) ? value : order.Status;
                builder.AppendLine(string.Join(',', new[]
                {
                    Csv(order.OrderNumber),
                    Csv(label),
                    Csv(order.PaymentStatus),
                    Csv(order.ReceiverName),
                    Csv(order.ReceiverPhone),
                    Csv(string.Concat(order.Province, order.City, order.District, order.Detail)),
                    order.ItemCount.ToString(),
                    Yuan(order.ProductAmountCents).ToString("0.00"),
                    Yuan(order.FreightCents).ToString("0.00"),
                    Yuan(order.TotalAmountCents).ToString("0.00"),
                    Csv(order.ExpressCompany),
                    Csv(order.ExpressNumber),
                    Csv(order.CreatedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")),
                    Csv(order.PaidAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")),
                    Csv(order.ShippedAt?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"))
                }));
            }

            // 带 BOM，Excel 打开中文不乱码。
            var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(builder.ToString())).ToArray();
            return Results.File(bytes, "text/csv; charset=utf-8", $"mall-orders-{DateTime.Now:yyyyMMddHHmmss}.csv");
        });

        mall.MapGet("/orders/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var order = await db.MallOrders
                .AsNoTracking()
                .Include(x => x.Items)
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            return order is null
                ? Results.NotFound(new ApiError("order_not_found", "订单不存在"))
                : Results.Ok(ToOrderRow(order));
        });

        mall.MapPost("/orders/{id:guid}/ship", async (
            Guid id,
            MallShipRequest request,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var order = await db.MallOrders.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            if (order.Status != MallOrderStatuses.PendingShipment)
            {
                return Results.BadRequest(new ApiError("order_not_shippable", "只有待发货订单可以发货"));
            }
            if (string.IsNullOrWhiteSpace(request.ExpressNumber))
            {
                return Results.BadRequest(new ApiError("validation_error", "请填写运单号"));
            }

            order.ExpressCompany = string.IsNullOrWhiteSpace(request.ExpressCompany) ? "快递" : request.ExpressCompany.Trim();
            order.ExpressNumber = request.ExpressNumber.Trim();
            order.Status = MallOrderStatuses.PendingReceipt;
            order.ShippedAt = DateTime.UtcNow;
            order.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });

        // 改价：只在待付款阶段允许，改完同步商品金额，支付时按新金额下单。
        mall.MapPost("/orders/{id:guid}/price", async (
            Guid id,
            MallOrderPriceRequest request,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var order = await db.MallOrders.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            if (order.Status != MallOrderStatuses.PendingPayment)
            {
                return Results.BadRequest(new ApiError("order_not_payable", "只有待付款订单可以改价"));
            }
            var total = ToCents(request.TotalAmount);
            if (total <= 0)
            {
                return Results.BadRequest(new ApiError("validation_error", "改价金额必须大于 0"));
            }

            order.TotalAmountCents = total;
            order.ProductAmountCents = Math.Max(0, total - order.FreightCents);
            order.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true, totalAmount = Yuan(order.TotalAmountCents) });
        });

        // 关闭订单：释放库存，状态置为已取消。
        mall.MapPost("/orders/{id:guid}/close", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var order = await db.MallOrders
                .Include(x => x.Items)
                .SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (order is null) return Results.NotFound(new ApiError("order_not_found", "订单不存在"));
            if (order.Status != MallOrderStatuses.PendingPayment)
            {
                return Results.BadRequest(new ApiError("order_not_closable", "只有待付款订单可以关闭"));
            }

            order.Status = MallOrderStatuses.Cancelled;
            order.CancellationReason = "后台关闭";
            order.CancelledAt = DateTime.UtcNow;
            order.UpdatedAt = DateTime.UtcNow;

            var skuIds = order.Items.Select(x => x.SkuId).ToList();
            if (skuIds.Count > 0)
            {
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

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { ok = true });
        });
    }

    private static IQueryable<MallOrder> BuildOrderQuery(
        AppDbContext db,
        string? status,
        string? keyword,
        DateTime? from,
        DateTime? to)
    {
        var query = db.MallOrders
            .AsNoTracking()
            .Include(x => x.Items)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(status) &&
            !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            query = status.ToLowerInvariant() switch
            {
                "pendingpayment" => query.Where(x => x.Status == MallOrderStatuses.PendingPayment),
                "pendingshipment" => query.Where(x => x.Status == MallOrderStatuses.PendingShipment),
                "pendingreceipt" => query.Where(x => x.Status == MallOrderStatuses.PendingReceipt),
                "completed" => query.Where(x => x.Status == MallOrderStatuses.Completed),
                "cancelled" => query.Where(x => x.Status == MallOrderStatuses.Cancelled),
                "aftersale" => query.Where(x => x.Status == MallOrderStatuses.Refunding || x.Status == MallOrderStatuses.Refunded),
                _ => query
            };
        }
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var text = keyword.Trim();
            query = query.Where(x =>
                x.OrderNumber.Contains(text) ||
                x.ReceiverName.Contains(text) ||
                x.ReceiverPhone.Contains(text));
        }
        if (from is { } start)
        {
            var startUtc = DateTime.SpecifyKind(start.Date, DateTimeKind.Local).ToUniversalTime();
            query = query.Where(x => x.CreatedAt >= startUtc);
        }
        if (to is { } end)
        {
            var endUtc = DateTime.SpecifyKind(end.Date.AddDays(1), DateTimeKind.Local).ToUniversalTime();
            query = query.Where(x => x.CreatedAt < endUtc);
        }

        return query;
    }

    /// <summary>
    /// 商品详情的兜底清洗。后台编辑器提交前已经洗过一遍，这里防的是绕过页面直接调接口写入的脏数据。
    /// 只做安全相关的剔除（脚本、事件属性、javascript: 协议），不改动排版结构，
    /// 保证小程序 rich-text 渲染时不会执行脚本、也不会被异常标签打断。
    /// </summary>
    private static string SanitizeDetailHtml(string? html)
    {
        if (string.IsNullOrWhiteSpace(html)) return string.Empty;
        var value = html.Trim();
        if (value.Length > 200_000)
        {
            value = value[..200_000];
        }

        // 危险标签连内容一起删掉；剩余的自闭合写法再单独兜一次。
        value = Regex.Replace(
            value,
            @"<\s*(script|style|iframe|object|embed|link|meta|form|input|textarea|select)\b[^>]*>[\s\S]*?<\s*/\s*\1\s*>",
            string.Empty,
            RegexOptions.IgnoreCase);
        value = Regex.Replace(
            value,
            @"<\s*/?\s*(script|style|iframe|object|embed|link|meta|form|input|textarea|select)\b[^>]*>",
            string.Empty,
            RegexOptions.IgnoreCase);

        // on* 事件属性、javascript: / vbscript: 协议一律摘掉。
        value = Regex.Replace(
            value,
            @"\s+on[a-z]+\s*=\s*(?:""[^""]*""|'[^']*'|[^\s>]+)",
            string.Empty,
            RegexOptions.IgnoreCase);
        value = Regex.Replace(
            value,
            @"\s+(?:href|src)\s*=\s*(?:""[^""]*(?:javascript|vbscript)\s*:[^""]*""|'[^']*(?:javascript|vbscript)\s*:[^']*')",
            string.Empty,
            RegexOptions.IgnoreCase);

        return value;
    }

    private static object ToProductRow(Product product) => new
    {
        id = product.Id,
        name = product.Name,
        subtitle = product.Subtitle,
        categoryId = product.CategoryId,
        categoryName = product.Category?.Name,
        coverImage = product.CoverImageUrl,
        imagesJson = product.ImagesJson,
        detailHtml = product.DetailHtml,
        price = Yuan(product.PriceCents),
        originalPrice = product.OriginalPriceCents == null ? (decimal?)null : Yuan(product.OriginalPriceCents.Value),
        stock = product.Stock,
        sales = product.SalesCount,
        status = product.Status,
        sortOrder = product.SortOrder,
        createdAt = product.CreatedAt,
        updatedAt = product.UpdatedAt,
        skus = product.Skus
            .OrderBy(x => x.SortOrder)
            .Select(x => new
            {
                id = x.Id,
                name = x.Name,
                price = Yuan(x.PriceCents),
                originalPrice = x.OriginalPriceCents == null ? (decimal?)null : Yuan(x.OriginalPriceCents.Value),
                stock = x.Stock,
                isEnabled = x.IsEnabled
            })
    };

    private static object ToOrderRow(MallOrder order)
    {
        var label = OrderStatusLabels.TryGetValue(order.Status, out var value) ? value : order.Status;
        return new
        {
            id = order.Id,
            orderNumber = order.OrderNumber,
            status = order.Status,
            statusLabel = label,
            paymentStatus = order.PaymentStatus,
            productAmount = Yuan(order.ProductAmountCents),
            freight = Yuan(order.FreightCents),
            totalAmount = Yuan(order.TotalAmountCents),
            itemCount = order.ItemCount,
            receiverName = order.ReceiverName,
            receiverPhone = order.ReceiverPhone,
            fullAddress = string.Concat(order.Province, order.City, order.District, order.Detail),
            note = order.Note,
            expressCompany = order.ExpressCompany,
            expressNumber = order.ExpressNumber,
            cancellationReason = order.CancellationReason,
            paymentExpiresAt = order.PaymentExpiresAt,
            createdAt = order.CreatedAt,
            paidAt = order.PaidAt,
            shippedAt = order.ShippedAt,
            receivedAt = order.ReceivedAt,
            completedAt = order.CompletedAt,
            cancelledAt = order.CancelledAt,
            items = order.Items.Select(i => new
            {
                productId = i.ProductId,
                skuId = i.SkuId,
                name = i.ProductName,
                skuName = i.SkuName,
                coverImage = i.CoverImageUrl,
                price = Yuan(i.UnitPriceCents),
                quantity = i.Quantity,
                total = Yuan(i.TotalCents)
            })
        };
    }

    private static bool IsValidProductStatus(string? status) =>
        status is ProductStatuses.Active or ProductStatuses.Offline or ProductStatuses.Draft;

    private static decimal Yuan(int cents) => Math.Round(cents / 100m, 2);

    private static int ToCents(decimal yuan) => (int)Math.Round(yuan * 100m, MidpointRounding.AwayFromZero);

    private static string Csv(string? value)
    {
        var text = (value ?? string.Empty).Replace("\"", "\"\"");
        return text.Contains(',') || text.Contains('"') ? $"\"{text}\"" : text;
    }
}

public sealed record MallProductSkuRequest(
    Guid? Id,
    string Name,
    decimal Price,
    decimal? OriginalPrice,
    int Stock,
    bool IsEnabled = true);

public sealed record MallProductSaveRequest(
    Guid? Id,
    Guid CategoryId,
    string Name,
    string? Subtitle = null,
    string? CoverImage = null,
    string? ImagesJson = null,
    string? DetailHtml = null,
    string? Status = null,
    int SortOrder = 0,
    List<MallProductSkuRequest>? Skus = null);

public sealed record MallProductStatusRequest(string Status);

public sealed record MallProductBatchStatusRequest(List<Guid>? Ids, string Status);

public sealed record MallCategorySaveRequest(Guid? Id, string Name, int SortOrder = 0, bool IsEnabled = true);

public sealed record MallShipRequest(string? ExpressCompany, string ExpressNumber);

public sealed record MallOrderPriceRequest(decimal TotalAmount);
