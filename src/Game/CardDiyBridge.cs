#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using ArenaCardDiy.Core;
using CardDiy.Core;
using CardDiy.Game;
using Proto;
using UnityEngine;
using UnityEngine.UI;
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
        const string LocalLibraryFileName = "arena_playable_library.json";
        const int InGameArtMaxDim = 256;
        const int MaxInGameCacheEntries = 48;

        sealed class InGameArtEntry
        {
            public string FileName;
            public Texture2D Texture;
            public Sprite Sprite;
            public bool Failed;
        }

        sealed class PendingArtBind
        {
            public string FileName;
            public Image TargetImage;
            public Action<Sprite> OnReady;
        }

        readonly ModContext _ctx;
        string _cachedFolder = "CardDiy";
        CustomArtLoader _artLoader;
        OffscreenCardStudio _studio;
        readonly List<InGameArtEntry> _inGameArtCache = new List<InGameArtEntry>();
        readonly List<string> _decodeQueue = new List<string>();
        readonly List<PendingArtBind> _pendingBinds = new List<PendingArtBind>();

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
            PumpOneInGameArtDecode();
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
            DisposeInGameArtCache();
        }

        /// <summary>
        /// 极速非阻塞局内立绘加载（最大 256px，比 1024px 少 16 倍像素）：
        ///   - 已缓存时零磁盘 IO、0ms 直接回调；
        ///   - 未缓存时入队并在主线程每帧最多解码 1 张，彻底消除打开自定义图鉴时的卡顿。
        /// </summary>
        public void RequestInGameArtAsync(string artImagePath, Image targetImage, Action<Sprite> onReady)
        {
            if (string.IsNullOrEmpty(artImagePath)) return;
            string key = artImagePath.Trim();
            if (key.Length == 0) return;

            InGameArtEntry cached = FindInGameArtEntry(key);
            if (cached != null)
            {
                if (!cached.Failed && cached.Sprite != null && onReady != null)
                {
                    onReady(cached.Sprite);
                }
                return;
            }

            if (targetImage != null && onReady != null)
            {
                // 同一个 Image 只保留最新一次绑定，避免对象池复用串图
                for (int i = _pendingBinds.Count - 1; i >= 0; i--)
                {
                    if (_pendingBinds[i].TargetImage == targetImage)
                    {
                        _pendingBinds.RemoveAt(i);
                    }
                }
                var bind = new PendingArtBind();
                bind.FileName = key;
                bind.TargetImage = targetImage;
                bind.OnReady = onReady;
                _pendingBinds.Add(bind);
            }

            EnqueueDecodeKey(key);
        }

        /// <summary>
        /// 进入练习场时后台逐帧预热已启用自定义牌的 PNG 立绘，打开图鉴时瞬开零等待。
        /// </summary>
        public void PrewarmInGameArts(IList<PlayableCard> cards)
        {
            if (cards == null) return;
            for (int i = 0; i < cards.Count; i++)
            {
                PlayableCard c = cards[i];
                if (c == null || !c.EnabledInArena || c.Visual == null) continue;
                if (!string.IsNullOrEmpty(c.Visual.ArtImagePath))
                {
                    EnqueueDecodeKey(c.Visual.ArtImagePath.Trim());
                }
                if (c.Visual.FusionEnabled && !string.IsNullOrEmpty(c.Visual.ArtBImagePath))
                {
                    EnqueueDecodeKey(c.Visual.ArtBImagePath.Trim());
                }
            }
        }

        void EnqueueDecodeKey(string key)
        {
            if (string.IsNullOrEmpty(key) || FindInGameArtEntry(key) != null) return;
            for (int i = 0; i < _decodeQueue.Count; i++)
            {
                if (string.Equals(_decodeQueue[i], key, StringComparison.OrdinalIgnoreCase)) return;
            }
            _decodeQueue.Add(key);
        }

        void PumpOneInGameArtDecode()
        {
            if (_decodeQueue.Count == 0) return;
            string key = _decodeQueue[0];
            _decodeQueue.RemoveAt(0);

            InGameArtEntry entry = FindInGameArtEntry(key);
            if (entry == null)
            {
                entry = DecodeInGameArtEntry(key);
                if (_inGameArtCache.Count >= MaxInGameCacheEntries)
                {
                    DestroyInGameArtEntry(_inGameArtCache[0]);
                    _inGameArtCache.RemoveAt(0);
                }
                _inGameArtCache.Add(entry);
            }

            for (int i = _pendingBinds.Count - 1; i >= 0; i--)
            {
                PendingArtBind b = _pendingBinds[i];
                if (!string.Equals(b.FileName, key, StringComparison.OrdinalIgnoreCase)) continue;
                _pendingBinds.RemoveAt(i);
                if (!entry.Failed && entry.Sprite != null && b.TargetImage != null && b.OnReady != null)
                {
                    try { b.OnReady(entry.Sprite); }
                    catch (Exception) { }
                }
            }
        }

        InGameArtEntry DecodeInGameArtEntry(string key)
        {
            var entry = new InGameArtEntry();
            entry.FileName = key;
            entry.Failed = true;

            try
            {
                string fullPath;
                string normName;
                string resolveErr;
                if (!DiyFileStorage.TryResolveManagedImagePath(_cachedFolder, key, out fullPath, out normName, out resolveErr))
                    return entry;
                if (!File.Exists(fullPath)) return entry;

                byte[] bytes = File.ReadAllBytes(fullPath);
                PngDecodedImage decoded;
                string decErr;
                if (!PngDecoder.Decode(bytes, InGameArtMaxDim, out decoded, out decErr))
                    return entry;

                int w = decoded.Width;
                int h = decoded.Height;
                Color32[] pixels = new Color32[w * h];
                byte[] rgba = decoded.Rgba;
                for (int y = 0; y < h; y++)
                {
                    int srcRow = (h - 1 - y) * w;
                    int dstRow = y * w;
                    for (int x = 0; x < w; x++)
                    {
                        int si = (srcRow + x) * 4;
                        pixels[dstRow + x] = new Color32(rgba[si], rgba[si + 1], rgba[si + 2], rgba[si + 3]);
                    }
                }

                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;
                tex.SetPixels32(pixels);
                tex.Apply(false, false);

                entry.Texture = tex;
                entry.Sprite = Sprite.Create(tex, new Rect(0f, 0f, w, h), new Vector2(0.5f, 0.5f), 100f);
                entry.Failed = false;
            }
            catch (Exception) { }
            return entry;
        }

        InGameArtEntry FindInGameArtEntry(string key)
        {
            for (int i = 0; i < _inGameArtCache.Count; i++)
            {
                if (string.Equals(_inGameArtCache[i].FileName, key, StringComparison.OrdinalIgnoreCase))
                    return _inGameArtCache[i];
            }
            return null;
        }

        void DisposeInGameArtCache()
        {
            _decodeQueue.Clear();
            _pendingBinds.Clear();
            for (int i = 0; i < _inGameArtCache.Count; i++)
            {
                DestroyInGameArtEntry(_inGameArtCache[i]);
            }
            _inGameArtCache.Clear();
        }

        static void DestroyInGameArtEntry(InGameArtEntry e)
        {
            if (e == null) return;
            if (e.Sprite != null) { try { UnityEngine.Object.Destroy(e.Sprite); } catch (Exception) { } }
            if (e.Texture != null) { try { UnityEngine.Object.Destroy(e.Texture); } catch (Exception) { } }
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
            if (ok)
            {
                if (_artLoader != null) _artLoader.DisposeAll();
                DisposeInGameArtCache();
            }
            return ok;
        }

        public bool TrySaveLocalLibraryFile(string json, out string error)
        {
            error = null;
            try
            {
                string dir = DiyFileStorage.ResolveRootDirectory(ExportFolderName);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                string fullPath = Path.Combine(dir, LocalLibraryFileName);
                File.WriteAllText(fullPath, json ?? "", System.Text.Encoding.UTF8);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public bool TryLoadLocalLibraryFile(out string json)
        {
            json = null;
            try
            {
                string dir = DiyFileStorage.ResolveRootDirectory(ExportFolderName);
                string fullPath = Path.Combine(dir, LocalLibraryFileName);
                if (!File.Exists(fullPath)) return false;
                string text = File.ReadAllText(fullPath, System.Text.Encoding.UTF8);
                if (string.IsNullOrEmpty(text) || text.Trim().Length == 0) return false;
                json = text;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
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
                DisposeInGameArtCache();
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
