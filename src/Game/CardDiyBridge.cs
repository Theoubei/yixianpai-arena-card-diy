#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using ArenaCardDiy.Core;
using CardDiy.Core;
using CardDiy.Game;
using Proto;
using UnityEngine;
using Yx.ModSdk;
using Yx.ModSdk.Hosting;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    public sealed class OfficialCardSummary
    {
        public int BaseId;
        public string Name;
        public string SectName;
        public string RealmName;
    }

    /// <summary>
    /// 前置 CardDiy（com.cuanbei.carddiy）的零修改桥接层：
    ///   - 通过 SdkRuntime.Host.Find("com.cuanbei.carddiy") 零反射读取实时 DataStore("libraryJson") 与 ConfigStore("exportFolder")；
    ///   - 直接复用 CardDiy.Game.OffscreenCardStudio（1:1 真机离屏原生 CardItem 渲染）与 CustomArtLoader / DiyFileStorage；
    ///   - 提供与 CardDiy/ 目录的双向文件导入导出及共享 Images/ 自定义立绘加载。
    /// </summary>
    public sealed class CardDiyBridge
    {
        public const string CardDiyModId = "com.cuanbei.carddiy";
        public const string CardDiyLibraryKey = "libraryJson";

        readonly ModContext _ctx;
        string _cachedFolder = "CardDiy";
        CustomArtLoader _artLoader;
        OffscreenCardStudio _studio;

        public CardDiyBridge(ModContext ctx)
        {
            _ctx = ctx;
            RefreshFolderName();
        }

        public string ExportFolderName
        {
            get
            {
                RefreshFolderName();
                return _cachedFolder;
            }
        }

        public bool IsCardDiyLoaded
        {
            get
            {
                ModRuntime rt = FindCardDiyRuntime();
                return rt != null && rt.State == ModStates.Running;
            }
        }

        public CustomArtLoader ArtLoader
        {
            get
            {
                EnsureArtLoader();
                return _artLoader;
            }
        }

        public OffscreenCardStudio Studio
        {
            get
            {
                EnsureStudio();
                return _studio;
            }
        }

        public void EnsureWorkspace()
        {
            DiyFileStorage.EnsureWorkspaceDirectories(ExportFolderName);
        }

        public void Tick()
        {
            if (_studio != null) _studio.Tick();
        }

        public void Dispose()
        {
            if (_studio != null)
            {
                _studio.Dispose();
                _studio = null;
            }
            if (_artLoader != null)
            {
                _artLoader.DisposeAll();
                _artLoader = null;
            }
        }

        public bool TryReadLiveLibraryJson(out string json, out string error)
        {
            json = null;
            error = null;
            ModRuntime rt = FindCardDiyRuntime();
            if (rt == null)
            {
                error = "未检测到已加载的卡牌 DIY 编辑器（com.cuanbei.carddiy）";
                return false;
            }
            if (rt.Data == null)
            {
                error = "无法读取 CardDiy 的数据存储";
                return false;
            }
            object raw = rt.Data.Get(CardDiyLibraryKey);
            string text = raw as string;
            if (string.IsNullOrEmpty(text) || text.Trim().Length == 0)
            {
                error = "CardDiy 当前尚未保存任何卡牌数据（请先在 CardDiy 中新建或保存一次卡牌）";
                return false;
            }
            json = text;
            return true;
        }

        public bool TryLoadCustomArt(string artImagePath, out Sprite sprite, out string error)
        {
            sprite = null;
            error = null;
            if (string.IsNullOrEmpty(artImagePath)) return false;
            EnsureArtLoader();
            return _artLoader.TryLoadSprite(artImagePath, out sprite, out error);
        }

        public List<string> ListManagedImages()
        {
            return DiyFileStorage.ListImageFileNames(ExportFolderName);
        }

        public bool SaveUploadedImagePng(string fileName, byte[] pngBytes, out string savedName, out string error)
        {
            string fullPath;
            bool ok = DiyFileStorage.SaveManagedImagePng(ExportFolderName, fileName, pngBytes, out savedName, out fullPath, out error);
            if (ok && _artLoader != null) _artLoader.DisposeAll();
            return ok;
        }

        public bool ExportJsonToCardDiyFolder(string fileName, string json, out string savedPath, out string error)
        {
            return DiyFileStorage.ExportJson(ExportFolderName, fileName, json, out savedPath, out error);
        }

        public bool ImportLatestJsonFromCardDiyFolder(out string json, out string loadedPath, out string error)
        {
            return DiyFileStorage.ImportLatestJson(ExportFolderName, out json, out loadedPath, out error);
        }

        public bool OpenCardDiyFolder(string kind, out string openedPath, out string error)
        {
            return DiyFileStorage.OpenFolderInExplorer(ExportFolderName, kind, out openedPath, out error);
        }

        public void RequestNativePreview(DiyCard card, bool trio, float scale, Action<StudioCaptureResult> onComplete)
        {
            EnsureStudio();
            _studio.RequestRenderCard(card, trio, false, scale, onComplete);
        }

        public List<OfficialCardSummary> SearchOfficialCards(string query, int limit)
        {
            var results = new List<OfficialCardSummary>();
            if (limit <= 0) limit = 40;
            string q = query == null ? "" : query.Trim();

            Dictionary<int, CardConfig> dict = ConfigManager.cardConfigDict;
            if (dict == null) return results;

            var seen = new Dictionary<int, bool>();
            foreach (KeyValuePair<int, CardConfig> kv in dict)
            {
                CardConfig cfg = kv.Value;
                if (cfg == null) continue;
                if (PlayableCard.IsCustomCardId(cfg.id)) continue;
                int baseId = CardFactory.GetBaseCardId(cfg.id);
                if (baseId <= 0 || seen.ContainsKey(baseId)) continue;
                if (cfg.rarity != 0) continue;
                if (string.IsNullOrEmpty(cfg.name)) continue;

                string idText = baseId.ToString(CultureInfo.InvariantCulture);
                string sectName = DiyEnumNames.SectDisplay(DiyEnumNames.SectFromInt((int)cfg.sect));
                if (q.Length > 0)
                {
                    bool hit = cfg.name.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                        || idText.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0
                        || sectName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit) continue;
                }

                seen[baseId] = true;
                var item = new OfficialCardSummary();
                item.BaseId = baseId;
                item.Name = cfg.name;
                item.SectName = sectName;
                item.RealmName = DiyEnumNames.RealmDisplay(DiyEnumNames.RealmFromInt((int)cfg.level));
                results.Add(item);
                if (results.Count >= limit) break;
            }
            return results;
        }

        void RefreshFolderName()
        {
            string resolved = "CardDiy";
            ModRuntime rt = FindCardDiyRuntime();
            if (rt != null && rt.Config != null)
            {
                object v = rt.Config.Get("general", "exportFolder");
                string s = v as string;
                if (!string.IsNullOrEmpty(s) && s.Trim().Length > 0) resolved = s.Trim();
            }
            if (!string.Equals(resolved, _cachedFolder, StringComparison.Ordinal))
            {
                _cachedFolder = resolved;
                if (_artLoader != null) { _artLoader.DisposeAll(); _artLoader = null; }
                if (_studio != null) { _studio.Dispose(); _studio = null; }
            }
        }

        void EnsureArtLoader()
        {
            RefreshFolderName();
            if (_artLoader == null) _artLoader = new CustomArtLoader(_cachedFolder);
        }

        void EnsureStudio()
        {
            RefreshFolderName();
            if (_studio == null) _studio = new OffscreenCardStudio(_ctx, _cachedFolder);
        }

        static ModRuntime FindCardDiyRuntime()
        {
            ModHost host = SdkRuntime.Host;
            if (host == null) return null;
            return host.Find(CardDiyModId);
        }
    }
}
#endif
