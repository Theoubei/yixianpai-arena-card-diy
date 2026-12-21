#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using CardDiy.Core;
using UnityEngine;
using Yx.ModSdk;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 零后台线程、纯主线程轮询的非阻塞本机 HTTP 桥接服务（默认端口 28511，仅监听 127.0.0.1 + 随机会话令牌）。
    /// 对接独立桌面工作台前端（studio/index.html），联动 CardDiy 离屏真机渲染与练习场发牌/热刷新。
    /// </summary>
    public sealed partial class WorkbenchHttpBridge
    {
        public const int DefaultStartPort = 28511;
        const int PortProbeCount = 20;
        const int MaxRequestBodyBytes = 16 * 1024 * 1024;
        const float ConnTimeoutSeconds = 18f;

        sealed class ClientConn
        {
            public Socket Sock;
            public float Age;
            public readonly MemoryStream RecvBuf = new MemoryStream();
            public bool HeadersParsed;
            public int HeaderEndOffset;
            public int ContentLength;
            public string Method;
            public string Path;
            public string RawQuery;
            public string HostHeader;
            public string OriginHeader;
            public string TokenHeader;
            public bool WaitingAsync;
            public byte[] SendBuf;
            public int SendOffset;
        }

        readonly ModContext _ctx;
        readonly ArenaCardDiyMod _mod;
        readonly CardDiyBridge _cardDiy;
        readonly CustomCardRegistry _registry;
        readonly ArenaDealBridge _dealBridge;
        readonly CustomCardBattleEngine _battleEngine;
        readonly List<ClientConn> _conns = new List<ClientConn>();
        readonly byte[] _ioScratch = new byte[65536];

        Socket _listener;
        int _port;
        string _sessionToken = "";

        public WorkbenchHttpBridge(
            ModContext ctx,
            ArenaCardDiyMod mod,
            CardDiyBridge cardDiy,
            CustomCardRegistry registry,
            ArenaDealBridge dealBridge,
            CustomCardBattleEngine battleEngine)
        {
            _ctx = ctx;
            _mod = mod;
            _cardDiy = cardDiy;
            _registry = registry;
            _dealBridge = dealBridge;
            _battleEngine = battleEngine;
        }

        public int Port { get { return _port; } }
        public string SessionToken { get { return _sessionToken; } }
        public bool IsRunning { get { return _listener != null && _port > 0; } }

        public bool Start(int preferredPort)
        {
            if (_listener != null) return true;
            int start = preferredPort >= 1024 && preferredPort <= 65000 ? preferredPort : DefaultStartPort;

            for (int offset = 0; offset < PortProbeCount; offset++)
            {
                int candidate = start + offset;
                Socket sock = null;
                try
                {
                    sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                    sock.Blocking = false;
                    sock.Bind(new IPEndPoint(IPAddress.Loopback, candidate));
                    sock.Listen(16);
                    _listener = sock;
                    _port = candidate;
                    _sessionToken = ManagedPathGuard.GenerateSessionTokenHex();
                    _ctx.Log.Info("练习场自定义卡牌工作台服务已启动：http://127.0.0.1:" + _port.ToString(CultureInfo.InvariantCulture) + "/");
                    return true;
                }
                catch (Exception)
                {
                    if (sock != null)
                    {
                        try { sock.Close(); } catch (Exception) { }
                    }
                }
            }
            _ctx.Log.Error("未能绑定本地端口（" + start.ToString(CultureInfo.InvariantCulture) + " 起连续尝试均失败）");
            return false;
        }

        public void Stop()
        {
            for (int i = 0; i < _conns.Count; i++) CloseConn(_conns[i]);
            _conns.Clear();
            if (_listener != null)
            {
                try { _listener.Close(); } catch (Exception) { }
                _listener = null;
            }
            _port = 0;
            _sessionToken = "";
        }

        public void Tick()
        {
            if (_listener == null) return;
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.2f) dt = 0.016f;

            for (int a = 0; a < 6; a++)
            {
                bool hasPending;
                try { hasPending = _listener.Poll(0, SelectMode.SelectRead); }
                catch (Exception) { break; }
                if (!hasPending) break;

                try
                {
                    Socket client = _listener.Accept();
                    if (client != null)
                    {
                        client.Blocking = false;
                        var c = new ClientConn();
                        c.Sock = client;
                        _conns.Add(c);
                    }
                }
                catch (Exception) { break; }
            }

            for (int i = _conns.Count - 1; i >= 0; i--)
            {
                ClientConn c = _conns[i];
                c.Age += dt;
                if (c.Age > ConnTimeoutSeconds || c.Sock == null)
                {
                    CloseConn(c);
                    _conns.RemoveAt(i);
                    continue;
                }

                if (c.SendBuf != null)
                {
                    if (PumpSend(c))
                    {
                        CloseConn(c);
                        _conns.RemoveAt(i);
                    }
                    continue;
                }

                if (c.WaitingAsync) continue;

                if (!PumpReceive(c))
                {
                    CloseConn(c);
                    _conns.RemoveAt(i);
                    continue;
                }

                if (c.HeadersParsed)
                {
                    long haveBody = c.RecvBuf.Length - c.HeaderEndOffset;
                    if (haveBody >= c.ContentLength)
                    {
                        DispatchRequest(c);
                        if (c.SendBuf != null && PumpSend(c))
                        {
                            CloseConn(c);
                            _conns.RemoveAt(i);
                        }
                    }
                }
            }
        }

        // ── 底层非阻塞 HTTP 收发与校验 ───────────────────────────────────

        bool PumpReceive(ClientConn c)
        {
            for (int loop = 0; loop < 8; loop++)
            {
                bool readable;
                try { readable = c.Sock.Poll(0, SelectMode.SelectRead); }
                catch (Exception) { return false; }
                if (!readable) break;

                int n;
                try { n = c.Sock.Receive(_ioScratch, 0, _ioScratch.Length, SocketFlags.None); }
                catch (SocketException se)
                {
                    if (se.SocketErrorCode == SocketError.WouldBlock) break;
                    return false;
                }
                catch (Exception) { return false; }

                if (n <= 0) return false;
                c.RecvBuf.Write(_ioScratch, 0, n);
                if (c.RecvBuf.Length > MaxRequestBodyBytes) return false;

                if (!c.HeadersParsed)
                {
                    TryParseHeaders(c);
                    if (c.HeadersParsed && c.ContentLength > MaxRequestBodyBytes) return false;
                }
            }
            return true;
        }

        bool PumpSend(ClientConn c)
        {
            while (c.SendOffset < c.SendBuf.Length)
            {
                bool writable;
                try { writable = c.Sock.Poll(0, SelectMode.SelectWrite); }
                catch (Exception) { return true; }
                if (!writable) return false;

                int sent;
                try { sent = c.Sock.Send(c.SendBuf, c.SendOffset, c.SendBuf.Length - c.SendOffset, SocketFlags.None); }
                catch (SocketException se)
                {
                    if (se.SocketErrorCode == SocketError.WouldBlock) return false;
                    return true;
                }
                catch (Exception) { return true; }

                if (sent <= 0) return true;
                c.SendOffset += sent;
            }
            return true;
        }

        static void TryParseHeaders(ClientConn c)
        {
            byte[] data = c.RecvBuf.GetBuffer();
            int len = (int)c.RecvBuf.Length;
            int headerEnd = -1;
            for (int i = 0; i <= len - 4; i++)
            {
                if (data[i] == 13 && data[i + 1] == 10 && data[i + 2] == 13 && data[i + 3] == 10)
                {
                    headerEnd = i + 4;
                    break;
                }
            }
            if (headerEnd < 0) return;

            string headerText = Encoding.ASCII.GetString(data, 0, headerEnd - 4);
            string[] lines = headerText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return;

            string[] reqLine = lines[0].Split(' ');
            if (reqLine.Length < 2) return;
            c.Method = reqLine[0];
            string rawTarget = reqLine[1];
            int qPos = rawTarget.IndexOf('?');
            if (qPos >= 0)
            {
                c.Path = rawTarget.Substring(0, qPos);
                c.RawQuery = rawTarget.Substring(qPos + 1);
            }
            else
            {
                c.Path = rawTarget;
                c.RawQuery = "";
            }

            c.ContentLength = 0;
            for (int i = 1; i < lines.Length; i++)
            {
                int colon = lines[i].IndexOf(':');
                if (colon <= 0) continue;
                string k = lines[i].Substring(0, colon).Trim();
                string v = lines[i].Substring(colon + 1).Trim();
                if (string.Equals(k, "Content-Length", StringComparison.OrdinalIgnoreCase))
                {
                    int cl;
                    if (int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out cl) && cl >= 0)
                        c.ContentLength = cl;
                }
                else if (string.Equals(k, "Host", StringComparison.OrdinalIgnoreCase))
                {
                    c.HostHeader = v;
                }
                else if (string.Equals(k, "Origin", StringComparison.OrdinalIgnoreCase))
                {
                    c.OriginHeader = v;
                }
                else if (string.Equals(k, "X-ArenaDiy-Token", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(k, "X-ArenaCardDiy-Token", StringComparison.OrdinalIgnoreCase))
                {
                    c.TokenHeader = v;
                }
            }

            c.HeaderEndOffset = headerEnd;
            c.HeadersParsed = true;
        }

        static string ReadBodyUtf8(ClientConn c)
        {
            if (c.ContentLength <= 0) return "";
            byte[] buf = c.RecvBuf.GetBuffer();
            int avail = (int)c.RecvBuf.Length - c.HeaderEndOffset;
            int take = avail < c.ContentLength ? avail : c.ContentLength;
            if (take <= 0) return "";
            return Encoding.UTF8.GetString(buf, c.HeaderEndOffset, take);
        }

        static void QueueJson(ClientConn c, int statusCode, string json)
        {
            byte[] body = Encoding.UTF8.GetBytes(json ?? "{}");
            QueueResponse(c, statusCode, "application/json; charset=utf-8", body);
        }

        static void QueueEmpty(ClientConn c, int statusCode)
        {
            QueueResponse(c, statusCode, "text/plain; charset=utf-8", new byte[0]);
        }

        static void QueueResponse(ClientConn c, int statusCode, string contentType, byte[] body)
        {
            string reason = statusCode == 200 ? "OK" : (statusCode == 204 ? "No Content" : (statusCode == 400 ? "Bad Request" : (statusCode == 401 ? "Unauthorized" : (statusCode == 403 ? "Forbidden" : "Not Found"))));
            var sb = new StringBuilder(256);
            sb.Append("HTTP/1.1 ").Append(statusCode.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(reason).Append("\r\n");
            sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(body.Length.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] head = Encoding.ASCII.GetBytes(sb.ToString());
            byte[] full = new byte[head.Length + body.Length];
            Buffer.BlockCopy(head, 0, full, 0, head.Length);
            if (body.Length > 0) Buffer.BlockCopy(body, 0, full, head.Length, body.Length);
            c.SendBuf = full;
            c.SendOffset = 0;
        }

        static void CloseConn(ClientConn c)
        {
            if (c == null) return;
            if (c.Sock != null)
            {
                try { c.Sock.Close(); } catch (Exception) { }
                c.Sock = null;
            }
            try { c.RecvBuf.Close(); } catch (Exception) { }
        }

        static bool IsAllowedLoopbackHost(string host)
        {
            if (string.IsNullOrEmpty(host)) return true;
            string h = host.Trim();
            int colon = h.IndexOf(':');
            if (colon >= 0) h = h.Substring(0, colon);
            return string.Equals(h, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(h, "localhost", StringComparison.OrdinalIgnoreCase);
        }

        static bool IsAllowedLoopbackOrigin(string origin)
        {
            if (string.IsNullOrEmpty(origin)) return true;
            return origin.StartsWith("http://127.0.0.1:", StringComparison.OrdinalIgnoreCase)
                || origin.StartsWith("http://localhost:", StringComparison.OrdinalIgnoreCase);
        }

        static string GetQueryParam(string query, string key)
        {
            if (string.IsNullOrEmpty(query) || string.IsNullOrEmpty(key)) return "";
            string[] parts = query.Split('&');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                string k = Uri.UnescapeDataString(parts[i].Substring(0, eq));
                if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase))
                {
                    return Uri.UnescapeDataString(parts[i].Substring(eq + 1).Replace('+', ' '));
                }
            }
            return "";
        }
    }
}
#endif
