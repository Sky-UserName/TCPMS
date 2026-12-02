namespace TCPMS.Api.Domain;

public static class ProductStatuses
{
    public const string Draft = "Draft";
    public const string Active = "Active";
    public const string Offline = "Offline";
}

/// <summary>
/// 商城订单状态。与住宿订单（OrderStatuses）完全独立：
/// 住宿是「支付→核销→入住」，商城是「支付→发货→收货」，两套状态机不能混用。
/// </summary>
public static class MallOrderStatuses
{
    public const string PendingPayment = "PendingPayment";
    public const string PendingShipment = "PendingShipment";
    public const string PendingReceipt = "PendingReceipt";
    public const string Completed = "Completed";
    public const string Cancelled = "Cancelled";
    public const string Refunding = "Refunding";
    public const string Refunded = "Refunded";
}

/// <summary>
/// 商城订单号规则。住宿单是 TCP 前缀，商城单固定用 SPM 前缀，
/// 微信支付回调据此判断该去哪张表找订单，避免串单。
/// </summary>
public static class MallOrderNumbers
{
    public const string Prefix = "SPM";

    public static bool IsMallOrder(string? orderNumber) =>
        !string.IsNullOrWhiteSpace(orderNumber) &&
        orderNumber.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    public static string Create() =>
        $"{Prefix}{DateTime.Now:yyyyMMddHHmmss}{Random.Shared.Next(100000, 1000000)}";
}

public class ProductCategory
{    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<Product> Products { get; set; } = new List<Product>();
}

public class Product
{
    public Guid Id { get; set; }
    public Guid CategoryId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public string? CoverImageUrl { get; set; }
    /// <summary>轮播图数组，存 JSON 字符串，避免再开一张图片表。</summary>
    public string? ImagesJson { get; set; }
    /// <summary>图文详情，存富文本 HTML。</summary>
    public string? DetailHtml { get; set; }
    /// <summary>展示价（取所有在售 SKU 的最低价），单位分。</summary>
    public int PriceCents { get; set; }
    public int? OriginalPriceCents { get; set; }
    /// <summary>总库存，等于各 SKU 之和，仅用于列表展示与售罄判断。</summary>
    public int Stock { get; set; }
    public int SalesCount { get; set; }
    public string Status { get; set; } = ProductStatuses.Draft;
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ProductCategory? Category { get; set; }
    public ICollection<ProductSku> Skus { get; set; } = new List<ProductSku>();
}

public class ProductSku
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int PriceCents { get; set; }
    public int? OriginalPriceCents { get; set; }
    public int Stock { get; set; }
    public int SalesCount { get; set; }
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;
    public Product? Product { get; set; }
}

public class UserAddress
{
    public Guid Id { get; set; }
    public Guid WxUserId { get; set; }
    public string ReceiverName { get; set; } = string.Empty;
    public string Phone { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class MallOrder
{
    public Guid Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public Guid WxUserId { get; set; }
    public string Status { get; set; } = MallOrderStatuses.PendingPayment;
    public string PaymentStatus { get; set; } = "Unpaid";
    public int ProductAmountCents { get; set; }
    public int FreightCents { get; set; }
    public int TotalAmountCents { get; set; }
    public int ItemCount { get; set; }

    // 收货信息按下单当时快照保存，后续改地址不影响历史订单。
    public string ReceiverName { get; set; } = string.Empty;
    public string ReceiverPhone { get; set; } = string.Empty;
    public string Province { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;

    public string? Note { get; set; }
    public string? ExpressCompany { get; set; }
    public string? ExpressNumber { get; set; }
    public string? CancellationReason { get; set; }
    public DateTime PaymentExpiresAt { get; set; }
    public DateTime? PaidAt { get; set; }
    public DateTime? ShippedAt { get; set; }
    public DateTime? ReceivedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<MallOrderItem> Items { get; set; } = new List<MallOrderItem>();
}

public class MallOrderItem
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Guid ProductId { get; set; }
    public Guid SkuId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string SkuName { get; set; } = string.Empty;
    public string? CoverImageUrl { get; set; }
    public int UnitPriceCents { get; set; }
    public int Quantity { get; set; }
    public int TotalCents { get; set; }
    public MallOrder? Order { get; set; }
}
