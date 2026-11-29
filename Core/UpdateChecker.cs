using System;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace 播放器.Core
{
    /// <summary>检查更新的结果（1.34.0）。失败也是结果，不抛异常。</summary>
    public sealed class UpdateCheckResult
    {
        internal UpdateCheckResult(
            bool succeeded,
            bool hasUpdate,
            string currentVersion,
            string? latestVersion,
            string? releaseUrl,
            string message)
        {
            Succeeded = succeeded;
            HasUpdate = hasUpdate;
            CurrentVersion = currentVersion;
            LatestVersion = latestVersion;
            ReleaseUrl = releaseUrl;
            Message = message;
        }

        /// <summary>这次检查本身成功（网络 / 解析都正常），不代表一定有新版本。</summary>
        public bool Succeeded { get; }

        /// <summary>GitHub 最新发布版是否比当前版本新。</summary>
        public bool HasUpdate { get; }

        public string CurrentVersion { get; }

        public string? LatestVersion { get; }

        /// <summary>受信任的发布页地址；失败或地址不合规时为仓库 Releases 首页。</summary>
        public string? ReleaseUrl { get; }

        /// <summary>给人看的一句话。</summary>
        public string Message { get; }
    }

    /// <summary>
    /// 手动检查 GitHub 最新 Release（1.34.0）。
    /// <para>
    /// 原则与 LrcApi 一致：<b>永远不抛异常</b>，网络失败 / 限流 / 坏 JSON 都变成一句人话；
    /// 只查用户点的那一次，不在启动时联网；只打开受信任的发布页，不自动下载或安装。
    /// </para>
    /// </summary>
    public static class UpdateChecker
    {
        /// <summary>固定的“最新 Release”接口；测试可以传本地替代地址。</summary>
        public const string DefaultLatestReleaseApi =
            "https://api.github.com/repos/non266/local-player/releases/latest";

        /// <summary>仓库 Releases 首页（地址不合规时的兜底）。</summary>
        public const string ReleasesPage = "https://github.com/non266/local-player/releases";

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private static readonly HttpClient Client = CreateClient();

        /// <summary>
        /// 查一次最新 Release 并与 <paramref name="currentVersion"/> 比较。
        /// <para><paramref name="apiUrl"/> 只给测试用；正常调用不传。</para>
        /// </summary>
        public static async Task<UpdateCheckResult> CheckAsync(
            string currentVersion, string? apiUrl = null, CancellationToken cancellationToken = default)
        {
            if (!TryParseVersion(currentVersion, out var current))
            {
                return Fail(currentVersion, "当前版本号读不出来：" + currentVersion);
            }

            var endpoint = string.IsNullOrWhiteSpace(apiUrl) ? DefaultLatestReleaseApi : apiUrl.Trim();

            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return Fail(currentVersion, "检查更新的地址不可用");
            }

            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
                request.Headers.TryAddWithoutValidation("User-Agent", "local-player-update-check");
                request.Headers.TryAddWithoutValidation("Accept", "application/vnd.github+json");

                using var response = await Client
                    .SendAsync(request, HttpCompletionOption.ResponseContentRead, cancellationToken)
                    .ConfigureAwait(false);

                if (response.StatusCode is HttpStatusCode.Forbidden or (HttpStatusCode)429)
                {
                    return Fail(currentVersion, "GitHub 拒绝了请求（可能是未登录限流：60 次/小时），稍后再试");
                }

                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return Fail(currentVersion, "GitHub 上找不到发布信息（仓库或网络地址不对）");
                }

                if (!response.IsSuccessStatusCode)
                {
                    return Fail(currentVersion, $"GitHub 返回 HTTP {(int)response.StatusCode}");
                }

                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

                if (!TryParseLatestRelease(json, out var tag, out var releaseUrl))
                {
                    return Fail(currentVersion, "GitHub 返回的发布信息读不出来");
                }

                if (!TryParseVersion(tag, out var latest))
                {
                    return Fail(currentVersion, "发布版本号读不出来：" + tag);
                }

                var safeUrl = IsTrustedReleaseUrl(releaseUrl) ? releaseUrl : ReleasesPage;
                var latestText = FormatVersion(latest);

                var comparison = current.CompareTo(latest);

                if (comparison < 0)
                {
                    return new UpdateCheckResult(
                        succeeded: true,
                        hasUpdate: true,
                        currentVersion,
                        latestText,
                        safeUrl,
                        $"发现新版本 {latestText}（当前 {FormatVersion(current)}）");
                }

                if (comparison == 0)
                {
                    return new UpdateCheckResult(
                        succeeded: true,
                        hasUpdate: false,
                        currentVersion,
                        latestText,
                        safeUrl,
                        $"已是最新版本（{FormatVersion(current)}）");
                }

                return new UpdateCheckResult(
                    succeeded: true,
                    hasUpdate: false,
                    currentVersion,
                    latestText,
                    safeUrl,
                    $"本地版本 {FormatVersion(current)} 比 GitHub 最新发布 {latestText} 还新（可能是开发版）");
            }
            catch (OperationCanceledException)
            {
                return Fail(currentVersion, "检查更新已取消或超时");
            }
            catch (HttpRequestException ex)
            {
                return Fail(currentVersion, "连接 GitHub 失败：" + ex.Message);
            }
            catch (Exception ex)
            {
                return Fail(currentVersion, "检查更新失败：" + ex.Message);
            }
        }

        /// <summary>从 GitHub Release JSON 里取 <c>tag_name</c> 与 <c>html_url</c>。</summary>
        public static bool TryParseLatestRelease(string? json, out string? tag, out string? url)
        {
            tag = null;
            url = null;

            if (string.IsNullOrWhiteSpace(json)) return false;

            try
            {
                using var document = JsonDocument.Parse(json);

                if (document.RootElement.ValueKind != JsonValueKind.Object) return false;

                tag = ReadString(document.RootElement, "tag_name");
                url = ReadString(document.RootElement, "html_url");

                return !string.IsNullOrWhiteSpace(tag);
            }
            catch (JsonException)
            {
                return false;
            }
        }

        /// <summary>
        /// 版本比较：接受 <c>v1.34.0</c>、<c>1.34</c>、<c>1.34.0.0</c>，忽略 <c>-beta</c> 这类后缀。
        /// 比较时统一补成四段（缺少的按 0），所以 <c>1.34</c> 与 <c>1.34.0.0</c> 相等。
        /// </summary>
        public static bool TryCompareVersions(string? left, string? right, out int comparison)
        {
            comparison = 0;

            if (!TryParseVersion(left, out var a) || !TryParseVersion(right, out var b)) return false;

            comparison = a.CompareTo(b);
            return true;
        }

        public static bool TryParseVersion(string? text, out Version version)
        {
            version = new Version(0, 0, 0, 0);

            var value = (text ?? string.Empty).Trim();
            if (value.Length == 0) return false;

            if (value[0] is 'v' or 'V') value = value[1..];

            // 预发布 / 构建后缀不参与比较。
            var cut = value.IndexOfAny(new[] { '-', '+' });
            if (cut >= 0) value = value[..cut];

            var parts = value.Split('.');
            if (parts.Length is < 2 or > 4) return false;

            var numbers = new int[4];

            for (var i = 0; i < parts.Length; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
                    number < 0)
                {
                    return false;
                }

                numbers[i] = number;
            }

            version = new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
            return true;
        }

        public static string FormatVersion(Version version) =>
            $"{version.Major}.{version.Minor}.{version.Build}";

        /// <summary>只信任本仓库的 GitHub Releases 地址；测试 / 坏响应里的外部地址不打开。</summary>
        public static bool IsTrustedReleaseUrl(string? url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            if (uri.Scheme != Uri.UriSchemeHttps) return false;
            if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;

            return uri.AbsolutePath.StartsWith(
                "/non266/local-player/releases", StringComparison.OrdinalIgnoreCase);
        }

        private static UpdateCheckResult Fail(string currentVersion, string message) =>
            new UpdateCheckResult(false, false, currentVersion, null, ReleasesPage, message);

        private static string? ReadString(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = Timeout };

            try
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("local-player-update-check");
            }
            catch (Exception ex)
            {
                // 头设置失败不影响后面的请求；GitHub 只会更严格地对待。
                AppLog.Swallowed("设置更新检查 User-Agent 失败", ex);
            }

            return client;
        }
    }
}
