using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TCPMS.Api.Contracts;
using TCPMS.Api.Domain;
using TCPMS.Api.Infrastructure;

namespace TCPMS.Api;

/// <summary>
/// 社区后台：内容审核与话题维护。
/// 机审通过的内容会直接发布，所以后台的价值在于「抽查与下架」，列表默认按时间倒序，
/// 待审（Pending）单独一个页签，避免漏审。
/// </summary>
public static class CommunityAdminEndpoints
{
    public static void MapCommunityAdminEndpoints(this IEndpointRouteBuilder admin)
    {
        var group = admin.MapGroup("/community").WithTags("社区管理");

        group.MapGet("/topics", async (AppDbContext db, CancellationToken cancellationToken) =>
        {
            var topics = await db.CommunityTopics.AsNoTracking()
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.CreatedAt)
                .Select(x => new
                {
                    x.Id,
                    x.Name,
                    x.SortOrder,
                    x.IsEnabled,
                    x.PostCount,
                    x.CreatedAt
                })
                .ToListAsync(cancellationToken);
            return Results.Ok(topics);
        });

        group.MapPost("/topics", async (
            CommunityTopicRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length < 1 || name.Length > 20)
            {
                return Results.BadRequest(new ApiError("community_topic_name_invalid", "话题名称需要 1-20 个字"));
            }
            var duplicated = await db.CommunityTopics
                .AnyAsync(x => x.Name == name, cancellationToken);
            if (duplicated)
            {
                return Results.BadRequest(new ApiError("community_topic_exists", "该话题已存在"));
            }

            var topic = new CommunityTopic
            {
                Id = Guid.NewGuid(),
                Name = name,
                SortOrder = request.SortOrder,
                IsEnabled = request.IsEnabled,
                CreatedAt = DateTime.UtcNow
            };
            db.CommunityTopics.Add(topic);
            db.AuditLogs.Add(CreateAudit(principal, "admin.community.topic.create", "CommunityTopic", topic.Id.ToString(), name));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { topic.Id, topic.Name, topic.SortOrder, topic.IsEnabled, topic.PostCount });
        });

        group.MapPost("/topics/{id:guid}", async (
            Guid id,
            CommunityTopicRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var topic = await db.CommunityTopics.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (topic is null) return Results.NotFound(new ApiError("community_topic_not_found", "话题不存在"));

            var name = (request.Name ?? string.Empty).Trim();
            if (name.Length < 1 || name.Length > 20)
            {
                return Results.BadRequest(new ApiError("community_topic_name_invalid", "话题名称需要 1-20 个字"));
            }
            var duplicated = await db.CommunityTopics
                .AnyAsync(x => x.Name == name && x.Id != id, cancellationToken);
            if (duplicated)
            {
                return Results.BadRequest(new ApiError("community_topic_exists", "该话题已存在"));
            }

            topic.Name = name;
            topic.SortOrder = request.SortOrder;
            topic.IsEnabled = request.IsEnabled;
            db.AuditLogs.Add(CreateAudit(principal, "admin.community.topic.update", "CommunityTopic", topic.Id.ToString(), name));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { topic.Id, topic.Name, topic.SortOrder, topic.IsEnabled, topic.PostCount });
        });

        group.MapDelete("/topics/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var topic = await db.CommunityTopics.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (topic is null) return Results.NotFound(new ApiError("community_topic_not_found", "话题不存在"));

            // 话题下还有帖子时不允许删，避免帖子突然失去归属；想停用可以把 IsEnabled 关掉。
            var postCount = await db.CommunityPosts.CountAsync(x => x.TopicId == id, cancellationToken);
            if (postCount > 0)
            {
                return Results.BadRequest(new ApiError("community_topic_in_use", $"该话题下还有 {postCount} 条帖子，先停用或移出后再删"));
            }

            db.CommunityTopics.Remove(topic);
            db.AuditLogs.Add(CreateAudit(principal, "admin.community.topic.delete", "CommunityTopic", topic.Id.ToString(), topic.Name));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { deleted = true });
        });

        group.MapGet("/posts", async (
            string? status,
            string? keyword,
            int? page,
            int? pageSize,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var currentPage = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 10, 1, 50);

            var query = db.CommunityPosts.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(status) && CommunityPostStatuses.All.Contains(status))
            {
                query = query.Where(x => x.Status == status);
            }
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var text = keyword.Trim();
                query = query.Where(x =>
                    x.Title.Contains(text) ||
                    x.Content.Contains(text) ||
                    (x.Author != null && x.Author.Nickname != null && x.Author.Nickname.Contains(text)));
            }

            var total = await query.CountAsync(cancellationToken);
            var rows = await query
                .OrderByDescending(x => x.CreatedAt)
                .Skip((currentPage - 1) * size)
                .Take(size)
                .Select(x => new
                {
                    x.Id,
                    x.Title,
                    x.Content,
                    x.ImagesJson,
                    x.Status,
                    x.ModerationNote,
                    x.IsPinned,
                    x.IsFeatured,
                    x.LikeCount,
                    x.CommentCount,
                    x.ViewCount,
                    x.CreatedAt,
                    x.AuthorUserId,
                    AuthorName = x.Author != null ? x.Author.Nickname : null,
                    AuthorAvatar = x.Author != null ? x.Author.AvatarUrl : null,
                    TopicName = x.Topic != null ? x.Topic.Name : null
                })
                .ToListAsync(cancellationToken);

            var items = rows.Select(x => new
            {
                id = x.Id,
                title = x.Title,
                summary = BuildSummary(x.Content, 80),
                content = x.Content,
                images = ParseImages(x.ImagesJson),
                status = x.Status,
                statusLabel = CommunityPostStatuses.LabelOf(x.Status),
                moderationNote = x.ModerationNote,
                isPinned = x.IsPinned,
                isFeatured = x.IsFeatured,
                likeCount = x.LikeCount,
                commentCount = x.CommentCount,
                viewCount = x.ViewCount,
                createdAt = x.CreatedAt,
                authorId = x.AuthorUserId,
                authorName = string.IsNullOrWhiteSpace(x.AuthorName) ? "匿名租客" : x.AuthorName,
                authorAvatar = x.AuthorAvatar ?? string.Empty,
                topicName = x.TopicName ?? string.Empty
            }).ToList();

            return Results.Ok(new
            {
                items,
                total,
                page = currentPage,
                pageSize = size,
                hasMore = currentPage * size < total
            });
        });

        group.MapGet("/posts/{id:guid}", async (
            Guid id,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var post = await db.CommunityPosts
                .Include(x => x.Author)
                .Include(x => x.Topic)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null) return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在"));

            var comments = await db.CommunityComments.AsNoTracking()
                .Where(x => x.PostId == id && x.Status == CommunityCommentStatuses.Published)
                .OrderByDescending(x => x.CreatedAt)
                .Take(50)
                .Select(x => new
                {
                    id = x.Id,
                    content = x.Content,
                    createdAt = x.CreatedAt,
                    authorName = x.Author != null && x.Author.Nickname != null ? x.Author.Nickname : "匿名租客"
                })
                .ToListAsync(cancellationToken);

            return Results.Ok(new
            {
                id = post.Id,
                title = post.Title,
                content = post.Content,
                images = ParseImages(post.ImagesJson),
                status = post.Status,
                statusLabel = CommunityPostStatuses.LabelOf(post.Status),
                moderationNote = post.ModerationNote,
                isPinned = post.IsPinned,
                isFeatured = post.IsFeatured,
                likeCount = post.LikeCount,
                commentCount = post.CommentCount,
                viewCount = post.ViewCount,
                createdAt = post.CreatedAt,
                updatedAt = post.UpdatedAt,
                authorId = post.AuthorUserId,
                authorName = string.IsNullOrWhiteSpace(post.Author?.Nickname) ? "匿名租客" : post.Author!.Nickname!,
                authorAvatar = post.Author?.AvatarUrl ?? string.Empty,
                topicId = post.TopicId,
                topicName = post.Topic?.Name ?? string.Empty,
                comments
            });
        });

        group.MapPost("/posts/{id:guid}/moderate", async (
            Guid id,
            CommunityModerateRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null) return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在"));

            var action = (request.Action ?? string.Empty).Trim().ToLowerInvariant();
            if (action is not ("approve" or "reject"))
            {
                return Results.BadRequest(new ApiError("community_action_invalid", "操作只支持 approve 或 reject"));
            }

            var wasPublished = post.Status == CommunityPostStatuses.Published;
            if (action == "approve")
            {
                post.Status = CommunityPostStatuses.Published;
                post.ModerationNote = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
                if (!wasPublished)
                {
                    await IncreaseTopicCountAsync(db, post.TopicId, cancellationToken);
                }
            }
            else
            {
                post.Status = CommunityPostStatuses.Rejected;
                post.ModerationNote = string.IsNullOrWhiteSpace(request.Note) ? "内容不符合社区规范" : request.Note.Trim();
                if (wasPublished)
                {
                    await DecreaseTopicCountAsync(db, post.TopicId, cancellationToken);
                }
            }
            post.UpdatedAt = DateTime.UtcNow;

            db.AuditLogs.Add(CreateAudit(
                principal,
                $"admin.community.post.{action}",
                "CommunityPost",
                post.Id.ToString(),
                post.Title));
            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                id = post.Id,
                status = post.Status,
                statusLabel = CommunityPostStatuses.LabelOf(post.Status),
                moderationNote = post.ModerationNote
            });
        });

        group.MapPost("/posts/{id:guid}/flags", async (
            Guid id,
            CommunityFlagsRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null) return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在"));

            if (request.IsPinned.HasValue) post.IsPinned = request.IsPinned.Value;
            if (request.IsFeatured.HasValue) post.IsFeatured = request.IsFeatured.Value;
            post.UpdatedAt = DateTime.UtcNow;

            db.AuditLogs.Add(CreateAudit(
                principal,
                "admin.community.post.flags",
                "CommunityPost",
                post.Id.ToString(),
                $"置顶={post.IsPinned} 加精={post.IsFeatured}"));
            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new { id = post.Id, isPinned = post.IsPinned, isFeatured = post.IsFeatured });
        });

        group.MapDelete("/posts/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null) return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在"));

            var wasPublished = post.Status == CommunityPostStatuses.Published;
            post.Status = CommunityPostStatuses.Removed;
            post.ModerationNote = "后台下架";
            post.UpdatedAt = DateTime.UtcNow;
            if (wasPublished)
            {
                await DecreaseTopicCountAsync(db, post.TopicId, cancellationToken);
            }

            db.AuditLogs.Add(CreateAudit(principal, "admin.community.post.remove", "CommunityPost", post.Id.ToString(), post.Title));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { removed = true });
        });

        group.MapDelete("/comments/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var comment = await db.CommunityComments.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (comment is null) return Results.NotFound(new ApiError("community_comment_not_found", "评论不存在"));

            if (comment.Status == CommunityCommentStatuses.Published)
            {
                comment.Status = CommunityCommentStatuses.Removed;
                var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == comment.PostId, cancellationToken);
                if (post is not null)
                {
                    post.CommentCount = Math.Max(0, post.CommentCount - 1);
                }
            }

            db.AuditLogs.Add(CreateAudit(principal, "admin.community.comment.remove", "CommunityComment", comment.Id.ToString()));
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { removed = true });
        });
    }

    private static async Task IncreaseTopicCountAsync(AppDbContext db, Guid? topicId, CancellationToken cancellationToken)
    {
        if (!topicId.HasValue) return;
        var topic = await db.CommunityTopics.FirstOrDefaultAsync(x => x.Id == topicId.Value, cancellationToken);
        if (topic is not null) topic.PostCount += 1;
    }

    private static async Task DecreaseTopicCountAsync(AppDbContext db, Guid? topicId, CancellationToken cancellationToken)
    {
        if (!topicId.HasValue) return;
        var topic = await db.CommunityTopics.FirstOrDefaultAsync(x => x.Id == topicId.Value, cancellationToken);
        if (topic is not null) topic.PostCount = Math.Max(0, topic.PostCount - 1);
    }

    private static List<string> ParseImages(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<List<string>>(json)?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList() ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private static string BuildSummary(string? content, int maxLength)
    {
        var text = (content ?? string.Empty).Replace("\r", string.Empty).Replace('\n', ' ').Trim();
        return text.Length <= maxLength ? text : text[..maxLength] + "…";
    }

    private static Guid? GetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static AuditLog CreateAudit(
        ClaimsPrincipal principal,
        string action,
        string resourceType,
        string resourceId,
        string? summary = null) => new()
    {
        Id = Guid.NewGuid(),
        ActorId = GetUserId(principal),
        ActorType = "Admin",
        Action = action,
        ResourceType = resourceType,
        ResourceId = resourceId,
        Summary = summary,
        CreatedAt = DateTime.UtcNow
    };
}

public sealed record CommunityTopicRequest(string? Name, int SortOrder = 0, bool IsEnabled = true);

public sealed record CommunityModerateRequest(string? Action, string? Note = null);

public sealed record CommunityFlagsRequest(bool? IsPinned = null, bool? IsFeatured = null);
