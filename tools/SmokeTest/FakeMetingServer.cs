// 一个"假 Meting"：本地 TCP 说最小可用的 HTTP/1.1，让 Meting 端到端检查不依赖外网。
//
// 故意照着真实测试服务的两个坑写：
//   · JSON 的 Content-Type 经常是 text/html；
//   · 错误仍然返回 HTTP 200，正文是 {"error":"..."}。

namespace SmokeTest
{
    internal static partial class Program
    {
        private sealed class FakeMetingServer : IDisposable
        {
            private readonly System.Net.Sockets.TcpListener _listener;
            private readonly Thread _thread;
            private volatile bool _running = true;

            public FakeMetingServer()
            {
                _listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
                _listener.Start();

                Port = ((System.Net.IPEndPoint)_listener.LocalEndpoint).Port;

                _thread = new Thread(Serve) { IsBackground = true, Name = "fake-meting" };
                _thread.Start();
            }

            public int Port { get; }

            public string BaseUrl => $"http://127.0.0.1:{Port}";

            /// <summary>建议填进主界面的 Meting 服务地址（带一层 /meting 路径，和真实地址形状一致）。</summary>
            public string MetingBaseUrl => BaseUrl + "/meting";

            public int RequestCount;

            public readonly List<string> Paths = new List<string>();

            /// <summary>每个请求收到的 User-Agent（没带就是空串），用来核对来源标记真的上了线。</summary>
            public readonly List<string> UserAgents = new List<string>();

            public string[] UserAgentSnapshot()
            {
                lock (UserAgents) return UserAgents.ToArray();
            }

            private void Serve()
            {
                while (_running)
                {
                    try
                    {
                        using var client = _listener.AcceptTcpClient();
                        client.ReceiveTimeout = 8000;
                        client.SendTimeout = 8000;

                        using var stream = client.GetStream();

                        var header = ReadRequest(stream);
                        if (header == null) continue;

                        Interlocked.Increment(ref RequestCount);

                        var requestLine = header.Split('\n').FirstOrDefault() ?? string.Empty;
                        var path = requestLine.Split(' ').ElementAtOrDefault(1) ?? "/";
                        var userAgentLine = header.Split('\n')
                            .Select(line => line.TrimEnd('\r'))
                            .FirstOrDefault(line => line.StartsWith("User-Agent:", StringComparison.OrdinalIgnoreCase));
                        var userAgent = userAgentLine == null
                            ? string.Empty
                            : userAgentLine.Substring("User-Agent:".Length).Trim();

                        lock (Paths) Paths.Add(path);
                        lock (UserAgents) UserAgents.Add(userAgent);

                        var (status, contentType, body) = Route(path);

                        WriteResponse(stream, status, contentType, body);

                        try
                        {
                            client.Client.Shutdown(System.Net.Sockets.SocketShutdown.Send);
                        }
                        catch (Exception)
                        {
                            // 已经断了
                        }
                    }
                    catch (Exception)
                    {
                        if (!_running) return;

                        Thread.Sleep(20);
                    }
                }
            }

            /// <summary>
            /// 路由：单曲 1 条；歌单 4 条（2 条有效 + 1 条重复 + 1 条空地址）。
            /// <c>id=error</c> 返回 HTTP 200 的 error 对象，<c>id=html</c> / <c>id=badjson</c> / <c>id=500</c> 各演一种坏面。
            /// </summary>
            private (string Status, string ContentType, byte[] Body) Route(string path)
            {
                var server = Query(path, "server") ?? "netease";
                var type = Query(path, "type") ?? "song";
                var id = Query(path, "id") ?? string.Empty;

                if (id == "500")
                {
                    return ("500 Internal Server Error", "text/plain; charset=utf-8",
                        Encoding.UTF8.GetBytes("upstream exploded"));
                }

                if (id == "html")
                {
                    return ("200 OK", "text/html; charset=utf-8",
                        Encoding.UTF8.GetBytes("<html><title>not json</title></html>"));
                }

                if (id == "badjson")
                {
                    return ("200 OK", "text/html; charset=utf-8",
                        Encoding.UTF8.GetBytes("[{\"name\":"));
                }

                if (id == "error" || id == "0")
                {
                    return ("200 OK", "application/json; charset=utf-8",
                        Encoding.UTF8.GetBytes("{\"error\":\"unknown " + type + "\"}"));
                }

                if (type == "lrc")
                    return RouteLyrics(id);

                if (type == "pic")
                    return RouteCover(id);

                if (type == "song" && id == "591321")
                {
                    var json = $$"""
                        [{"name":"测试单曲","artist":"测试歌手","url":"http://127.0.0.1:{{Port}}/audio/song.mp3","pic":"http://127.0.0.1:{{Port}}/meting/?server=netease&type=pic&id=591321","lrc":"http://127.0.0.1:{{Port}}/meting/?server=netease&type=lrc&id=591321"}]
                        """;

                    return ("200 OK", "text/html; charset=UTF-8", Encoding.UTF8.GetBytes(json));
                }

                if (type == "song" && id == "fallback")
                {
                    var json = $$"""
                        [{"name":"封面兜底","artist":"测试歌手","url":"http://127.0.0.1:{{Port}}/audio/fallback.mp3","pic":"http://127.0.0.1:{{Port}}/meting/?server=netease&type=pic&id=591321"}]
                        """;

                    return ("200 OK", "text/html; charset=UTF-8", Encoding.UTF8.GetBytes(json));
                }

                if (type == "playlist" && id == "2619366284")
                {
                    var json = $$"""
                        [
                          {"name":"列表第一首","artist":"歌手甲","url":"http://127.0.0.1:{{Port}}/audio/a.mp3"},
                          {"name":"列表第二首","artist":"歌手乙","url":"http://127.0.0.1:{{Port}}/audio/b.mp3"},
                          {"name":"重复项","artist":"歌手甲","url":"http://127.0.0.1:{{Port}}/audio/a.mp3"},
                          {"name":"没有地址","artist":"歌手丙","url":""}
                        ]
                        """;

                    return ("200 OK", "text/html; charset=UTF-8", Encoding.UTF8.GetBytes(json));
                }

                // 真服务对未知 id 也是 200 + error 对象。
                return ("200 OK", "application/json; charset=utf-8",
                    Encoding.UTF8.GetBytes("{\"error\":\"unknown " + type + "\"}"));
            }

            private static (string Status, string ContentType, byte[] Body) RouteLyrics(string id)
            {
                switch (id)
                {
                    case "591321":
                        return ("200 OK", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes(
                                "[00:00.00]Meting 第一句\n[00:02.00]Meting 第二句\n"));

                    case "lrc-empty":
                        return ("200 OK", "text/plain; charset=utf-8", Array.Empty<byte>());

                    case "lrc-html":
                        return ("200 OK", "text/html; charset=utf-8",
                            Encoding.UTF8.GetBytes("<html><title>not lyrics</title></html>"));

                    case "lrc-error":
                        return ("200 OK", "application/json; charset=utf-8",
                            Encoding.UTF8.GetBytes("{\"error\":\"unknown lyrics\"}"));

                    case "lrc-big":
                        return ("200 OK", "text/plain; charset=utf-8",
                            Encoding.ASCII.GetBytes(new string('x', 1024 * 1024 + 1)));

                    case "lrc-500":
                        return ("500 Internal Server Error", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes("lyrics upstream exploded"));

                    case "lrc-slow":
                        Thread.Sleep(500);
                        return ("200 OK", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes("[00:00.00]slow lyrics should be cancelled\n"));

                    default:
                        return ("404 Not Found", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes("lyrics not found"));
                }
            }

            private static (string Status, string ContentType, byte[] Body) RouteCover(string id)
            {
                switch (id)
                {
                    case "591321":
                        return ("200 OK", "image/png", OnePixelPng());

                    case "pic-html":
                        return ("200 OK", "text/html; charset=utf-8",
                            Encoding.UTF8.GetBytes("<html><title>not an image</title></html>"));

                    case "pic-bad":
                        return ("200 OK", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes("this is not a png"));

                    case "pic-big":
                        return ("200 OK", "image/png",
                            Enumerable.Repeat((byte)0x41, 4 * 1024 * 1024 + 1).ToArray());

                    case "pic-404":
                        return ("404 Not Found", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes("cover not found"));

                    default:
                        return ("404 Not Found", "text/plain; charset=utf-8",
                            Encoding.UTF8.GetBytes("cover not found"));
                }
            }

            private static byte[] OnePixelPng() => Convert.FromBase64String(
                "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=");

            private static string? Query(string path, string name)
            {
                var question = path.IndexOf('?');
                if (question < 0) return null;

                foreach (var pair in path[(question + 1)..].Split('&'))
                {
                    var equals = pair.IndexOf('=');
                    if (equals <= 0) continue;

                    var key = Uri.UnescapeDataString(pair[..equals]);
                    if (!string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) continue;

                    return Uri.UnescapeDataString(pair[(equals + 1)..]);
                }

                return null;
            }

            private static string? ReadRequest(Stream stream)
            {
                var buffer = new List<byte>();
                var single = new byte[1];

                while (buffer.Count < 16384)
                {
                    var read = stream.Read(single, 0, 1);
                    if (read <= 0) return buffer.Count == 0 ? null : Encoding.UTF8.GetString(buffer.ToArray());

                    buffer.Add(single[0]);

                    if (buffer.Count >= 4 &&
                        buffer[^4] == (byte)'\r' && buffer[^3] == (byte)'\n' &&
                        buffer[^2] == (byte)'\r' && buffer[^1] == (byte)'\n')
                    {
                        break;
                    }
                }

                return Encoding.UTF8.GetString(buffer.ToArray());
            }

            private static void WriteResponse(Stream stream, string status, string contentType, byte[] body)
            {
                var header = new StringBuilder()
                    .Append("HTTP/1.1 ").Append(status).Append("\r\n")
                    .Append("Content-Type: ").Append(contentType).Append("\r\n")
                    .Append("Content-Length: ").Append(body.Length).Append("\r\n")
                    .Append("Connection: close\r\n\r\n")
                    .ToString();

                var headerBytes = Encoding.ASCII.GetBytes(header);

                stream.Write(headerBytes, 0, headerBytes.Length);
                stream.Write(body, 0, body.Length);
                stream.Flush();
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
            }
        }
    }
}
