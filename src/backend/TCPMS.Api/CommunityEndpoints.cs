using System.Security.Claims;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TCPMS.Api.Contracts;
using TCPMS.Api.Domain;
using TCPMS.Api.Infrastructure;
using TCPMS.Api.Services;

namespace TCPMS.Api;

/// <summary>
/// 租客社区接口。
/// 约定：
/// 1) 浏览公开，发帖 / 评论 / 点赞必须登录（Miniapp 策略）；
/// 2) 帖子状态机独立于订单，机审通过直接发布，机审异常进待审，绝不默认放行；
/// 3) 图片存相对路径（/uploads/...），返回时按当前请求域名补全，换域名不用回库改数据。
/// </summary>
public static class CommunityEndpoints
{
    private const int MaxImages = 9;
    private const int MaxTitleLength = 30;
    private const int MaxContentLength = 500;
    private const int MaxCommentLength = 200;

    public static void MapCommunityEndpoints(this IEndpointRouteBuilder api)
    {
        var catalog = api.MapGroup("/community").WithTags("社区");

        catalog.MapGet("/topics", async (AppDbContext db, CancellationToken cancellationToken) =>
        {
            var topics = await db.CommunityTopics.AsNoTracking()
                .Where(x => x.IsEnabled)
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.CreatedAt)
                .Select(x => new { x.Id, x.Name, x.PostCount })
                .ToListAsync(cancellationToken);
            return Results.Ok(topics);
        });

        catalog.MapGet("/posts", async (
            string? topicId,
            string? sort,
            string? keyword,
            int? page,
            int? pageSize,
            HttpRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var currentPage = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 10, 1, 30);
            var userId = GetUserId(principal);

            var query = db.CommunityPosts.AsNoTracking()
                .Where(x => x.Status == CommunityPostStatuses.Published);

            if (!string.IsNullOrWhiteSpace(topicId) && Guid.TryParse(topicId, out var topicGuid))
            {
                query = query.Where(x => x.TopicId == topicGuid);
            }

            // 搜索框走标题 + 正文的模糊匹配，够用且不引入分词依赖。
            var trimmedKeyword = keyword?.Trim();
            if (!string.IsNullOrWhiteSpace(trimmedKeyword))
            {
                query = query.Where(x =>
                    x.Title.Contains(trimmedKeyword) || x.Content.Contains(trimmedKeyword));
            }

            var total = await query.CountAsync(cancellationToken);

            // 四种排序：
            //  default（综合）：置顶 > 加精 > 时间，保证运营指定的内容优先；
            //  latest ：纯时间倒序，置顶也不插队；
            //  hot    ：点赞 + 评论×2 加权，避免纯按点赞让新帖沉底；
            //  views  ：按阅读量倒序，对应首页「阅读量」页签。
            IOrderedQueryable<CommunityPost> ordered;
            if (string.Equals(sort, "latest", StringComparison.OrdinalIgnoreCase))
            {
                ordered = query.OrderByDescending(x => x.CreatedAt);
            }
            else if (string.Equals(sort, "views", StringComparison.OrdinalIgnoreCase))
            {
                ordered = query.OrderByDescending(x => x.ViewCount).ThenByDescending(x => x.CreatedAt);
            }
            else if (string.Equals(sort, "hot", StringComparison.OrdinalIgnoreCase))
            {
                ordered = query.OrderByDescending(x => x.IsPinned)
                    .ThenByDescending(x => x.IsFeatured)
                    .ThenByDescending(x => x.LikeCount + x.CommentCount * 2)
                    .ThenByDescending(x => x.CreatedAt);
            }
            else
            {
                ordered = query.OrderByDescending(x => x.IsPinned)
                    .ThenByDescending(x => x.IsFeatured)
                    .ThenByDescending(x => x.CreatedAt);
            }

            var rows = await ordered
                .Skip((currentPage - 1) * size)
                .Take(size)
                .Select(x => new
                {
                    x.Id,
                    x.Title,
                    x.Content,
                    x.ImagesJson,
                    x.LikeCount,
                    x.CommentCount,
                    x.ViewCount,
                    x.IsPinned,
                    x.IsFeatured,
                    x.CreatedAt,
                    AuthorName = x.Author != null ? x.Author.Nickname : null,
                    AuthorAvatar = x.Author != null ? x.Author.AvatarUrl : null,
                    TopicName = x.Topic != null ? x.Topic.Name : null
                })
                .ToListAsync(cancellationToken);

            var likedIds = await LoadLikedIdsAsync(db, userId, rows.Select(x => x.Id), cancellationToken);

            var items = rows.Select(x =>
            {
                var images = ParseImages(x.ImagesJson);
                return new
                {
                    id = x.Id,
                    title = x.Title,
                    summary = BuildSummary(x.Content, 60),
                    coverImage = images.Count > 0 ? ToAbsolute(request, images[0]) : string.Empty,
                    imageCount = images.Count,
                    authorName = DisplayName(x.AuthorName),
                    authorAvatar = x.AuthorAvatar ?? string.Empty,
                    topicName = x.TopicName ?? string.Empty,
                    likeCount = x.LikeCount,
                    commentCount = x.CommentCount,
                    viewCount = x.ViewCount,
                    isPinned = x.IsPinned,
                    isFeatured = x.IsFeatured,
                    liked = likedIds.Contains(x.Id),
                    createdAt = x.CreatedAt
                };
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

        catalog.MapGet("/posts/{id:guid}", async (
            Guid id,
            HttpRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var post = await db.CommunityPosts
                .Include(x => x.Author)
                .Include(x => x.Topic)
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null)
            {
                return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在或已删除"));
            }

            var userId = GetUserId(principal);
            var isAuthor = userId.HasValue && userId.Value == post.AuthorUserId;
            if (post.Status != CommunityPostStatuses.Published && !isAuthor)
            {
                return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在或已删除"));
            }

            post.ViewCount += 1;
            await db.SaveChangesAsync(cancellationToken);

            var liked = userId.HasValue &&
                        await db.CommunityLikes.AsNoTracking()
                            .AnyAsync(x => x.PostId == id && x.UserId == userId.Value, cancellationToken);

            var images = ParseImages(post.ImagesJson)
                .Select(x => ToAbsolute(request, x))
                .ToList();

            return Results.Ok(new
            {
                id = post.Id,
                title = post.Title,
                content = post.Content,
                images,
                authorName = DisplayName(post.Author?.Nickname),
                authorAvatar = post.Author?.AvatarUrl ?? string.Empty,
                authorId = post.AuthorUserId,
                topicId = post.TopicId,
                topicName = post.Topic?.Name ?? string.Empty,
                likeCount = post.LikeCount,
                commentCount = post.CommentCount,
                viewCount = post.ViewCount,
                isPinned = post.IsPinned,
                isFeatured = post.IsFeatured,
                liked,
                isAuthor,
                status = post.Status,
                statusLabel = CommunityPostStatuses.LabelOf(post.Status),
                moderationNote = isAuthor ? post.ModerationNote : null,
                createdAt = post.CreatedAt
            });
        });

        catalog.MapGet("/posts/{id:guid}/comments", async (
            Guid id,
            int? page,
            int? pageSize,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var exists = await db.CommunityPosts.AsNoTracking()
                .AnyAsync(x => x.Id == id && x.Status == CommunityPostStatuses.Published, cancellationToken);
            if (!exists)
            {
                return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在或已删除"));
            }

            var currentPage = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 20, 1, 50);

            var query = db.CommunityComments.AsNoTracking()
                .Where(x => x.PostId == id && x.Status == CommunityCommentStatuses.Published);

            var total = await query.CountAsync(cancellationToken);
            var rows = await query
                .OrderByDescending(x => x.CreatedAt)
                .Skip((currentPage - 1) * size)
                .Take(size)
                .Select(x => new
                {
                    x.Id,
                    x.Content,
                    x.CreatedAt,
                    x.AuthorUserId,
                    AuthorName = x.Author != null ? x.Author.Nickname : null,
                    AuthorAvatar = x.Author != null ? x.Author.AvatarUrl : null
                })
                .ToListAsync(cancellationToken);

            var items = rows.Select(x => new
            {
                id = x.Id,
                content = x.Content,
                authorName = DisplayName(x.AuthorName),
                authorAvatar = x.AuthorAvatar ?? string.Empty,
                authorId = x.AuthorUserId,
                createdAt = x.CreatedAt
            }).ToList();

            return Results.Ok(new { items, total, page = currentPage, pageSize = size, hasMore = currentPage * size < total });
        });

        var user = api.MapGroup("/community").WithTags("社区").RequireAuthorization("Miniapp");

        user.MapPost("/posts", async (
            CommunityPostRequest request,
            ClaimsPrincipal principal,
            IConfiguration configuration,
            WeChatContentSecurityService security,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (!userId.HasValue) return Results.Unauthorized();

            var account = await db.WxUsers.FirstOrDefaultAsync(x => x.Id == userId.Value, cancellationToken);
            if (account is null || !account.IsEnabled) return Results.Unauthorized();

            var title = (request.Title ?? string.Empty).Trim();
            var content = (request.Content ?? string.Empty).Trim();
            var images = NormalizeImages(request.Images);

            if (title.Length < 2 || title.Length > MaxTitleLength)
            {
                return Results.BadRequest(new ApiError("community_title_invalid", $"标题需要 2-{MaxTitleLength} 个字"));
            }
            if (content.Length < 2 || content.Length > MaxContentLength)
            {
                return Results.BadRequest(new ApiError("community_content_invalid", $"正文需要 2-{MaxContentLength} 个字"));
            }
            if (images.Count > MaxImages)
            {
                return Results.BadRequest(new ApiError("community_images_invalid", $"最多上传 {MaxImages} 张图片"));
            }

            CommunityTopic? topic = null;
            if (!string.IsNullOrWhiteSpace(request.TopicId) && Guid.TryParse(request.TopicId, out var topicId))
            {
                topic = await db.CommunityTopics
                    .FirstOrDefaultAsync(x => x.Id == topicId && x.IsEnabled, cancellationToken);
                if (topic is null)
                {
                    return Results.BadRequest(new ApiError("community_topic_invalid", "话题不存在或已停用"));
                }
            }

            var (status, note) = await ResolvePublishStatusAsync(
                configuration,
                security,
                account.OpenId,
                $"{title}\n{content}",
                cancellationToken);
            if (status is null)
            {
                return Results.BadRequest(new ApiError(
                    "community_content_risky",
                    $"内容未通过安全检测：{note ?? "请修改后重试"}"));
            }

            var post = new CommunityPost
            {
                Id = Guid.NewGuid(),
                AuthorUserId = userId.Value,
                TopicId = topic?.Id,
                Title = title,
                Content = content,
                ImagesJson = images.Count > 0 ? JsonSerializer.Serialize(images) : null,
                Status = status,
                ModerationNote = note,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            db.CommunityPosts.Add(post);

            if (topic is not null && status == CommunityPostStatuses.Published)
            {
                topic.PostCount += 1;
            }

            db.AuditLogs.Add(new AuditLog
            {
                Id = Guid.NewGuid(),
                ActorId = userId.Value,
                ActorType = "WxUser",
                Action = "community.post.create",
                ResourceType = "CommunityPost",
                ResourceId = post.Id.ToString(),
                Summary = title,
                CreatedAt = DateTime.UtcNow
            });

            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                id = post.Id,
                status,
                statusLabel = CommunityPostStatuses.LabelOf(status),
                moderationNote = note
            });
        });

        user.MapDelete("/posts/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (!userId.HasValue) return Results.Unauthorized();

            var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null) return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在"));
            if (post.AuthorUserId != userId.Value)
            {
                return Results.Forbid();
            }

            await RemovePostAsync(db, post, "作者删除", cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { removed = true });
        });

        user.MapPost("/posts/{id:guid}/like", async (
            Guid id,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (!userId.HasValue) return Results.Unauthorized();

            var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null || post.Status != CommunityPostStatuses.Published)
            {
                return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在或已删除"));
            }

            var existing = await db.CommunityLikes
                .FirstOrDefaultAsync(x => x.PostId == id && x.UserId == userId.Value, cancellationToken);
            if (existing is null)
            {
                db.CommunityLikes.Add(new CommunityLike
                {
                    PostId = id,
                    UserId = userId.Value,
                    CreatedAt = DateTime.UtcNow
                });
                post.LikeCount += 1;
            }
            else
            {
                db.CommunityLikes.Remove(existing);
                post.LikeCount = Math.Max(0, post.LikeCount - 1);
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { liked = existing is null, likeCount = post.LikeCount });
        });

        user.MapPost("/posts/{id:guid}/comments", async (
            Guid id,
            CommunityCommentRequest request,
            ClaimsPrincipal principal,
            IConfiguration configuration,
            WeChatContentSecurityService security,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (!userId.HasValue) return Results.Unauthorized();

            var content = (request.Content ?? string.Empty).Trim();
            if (content.Length < 1 || content.Length > MaxCommentLength)
            {
                return Results.BadRequest(new ApiError("community_comment_invalid", $"评论需要 1-{MaxCommentLength} 个字"));
            }

            var account = await db.WxUsers.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == userId.Value, cancellationToken);
            if (account is null || !account.IsEnabled) return Results.Unauthorized();

            var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (post is null || post.Status != CommunityPostStatuses.Published)
            {
                return Results.NotFound(new ApiError("community_post_not_found", "帖子不存在或已删除"));
            }

            // 评论不做「待审」态：命中违规直接拒绝，其余放行，后台仍可单条删除。
            var mode = ReadModerationMode(configuration);
            if (!mode.Equals("Off", StringComparison.OrdinalIgnoreCase))
            {
                var check = await security.CheckTextAsync(content, account.OpenId, cancellationToken);
                if (check.Verdict == ContentVerdict.Reject)
                {
                    return Results.BadRequest(new ApiError(
                        "community_comment_risky",
                        $"评论未通过安全检测：{check.Reason ?? "请修改后重试"}"));
                }
            }

            var comment = new CommunityComment
            {
                Id = Guid.NewGuid(),
                PostId = id,
                AuthorUserId = userId.Value,
                Content = content,
                Status = CommunityCommentStatuses.Published,
                CreatedAt = DateTime.UtcNow
            };
            db.CommunityComments.Add(comment);
            post.CommentCount += 1;
            await db.SaveChangesAsync(cancellationToken);

            return Results.Ok(new
            {
                id = comment.Id,
                content = comment.Content,
                authorName = DisplayName(account.Nickname),
                authorAvatar = account.AvatarUrl ?? string.Empty,
                authorId = userId.Value,
                createdAt = comment.CreatedAt,
                commentCount = post.CommentCount
            });
        });

        user.MapDelete("/comments/{id:guid}", async (
            Guid id,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (!userId.HasValue) return Results.Unauthorized();

            var comment = await db.CommunityComments.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (comment is null) return Results.NotFound(new ApiError("community_comment_not_found", "评论不存在"));
            if (comment.AuthorUserId != userId.Value) return Results.Forbid();

            if (comment.Status == CommunityCommentStatuses.Published)
            {
                comment.Status = CommunityCommentStatuses.Removed;
                var post = await db.CommunityPosts.FirstOrDefaultAsync(x => x.Id == comment.PostId, cancellationToken);
                if (post is not null)
                {
                    post.CommentCount = Math.Max(0, post.CommentCount - 1);
                }
            }

            await db.SaveChangesAsync(cancellationToken);
            return Results.Ok(new { removed = true });
        });

        user.MapGet("/mine", async (
            string? type,
            int? page,
            int? pageSize,
            HttpRequest request,
            ClaimsPrincipal principal,
            AppDbContext db,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (!userId.HasValue) return Results.Unauthorized();

            var currentPage = Math.Max(1, page ?? 1);
            var size = Math.Clamp(pageSize ?? 10, 1, 30);
            var likedMode = string.Equals(type, "likes", StringComparison.OrdinalIgnoreCase);

            IQueryable<CommunityPost> query;
            if (likedMode)
            {
                var likedIds = db.CommunityLikes.AsNoTracking()
                    .Where(x => x.UserId == userId.Value)
                    .Select(x => x.PostId);
                query = db.CommunityPosts.AsNoTracking()
                    .Where(x => likedIds.Contains(x.Id) && x.Status == CommunityPostStatuses.Published);
            }
            else
            {
                // 我的发布：包含待审、被拒、已下架，作者需要看到自己帖子的真实状态。
                query = db.CommunityPosts.AsNoTracking()
                    .Where(x => x.AuthorUserId == userId.Value);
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
                    x.LikeCount,
                    x.CommentCount,
                    x.Status,
                    x.CreatedAt,
                    TopicName = x.Topic != null ? x.Topic.Name : null
                })
                .ToListAsync(cancellationToken);

            var items = rows.Select(x =>
            {
                var images = ParseImages(x.ImagesJson);
                return new
                {
                    id = x.Id,
                    title = x.Title,
                    summary = BuildSummary(x.Content, 60),
                    coverImage = images.Count > 0 ? ToAbsolute(request, images[0]) : string.Empty,
                    likeCount = x.LikeCount,
                    commentCount = x.CommentCount,
                    topicName = x.TopicName ?? string.Empty,
                    status = x.Status,
                    statusLabel = CommunityPostStatuses.LabelOf(x.Status),
                    createdAt = x.CreatedAt
                };
            }).ToList();

            return Results.Ok(new { items, total, page = currentPage, pageSize = size, hasMore = currentPage * size < total });
        });

        user.MapPost("/uploads", async (
            ClaimsPrincipal principal,
            IWebHostEnvironment environment,
            HttpRequest request,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(principal);
            if (!userId.HasValue) return Results.Unauthorized();

            IFormFile? file;
            try
            {
                var form = await request.ReadFormAsync(cancellationToken);
                file = form.Files.GetFile("file");
            }
            catch (InvalidDataException)
            {
                return Results.BadRequest(new ApiError("community_image_invalid", "图片上传内容无效"));
            }

            if (file is null || file.Length <= 0)
            {
                return Results.BadRequest(new ApiError("community_image_required", "请选择图片"));
            }
            if (file.Length > 10 * 1024 * 1024)
            {
                return Results.BadRequest(new ApiError("community_image_too_large", "图片不能超过 10MB"));
            }

            var extension = await DetectImageExtensionAsync(file, cancellationToken);
            if (extension is null)
            {
                return Results.BadRequest(new ApiError("community_image_type_invalid", "图片必须是 JPG、PNG 或 WEBP 格式"));
            }

            var directoryPath = StoragePaths.Uploads(environment, "community", userId.Value.ToString("N"));
            Directory.CreateDirectory(directoryPath);
            var fileName = $"{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}{extension}";
            var targetPath = Path.Combine(directoryPath, fileName);
            await using (var stream = new FileStream(targetPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await file.CopyToAsync(stream, cancellationToken);
            }

            // 返回相对路径：小程序端统一用 getApiAssetUrl 补域名，换域名不用改库。
            return Results.Ok(new
            {
                url = $"/uploads/community/{userId.Value:N}/{fileName}",
                fileName,
                size = file.Length
            });
        });
    }

    /// <summary>
    /// 决定新帖的初始状态。返回 status 为 null 表示机审明确拒绝，调用方应中止发布。
    /// </summary>
    private static async Task<(string? Status, string? Note)> ResolvePublishStatusAsync(
        IConfiguration configuration,
        WeChatContentSecurityService security,
        string? openId,
        string text,
        CancellationToken cancellationToken)
    {
        var mode = ReadModerationMode(configuration);
        if (mode.Equals("Off", StringComparison.OrdinalIgnoreCase))
        {
            return (CommunityPostStatuses.Published, null);
        }
        if (mode.Equals("Review", StringComparison.OrdinalIgnoreCase))
        {
            return (CommunityPostStatuses.Pending, "人工审核");
        }

        var check = await security.CheckTextAsync(text, openId, cancellationToken);
        return check.Verdict switch
        {
            ContentVerdict.Pass => (CommunityPostStatuses.Published, null),
            ContentVerdict.Review => (CommunityPostStatuses.Pending, check.Reason),
            _ => (null, check.Reason)
        };
    }

    private static string ReadModerationMode(IConfiguration configuration) =>
        (configuration["Community:ModerationMode"] ?? "Auto").Trim();

    /// <summary>帖子下架/删除统一走软删除，保留数据便于追溯，同时维护话题计数。</summary>
    private static async Task RemovePostAsync(
        AppDbContext db,
        CommunityPost post,
        string note,
        CancellationToken cancellationToken)
    {
        var wasPublished = post.Status == CommunityPostStatuses.Published;
        post.Status = CommunityPostStatuses.Removed;
        post.ModerationNote = note;
        post.UpdatedAt = DateTime.UtcNow;

        if (wasPublished && post.TopicId.HasValue)
        {
            var topic = await db.CommunityTopics
                .FirstOrDefaultAsync(x => x.Id == post.TopicId.Value, cancellationToken);
            if (topic is not null)
            {
                topic.PostCount = Math.Max(0, topic.PostCount - 1);
            }
        }
    }

    private static async Task<HashSet<Guid>> LoadLikedIdsAsync(
        AppDbContext db,
        Guid? userId,
        IEnumerable<Guid> postIds,
        CancellationToken cancellationToken)
    {
        if (!userId.HasValue) return [];
        var ids = postIds.ToList();
        if (ids.Count == 0) return [];
        var liked = await db.CommunityLikes.AsNoTracking()
            .Where(x => x.UserId == userId.Value && ids.Contains(x.PostId))
            .Select(x => x.PostId)
            .ToListAsync(cancellationToken);
        return liked.ToHashSet();
    }

    private static List<string> ParseImages(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<string>>(json)?
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList() ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>入库前把图片地址收成相对路径，并挡掉非图片站点。最多 9 张，重复地址直接去重。</summary>
    private static List<string> NormalizeImages(IEnumerable<string>? images)
    {
        if (images is null) return [];
        var result = new List<string>();
        foreach (var raw in images)
        {
            var url = (raw ?? string.Empty).Trim();
            if (url.Length == 0) continue;
            if (!url.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("/static/", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            var normalized = ToRelative(url);
            if (!result.Contains(normalized)) result.Add(normalized);
            if (result.Count >= MaxImages) break;
        }
        return result;
    }

    /// <summary>http(s)://任意域名/uploads/... → /uploads/...，与商城详情的图片策略一致。</summary>
    private static string ToRelative(string url)
    {
        var index = url.IndexOf("/uploads/", StringComparison.OrdinalIgnoreCase);
        if (index > 0 && (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                          url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
        {
            return url[index..];
        }
        return url;
    }

    private static string ToAbsolute(HttpRequest? request, string url)
    {
        if (string.IsNullOrWhiteSpace(url)) return string.Empty;
        if (url.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("/static/", StringComparison.OrdinalIgnoreCase))
        {
            if (request is null) return url;
            return $"{request.Scheme}://{request.Host}{url}";
        }
        return url;
    }

    private static string DisplayName(string? nickname) =>
        string.IsNullOrWhiteSpace(nickname) ? "匿名租客" : nickname.Trim();

    private static string BuildSummary(string? content, int maxLength)
    {
        var text = (content ?? string.Empty).Replace("\r", string.Empty).Replace('\n', ' ').Trim();
        if (text.Length <= maxLength) return text;
        return text[..maxLength] + "…";
    }

    private static Guid? GetUserId(ClaimsPrincipal principal)
    {
        var raw = principal.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? principal.FindFirstValue("sub");
        return Guid.TryParse(raw, out var id) ? id : null;
    }

    private static async Task<string?> DetectImageExtensionAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAsync(header.AsMemory(0, header.Length), cancellationToken);
        if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF) return ".jpg";
        if (read >= 8 && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47 &&
            header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A) return ".png";
        if (read >= 12 && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F' &&
            header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P') return ".webp";
        return null;
    }
}

public sealed record CommunityPostRequest(
    string? Title,
    string? Content,
    string? TopicId = null,
    List<string>? Images = null);

public sealed record CommunityCommentRequest(string? Content);
