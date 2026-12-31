#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using ArenaCardDiy.Core;
using CardDiy.Core;
using CardDiy.Game;

namespace ArenaCardDiy.Game
{
    public sealed partial class WorkbenchHttpBridge
    {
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

        // ── /api/* 业务路由调度 ──────────────────────────────────────────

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
                if (isPost && path == "/api/card/delete-batch")
                {
                    HandleDeleteBatch(c, body);
                    return;
                }
                if (isPost && path == "/api/card/enable-batch")
                {
                    HandleEnableBatch(c, body);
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

        void HandleDeleteBatch(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }
            var ids = new List<string>();
            object idsVal;
            if (obj.TryGetValue("ids", out idsVal) && idsVal is List<object>)
            {
                var arr = (List<object>)idsVal;
                for (int i = 0; i < arr.Count; i++)
                {
                    var s = arr[i] as string;
                    if (!string.IsNullOrEmpty(s)) ids.Add(s);
                }
            }
            if (ids.Count == 0)
            {
                QueueSimpleResult(c, false, "未选择任何要删除的卡牌");
                return;
            }
            int removed = _mod.Library.DeleteByVisualIds(ids);
            _mod.OnLibraryMutated(true);
            QueueStateWithMessage(c, true, "已批量删除 " + removed.ToString(CultureInfo.InvariantCulture) + " 张自定义卡牌");
        }

        void HandleEnableBatch(ClientConn c, string body)
        {
            Dictionary<string, object> obj;
            string err;
            if (!DiyCardJson.TryParseJsonObject(body, out obj, out err))
            {
                QueueSimpleResult(c, false, err);
                return;
            }
            var ids = new List<string>();
            object idsVal;
            if (obj.TryGetValue("ids", out idsVal) && idsVal is List<object>)
            {
                var arr = (List<object>)idsVal;
                for (int i = 0; i < arr.Count; i++)
                {
                    var s = arr[i] as string;
                    if (!string.IsNullOrEmpty(s)) ids.Add(s);
                }
            }
            if (ids.Count == 0)
            {
                QueueSimpleResult(c, false, "未选择任何卡牌");
                return;
            }
            bool enabled = GetBool(obj, "enabled", true);
            int changed = _mod.Library.SetEnabledByVisualIds(ids, enabled);
            _mod.OnLibraryMutated(true);
            string verb = enabled ? "启用" : "停用";
            QueueStateWithMessage(c, true, "已批量" + verb + " " + changed.ToString(CultureInfo.InvariantCulture) + " 张自定义卡牌");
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
            int added;
            int updated;
            PlayableJsonImportResult res = _mod.Library.ImportJsonWithMode(json, "merge", out added, out updated);
            if (!res.Ok)
            {
                QueueSimpleResult(c, false, res.Error);
                return;
            }
            _mod.OnLibraryMutated(true);
            QueueStateWithMessage(c, true, "已从 " + Path.GetFileName(path) + " 智能导入：新增 " + added.ToString(CultureInfo.InvariantCulture) + " 张，合并更新 " + updated.ToString(CultureInfo.InvariantCulture) + " 张");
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
            string mode = GetString(obj, "mode", replace ? "replace" : "merge");
            int added;
            int updated;
            PlayableJsonImportResult res = _mod.Library.ImportJsonWithMode(json, mode, out added, out updated);
            if (!res.Ok)
            {
                QueueSimpleResult(c, false, res.Error);
                return;
            }
            _mod.OnLibraryMutated(true);
            string msg = mode == "merge"
                ? ("智能导入完成：新增 " + added.ToString(CultureInfo.InvariantCulture) + " 张，合并更新 " + updated.ToString(CultureInfo.InvariantCulture) + " 张")
                : ("成功导入 " + res.Cards.Count.ToString(CultureInfo.InvariantCulture) + " 张卡牌");
            QueueStateWithMessage(c, true, msg);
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
            string slot = GetString(obj, "slot", "a");
            if (_mod.Library.SelectedCard != null)
            {
                if (string.Equals(slot, "b", StringComparison.OrdinalIgnoreCase))
                {
                    _mod.Library.SelectedCard.Visual.ArtBImagePath = savedName;
                    _mod.Library.SelectedCard.Visual.ResetArtBTransform();
                }
                else
                {
                    _mod.Library.SelectedCard.Visual.ArtImagePath = savedName;
                    _mod.Library.SelectedCard.Visual.ResetArtTransform();
                }
                _mod.OnLibraryMutated(true);
            }
            QueueStateWithMessage(c, true, "已保存共享立绘到 CardDiy/Images/" + savedName);
        }

        // ── JSON 响应拼装与参数读取 ──────────────────────────────────────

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
            sb.Append(DiyCardJson.EscapeString(_ctx != null ? _ctx.Version : "0.7.2"));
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
