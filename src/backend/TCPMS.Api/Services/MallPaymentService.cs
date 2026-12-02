using Microsoft.EntityFrameworkCore;
using TCPMS.Api.Domain;
using TCPMS.Api.Infrastructure;

namespace TCPMS.Api.Services;

/// <summary>
/// 商城订单支付状态流转。与住宿订单的 PaymentOrderService 分开：
/// 住宿订单支付成功后进入「待核销」，商城订单进入「待发货」，后续链路完全不同。
/// </summary>
public static class MallPaymentService
{
    /// <summary>
    /// 标记商城订单已支付。幂等：重复回调直接返回 false，不会重复累加销量。
    /// </summary>
    public static async Task<bool> MarkOrderPaidAsync(
        AppDbContext db,
        MallOrder order,
        string transactionNumber,
        string? rawCallback,
        CancellationToken cancellationToken)
    {
        if (order.PaymentStatus == "Paid" || order.Status != MallOrderStatuses.PendingPayment)
        {
            return false;
        }

        order.Status = MallOrderStatuses.PendingShipment;
        order.PaymentStatus = "Paid";
        order.PaidAt = DateTime.UtcNow;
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
                sku.SalesCount += item.Quantity;
                if (sku.Product is not null)
                {
                    sku.Product.SalesCount += item.Quantity;
                }
            }
        }

        return true;
    }
}
