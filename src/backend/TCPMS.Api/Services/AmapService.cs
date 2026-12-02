using System.Net;
using System.Net.Http.Json;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using TCPMS.Api.Contracts;

namespace TCPMS.Api.Services;

/// <summary>
/// POI 关键词检索结果。门店名、民宿名、楼栋名这类"地点"只能靠 place/text 检索，
/// 用地理编码（geocode/geo）去解析会直接返回 ENGINE_RESPONSE_DATA_ERROR。
/// </summary>
public sealed record PoiResult(
    string? PoiId,
    string Name,
    string? Address,
    decimal Longitude,
    decimal Latitude,
    string? Province,
    string? City,
    string? District);

public sealed class AmapOptions
{
    public string ServerKey { get; set; } = string.Empty;
    public string MiniProgramKey { get; set; } = string.Empty;
    public double DefaultRadiusKm { get; set; } = 50;
}

public sealed class AmapService(HttpClient httpClient, IOptions<AmapOptions> options, ILogger<AmapService> logger)
{
    private readonly AmapOptions _options = options.Value;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_options.ServerKey);
    public bool HasServerKey => !string.IsNullOrWhiteSpace(_options.ServerKey);
    public bool HasMiniProgramKey => !string.IsNullOrWhiteSpace(_options.MiniProgramKey);
    public double DefaultRadiusKm => _options.DefaultRadiusKm;

    public async Task<GeoResult?> GeocodeAsync(string address, string? city, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("高德服务端 Key 尚未配置");
        }

        var query = new Dictionary<string, string?>
        {
            ["key"] = _options.ServerKey,
            ["address"] = address,
            ["city"] = city,
            ["output"] = "json"
        };
        var payload = await GetAsync<AmapGeocodeResponse>("v3/geocode/geo", query, cancellationToken);
        if (payload?.Status != "1")
        {
            throw new InvalidOperationException(payload?.Info ?? "高德地理编码接口调用失败");
        }
        var geocode = payload?.Geocodes?.FirstOrDefault();
        if (geocode?.Location is null || !TryParseLocation(geocode.Location, out var longitude, out var latitude))
        {
            return null;
        }

        return new GeoResult(
            longitude,
            latitude,
            geocode.FormattedAddress,
            geocode.Province,
            geocode.City,
            geocode.District,
            geocode.Adcode,
            geocode.Level);
    }

    public async Task<GeoResult?> ReverseGeocodeAsync(decimal longitude, decimal latitude, CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("高德服务端 Key 尚未配置");
        }

        var query = new Dictionary<string, string?>
        {
            ["key"] = _options.ServerKey,
            ["location"] = $"{longitude:F6},{latitude:F6}",
            ["extensions"] = "all",
            ["output"] = "json"
        };
        var payload = await GetAsync<AmapReverseGeocodeResponse>("v3/geocode/regeo", query, cancellationToken);
        if (payload?.Status != "1" || payload.Regeocode is null)
        {
            throw new InvalidOperationException(payload?.Info ?? "高德逆地理编码接口调用失败");
        }
        var component = payload?.Regeocode?.AddressComponent;
        return new GeoResult(
            longitude,
            latitude,
            payload?.Regeocode?.FormattedAddress,
            component?.Province,
            component?.City,
            component?.District,
            component?.Adcode,
            component?.Towncode);
    }

    /// <summary>
    /// POI 关键词检索（v3/place/text）。后台选点搜索必须走这里：
    /// 地理编码只认"省市区+道路门牌"结构，搜"一壶一酒"这类店名会直接失败；
    /// place/text 才是高德 App 搜索框用的接口，店铺、民宿、写字楼都能命中。
    /// </summary>
    public async Task<IReadOnlyList<PoiResult>> SearchPlacesAsync(
        string keywords,
        string? city,
        CancellationToken cancellationToken)
    {
        if (!IsConfigured)
        {
            throw new InvalidOperationException("高德服务端 Key 尚未配置");
        }

        var query = new Dictionary<string, string?>
        {
            ["key"] = _options.ServerKey,
            ["keywords"] = keywords,
            ["city"] = city,
            // 城市只作为权重偏好，不硬限制：门店城市字段填错时也能搜到外地同名地点。
            ["citylimit"] = string.IsNullOrWhiteSpace(city) ? null : "false",
            ["offset"] = "10",
            ["page"] = "1",
            ["extensions"] = "base",
            ["output"] = "json"
        };
        var payload = await GetAsync<AmapPlaceResponse>("v3/place/text", query, cancellationToken);
        if (payload?.Status != "1")
        {
            throw new InvalidOperationException(payload?.Info ?? "高德地点检索接口调用失败");
        }

        var pois = payload.Pois ?? [];
        var results = new List<PoiResult>(pois.Count);
        foreach (var poi in pois)
        {
            if (poi is null) continue;
            var name = ReadText(poi.Name);
            var location = ReadText(poi.Location);
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(location)) continue;
            if (!TryParseLocation(location, out var longitude, out var latitude)) continue;
            results.Add(new PoiResult(
                ReadText(poi.Id),
                name,
                ReadText(poi.Address),
                longitude,
                latitude,
                ReadText(poi.Pname),
                ReadText(poi.Cityname),
                ReadText(poi.Adname)));
        }

        return results;
    }

    private async Task<T?> GetAsync<T>(
        string path,
        IReadOnlyDictionary<string, string?> query,
        CancellationToken cancellationToken)
    {
        var queryString = string.Join(
            "&",
            query
                .Where(x => !string.IsNullOrWhiteSpace(x.Value))
                .Select(x => $"{Uri.EscapeDataString(x.Key)}={Uri.EscapeDataString(x.Value!)}"));
        var uri = new Uri($"https://restapi.amap.com/{path}?{queryString}");

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            try
            {
                using var response = await httpClient.GetAsync(uri, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException($"高德接口返回 {(int)response.StatusCode} {response.ReasonPhrase}");
                }

                var payload = await response.Content.ReadFromJsonAsync<T>(cancellationToken);
                return payload;
            }
            catch (Exception ex) when (attempt < 3 && ex is HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning(ex, "高德接口调用失败，将进行第 {Attempt} 次重试", attempt + 1);
                await Task.Delay(TimeSpan.FromMilliseconds(250 * attempt), cancellationToken);
            }
        }

        return default;
    }

    private static bool TryParseLocation(string location, out decimal longitude, out decimal latitude)
    {
        longitude = 0;
        latitude = 0;
        var parts = location.Split(',', StringSplitOptions.TrimEntries);
        return parts.Length == 2
            && decimal.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out longitude)
            && decimal.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out latitude);
    }

    private sealed class AmapGeocodeResponse
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("info")]
        public string? Info { get; set; }

        [JsonPropertyName("geocodes")]
        public List<AmapGeocode>? Geocodes { get; set; }
    }

    private sealed class AmapGeocode
    {
        [JsonPropertyName("formatted_address")]
        public string? FormattedAddress { get; set; }

        [JsonPropertyName("province")]
        public string? Province { get; set; }

        [JsonPropertyName("city")]
        public string? City { get; set; }

        [JsonPropertyName("district")]
        public string? District { get; set; }

        [JsonPropertyName("adcode")]
        public string? Adcode { get; set; }

        [JsonPropertyName("location")]
        public string? Location { get; set; }

        [JsonPropertyName("level")]
        public string? Level { get; set; }
    }

    private sealed class AmapPlaceResponse
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("info")]
        public string? Info { get; set; }

        [JsonPropertyName("pois")]
        public List<AmapPoi?>? Pois { get; set; }
    }

    // 高德对"无值"字段会返回空数组（[]）而不是空字符串，直接映射成 string 会抛 JsonException，
    // 所以 POI 的文本字段统一收成 JsonElement，再用 ReadText 取第一个字符串。
    private sealed class AmapPoi
    {
        [JsonPropertyName("id")]
        public JsonElement Id { get; set; }

        [JsonPropertyName("name")]
        public JsonElement Name { get; set; }

        [JsonPropertyName("address")]
        public JsonElement Address { get; set; }

        [JsonPropertyName("location")]
        public JsonElement Location { get; set; }

        [JsonPropertyName("pname")]
        public JsonElement Pname { get; set; }

        [JsonPropertyName("cityname")]
        public JsonElement Cityname { get; set; }

        [JsonPropertyName("adname")]
        public JsonElement Adname { get; set; }
    }

    private static string? ReadText(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString(),
        JsonValueKind.Number => element.ToString(),
        JsonValueKind.Array => element
            .EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString())
            .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)),
        _ => null
    };

    private sealed class AmapReverseGeocodeResponse
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("info")]
        public string? Info { get; set; }

        [JsonPropertyName("regeocode")]
        public AmapRegeocode? Regeocode { get; set; }
    }

    private sealed class AmapRegeocode
    {
        [JsonPropertyName("formatted_address")]
        public string? FormattedAddress { get; set; }

        [JsonPropertyName("addressComponent")]
        public AmapAddressComponent? AddressComponent { get; set; }
    }

    private sealed class AmapAddressComponent
    {
        [JsonPropertyName("province")]
        public string? Province { get; set; }

        [JsonPropertyName("city")]
        public string? City { get; set; }

        [JsonPropertyName("district")]
        public string? District { get; set; }

        [JsonPropertyName("adcode")]
        public string? Adcode { get; set; }

        [JsonPropertyName("towncode")]
        public string? Towncode { get; set; }
    }
}
