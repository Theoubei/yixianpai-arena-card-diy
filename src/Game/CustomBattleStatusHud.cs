#if YX_GAME
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 统一风格的局内自定义持续/限时状态浮标（基于 SDK UiKit，不强行借用原版缺失的 Buff 图标）：
    /// 仅在练习场战斗且某一方存在活跃自定义规则时显示，离开战斗或清空时自动隐藏，且不拦截点击。
    /// </summary>
    public sealed class CustomBattleStatusHud
    {
        const float PanelWidth = 228f;
        const float PadX = 8f;
        const float PadY = 6f;
        const float LineHeight = 20f;
        const int MaxLines = 6;

        readonly UiKit _ui;
        GameObject _leftPanel;
        TextMeshProUGUI _leftLabel;
        GameObject _rightPanel;
        TextMeshProUGUI _rightLabel;

        public CustomBattleStatusHud(ModContext ctx)
        {
            _ui = new UiKit(ctx);
        }

        public void UpdateSide(bool isRight, List<string> lines)
        {
            if (lines == null || lines.Count == 0)
            {
                GameObject p = isRight ? _rightPanel : _leftPanel;
                if (p != null && p.activeSelf) p.SetActive(false);
                return;
            }

            int shown = lines.Count > MaxLines ? MaxLines : lines.Count;
            var sb = new StringBuilder();
            for (int i = 0; i < shown; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append("· ").Append(lines[i]);
            }
            if (lines.Count > MaxLines)
            {
                sb.Append("\n· …");
                shown++;
            }

            float h = PadY * 2f + shown * LineHeight;
            GameObject panel;
            TextMeshProUGUI label;
            EnsureSide(isRight, h, out panel, out label);
            if (panel == null || label == null) return;

            RectTransform prt = panel.GetComponent<RectTransform>();
            if (prt != null) prt.sizeDelta = new Vector2(PanelWidth, h);
            RectTransform lrt = label.rectTransform;
            if (lrt != null) lrt.sizeDelta = new Vector2(PanelWidth - PadX * 2f, h - PadY * 2f);

            label.text = sb.ToString();
            if (!panel.activeSelf) panel.SetActive(true);
        }

        public void Hide()
        {
            if (_leftPanel != null && _leftPanel.activeSelf) _leftPanel.SetActive(false);
            if (_rightPanel != null && _rightPanel.activeSelf) _rightPanel.SetActive(false);
        }

        public void Destroy()
        {
            _ui.DestroyAll();
            _leftPanel = null;
            _leftLabel = null;
            _rightPanel = null;
            _rightLabel = null;
        }

        void EnsureSide(bool isRight, float height, out GameObject panel, out TextMeshProUGUI label)
        {
            if (isRight)
            {
                if (_rightPanel == null)
                {
                    _rightPanel = _ui.Panel(
                        "YxArenaCustomStatusR",
                        new Vector2(1f, 0.72f),
                        new Vector2(1f, 1f),
                        new Vector2(-12f, 0f),
                        new Vector2(PanelWidth, height),
                        new Color(0.06f, 0.08f, 0.12f, 0.72f),
                        false);
                    if (_rightPanel != null)
                    {
                        _rightLabel = _ui.Label(
                            _rightPanel.transform,
                            "txtR",
                            "",
                            new Vector2(PadX, -PadY),
                            new Vector2(PanelWidth - PadX * 2f, height - PadY * 2f),
                            13f);
                    }
                }
                panel = _rightPanel;
                label = _rightLabel;
                return;
            }

            if (_leftPanel == null)
            {
                _leftPanel = _ui.Panel(
                    "YxArenaCustomStatusL",
                    new Vector2(0f, 0.72f),
                    new Vector2(0f, 1f),
                    new Vector2(12f, 0f),
                    new Vector2(PanelWidth, height),
                    new Color(0.06f, 0.08f, 0.12f, 0.72f),
                    false);
                if (_leftPanel != null)
                {
                    _leftLabel = _ui.Label(
                        _leftPanel.transform,
                        "txtL",
                        "",
                        new Vector2(PadX, -PadY),
                        new Vector2(PanelWidth - PadX * 2f, height - PadY * 2f),
                        13f);
                }
            }
            panel = _leftPanel;
            label = _leftLabel;
        }
    }
}
#endif
