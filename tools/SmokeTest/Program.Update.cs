// 检查更新（1.34.0）：版本比较、JSON 解析、受信任地址、假 GitHub 服务与帮助菜单。
//
// 这里不访问真的 GitHub：本机开一个最小 HTTP 服务，把"有新版本 / 没新版本 / 限流 / 坏 JSON"
// 四条路都走一遍。真正联网检查留给人工（见文档的如实说明）。

namespace SmokeTest
{
    internal static partial class Program
    {
        private static bool CheckUpdateChecker(播放器.MainForm form)
        {
            // ---- 纯逻辑：版本比较 ----
            if (!UpdateChecker.TryParseVersion("v1.34.0", out var parsed) ||
                UpdateChecker.FormatVersion(parsed) != "1.34.0")
            {
                Log(22, "检查更新：v1.34.0 解析不对");
                return false;
            }

            if (!UpdateChecker.TryCompareVersions("1.34.0.0", "1.34", out var equal) || equal != 0)
            {
                Log(22, "检查更新：1.34.0.0 与 1.34 没有算成同一个版本");
                return false;
            }

            if (!UpdateChecker.TryCompareVersions("1.10.0", "1.9.0", out var newer) || newer <= 0)
            {
                Log(22, "检查更新：1.10.0 没有大于 1.9.0");
                return false;
            }

            if (UpdateChecker.TryParseVersion("这不是版本", out _))
            {
                Log(22, "检查更新：畸形版本号被当成了合法版本");
                return false;
            }

            if (!UpdateChecker.TryParseLatestRelease(
                    """{"tag_name":"v9.9.9","html_url":"https://github.com/non266/local-player/releases/tag/v9.9.9"}""",
                    out var tag, out var url) || tag != "v9.9.9" || url == null)
            {
                Log(22, "检查更新：合法 Release JSON 解析不出来");
                return false;
            }

            if (!UpdateChecker.IsTrustedReleaseUrl("https://github.com/non266/local-player/releases/tag/v1.34.0"))
            {
                Log(22, "检查更新：本仓库发布页被判定成不受信任");
                return false;
            }

            if (UpdateChecker.IsTrustedReleaseUrl("http://github.com/non266/local-player/releases") ||
                UpdateChecker.IsTrustedReleaseUrl("https://evil.example/non266/local-player/releases"))
            {
                Log(22, "检查更新：不受信任的发布页被放过了");
                return false;
            }

            // ---- 假 GitHub：有新版本 / 没新版本 / 限流 / 坏 JSON ----
            using (var server = new FakeUpdateServer(
                       200,
                       """{"tag_name":"v9.9.9","html_url":"https://github.com/non266/local-player/releases/tag/v9.9.9"}"""))
            {
                var result = UpdateChecker.CheckAsync("1.34.0", server.Url).GetAwaiter().GetResult();

                if (!result.Succeeded || !result.HasUpdate || result.LatestVersion != "9.9.9" ||
                    result.ReleaseUrl == null ||
                    !result.ReleaseUrl.Contains("/v9.9.9", StringComparison.Ordinal))
                {
                    Log(22, "检查更新：假服务返回新版本时结果不对（" + result.Message + "）");
                    return false;
                }
            }

            using (var server = new FakeUpdateServer(
                       200,
                       """{"tag_name":"v1.34.0","html_url":"https://github.com/non266/local-player/releases/tag/v1.34.0"}"""))
            {
                var result = UpdateChecker.CheckAsync("1.34.0", server.Url).GetAwaiter().GetResult();

                if (!result.Succeeded || result.HasUpdate || !result.Message.Contains("最新", StringComparison.Ordinal))
                {
                    Log(22, "检查更新：同版本被误报成有更新（" + result.Message + "）");
                    return false;
                }
            }

            using (var server = new FakeUpdateServer(403, """{"message":"rate limited"}"""))
            {
                var result = UpdateChecker.CheckAsync("1.34.0", server.Url).GetAwaiter().GetResult();

                if (result.Succeeded || !result.Message.Contains("限流", StringComparison.Ordinal))
                {
                    Log(22, "检查更新：403 没有被说成限流（" + result.Message + "）");
                    return false;
                }
            }

            using (var server = new FakeUpdateServer(200, "<html>不是 JSON</html>"))
            {
                var result = UpdateChecker.CheckAsync("1.34.0", server.Url).GetAwaiter().GetResult();

                if (result.Succeeded || !result.Message.Contains("读不出来", StringComparison.Ordinal))
                {
                    Log(22, "检查更新：坏 JSON 没有被当成失败（" + result.Message + "）");
                    return false;
                }
            }

            // ---- 菜单入口：只验在不在，不点（点了会联网）----
            if (form.MenuCheckUpdates is not { } item ||
                !item.Text.Contains("检查更新", StringComparison.Ordinal) ||
                !item.Enabled)
            {
                Log(22, "检查更新：帮助菜单里没有可点的「检查更新…」");
                return false;
            }

            Log(22, "检查更新正常：版本比较 / JSON / 信任地址 / 假服务四态 / 帮助菜单入口");
            return true;
        }

        /// <summary>最小假 GitHub Releases 服务：固定状态码与 JSON，一次连接处理完就关。</summary>
        private sealed class FakeUpdateServer : IDisposable
        {
            private readonly System.Net.Sockets.TcpListener _listener;
            private readonly Thread _thread;
            private readonly int _status;
            private readonly byte[] _body;
            private volatile bool _running = true;

            public FakeUpdateServer(int status, string body)
            {
                _status = status;
                _body = Encoding.UTF8.GetBytes(body);
                _listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                _listener.Start();

                Port = ((System.Net.IPEndPoint)_listener.LocalEndpoint).Port;
                _thread = new Thread(Serve) { IsBackground = true, Name = "fake-update-server" };
                _thread.Start();
            }

            public int Port { get; }

            public string Url => $"http://127.0.0.1:{Port}/repos/non266/local-player/releases/latest";

            private void Serve()
            {
                while (_running)
                {
                    try
                    {
                        using var client = _listener.AcceptTcpClient();
                        using var stream = client.GetStream();
                        stream.ReadTimeout = 4000;
                        stream.WriteTimeout = 4000;

                        // 读到请求头结束即可；这个假服务不看路径。
                        var buffer = new byte[4096];
                        var received = 0;

                        while (received < buffer.Length)
                        {
                            var read = stream.Read(buffer, received, buffer.Length - received);
                            if (read <= 0) break;

                            received += read;

                            var text = Encoding.ASCII.GetString(buffer, 0, received);
                            if (text.Contains("\r\n\r\n", StringComparison.Ordinal)) break;
                        }

                        var reason = _status switch
                        {
                            200 => "OK",
                            403 => "Forbidden",
                            _ => "Error"
                        };

                        var header = $"HTTP/1.1 {_status} {reason}\r\n"
                                     + "Content-Type: application/json; charset=utf-8\r\n"
                                     + $"Content-Length: {_body.Length}\r\n"
                                     + "Connection: close\r\n\r\n";

                        var headerBytes = Encoding.ASCII.GetBytes(header);
                        stream.Write(headerBytes, 0, headerBytes.Length);
                        stream.Write(_body, 0, _body.Length);
                        stream.Flush();
                    }
                    catch (Exception)
                    {
                        if (!_running) return;
                        Thread.Sleep(20);
                    }
                }
            }

            public void Dispose()
            {
                _running = false;

                try
                {
                    _listener.Stop();
                }
                catch (Exception)
                {
                    // 已经停了
                }

                try
                {
                    _thread.Join(1200);
                }
                catch (Exception)
                {
                    // 后台线程不阻塞退出
                }
            }
        }
    }
}
