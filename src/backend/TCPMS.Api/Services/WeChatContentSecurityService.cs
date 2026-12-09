using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace TCPMS.Api.Services;

public enum ContentVerdict
{
    /// <summary>机审通过，可直接发布。</summary>
    Pass,
    /// <summary>机审建议人工复核，或机审不可用；内容进入待审，不直接对外展示。</summary>
    Review,
    /// <summary>明确命中违规，直接拒绝。</summary>
    Reject
}

public sealed record ContentCheckResult(ContentVerdict Verdict, string? Reason)
{
    public static ContentCheckResult Pass() => new(ContentVerdict.Pass, null);
    public static ContentCheckResult Review(string reason) => new(ContentVerdict.Review, reason);
    public static ContentCheckResult Reject(string reason) => new(ContentVerdict.Reject, reason);
}

/// <summary>
/// 微信内容安全检测（msgSecCheck v2）。
///
/// 只做文本检测：图片检测（mediaCheckAsync）要求图片是公网可访问地址且结果是异步回调推送，
/// 本地开发环境和当前部署形态都拿不到回调，所以图片统一交给后台人工审核，不在发布链路里阻塞。
///
/// 调用失败一律降级为 Review（进待审），而不是放行——UGC 场景下宁可多一次人工点击。
/// </summary>
public sealed class WeChatContentSecurityService(
    HttpClient httpClient,
    IOptions<WeChatOptions> options,
    ILogger<WeChatContentSecurityService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly SemaphoreSlim TokenLock = new(1, 1);
    private static string? cachedAccessToken;
    private static DateTimeOffset cachedAccessTokenExpiresAt;

    private readonly WeChatOptions _options = options.Value;

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_options.MiniProgramAppId) &&
        !string.IsNullOrWhiteSpace(_options.MiniProgramSecret);

    /// <summary>
    /// 检测一段文本。openid 必须是本小程序的用户；缺失时微信会拒绝请求，此时按“需人工复核”处理。
    /// </summary>
    public async Task<ContentCheckResult> CheckTextAsync(
        string? content,
        string? openId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return ContentCheckResult.Pass();
        }
        if (!IsConfigured)
        {
            return ContentCheckResult.Review("内容安全服务未配置");
        }
        if (string.IsNullOrWhiteSpace(openId))
        {
            return ContentCheckResult.Review("缺少用户身份，需人工复核");
        }

        try
        {
            var accessToken = await GetAccessTokenAsync(cancellationToken);
            var url = $"https://api.weixin.qq.com/wxa/msg_sec_check?access_token={Uri.EscapeDataString(accessToken)}";
            var body = new
            {
                content = content.Length > 2500 ? content[..2500] : content,
                version = 2,
                scene = 2,
                openid = openId
            };
            var response = await httpClient.PostAsJsonAsync(url, body, JsonOptions, cancellationToken);
            var payload = await response.Content.ReadFromJsonAsync<MsgSecCheckResponse>(JsonOptions, cancellationToken);

            if (payload is null)
            {
                return ContentCheckResult.Review("内容安全服务无响应");
            }
            if (payload.ErrCode != 0)
            {
                logger.LogWarning(
                    "msgSecCheck 返回异常：errcode={ErrCode} errmsg={ErrMsg}",
                    payload.ErrCode,
                    payload.ErrMsg);
                // 61010 = 用户访问记录超时；40003 = openid 无效。都交给人工，不误杀用户内容。
                return ContentCheckResult.Review($"内容安全服务异常（{payload.ErrCode}）");
            }

            return payload.Result?.Suggest switch
            {
                "pass" => ContentCheckResult.Pass(),
                "risky" => ContentCheckResult.Reject(DescribeLabel(payload.Result?.Label)),
                "review" => ContentCheckResult.Review(DescribeLabel(payload.Result?.Label)),
                _ => ContentCheckResult.Review("内容安全结果未知")
            };
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "内容安全检测调用失败，降级为人工审核");
            return ContentCheckResult.Review("内容安全服务不可用");
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(cachedAccessToken) &&
            cachedAccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
        {
            return cachedAccessToken;
        }

        await TokenLock.WaitAsync(cancellationToken);
        try
        {
            if (!string.IsNullOrWhiteSpace(cachedAccessToken) &&
                cachedAccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(2))
            {
                return cachedAccessToken;
            }

            var url = "https://api.weixin.qq.com/cgi-bin/token" +
                      $"?grant_type=client_credential&appid={Uri.EscapeDataString(_options.MiniProgramAppId)}" +
                      $"&secret={Uri.EscapeDataString(_options.MiniProgramSecret)}";
            var payload = await httpClient.GetFromJsonAsync<AccessTokenResponse>(url, JsonOptions, cancellationToken);
            if (payload is null || payload.ErrCode != 0 || string.IsNullOrWhiteSpace(payload.AccessToken))
            {
                throw new InvalidOperationException(payload?.ErrMsg ?? "微信 access_token 获取失败");
            }

            cachedAccessToken = payload.AccessToken;
            cachedAccessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, payload.ExpiresIn - 120));
            return cachedAccessToken;
        }
        finally
        {
            TokenLock.Release();
        }
    }

    /// <summary>把微信的违规 label 翻成人话，用于后台审核备注和用户提示。</summary>
    private static string DescribeLabel(int? label) => label switch
    {
        20001 => "内容涉及违规信息",
        20002 => "内容涉及广告推广",
        20003 => "内容涉及辱骂或人身攻击",
        20006 => "内容涉及违法犯罪",
        20008 => "内容涉及欺诈",
        20012 => "内容涉及低俗信息",
        20013 => "内容涉及政治敏感",
        21000 => "内容涉及其他违规",
        _ => "内容疑似违规"
    };

    private sealed class AccessTokenResponse
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; set; }

        [JsonPropertyName("expires_in")]
        public int ExpiresIn { get; set; }

        [JsonPropertyName("errcode")]
        public int ErrCode { get; set; }

        [JsonPropertyName("errmsg")]
        public string? ErrMsg { get; set; }
    }

    private sealed class MsgSecCheckResponse
    {
        [JsonPropertyName("errcode")]
        public int ErrCode { get; set; }

        [JsonPropertyName("errmsg")]
        public string? ErrMsg { get; set; }

        [JsonPropertyName("result")]
        public MsgSecCheckResult? Result { get; set; }
    }

    private sealed class MsgSecCheckResult
    {
        [JsonPropertyName("suggest")]
        public string? Suggest { get; set; }

        [JsonPropertyName("label")]
        public int? Label { get; set; }
    }
}
