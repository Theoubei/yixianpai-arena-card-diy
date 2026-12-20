#if YX_GAME
using System;
using System.Collections.Generic;
using System.Globalization;
using ArenaCardDiy.Core;
using Proto;
using Yx.ModSdk;
using Yx.ModSdk.Unity;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 练习场发牌、原生自定义图鉴打开与在场卡面热刷新桥接器：
    ///   - 发牌直接同步当前 CardPanel 的实时手牌与棋盘再推给 RefreshMainPlayerInfo，
    ///     下一次练习场切换编辑方/开打/自动存档时 ArenaSession.Capture() 会自动持久化；
    ///   - 打开原生 SpecificCardIllustrationPanel 显示全部已启用自定义牌，点击即可走练习场原生发牌钩子；
    ///   - 工作台保存修改后，调用 HotRefreshLiveCards 即时刷新手牌与棋盘上的所有同名自定义牌。
    /// </summary>
    public sealed class ArenaDealBridge
    {
        const int HandLimit = 50;

        readonly ModContext _ctx;
        readonly CustomCardRegistry _registry;
        readonly CustomCardVisualHooks _visualHooks;

        public ArenaDealBridge(ModContext ctx, CustomCardRegistry registry, CustomCardVisualHooks visualHooks)
        {
            _ctx = ctx;
            _registry = registry;
            _visualHooks = visualHooks;
        }

        public bool DealCard(PlayableCard card, int star, out string message)
        {
            message = null;
            if (!ArenaDetector.IsInArenaPlacement())
            {
                message = "只能在练习场「备战界面」发牌";
                return false;
            }
            if (card == null)
            {
                message = "请先选择一张自定义卡牌";
                return false;
            }
            if (!card.EnabledInArena)
            {
                message = "该卡牌当前未启用，请先勾选「启用到练习场」";
                return false;
            }

            _registry.SyncInjectionState(true);
            int runtimeId = card.GetRuntimeCardId(star);
            if (runtimeId <= 0 || !CardFactory.CheckCardExist(runtimeId))
            {
                _registry.InjectAll();
                if (runtimeId <= 0 || !CardFactory.CheckCardExist(runtimeId))
                {
                    message = "卡牌尚未成功注入游戏配置表";
                    return false;
                }
            }

            try
            {
                BattleManager bm = BattleManager.Instance;
                GameStatus gs = bm != null ? bm.currentGameStatus : null;
                CardPanel cardPanel = FindCardPanel();
                if (bm == null || gs == null || gs.playerPrivateData == null || cardPanel == null)
                {
                    message = "练习场牌桌尚未就绪，请稍后再试";
                    return false;
                }

                // 与 ArenaSession.Capture() 一致：先回读当前实时手牌和场上格子，避免冲掉刚拖动的牌
                List<CardItem> handItems = cardPanel.GetHandCards();
                if (handItems != null && handItems.Count >= HandLimit)
                {
                    message = "手牌已满（" + HandLimit.ToString(CultureInfo.InvariantCulture) + " 张）";
                    return false;
                }

                BattlePlayerPrivateData priv = gs.playerPrivateData;
                priv.handCards.Clear();
                if (handItems != null)
                {
                    for (int i = 0; i < handItems.Count; i++)
                    {
                        if (handItems[i] != null && handItems[i].cardInfo != null)
                        {
                            priv.handCards.Add(handItems[i].cardInfo.id);
                        }
                    }
                }
                priv.handCards.Add(runtimeId);

                List<CardGrid> grids = cardPanel.GetCardGrids();
                if (grids != null)
                {
                    priv.usedCards.Clear();
                    for (int i = 0; i < grids.Count; i++)
                    {
                        if (grids[i] != null && grids[i].unlocked)
                        {
                            CardItem placed = grids[i].GetCard();
                            priv.usedCards.Add((placed != null && placed.cardInfo != null) ? placed.cardInfo.id : 0);
                        }
                    }
                }

                var playerData = new PlayerData();
                playerData.publicData = ResolveSelfPublicData(gs);
                playerData.privateData = priv;
                bm.RefreshMainPlayerInfo(playerData);

                string side = ArenaDetector.GetEditingSideDisplay();
                string starText = (star < 1 ? 1 : (star > 3 ? 3 : star)).ToString(CultureInfo.InvariantCulture) + "级";
                message = "已发牌给「" + side + "」：" + card.Visual.Name + "（" + starText + "）";
                Ui.Toast(message);
                return true;
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("练习场发自定义牌失败", ex);
                message = "发牌失败：" + ex.Message;
                return false;
            }
        }

        public bool OpenCustomGallery(out string message)
        {
            message = null;
            if (!ArenaDetector.IsInArenaPlacement())
            {
                message = "只能在练习场「备战界面」打开自定义图鉴";
                return false;
            }

            _registry.SyncInjectionState(true);
            _registry.InjectAll();
            List<int> ids = _registry.GetEnabledBaseIds();
            if (ids.Count == 0)
            {
                message = "当前没有启用到练习场的自定义卡牌";
                Ui.Toast(message);
                return false;
            }

            try
            {
                BattlePanel bp = ILRPanelBase.FindILRPanel<BattlePanel>();
                if (bp == null || bp.readyLayer == null)
                {
                    message = "找不到练习场备战面板";
                    return false;
                }
                SpecificCardIllustrationPanel panel = bp.FindILRSubPanelRuntime<SpecificCardIllustrationPanel>(bp.readyLayer.subPanelContainer);
                if (panel == null)
                {
                    message = "无法打开原生自定义卡牌图鉴面板";
                    return false;
                }
                panel.Show(ids);
                message = "已打开自定义卡牌图鉴（共 " + ids.Count.ToString(CultureInfo.InvariantCulture) + " 张，点牌即发给当前编辑方）";
                return true;
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Error("打开自定义卡牌图鉴失败", ex);
                message = "打开图鉴失败：" + ex.Message;
                return false;
            }
        }

        public int HotRefreshLiveCards()
        {
            if (!ArenaDetector.IsInArena()) return 0;
            _registry.ReloadIfInjected();

            int refreshed = 0;
            try
            {
                CardPanel cardPanel = FindCardPanel();
                if (cardPanel != null)
                {
                    List<CardItem> hand = cardPanel.GetHandCards();
                    if (hand != null)
                    {
                        for (int i = 0; i < hand.Count; i++)
                        {
                            if (RefreshOneCardItem(hand[i])) refreshed++;
                        }
                    }

                    List<CardGrid> grids = cardPanel.GetCardGrids();
                    if (grids != null)
                    {
                        for (int i = 0; i < grids.Count; i++)
                        {
                            if (grids[i] != null && RefreshOneCardItem(grids[i].GetCard()))
                                refreshed++;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                if (_ctx != null) _ctx.Log.Warn("热刷新在场自定义卡面出错：" + ex.Message);
            }
            return refreshed;
        }

        bool RefreshOneCardItem(CardItem item)
        {
            if (item == null || item.cardInfo == null) return false;
            int id = item.cardInfo.id;
            if (!PlayableCard.IsCustomCardId(id)) return false;
            CardConfig cfg = CardFactory.FindCardConfig(id);
            if (cfg == null || cfg.id != id) return false;

            item.InitData(cfg, null, item.skinId, item.cardSkins);
            item.RefreshDescription();
            _visualHooks.ApplyOrRestoreCardItem(item, true);
            return true;
        }

        static CardPanel FindCardPanel()
        {
            BattlePanel bp = ILRPanelBase.FindILRPanel<BattlePanel>();
            if (bp == null) return null;
            return bp.FindILRSubPanel<CardPanel>();
        }

        static BattlePlayerData ResolveSelfPublicData(GameStatus gs)
        {
            BattlePanel bp = ILRPanelBase.FindILRPanel<BattlePanel>();
            if (bp != null && bp.readyLayer != null
                && bp.readyLayer.playerSelfInfoItem != null
                && bp.readyLayer.playerSelfInfoItem.battlePlayerData != null)
            {
                return bp.readyLayer.playerSelfInfoItem.battlePlayerData;
            }
            return gs.GetSelfBattlePlayerData() ?? gs.GetMainPlayerData();
        }
    }
}
#endif
