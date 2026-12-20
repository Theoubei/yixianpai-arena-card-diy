#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ArenaCardDiy.Core;
using CardDiy.Core;
using CardDiy.Game;
using UnityEngine;
using Yx.ModSdk;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 零后台线程、纯主线程轮询的非阻塞本机 HTTP 桥接服务（默认端口 28511，仅监听 127.0.0.1 + 随机会话令牌）。
    /// 对接独立桌面工作台前端（studio/index.html），联动 CardDiy 离屏真机渲染与练习场发牌/热刷新。
    /// </summary>
    public sealed class WorkbenchHttpBridge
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

        sealed class PreviewCallbackBinder
        {
            readonly WorkbenchHttpBridge _bridge;
            readonly ClientConn _conn;
            public PreviewCallbackBinder(WorkbenchHttpBridge bridge, ClientConn conn)
            {
                _bridge = bridge;
                _conn = conn;
            }
            public void OnDone(StudioCaptureResult res)
            {
                _bridge.CompletePreviewResponse(_conn, res);
            }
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

        void DispatchRequest(ClientConn c)
        {
            try
            {
                if (!IsAllowedLoopbackHost(c.HostHeader))
                {
                    QueueJson(c, 403, "{\"ok\":false,\"error\":\"拒绝非本机 Host 访问\"}");
                    return;
                }
                if (!string.IsNullOrEmpty(c.OriginHeader) && !IsAllowedLoopbackOrigin(c.OriginHeader))
                {
                    QueueJson(c, 403, "{\"ok\":false,\"error\":\"拒绝跨源请求\"}");
                    return;
                }

                if (string.Equals(c.Method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
                {
                    QueueEmpty(c, 204);
                    return;
                }

                string path = c.Path ?? "/";
                if (string.Equals(c.Method, "GET", StringComparison.OrdinalIgnoreCase) && (path == "/" || path == "/index.html"))
                {
                    QueueResponse(c, 200, "text/html; charset=utf-8", WorkbenchHtmlAsset.GetHtmlBytes());
                    return;
                }

                // 除首页外全部 /api/* 校验随机会话令牌
                string reqToken = !string.IsNullOrEmpty(c.TokenHeader) ? c.TokenHeader : GetQueryParam(c.RawQuery, "token");
                if (!string.Equals(reqToken, _sessionToken, StringComparison.Ordinal))
                {
                    QueueJson(c, 401, "{\"ok\":false,\"error\":\"会话令牌无效，请从游戏按 F10 重新打开工作台\"}");
                    return;
                }

                string body = ReadBodyUtf8(c);
                bool isGet = string.Equals(c.Method, "GET", StringComparison.OrdinalIgnoreCase);
                bool isPost = string.Equals(c.Method, "POST", StringComparison.OrdinalIgnoreCase);

                if (isGet && path == "/api/state")
                {
                    QueueJson(c, 200, BuildStateJson());
                    return;
                }
                if (isGet && path == "/api/export-json")
                {
                    string scope = GetQueryParam(c.RawQuery, "scope");
                    bool all = string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase);
                    string exported = all ? _mod.Library.ExportAllJson(true) : _mod.Library.ExportSelectedJson(true);
                    QueueJson(c, 200, "{\"ok\":true,\"json\":" + DiyCardJson.EscapeString(exported) + "}");
                    return;
                }
                if (isGet && path == "/api/official-cards")
                {
                    string q = GetQueryParam(c.RawQuery, "q");
                    List<OfficialCardSummary> list = _cardDiy.SearchOfficialCards(q, 50);
                    QueueJson(c, 200, BuildOfficialCardsJson(list));
                    return;
                }
                if (isPost && path == "/api/card/select")
                {
                    HandleSelectCard(c, body);
                    return;
                }
                if (isPost && path == "/api/card/create")
                {
                    _mod.Library.CreateNew(_mod.DefaultAuthor);
                    _mod.OnLibraryMutated(true);
                    QueueJson(c, 200, BuildStateJson());
                    return;
                }
                if (isPost && path == "/api/card/duplicate")
                {
                    _mod.Library.DuplicateSelected();
                    _mod.OnLibraryMutated(true);
                    QueueJson(c, 200, BuildStateJson());
                    return;
                }
                if (isPost && path == "/api/card/delete")
                {
                    _mod.Library.DeleteSelected();
                    _mod.OnLibraryMutated(true);
                    QueueJson(c, 200, BuildStateJson());
                    return;
                }
                if (isPost && path == "/api/card/update")
                {
                    HandleUpdateCard(c, body);
                    return;
                }
                if (isPost && path == "/api/card/copy-star")
                {
                    HandleCopyStar(c, body);
                    return;
                }
                if (isPost && path == "/api/preview")
                {
                    HandlePreview(c, body);
                    return;
                }
                if (isPost && path == "/api/arena/deal")
                {
                    HandleArenaDeal(c, body);
                    return;
                }
                if (isPost && path == "/api/arena/gallery")
                {
                    string msg;
                    bool ok = _dealBridge.OpenCustomGallery(out msg);
                    QueueSimpleResult(c, ok, msg);
                    return;
                }
                if (isPost && path == "/api/arena/refresh")
                {
                    int refreshed = _dealBridge.HotRefreshLiveCards();
                    QueueSimpleResult(c, true, "已重新注入并热刷新 " + refreshed.ToString(CultureInfo.InvariantCulture) + " 张在场自定义卡牌");
                    return;
                }
                if (isPost && path == "/api/arena/clear-refined")
                {
                    string uid = ArenaDetector.GetEditingSideUid();
                    int cleared = 0;
                    if (_battleEngine != null)
                    {
                        if (!string.IsNullOrEmpty(uid)) cleared = _battleEngine.ClearRefinedForUid(uid);
                        else _battleEngine.ClearAllRefined();
                    }
                    QueueStateWithMessage(c, true, "已清空当前方已炼化自制牌效果（共 " + cleared.ToString(CultureInfo.InvariantCulture) + " 条）");
                    return;
                }
                if (isPost && path == "/api/carddiy/sync-live")
                {
                    HandleSyncFromCardDiyLive(c);
                    return;
                }
                if (isPost && path == "/api/carddiy/import-latest")
                {
                    HandleImportLatestFromCardDiyFolder(c);
                    return;
                }
                if (isPost && path == "/api/carddiy/export-folder")
                {
                    HandleExportToCardDiyFolder(c, body);
                    return;
                }
                if (isPost && path == "/api/carddiy/open-folder")
                {
                    HandleOpenCardDiyFolder(c, body);
                    return;
                }
                if (isPost && path == "/api/import-json")
                {
                    HandleImportJson(c, body);
                    return;
                }
                if (isPost && path == "/api/upload-image")
                {
                    HandleUploadImage(c, body);
                    return;
                }

                QueueJson(c, 404, "{\"ok\":false,\"error\":\"未知接口：" + path + "\"}");
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("工作台 HTTP 请求异常：" + ex.Message);
                QueueSimpleResult(c, false, "服务端异常：" + ex.Message);
            }
        }

        void HandleSelectCard(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }
            int idx = GetInt(obj, "index", -1);
            if (!_mod.Library.Select(idx))
            {
                QueueSimpleResult(c, false, "卡牌索引无效");
                return;
            }
            QueueJson(c, 200, BuildStateJson());
        }

        void HandleUpdateCard(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }

            PlayableCard target = _mod.Library.SelectedCard;
            if (target == null)
            {
                QueueSimpleResult(c, false, "当前没有选中的卡牌");
                return;
            }

            PlayableCard incoming = PlayableCardJson.ReadPlayableCard(obj);
            int keepBaseId = target.RuntimeBaseId;
            string keepId = target.Visual.Id;
            string keepSourceId = !string.IsNullOrEmpty(incoming.SourceCardDiyId) ? incoming.SourceCardDiyId : target.SourceCardDiyId;

            target.Visual = incoming.Visual;
            target.Visual.Id = keepId;
            target.RuntimeBaseId = keepBaseId;
            target.EnabledInArena = incoming.EnabledInArena;
            target.SourceCardDiyId = keepSourceId;
            target.Effects = incoming.Effects;
            target.Normalize();

            _mod.OnLibraryMutated(true);
            QueueJson(c, 200, BuildStateJson());
        }

        void HandleCopyStar(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }
            PlayableCard target = _mod.Library.SelectedCard;
            if (target == null)
            {
                QueueSimpleResult(c, false, "当前没有选中的卡牌");
                return;
            }
            int sourceStar = GetInt(obj, "sourceStar", 1);
            target.Effects.CopyFromStarToAll(sourceStar);
            target.Normalize();
            _mod.OnLibraryMutated(true);
            QueueJson(c, 200, BuildStateJson());
        }

        void HandlePreview(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }

            bool trio = GetBool(obj, "trio", false);
            float scale = GetFloat(obj, "scale", 1.35f);
            int star = GetInt(obj, "star", 1);

            DiyCard previewCard = null;
            object cardVal;
            if (obj.TryGetValue("card", out cardVal) && cardVal is Dictionary<string, object>)
            {
                PlayableCard parsed = PlayableCardJson.ReadPlayableCard((Dictionary<string, object>)cardVal);
                previewCard = parsed.Visual;
            }
            else if (_mod.Library.SelectedCard != null)
            {
                previewCard = _mod.Library.SelectedCard.Visual.Clone(_mod.Library.SelectedCard.Visual.Id);
            }

            if (previewCard == null)
            {
                QueueSimpleResult(c, false, "没有可预览的卡牌");
                return;
            }
            previewCard.StarLevel = star < 1 ? 1 : (star > 3 ? 3 : star);
            previewCard.Normalize();

            c.WaitingAsync = true;
            var binder = new PreviewCallbackBinder(this, c);
            _cardDiy.RequestNativePreview(previewCard, trio, scale, binder.OnDone);
        }

        void CompletePreviewResponse(ClientConn c, StudioCaptureResult res)
        {
            c.WaitingAsync = false;
            if (res == null || !res.Ok || res.PngBytes == null || res.PngBytes.Length == 0)
            {
                string errMsg = (res != null && !string.IsNullOrEmpty(res.Error)) ? res.Error : "离屏渲染失败";
                QueueSimpleResult(c, false, errMsg);
                return;
            }

            string b64 = Convert.ToBase64String(res.PngBytes);
            var sb = new StringBuilder(b64.Length + 256);
            sb.Append("{\"ok\":true,\"usingNative\":");
            sb.Append(res.UsingNativePrefab ? "true" : "false");
            sb.Append(",\"warning\":");
            sb.Append(DiyCardJson.EscapeString(res.Warning ?? ""));
            sb.Append(",\"pngBase64\":");
            sb.Append(DiyCardJson.EscapeString(b64));
            sb.Append("}");
            QueueJson(c, 200, sb.ToString());
        }

        void HandleArenaDeal(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            int star = 1;
            if (DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                star = GetInt(obj, "star", 1);
            }
            string msg;
            bool ok = _dealBridge.DealCard(_mod.Library.SelectedCard, star, out msg);
            QueueSimpleResult(c, ok, msg);
        }

        void HandleSyncFromCardDiyLive(ClientConn c)
        {
            string liveJson;
            string readErr;
            if (!_cardDiy.TryReadLiveLibraryJson(out liveJson, out readErr))
            {
                QueueSimpleResult(c, false, readErr);
                return;
            }

            CardDiySyncReport rep = _mod.Library.SyncFromCardDiyJson(liveJson);
            if (!rep.Ok)
            {
                QueueSimpleResult(c, false, "解析 CardDiy 卡库失败：" + rep.Error);
                return;
            }
            _mod.OnLibraryMutated(true);
            string msg = "已从 CardDiy 实时同步：新增 " + rep.Added.ToString(CultureInfo.InvariantCulture)
                + " 张，更新外观 " + rep.Updated.ToString(CultureInfo.InvariantCulture) + " 张（已有战斗效果完整保留）";
            QueueStateWithMessage(c, true, msg);
        }

        void HandleImportLatestFromCardDiyFolder(ClientConn c)
        {
            string json;
            string path;
            string err;
            if (!_cardDiy.ImportLatestJsonFromCardDiyFolder(out json, out path, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }
            PlayableJsonImportResult res = _mod.Library.ImportJson(json, false);
            if (!res.Ok)
            {
                QueueSimpleResult(c, false, res.Error);
                return;
            }
            _mod.OnLibraryMutated(true);
            QueueStateWithMessage(c, true, "已从 " + Path.GetFileName(path) + " 导入 " + res.Cards.Count.ToString(CultureInfo.InvariantCulture) + " 张卡牌");
        }

        void HandleExportToCardDiyFolder(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            bool exportAll = false;
            if (DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                string scope = GetString(obj, "scope", "selected");
                exportAll = string.Equals(scope, "all", StringComparison.OrdinalIgnoreCase);
            }

            string json = exportAll ? _mod.Library.ExportAllJson(true) : _mod.Library.ExportSelectedJson(true);
            string rawName = exportAll
                ? "arena_custom_pack"
                : (_mod.Library.SelectedCard != null ? _mod.Library.SelectedCard.Visual.Name : "arena_custom_card");

            string savedPath;
            string saveErr;
            if (!_cardDiy.ExportJsonToCardDiyFolder(rawName, json, out savedPath, out saveErr))
            {
                QueueSimpleResult(c, false, saveErr);
                return;
            }
            QueueSimpleResult(c, true, "已导出 v4 兼容 JSON 到 CardDiy 目录：" + Path.GetFileName(savedPath));
        }

        void HandleOpenCardDiyFolder(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            string kind = "root";
            if (DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                kind = GetString(obj, "kind", "root");
            }
            string opened;
            string openErr;
            bool ok = _cardDiy.OpenCardDiyFolder(kind, out opened, out openErr);
            QueueSimpleResult(c, ok, ok ? ("已打开目录：" + opened) : openErr);
        }

        void HandleImportJson(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }
            string json = GetString(obj, "json", "");
            bool replace = GetBool(obj, "replace", false);
            PlayableJsonImportResult res = _mod.Library.ImportJson(json, replace);
            if (!res.Ok)
            {
                QueueSimpleResult(c, false, res.Error);
                return;
            }
            _mod.OnLibraryMutated(true);
            QueueStateWithMessage(c, true, "成功导入 " + res.Cards.Count.ToString(CultureInfo.InvariantCulture) + " 张卡牌");
        }

        void HandleUploadImage(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }
            string fileName = GetString(obj, "fileName", "custom.png");
            string b64 = GetString(obj, "base64", "");
            if (string.IsNullOrEmpty(b64))
            {
                QueueSimpleResult(c, false, "图片数据为空");
                return;
            }
            byte[] pngBytes;
            try { pngBytes = Convert.FromBase64String(b64); }
            catch (Exception ex) { QueueSimpleResult(c, false, "Base64 解码失败：" + ex.Message); return; }

            string savedName;
            string saveErr;
            if (!_cardDiy.SaveUploadedImagePng(fileName, pngBytes, out savedName, out saveErr))
            {
                QueueSimpleResult(c, false, saveErr);
                return;
            }
            if (_mod.Library.SelectedCard != null)
            {
                _mod.Library.SelectedCard.Visual.ArtImagePath = savedName;
                _mod.Library.SelectedCard.Visual.ResetArtTransform();
                _mod.OnLibraryMutated(true);
            }
            QueueStateWithMessage(c, true, "已保存共享立绘到 CardDiy/Images/" + savedName);
        }

        // ── JSON 响应拼装 ─────────────────────────────────────────────────

        string BuildStateJson()
        {
            return BuildStateJsonCore(true, "");
        }

        void QueueStateWithMessage(ClientConn c, bool ok, string message)
        {
            QueueJson(c, 200, BuildStateJsonCore(ok, message));
        }

        string BuildStateJsonCore(bool ok, string message)
        {
            var sb = new StringBuilder(4096);
            sb.Append("{\"ok\":");
            sb.Append(ok ? "true" : "false");
            sb.Append(",\"message\":");
            sb.Append(DiyCardJson.EscapeString(message ?? ""));
            sb.Append(",\"version\":");
            sb.Append(DiyCardJson.EscapeString(_ctx != null ? _ctx.Version : "0.2.0"));
            sb.Append(",\"selectedIndex\":");
            sb.Append(_mod.Library.SelectedIndex.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"cards\":");

            List<PlayableCard> cards = _mod.Library.GetAllSnapshot();
            sb.Append("[");
            for (int i = 0; i < cards.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(PlayableCardJson.SerializeCard(cards[i], false));
            }
            sb.Append("]");

            // 练习场实时状态
            sb.Append(",\"arena\":{");
            sb.Append("\"inArena\":");
            sb.Append(ArenaDetector.IsInArena() ? "true" : "false");
            sb.Append(",\"inPlacement\":");
            sb.Append(ArenaDetector.IsInArenaPlacement() ? "true" : "false");
            sb.Append(",\"inBattle\":");
            sb.Append(ArenaDetector.IsInArenaBattle() ? "true" : "false");
            sb.Append(",\"editingSide\":");
            sb.Append(DiyCardJson.EscapeString(ArenaDetector.GetEditingSideDisplay()));
            sb.Append(",\"injectedCount\":");
            sb.Append(_registry.InjectedCardCount.ToString(CultureInfo.InvariantCulture));
            sb.Append(",\"refinedCards\":[");
            if (_battleEngine != null)
            {
                string uid = ArenaDetector.GetEditingSideUid();
                List<string> rNames = _battleEngine.GetRefinedNamesForUid(uid);
                for (int i = 0; i < rNames.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    sb.Append(DiyCardJson.EscapeString(rNames[i]));
                }
            }
            sb.Append("]}");

            // 前置 CardDiy 状态
            sb.Append(",\"cardDiy\":{");
            sb.Append("\"loaded\":");
            sb.Append(_cardDiy.IsCardDiyLoaded ? "true" : "false");
            sb.Append(",\"folder\":");
            sb.Append(DiyCardJson.EscapeString(_cardDiy.ExportFolderName));
            sb.Append("}");

            // 共享 Images/ 立绘列表
            List<string> imgs = _cardDiy.ListManagedImages();
            sb.Append(",\"images\":[");
            for (int i = 0; i < imgs.Count; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append(DiyCardJson.EscapeString(imgs[i]));
            }
            sb.Append("]");

            // 原版 Buff 元数据表
            sb.Append(",\"buffs\":[");
            for (int i = 0; i < EffectCatalog.Buffs.Length; i++)
            {
                if (i > 0) sb.Append(",");
                BuffMeta b = EffectCatalog.Buffs[i];
                sb.Append("{\"id\":");
                sb.Append(b.Id.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"key\":");
                sb.Append(DiyCardJson.EscapeString(b.Key));
                sb.Append(",\"name\":");
                sb.Append(DiyCardJson.EscapeString(b.Name));
                sb.Append(",\"category\":");
                sb.Append(DiyCardJson.EscapeString(b.Category));
                sb.Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        static string BuildOfficialCardsJson(List<OfficialCardSummary> list)
        {
            var sb = new StringBuilder(1024);
            sb.Append("{\"ok\":true,\"items\":[");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(",");
                OfficialCardSummary it = list[i];
                sb.Append("{\"baseId\":");
                sb.Append(it.BaseId.ToString(CultureInfo.InvariantCulture));
                sb.Append(",\"name\":");
                sb.Append(DiyCardJson.EscapeString(it.Name));
                sb.Append(",\"sect\":");
                sb.Append(DiyCardJson.EscapeString(it.SectName));
                sb.Append(",\"realm\":");
                sb.Append(DiyCardJson.EscapeString(it.RealmName));
                sb.Append("}");
            }
            sb.Append("]}");
            return sb.ToString();
        }

        void QueueSimpleResult(ClientConn c, bool ok, string message)
        {
            string key = ok ? "message" : "error";
            QueueJson(c, ok ? 200 : 400, "{\"ok\":" + (ok ? "true" : "false") + ",\"" + key + "\":" + DiyCardJson.EscapeString(message ?? "") + "}");
        }

        // ── 底层非阻塞 HTTP 收发 ─────────────────────────────────────────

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
                else if (string.Equals(k, "X-ArenaDiy-Token", StringComparison.OrdinalIgnoreCase))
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

        static string GetString(Dictionary<string, object> obj, string key, string fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            var s = v as string;
            return s != null ? s : fallback;
        }

        static int GetInt(Dictionary<string, object> obj, string key, int fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (int)(double)v;
            if (v is int) return (int)v;
            if (v is long) return (int)(long)v;
            var s = v as string;
            int parsed;
            if (s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return fallback;
        }

        static float GetFloat(Dictionary<string, object> obj, string key, float fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is double) return (float)(double)v;
            if (v is float) return (float)v;
            if (v is int) return (float)(int)v;
            return fallback;
        }

        static bool GetBool(Dictionary<string, object> obj, string key, bool fallback)
        {
            object v;
            if (!obj.TryGetValue(key, out v) || v == null) return fallback;
            if (v is bool) return (bool)v;
            return fallback;
        }
    }
}
#endif
