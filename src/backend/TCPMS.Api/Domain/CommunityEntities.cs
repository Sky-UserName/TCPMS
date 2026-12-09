namespace TCPMS.Api.Domain;

/// <summary>
/// 社区帖子状态。与住宿订单、商城订单都无关，是独立的内容审核状态机：
/// Pending（待审）→ Published（已发布）/ Rejected（已拒绝），已发布的还能被后台 Removed（下架）。
/// 机审通过直接落 Published，机审未配置或调用失败时落 Pending，由后台人工处理，安全优先。
/// </summary>
public static class CommunityPostStatuses
{
    public const string Pending = "Pending";
    public const string Published = "Published";
    public const string Rejected = "Rejected";
    public const string Removed = "Removed";

    public static readonly string[] All = [Pending, Published, Rejected, Removed];

    public static string LabelOf(string? status) => status switch
    {
        Published => "已发布",
        Pending => "待审核",
        Rejected => "已拒绝",
        Removed => "已下架",
        _ => "未知"
    };
}

public static class CommunityCommentStatuses
{
    public const string Published = "Published";
    public const string Removed = "Removed";
}

/// <summary>
/// 话题。首期由后台维护，用户发布时只能选现成话题，避免出现大量同义或空话题。
/// </summary>
public class CommunityTopic
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsEnabled { get; set; } = true;
    /// <summary>该话题下已发布帖子数，冗余计数避免列表页聚合查询。</summary>
    public int PostCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public ICollection<CommunityPost> Posts { get; set; } = new List<CommunityPost>();
}

/// <summary>
/// 社区帖子。图片存 JSON 数组字符串（与商品轮播图一致的做法），不再单开图片表。
/// </summary>
public class CommunityPost
{
    public Guid Id { get; set; }
    public Guid AuthorUserId { get; set; }
    public Guid? TopicId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    /// <summary>图片地址数组，JSON 字符串，最多 9 张。</summary>
    public string? ImagesJson { get; set; }
    public string Status { get; set; } = CommunityPostStatuses.Pending;
    /// <summary>审核备注：机审命中原因或后台拒绝理由，用户端只在被拒时展示。</summary>
    public string? ModerationNote { get; set; }
    public bool IsPinned { get; set; }
    public bool IsFeatured { get; set; }
    public int LikeCount { get; set; }
    public int CommentCount { get; set; }
    public int ViewCount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public WxUser? Author { get; set; }
    public CommunityTopic? Topic { get; set; }
    public ICollection<CommunityComment> Comments { get; set; } = new List<CommunityComment>();
}

public class CommunityComment
{
    public Guid Id { get; set; }
    public Guid PostId { get; set; }
    public Guid AuthorUserId { get; set; }
    public string Content { get; set; } = string.Empty;
    public string Status { get; set; } = CommunityCommentStatuses.Published;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public CommunityPost? Post { get; set; }
    public WxUser? Author { get; set; }
}

/// <summary>
/// 点赞关系。PostId + UserId 复合主键，天然去重，重复点赞只会有一次写入。
/// </summary>
public class CommunityLike
{
    public Guid PostId { get; set; }
    public Guid UserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
