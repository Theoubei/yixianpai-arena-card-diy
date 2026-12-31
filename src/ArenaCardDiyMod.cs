using System;
using System.Globalization;
using ArenaCardDiy.Core;
using Yx.ModSdk;
using Yx.Shared;

namespace ArenaCardDiy
{
    /// <summary>
    /// 练习场自定义卡牌 Mod 入口（com.cuanbei.arenacarddiy）：
    ///   - 依赖 com.yx.arena（练习场）与 com.cuanbei.carddiy（卡牌 DIY 编辑器）；
    ///   - 纯 Core 层负责积木效果模型、双向 v4 JSON、CardDiy 增量同步与可单测效果求值；
    ///   - 游戏层（#if YX_GAME）负责练习场隔离注入、实时卡面渲染、实战效果执行、发牌悬浮栏与独立桌面工作台。
    /// </summary>
    public sealed class ArenaCardDiyMod : YxMod
    {
        public const string LibraryDataKey = "playableLibraryJson";

        readonly PlayableCardLibrary _library = new PlayableCardLibrary();
        ConfigEntry<string> _defaultAuthor;
        ConfigEntry<int> _workbenchPort;
        ConfigEntry<bool> _showOverlayBar;
        ConfigEntry<bool> _autoSave;
        ConfigEntry<bool> _showToast;
        int _toggleCount;
        int _galleryOpenCount;

#if YX_GAME
        const int ArenaPollFrames = 20;

        Game.CardDiyBridge _cardDiy;
        Game.CustomCardRegistry _registry;
        Game.CustomCardVisualHooks _visualHooks;
        Game.CustomCardBattleEngine _battleEngine;
        Game.ArenaDealBridge _dealBridge;
        Game.ArenaOverlayBar _overlayBar;
        Game.WorkbenchHttpBridge _httpBridge;
        ISubscription _pumpSub;
        int _frame;
        bool _wasInArena;
        float _lastTickErrorTime = -100f;
#endif

        public PlayableCardLibrary Library { get { return _library; } }
        public int ToggleCount { get { return _toggleCount; } }
        public int GalleryOpenCount { get { return _galleryOpenCount; } }
        public string DefaultAuthor { get { return _defaultAuthor != null ? _defaultAuthor.Value : "道友"; } }

        public override void OnLoad(ModContext ctx)
        {
            _defaultAuthor = ctx.Config.Bind("general", "defaultAuthor", "道友", "新建自定义卡牌时的默认作者署名");
            _workbenchPort = ctx.Config.Bind("general", "workbenchPort", 28511, "独立效果工作台本机端口（127.0.0.1，避让 CardDiy 的 28491）");
            _showOverlayBar = ctx.Config.Bind("general", "showOverlayBar", true, "在练习场备战界面显示自定义卡牌快捷悬浮栏");
            _autoSave = ctx.Config.Bind("general", "autoSave", true, "编辑自定义卡牌时自动持久化保存到 MOD 管理器数据");
            _showToast = ctx.Config.Bind("general", "showToast", true, "操作反馈时在屏幕上方弹出提示");

            string savedJson = ctx.Data.Get<string>(LibraryDataKey, "");
            if (!_library.LoadFromStorageJson(savedJson))
            {
                _library.EnsureDefaultCards();
            }

            if (!ctx.Input.RegisterHotkey("openWorkbench", "F10", OpenWorkbench))
            {
                ctx.Log.Warn("热键 F10 已被占用，请在 MOD 管理器中重新绑定 openWorkbench");
            }
            if (!ctx.Input.RegisterHotkey("openCustomGallery", "CTRL+ALT+5", OpenCustomGallery))
            {
                ctx.Log.Warn("热键 CTRL+ALT+5 已被占用，请在 MOD 管理器中重新绑定 openCustomGallery");
            }

#if YX_GAME
            InitializeGameLayer(ctx);
#endif

            ctx.Log.Info("练习场自定义卡牌 v" + ctx.Version + " 已加载，卡库 "
                + _library.Count.ToString(CultureInfo.InvariantCulture)
                + " 张（按 F10 打开工作台，练习场内按 CTRL+ALT+5 打开自定义图鉴）");
        }

        public override void OnGameReady()
        {
#if YX_GAME
            if (_cardDiy != null) _cardDiy.EnsureWorkspace();
            NotifyUser("练习场自定义卡牌已就绪（按 " + GetHotkeyLabel("openWorkbench", "F10") + " 打开效果工作台）");
#endif
        }

        public override void OnSceneChanged(GameScene scene)
        {
#if YX_GAME
            if (scene == GameScene.Lobby || scene == GameScene.Home)
            {
                if (_registry != null) _registry.SyncInjectionState(false);
                if (_battleEngine != null)
                {
                    _battleEngine.ResetBattleState();
                    _battleEngine.ClearAllRefined();
                    _battleEngine.DestroyHud();
                }
                if (_overlayBar != null) _overlayBar.Destroy();
            }
#endif
        }

        public override void OnDisable()
        {
            SaveLibraryIfEnabled();
#if YX_GAME
            if (_pumpSub != null) { _pumpSub.Cancel(); _pumpSub = null; }
            if (_httpBridge != null) { _httpBridge.Stop(); _httpBridge = null; }
            if (_overlayBar != null) { _overlayBar.Destroy(); _overlayBar = null; }
            if (_registry != null) { _registry.UnloadAll(); _registry = null; }
            if (_battleEngine != null)
            {
                _battleEngine.ResetBattleState();
                _battleEngine.ClearAllRefined();
                _battleEngine.DestroyHud();
                _battleEngine = null;
            }
            if (_cardDiy != null) { _cardDiy.Dispose(); _cardDiy = null; }
#endif
        }

        public void OpenWorkbench()
        {
            _toggleCount++;
#if YX_GAME
            try
            {
                if (_httpBridge == null || !_httpBridge.IsRunning)
                {
                    StartHttpBridge(Context);
                }
                if (_httpBridge == null || !_httpBridge.IsRunning)
                {
                    NotifyUser("本地工作台服务启动失败，请查看 MOD 管理器日志");
                    return;
                }
                string mode;
                if (CardDiy.Game.StudioLauncher.OpenExternalWindow(Context, _httpBridge.Port, _httpBridge.SessionToken, out mode))
                {
                    NotifyUser("已打开练习场自定义卡牌工作台（" + mode + "）");
                }
                else
                {
                    NotifyUser("打开工作台失败：" + mode);
                }
            }
            catch (Exception ex)
            {
                if (Context != null) Context.Log.Warn("打开工作台异常：" + ex.Message);
                NotifyUser("打开工作台异常：" + ex.Message);
            }
#else
            Context.Log.Info("arenacarddiy:workbench count=" + _toggleCount.ToString(CultureInfo.InvariantCulture));
#endif
        }

        public void OpenCustomGallery()
        {
            _galleryOpenCount++;
#if YX_GAME
            if (_dealBridge == null) return;
            string msg;
            if (!_dealBridge.OpenCustomGallery(out msg))
            {
                NotifyUser(msg);
            }
#else
            Context.Log.Info("arenacarddiy:gallery count=" + _galleryOpenCount.ToString(CultureInfo.InvariantCulture));
#endif
        }

        public void OnLibraryMutated(bool hotRefreshArena)
        {
            SaveLibraryIfEnabled();
#if YX_GAME
            if (hotRefreshArena && _dealBridge != null && Game.ArenaDetector.IsInArena())
            {
                _dealBridge.HotRefreshLiveCards();
            }
#endif
        }

        public void SaveLibraryIfEnabled()
        {
            if (_autoSave != null && !_autoSave.Value) return;
            SaveLibraryNow();
        }

        public void SaveLibraryNow()
        {
            if (Context == null) return;
#if YX_GAME
            // 本地完整文件持久化：彻底突破 MOD 管理器单键 256KB 上限，支持大卡组无损保存
            if (_cardDiy != null)
            {
                string fullErr;
                string fullCompact = _library.ExportAllJson(false);
                if (!_cardDiy.TrySaveLocalLibraryFile(fullCompact, out fullErr))
                {
                    Context.Log.Warn("写入本地完整卡库文件失败：" + (fullErr ?? ""));
                }
            }
#endif
            bool truncated;
            string compact = _library.BuildStorageJson(out truncated);
            if (truncated)
            {
                Context.Log.Info("自定义卡库体积超过 190KB，已由本地完整文件 arena_playable_library.json 无损持久化");
            }
            Context.Data.Set(LibraryDataKey, compact);
        }

        public void NotifyUser(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            if (Context != null) Context.Log.Info("arenacarddiy: " + message);
#if YX_GAME
            if (_showToast != null && _showToast.Value)
            {
                Yx.ModSdk.Unity.Ui.Toast(message);
            }
#endif
        }

        string GetHotkeyLabel(string id, string fallback)
        {
            if (Context == null) return fallback;
            string b = Context.Input.GetBinding(id);
            return string.IsNullOrEmpty(b) ? fallback : b;
        }

#if YX_GAME
        void InitializeGameLayer(ModContext ctx)
        {
            _cardDiy = new Game.CardDiyBridge(ctx);
            _cardDiy.EnsureWorkspace();
            string localJson;
            if (_cardDiy.TryLoadLocalLibraryFile(out localJson))
            {
                _library.LoadFromStorageJson(localJson);
            }
            _registry = new Game.CustomCardRegistry(ctx, _library);
            _visualHooks = new Game.CustomCardVisualHooks(ctx, _registry, _cardDiy);
            _visualHooks.Install();
            _battleEngine = new Game.CustomCardBattleEngine(ctx, _registry);
            _battleEngine.Install();
            _dealBridge = new Game.ArenaDealBridge(ctx, _registry, _visualHooks);
            _overlayBar = new Game.ArenaOverlayBar(ctx, OpenCustomGallery, OpenWorkbench);

            StartHttpBridge(ctx);
            _pumpSub = ctx.MainThread.EveryFrame(OnFrameTick);
        }

        void StartHttpBridge(ModContext ctx)
        {
            if (_httpBridge == null)
            {
                _httpBridge = new Game.WorkbenchHttpBridge(ctx, this, _cardDiy, _registry, _dealBridge, _battleEngine);
            }
            if (!_httpBridge.IsRunning)
            {
                int port = _workbenchPort != null ? _workbenchPort.Value : Game.WorkbenchHttpBridge.DefaultStartPort;
                _httpBridge.Start(port);
            }
        }

        void OnFrameTick()
        {
            try
            {
                if (_cardDiy != null) _cardDiy.Tick();
                if (_httpBridge != null) _httpBridge.Tick();

                _frame++;
                if (_frame % ArenaPollFrames != 0) return;

                bool inArena = Game.ArenaDetector.IsInArena();
                if (_registry != null)
                {
                    _registry.SyncInjectionState(inArena);
                }
                if (inArena && !_wasInArena && _cardDiy != null)
                {
                    _cardDiy.PrewarmInGameArts(_library.GetAllSnapshot());
                }
                _wasInArena = inArena;

                bool showBar = inArena && Game.ArenaDetector.IsInArenaPlacement()
                    && (_showOverlayBar == null || _showOverlayBar.Value);
                if (_overlayBar != null)
                {
                    _overlayBar.SetVisible(showBar);
                }
                if (showBar && _battleEngine != null)
                {
                    _battleEngine.HideHud();
                }
            }
            catch (Exception ex)
            {
                float now = UnityEngine.Time.unscaledTime;
                if (now - _lastTickErrorTime >= 5f)
                {
                    _lastTickErrorTime = now;
                    if (Context != null) Context.Log.Warn("练习场自定义卡牌帧调度异常：" + ex.Message);
                }
            }
        }

#endif
    }
}
