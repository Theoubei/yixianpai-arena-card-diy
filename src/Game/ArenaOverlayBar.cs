#if YX_GAME
using System;
using UnityEngine;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 练习场备战界面的顶部右侧快捷入口栏（基于 SDK UiKit）：
    /// 与练习场顶栏「快捷发牌 | 详细设置」（顶部居中 337×52，右边缘 x=+168.5）无缝并排对齐，
    /// 采用相同高度、字号与半透明深色底板，提供「自定义图鉴」与「自定义工作台」两个等宽按钮。
    /// 图鉴点牌自动遵循练习场自身设置的牌级，工作台保存自动热刷新，无需冗余控件。
    /// </summary>
    public sealed class ArenaOverlayBar
    {
        const float Pad = 6f;
        const float Gap = 5f;
        const float ButtonWidth = 160f;
        const float ButtonHeight = 40f;
        const float PanelWidth = Pad * 2f + ButtonWidth * 2f + Gap; // 337f，与练习场顶栏严格对称
        const float PanelHeight = Pad * 2f + ButtonHeight;          // 52f，与练习场顶栏等高
        const float DockLeftOffsetX = 174f;                         // 紧贴练习场顶栏右边缘 (+168.5f) 右侧 5.5px
        const float TopOffsetY = -4f;

        readonly UiKit _ui;
        readonly Action _onOpenGallery;
        readonly Action _onOpenWorkbench;

        GameObject _panel;

        public ArenaOverlayBar(
            ModContext ctx,
            Action onOpenGallery,
            Action onOpenWorkbench)
        {
            _ui = new UiKit(ctx);
            _onOpenGallery = onOpenGallery;
            _onOpenWorkbench = onOpenWorkbench;
        }

        public void SetVisible(bool visible)
        {
            if (!visible)
            {
                if (_panel != null && _panel.activeSelf) _panel.SetActive(false);
                return;
            }
            EnsureBuilt();
            if (_panel != null && !_panel.activeSelf)
            {
                _panel.SetActive(true);
            }
        }

        public void Destroy()
        {
            _ui.DestroyAll();
            _panel = null;
        }

        void EnsureBuilt()
        {
            if (_panel != null) return;
            Color bg = new Color(0f, 0f, 0f, 0.6f);
            // 锚定屏幕顶部居中 (0.5, 1)，以左上角 (0, 1) 为轴心，从练习场顶栏右侧 x=+174 起无缝拼接
            _panel = _ui.Panel(
                "YxArenaCustomCardBar",
                new Vector2(0.5f, 1f),
                new Vector2(0f, 1f),
                new Vector2(DockLeftOffsetX, TopOffsetY),
                new Vector2(PanelWidth, PanelHeight),
                bg,
                true);
            if (_panel == null) return;

            _ui.TextButton(
                _panel.transform,
                "customGallery",
                "自定义图鉴",
                new Vector2(Pad, -Pad),
                new Vector2(ButtonWidth, ButtonHeight),
                _onOpenGallery);

            _ui.TextButton(
                _panel.transform,
                "customWorkbench",
                "自定义工作台",
                new Vector2(Pad + ButtonWidth + Gap, -Pad),
                new Vector2(ButtonWidth, ButtonHeight),
                _onOpenWorkbench);
        }
    }
}
#endif
