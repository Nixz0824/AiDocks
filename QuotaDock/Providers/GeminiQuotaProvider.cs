using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.IO;
using System.Net.Http;
using QuotaDock.Models;

namespace QuotaDock.Providers;

public sealed class GeminiQuotaProvider(HttpClient httpClient) : IQuotaProvider
{
    private const string LoadUrl = "https://cloudcode-pa.googleapis.com/v1internal:loadCodeAssist";
    private const string QuotaUrl = "https://cloudcode-pa.googleapis.com/v1internal:retrieveUserQuota";
    private const string RefreshUrl = "https://oauth2.googleapis.com/token";

    private readonly object _tokenGate = new();
    private string? _cachedSourceRefresh;
    private string? _cachedAccessToken;
    private DateTimeOffset _cachedExpiresAt;

    public string Id => "gemini-cli";
    public string DisplayName => "Gemini CLI";
    public string Glyph => "✦";
    public string AccentHex => "#8AB4F8";

    public async Task<QuotaSnapshot> FetchAsync(CancellationToken cancellationToken)
    {
        GeminiCredentials? credentials;
        try
        {
            credentials = ReadCredentials();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return ProviderResult.Unavailable(this, "Gemini CLI 登录文件无法读取");
        }

        if (credentials is null)
        {
            return ProviderResult.Missing(this, "请先在终端运行 gemini 完成 Google 登录");
        }

        var token = credentials.AccessToken;
        var needsRefresh = string.IsNullOrWhiteSpace(token) || credentials.IsExpired;
        if (needsRefresh && !string.IsNullOrWhiteSpace(credentials.RefreshToken))
        {
            token = GetCachedToken(credentials.RefreshToken)
                    ?? await TryRefreshAsync(credentials, cancellationToken)
                    ?? token;
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return ProviderResult.AuthenticationRequired(this, "登录已过期，请在终端运行一次 gemini 续期");
        }

        return await FetchWithTokenAsync(token, credentials, true, cancellationToken);
    }

    private async Task<QuotaSnapshot> FetchWithTokenAsync(string token, GeminiCredentials credentials, bool allowRefresh, CancellationToken cancellationToken)
    {
        try
        {
            var (project, projectAuthFailed) = await LoadProjectAsync(token, cancellationToken);
            if (projectAuthFailed)
            {
                if (allowRefresh && !string.IsNullOrWhiteSpace(credentials.RefreshToken))
                {
                    InvalidateCachedToken(credentials.RefreshToken);
                    var refreshed = await TryRefreshAsync(credentials, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(refreshed))
                    {
                        return await FetchWithTokenAsync(refreshed, credentials, false, cancellationToken);
                    }
                }

                return ProviderResult.AuthenticationRequired(this, "登录已过期，请在终端运行一次 gemini 续期");
            }

            project ??= FirstNonEmpty(
                Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT"),
                Environment.GetEnvironmentVariable("GOOGLE_CLOUD_PROJECT_ID"),
                Environment.GetEnvironmentVariable("DEVSHELL_PROJECT_ID"));
            if (string.IsNullOrWhiteSpace(project))
            {
                return ProviderResult.Unavailable(this, "Gemini CLI 未返回可用项目（可尝试设置 GOOGLE_CLOUD_PROJECT）");
            }

            using var request = new HttpRequestMessage(HttpMethod.Post, QuotaUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { project }), Encoding.UTF8, "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                if (allowRefresh && !string.IsNullOrWhiteSpace(credentials.RefreshToken))
                {
                    InvalidateCachedToken(credentials.RefreshToken);
                    var refreshed = await TryRefreshAsync(credentials, cancellationToken);
                    if (!string.IsNullOrWhiteSpace(refreshed))
                    {
                        return await FetchWithTokenAsync(refreshed, credentials, false, cancellationToken);
                    }
                }

                return ProviderResult.AuthenticationRequired(this, "登录已过期，请在终端运行一次 gemini 续期");
            }

            if (!response.IsSuccessStatusCode)
            {
                return ProviderResult.Unavailable(this, $"Gemini 返回 {(int)response.StatusCode}");
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var windows = await ParseUsageAsync(stream, cancellationToken);
            return windows.Count == 0
                ? ProviderResult.Unavailable(this, "Gemini 未返回可用额度窗口")
                : new QuotaSnapshot(Id, DisplayName, Glyph, AccentHex, windows, DateTimeOffset.Now, ProviderState.Ready);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ProviderResult.Unavailable(this, "Gemini 请求超时");
        }
        catch (HttpRequestException)
        {
            return ProviderResult.Unavailable(this, "Gemini 网络不可用");
        }
        catch (Exception)
        {
            return ProviderResult.Unavailable(this, "Gemini 暂时无法读取");
        }
    }

    internal static GeminiCredentials? ParseCredentials(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var access = root.TryGetProperty("access_token", out var accessToken) ? accessToken.GetString() : null;
        var refresh = root.TryGetProperty("refresh_token", out var refreshToken) ? refreshToken.GetString() : null;
        var clientId = root.TryGetProperty("client_id", out var clientIdEl) ? clientIdEl.GetString() : null;
        var clientSecret = root.TryGetProperty("client_secret", out var clientSecretEl) ? clientSecretEl.GetString() : null;
        long? expiryDate = null;
        if (root.TryGetProperty("expiry_date", out var expEl) && expEl.TryGetInt64(out var expVal) && expVal > 0)
        {
            expiryDate = expVal;
        }

        return string.IsNullOrWhiteSpace(access) && string.IsNullOrWhiteSpace(refresh)
            ? null
            : new GeminiCredentials(access, refresh, clientId, clientSecret, expiryDate);
    }

    internal static async Task<IReadOnlyList<QuotaWindow>> ParseUsageAsync(Stream stream, CancellationToken cancellationToken)
    {
        try
        {
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            return ParseUsageElement(document.RootElement);
        }
        catch (JsonException)
        {
            return [];
        }
    }

    internal static IReadOnlyList<QuotaWindow> ParseUsageElement(JsonElement root)
    {
        if (!root.TryGetProperty("buckets", out var buckets) || buckets.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var hasModelGroups = false;
        var groups = new Dictionary<string, (double MinRemaining, DateTimeOffset? ResetAt, int Rank)>(StringComparer.OrdinalIgnoreCase);
        double? overallMinRemaining = null;
        DateTimeOffset? overallResetAt = null;

        foreach (var bucket in buckets.EnumerateArray())
        {
            if (!bucket.TryGetProperty("remainingFraction", out var fraction) || !fraction.TryGetDouble(out var remaining))
            {
                continue;
            }

            DateTimeOffset? reset = null;
            if (bucket.TryGetProperty("resetTime", out var resetEl) && DateTimeOffset.TryParse(resetEl.GetString(), out var parsed))
            {
                reset = parsed;
            }

            overallMinRemaining = overallMinRemaining is null ? remaining : Math.Min(overallMinRemaining.Value, remaining);
            if (overallResetAt is null || (reset is not null && reset < overallResetAt))
            {
                overallResetAt = reset;
            }

            var modelId = bucket.TryGetProperty("modelId", out var modelEl) ? modelEl.GetString() : null;
            if (!string.IsNullOrWhiteSpace(modelId))
            {
                hasModelGroups = true;
                var (label, rank) = ClassifyModelBucket(modelId);
                if (groups.TryGetValue(label, out var existing))
                {
                    var min = Math.Min(existing.MinRemaining, remaining);
                    var earliest = existing.ResetAt is null ? reset : (reset is null ? existing.ResetAt : (reset < existing.ResetAt ? reset : existing.ResetAt));
                    groups[label] = (min, earliest, existing.Rank);
                }
                else
                {
                    groups[label] = (remaining, reset, rank);
                }
            }
        }

        if (hasModelGroups && groups.Count > 0)
        {
            return groups
                .OrderBy(entry => entry.Value.Rank)
                .ThenBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase)
                .Take(3)
                .Select(entry => new QuotaWindow(
                    entry.Key,
                    Math.Clamp((1 - entry.Value.MinRemaining) * 100, 0, 100),
                    entry.Value.ResetAt,
                    TimeSpan.FromHours(24)))
                .ToArray();
        }

        if (overallMinRemaining is null)
        {
            return [];
        }

        var used = Math.Clamp((1 - overallMinRemaining.Value) * 100, 0, 100);
        return [new QuotaWindow("每日限额", used, overallResetAt, TimeSpan.FromHours(24))];
    }

    private static (string Label, int Rank) ClassifyModelBucket(string modelId)
    {
        if (modelId.Contains("pro", StringComparison.OrdinalIgnoreCase))
        {
            return ("Pro 限额", 0);
        }

        if (modelId.Contains("flash", StringComparison.OrdinalIgnoreCase))
        {
            return ("Flash 限额", 1);
        }

        return ("其他模型", 2);
    }

    private static GeminiCredentials? ReadCredentials()
    {
        var path = ResolveCredentialsPath();
        return path is null ? null : ParseCredentials(File.ReadAllText(path));
    }

    private static string? ResolveCredentialsPath()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string[] candidates =
        [
            Path.Combine(home, ".gemini", "oauth_creds.json"),
            Path.Combine(home, ".config", "gemini", "oauth_creds.json"),
            Path.Combine(appData, "gemini", "oauth_creds.json"),
            Path.Combine(local, "gemini", "oauth_creds.json")
        ];
        return candidates.FirstOrDefault(File.Exists);
    }

    private async Task<(string? Project, bool AuthFailed)> LoadProjectAsync(string token, CancellationToken cancellationToken)
    {
        var body = """{"metadata":{"ideType":"GEMINI_CLI","pluginType":"GEMINI"}}""";
        using var request = new HttpRequestMessage(HttpMethod.Post, LoadUrl)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return (null, true);
        }

        if (!response.IsSuccessStatusCode)
        {
            return (null, false);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        var project = document.RootElement.TryGetProperty("cloudaicompanionProject", out var projectEl)
            ? projectEl.GetString()
            : null;
        return (project, false);
    }

    private async Task<string?> TryRefreshAsync(GeminiCredentials credentials, CancellationToken cancellationToken)
    {
        var refreshToken = credentials.RefreshToken;
        var clientId = FirstNonEmpty(credentials.ClientId, Environment.GetEnvironmentVariable("GEMINI_OAUTH_CLIENT_ID"));
        var clientSecret = FirstNonEmpty(credentials.ClientSecret, Environment.GetEnvironmentVariable("GEMINI_OAUTH_CLIENT_SECRET"));
        if (string.IsNullOrWhiteSpace(refreshToken) || string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return null;
        }

        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = clientId,
            ["client_secret"] = clientSecret
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, RefreshUrl) { Content = content };
        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
            var accessToken = document.RootElement.TryGetProperty("access_token", out var token) ? token.GetString() : null;
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                var expiresIn = document.RootElement.TryGetProperty("expires_in", out var exp) && exp.TryGetInt64(out var seconds) && seconds > 120
                    ? TimeSpan.FromSeconds(seconds - 90)
                    : TimeSpan.FromMinutes(45);
                StoreCachedToken(refreshToken, accessToken, expiresIn);
            }

            return accessToken;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException or IOException or OperationCanceledException)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return null;
        }
    }

    private string? GetCachedToken(string refreshToken)
    {
        lock (_tokenGate)
        {
            if (string.Equals(_cachedSourceRefresh, refreshToken, StringComparison.Ordinal) &&
                !string.IsNullOrWhiteSpace(_cachedAccessToken) &&
                DateTimeOffset.UtcNow < _cachedExpiresAt)
            {
                return _cachedAccessToken;
            }

            return null;
        }
    }

    private void StoreCachedToken(string refreshToken, string accessToken, TimeSpan ttl)
    {
        lock (_tokenGate)
        {
            _cachedSourceRefresh = refreshToken;
            _cachedAccessToken = accessToken;
            _cachedExpiresAt = DateTimeOffset.UtcNow + ttl;
        }
    }

    private void InvalidateCachedToken(string refreshToken)
    {
        lock (_tokenGate)
        {
            if (string.Equals(_cachedSourceRefresh, refreshToken, StringComparison.Ordinal))
            {
                _cachedAccessToken = null;
                _cachedExpiresAt = DateTimeOffset.MinValue;
            }
        }
    }

    internal sealed record GeminiCredentials(string? AccessToken, string? RefreshToken, string? ClientId = null, string? ClientSecret = null, long? ExpiryDate = null)
    {
        public bool IsExpired
        {
            get
            {
                if (ExpiryDate is null)
                {
                    return false;
                }

                var milliseconds = ExpiryDate.Value > 10_000_000_000 ? ExpiryDate.Value : ExpiryDate.Value * 1000;
                return DateTimeOffset.FromUnixTimeMilliseconds(milliseconds) <= DateTimeOffset.UtcNow.AddMinutes(2);
            }
        }
    }

    private static string? FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
}

/// <summary>
/// Antigravity (反重力) 平台监测项：仅走公开合规路径。
/// 若用户通过 ANTIGRAVITY_QUOTA_FILE 提供了只读额度快照 JSON（支持 buckets 或 windows 结构），则直接解析展示；
/// 否则如实提示在 Antigravity 客户端或 agy /usage 中查看，绝不探测未公开本地服务端口。
/// </summary>
public sealed class AntigravityQuotaProvider : IQuotaProvider
{
    public string Id => "gemini-antigravity";
    public string DisplayName => "Antigravity";
    public string Glyph => "✦";
    public string AccentHex => "#A8C7FA";

    public async Task<QuotaSnapshot> FetchAsync(CancellationToken cancellationToken)
    {
        var snapshotPath = ResolveSnapshotPath();
        if (!string.IsNullOrWhiteSpace(snapshotPath) && File.Exists(snapshotPath))
        {
            try
            {
                var json = await File.ReadAllTextAsync(snapshotPath, cancellationToken);
                var windows = ParseSnapshot(json);
                if (windows.Count > 0)
                {
                    return new QuotaSnapshot(Id, DisplayName, Glyph, AccentHex, windows, DateTimeOffset.Now, ProviderState.Ready);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                return ProviderResult.Unavailable(this, "Antigravity 额度快照文件无法读取");
            }
        }

        return ProviderResult.Unavailable(this, "Antigravity 暂未开放外部只读额度 API，请在 Antigravity 侧栏或 agy /usage 中查看（下方线路监测实时可用）");
    }

    internal static IReadOnlyList<QuotaWindow> ParseSnapshot(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var fromBuckets = GeminiQuotaProvider.ParseUsageElement(root);
        if (fromBuckets.Count > 0)
        {
            return fromBuckets;
        }

        if (!root.TryGetProperty("windows", out var windowsEl) || windowsEl.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var result = new List<QuotaWindow>();
        foreach (var item in windowsEl.EnumerateArray())
        {
            var label = item.TryGetProperty("label", out var labelEl) ? labelEl.GetString() : null;
            if (string.IsNullOrWhiteSpace(label))
            {
                continue;
            }

            double usedPercent;
            if (item.TryGetProperty("usedPercent", out var usedEl) && usedEl.TryGetDouble(out var used))
            {
                usedPercent = used;
            }
            else if (item.TryGetProperty("remainingPercent", out var remEl) && remEl.TryGetDouble(out var remaining))
            {
                usedPercent = 100 - remaining;
            }
            else
            {
                continue;
            }

            DateTimeOffset? resetsAt = null;
            if (item.TryGetProperty("resetsAt", out var resetEl) && DateTimeOffset.TryParse(resetEl.GetString(), out var parsed))
            {
                resetsAt = parsed;
            }

            result.Add(new QuotaWindow(label.Trim(), Math.Clamp(usedPercent, 0, 100), resetsAt, null));
        }

        return result;
    }

    private static string? ResolveSnapshotPath()
    {
        var configured = Environment.GetEnvironmentVariable("ANTIGRAVITY_QUOTA_FILE");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured.Trim();
        }

        var local = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AiDocks",
            "antigravity-quota.json");
        return File.Exists(local) ? local : null;
    }
}

/// <summary>
/// Google AI Studio 平台监测项：只读检测本机 API Key，不发送消耗额度的生成请求。
/// </summary>
public sealed class AiStudioQuotaProvider : IQuotaProvider
{
    public string Id => "gemini-aistudio";
    public string DisplayName => "AI Studio";
    public string Glyph => "✦";
    public string AccentHex => "#66D9EF";

    public Task<QuotaSnapshot> FetchAsync(CancellationToken cancellationToken)
    {
        var hasKey = !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY")) ||
                     !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GOOGLE_API_KEY"));
        var snapshot = hasKey
            ? ProviderResult.Unavailable(this, "已检测到 AI Studio API Key · Google 未提供只读剩余额度接口，请前往 aistudio.google.com 查看用量")
            : ProviderResult.Missing(this, "未检测到 GEMINI_API_KEY / GOOGLE_API_KEY（Google 未提供只读剩余额度接口，请前往 aistudio.google.com 查看）");
        return Task.FromResult(snapshot);
    }
}
