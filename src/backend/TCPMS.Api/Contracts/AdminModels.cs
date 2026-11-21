using System.Text.Json;

namespace TCPMS.Api.Contracts;

public sealed record RoomTypeRequest(
    Guid StoreId,
    string Name,
    string Kind,
    int BedCount,
    string? Gender,
    int MaxGuests,
    int BasePriceCents,
    string? Description,
    string? FacilitiesJson,
    string? ImageUrlsJson,
    bool IsPublished,
    string? ApprovalStatus,
    string? LongName = null,
    string? RoomCategory = null,
    string? TagsJson = null,
    string? ServicesJson = null,
    string? BathroomFacilitiesJson = null,
    string? NearbyFacilitiesJson = null,
    string? CheckInTime = null,
    string? CheckOutTime = null,
    string? CancellationRule = null,
    string? JoinRule = null,
    decimal? Area = null,
    string? Orientation = null,
    int RoomCount = 1,
    string? Layout = null,
    int DefaultInventory = 0,
    int SortOrder = 0,
    bool IsDraft = false,
    string? RejectionReason = null,
    int ChildCapacity = 0);

public sealed record RoomTypeReviewRequest(
    bool Approved,
    string? RejectionReason);

public sealed record RoomUnitRequest(
    Guid RoomTypeId,
    string Code,
    string Kind,
    string? Gender,
    string Status,
    string? Note);

public sealed record BulkPriceRequest(
    Guid RoomTypeId,
    DateTime From,
    DateTime To,
    int PriceCents,
    string? Source,
    int? TotalQuantity = null);

public sealed record InventoryAdjustRequest(
    Guid RoomTypeId,
    DateTime From,
    DateTime To,
    int Delta,
    string Reason);

public sealed record CheckInRequest(
    IReadOnlyList<string>? ResourceCodes,
    string? Note);

public sealed record CreateRefundRequest(
    int AmountCents,
    string Reason);

public sealed record AdminUserRequest(
    string Username,
    string DisplayName,
    string? Password,
    string? PhoneNumber,
    Guid? StoreId,
    bool IsEnabled,
    IReadOnlyList<Guid>? RoleIds);

public sealed record AdminUserItem(
    Guid Id,
    string Username,
    string DisplayName,
    string? PhoneNumber,
    Guid? StoreId,
    string? StoreName,
    bool IsEnabled,
    bool MustChangePassword,
    DateTime? LastLoginAt,
    IReadOnlyList<string> Roles);

public sealed record AdminMemberItem(
    Guid Id,
    string OpenId,
    string? Nickname,
    string? Phone,
    string? Avatar,
    string? Gender,
    int BalanceCents,
    int CommissionCents,
    int DirectUserCount,
    int IndirectUserCount,
    DateTime? LastLoginAt,
    DateTime CreatedAt,
    bool IsEnabled);

public sealed record AdminMemberPage(
    IReadOnlyList<AdminMemberItem> Items,
    int Total,
    int Page,
    int PageSize);

public sealed record AdminMemberRequest(
    string OpenId,
    string? Nickname,
    string? PhoneNumber,
    string? AvatarUrl,
    string? Gender,
    int BalanceCents,
    int CommissionCents,
    Guid? ParentUserId,
    bool IsEnabled);

public sealed record AdminReviewItem(
    Guid Id,
    Guid OrderId,
    Guid StoreId,
    Guid RoomTypeId,
    string User,
    string Store,
    string Room,
    string? Image,
    IReadOnlyList<string> Images,
    string Content,
    int Score,
    string Status,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    string? ReviewComment);

public sealed record AdminReviewRequest(
    string? Content,
    int? Score,
    string? Status,
    string? ReviewComment,
    IReadOnlyList<string>? Images = null);

public sealed record ManagedItemRequest(JsonElement Data);

public sealed record PermissionMenuRequest(
    string Key,
    string Title,
    string IconKey,
    string? IconUrl,
    string Route,
    int Weight,
    string Status);

public sealed record PermissionMenuItem(
    string Key,
    string Title,
    string IconKey,
    string? IconUrl,
    string Route,
    int Weight,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record PermissionMenuSyncRequest(
    IReadOnlyList<PermissionMenuRequest> Items);

public sealed record SubscriptionTemplateParameter(
    string Description,
    string Field,
    string MappingField);

public sealed record SubscriptionTemplateRequest(
    string? Type,
    string Identifier,
    string Name,
    string TemplateId,
    IReadOnlyList<SubscriptionTemplateParameter>? Parameters,
    bool IsEnabled = true);

public sealed record SubscriptionTemplateItem(
    Guid Id,
    string Type,
    string Identifier,
    string Name,
    string TemplateId,
    IReadOnlyList<SubscriptionTemplateParameter> Parameters,
    bool IsEnabled,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record MessageLogRequest(
    Guid? SubscriptionTemplateId,
    string? TemplateName,
    string TemplateId,
    Guid? MemberId,
    string? OpenId,
    JsonElement? Template,
    JsonElement? SendResult,
    string? SendStatus);

public sealed record MessageLogItem(
    Guid Id,
    Guid? SubscriptionTemplateId,
    string TemplateName,
    string TemplateId,
    Guid? MemberId,
    string? OpenId,
    string? Template,
    string? SendResult,
    string SendStatus,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record MessageLogPage(
    IReadOnlyList<MessageLogItem> Items,
    int Total,
    int Page,
    int PageSize);

public sealed record StoreStaffRequest(
    string Username,
    string? DisplayName,
    string? Gender,
    string? Phone,
    string Status,
    Guid? StoreId,
    IReadOnlyList<string>? Permissions,
    Guid? WxUserId = null);

public sealed record StoreStaffItem(
    Guid Id,
    string Username,
    string DisplayName,
    string Gender,
    string? Phone,
    string Status,
    Guid? StoreId,
    string? StoreName,
    IReadOnlyList<string> Permissions,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    Guid? WxUserId = null);

public sealed record ReviewWithdrawalRequest(
    bool Approved,
    string? Comment);

public sealed record CompleteWithdrawalRequest(
    int ActualAmountCents,
    string? PaymentVoucherUrl,
    string? PaymentReference);

public sealed record AdminWithdrawalItem(
    Guid Id,
    Guid StoreId,
    string Store,
    string WithdrawalNumber,
    string Account,
    int Amount,
    int? ActualAmountCents,
    string PayoutAccountName,
    string PayoutBankName,
    string PayoutBankBranch,
    string PayoutCardNumber,
    string Status,
    string? PaymentVoucherUrl,
    string? PaymentReference,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    DateTime? CompletedAt,
    DateTime UpdatedAt,
    string? ReviewComment);

public sealed record AdminIncomeItem(
    string Id,
    Guid StoreId,
    string Store,
    int Orders,
    int Income,
    int Refund,
    int Settlement,
    DateTime Date);

public sealed record RoleItem(
    Guid Id,
    string Name,
    string Code,
    int UserCount);

public sealed record AdminRegionItem(
    string Code,
    string? ParentCode,
    string Name,
    string ShortName,
    string FullName,
    string Level,
    string? Initial,
    bool IsHot,
    bool IsEnabled,
    int SortOrder);

public sealed record RegionRequest(
    string? Code,
    string? ParentCode,
    string? Name,
    string? ShortName,
    string? FullName,
    string? Level,
    string? Initial,
    bool IsHot = false,
    bool IsEnabled = true,
    int SortOrder = 0);

public sealed record AdminRegionTreeItem(
    string Code,
    string? ParentCode,
    string Name,
    string ShortName,
    string FullName,
    string Level,
    string? Initial,
    bool IsHot,
    bool IsEnabled,
    int SortOrder,
    IReadOnlyList<AdminRegionTreeItem> Children);

public sealed record RoomUnitItem(
    Guid Id,
    Guid StoreId,
    Guid RoomTypeId,
    string Code,
    string Kind,
    string? Gender,
    string Status,
    string? Note);

public sealed record AdminRoomTypeItem(
    Guid Id,
    Guid StoreId,
    string StoreName,
    string Name,
    string Kind,
    int BedCount,
    string? Gender,
    int MaxGuests,
    int BasePriceCents,
    string? Description,
    string? FacilitiesJson,
    string? ImageUrlsJson,
    bool IsPublished,
    string ApprovalStatus,
    int ResourceCount,
    string? LongName = null,
    string? RoomCategory = null,
    string? TagsJson = null,
    string? ServicesJson = null,
    string? BathroomFacilitiesJson = null,
    string? NearbyFacilitiesJson = null,
    string? CheckInTime = null,
    string? CheckOutTime = null,
    string? CancellationRule = null,
    string? JoinRule = null,
    decimal? Area = null,
    string? Orientation = null,
    int RoomCount = 1,
    string? Layout = null,
    int DefaultInventory = 0,
    int SortOrder = 0,
    bool IsDraft = false,
    string? RejectionReason = null,
    DateTime? ReviewedAt = null,
    DateTime? CreatedAt = null,
    DateTime? UpdatedAt = null,
    int TotalBookings = 0,
    int ChildCapacity = 0);

public sealed record PriceCalendarItem(
    Guid Id,
    Guid RoomTypeId,
    DateTime Date,
    int PriceCents,
    string Source);

public sealed record InventorySummaryItem(
    Guid Id,
    Guid StoreId,
    Guid RoomTypeId,
    DateTime Date,
    int TotalQuantity,
    int LockedQuantity,
    int SoldQuantity,
    int AvailableQuantity,
    DateTime UpdatedAt);

public sealed record AdminOrderDetail(
    Guid Id,
    string OrderNumber,
    Guid WxUserId,
    string UserNickname,
    string? VerificationCode,
    Guid StoreId,
    string StoreName,
    Guid RoomTypeId,
    string RoomTypeName,
    DateTime CheckIn,
    DateTime CheckOut,
    int Quantity,
    int GuestCount,
    int TotalAmountCents,
    string Currency,
    string Status,
    string PaymentStatus,
    string? GuestSnapshotJson,
    string? AssignedResourcesJson,
    DateTime? CheckedInAt,
    DateTime? CheckedOutAt,
    DateTime CreatedAt,
    DateTime? PaymentExpiresAt,
    IReadOnlyList<PaymentItem> Payments,
    IReadOnlyList<RefundItem> Refunds,
    int ActualPaidAmountCents,
    DateTime? PaidAt,
    string VerificationStatus,
    DateTime? VerifiedAt,
    DateTime? RefundedAt,
    string? Note);

public sealed record AdminOrderListItem(
    Guid Id,
    Guid WxUserId,
    string UserNickname,
    string OrderNumber,
    int TotalAmountCents,
    int ActualPaidAmountCents,
    string Status,
    string PaymentStatus,
    DateTime? PaidAt,
    string VerificationStatus,
    DateTime? VerifiedAt,
    DateTime? RefundedAt,
    DateTime CheckIn,
    DateTime CheckOut,
    Guid StoreId,
    string StoreName,
    Guid RoomTypeId,
    string RoomTypeName,
    string? Note,
    int GuestCount,
    int Quantity,
    DateTime CreatedAt,
    string? VerificationCode);

public sealed record PaymentItem(
    Guid Id,
    string TransactionNumber,
    string Provider,
    int AmountCents,
    string Status,
    DateTime CreatedAt,
    DateTime? PaidAt);

public sealed record RefundItem(
    Guid Id,
    string RefundNumber,
    int AmountCents,
    string Reason,
    string Status,
    string? ReviewComment,
    string? ProviderRefundNumber,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    DateTime? CompletedAt);

public sealed record AdminRefundItem(
    Guid Id,
    Guid OrderId,
    string OrderNumber,
    string StoreName,
    string RoomTypeName,
    int AmountCents,
    string Reason,
    string Status,
    string? ReviewComment,
    DateTime CreatedAt,
    DateTime? ReviewedAt,
    string? ProviderRefundNumber);

public sealed record DashboardTrendItem(
    DateTime Date,
    int OrderCount,
    int PaidOrderCount,
    int SalesCents,
    int RefundCents);

public sealed record DashboardStoreRankItem(
    Guid StoreId,
    string StoreName,
    int OrderCount,
    int SalesCents);

public sealed record AdminNotificationItem(
    string Id,
    string Type,
    string Title,
    string Description,
    string View,
    string Tone,
    DateTime CreatedAt,
    Guid? ResourceId,
    string? ResourceNumber,
    string? StoreName);

public sealed record AdminNotificationCenter(
    int PendingCount,
    int PendingOrderCount,
    int PendingRefundCount,
    int PendingStoreReviewCount,
    int PendingRoomReviewCount,
    int PendingReviewCount,
    int PendingWithdrawalCount,
    DateTime GeneratedAt,
    IReadOnlyList<AdminNotificationItem> Items);
