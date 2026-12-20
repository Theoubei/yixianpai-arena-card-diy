#if YX_GAME
using System;
using Proto;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 练习场会话状态探测器（对齐 Airexplosion/yixianpai-arena 的 RoomGuard 与 PracticeMode 判据）：
    /// 保证所有自定义牌注入、渲染覆写与战斗执行钩子严格隔离在离线练习场内，绝不触碰任何在线房间或匹配对局。
    /// </summary>
    public static class ArenaDetector
    {
        const string ArenaDummyUid = "YxArenaDummy";

        public static bool IsSafeOffline()
        {
            try
            {
                GameClient client = GameClientUtil.client;
                if (client == null) return false;
                if (client.isInRoom) return false;
                if (client.needReconnectToRoom) return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool IsInArena()
        {
            try
            {
                if (!IsSafeOffline()) return false;
                if (SceneLoader.currentSceneName != "Battle") return false;
                BattleManager bm = BattleManager.Instance;
                if (bm == null) return false;

                GameStatus gs = bm.currentGameStatus;
                if (gs != null)
                {
                    if (gs.gameMode != GameMode.PracticeMode) return false;
                    if (HasArenaDummy(gs)) return true;
                    // 复盘导入场景下 opponent 可能不是 YxArenaDummy，但仍为离线 PracticeMode 且 bm.replaying 为 true
                    if (bm.replaying) return true;
                }

                BattleResult br = BattleManager.currentBattleResult;
                if (br != null && br.gameMode == GameMode.PracticeMode && bm.replaying)
                {
                    return true;
                }

                return false;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool IsInArenaPlacement()
        {
            if (!IsInArena()) return false;
            try
            {
                BattleManager bm = BattleManager.Instance;
                if (bm == null || bm.currentGameStatus == null) return false;
                if (bm.currentScene != SceneType.修炼阶段) return false;
                BattleExecuter ex = bm.defaultBattleExecuter;
                if (ex != null && ex.isExecuting) return false;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static bool IsInArenaBattle()
        {
            if (!IsInArena()) return false;
            try
            {
                BattleManager bm = BattleManager.Instance;
                if (bm == null || bm.currentGameStatus == null) return false;
                return bm.currentScene == SceneType.斗法阶段;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static string GetEditingSideUid()
        {
            if (!IsInArena()) return "";
            try
            {
                BattlePanel bp = ILRPanelBase.FindILRPanel<BattlePanel>();
                if (bp != null && bp.readyLayer != null
                    && bp.readyLayer.playerSelfInfoItem != null
                    && bp.readyLayer.playerSelfInfoItem.battlePlayerData != null)
                {
                    string uid = bp.readyLayer.playerSelfInfoItem.battlePlayerData.uid;
                    if (!string.IsNullOrEmpty(uid)) return uid;
                }
                GameStatus gs = BattleManager.Instance != null ? BattleManager.Instance.currentGameStatus : null;
                if (gs != null)
                {
                    BattlePlayerData self = gs.GetSelfBattlePlayerData() ?? gs.GetMainPlayerData();
                    if (self != null && !string.IsNullOrEmpty(self.uid)) return self.uid;
                }
            }
            catch (Exception) { }
            return "";
        }

        public static string GetEditingSideDisplay()
        {
            if (!IsInArenaPlacement()) return "未在练习场备战";
            try
            {
                BattlePanel bp = ILRPanelBase.FindILRPanel<BattlePanel>();
                if (bp != null && bp.readyLayer != null
                    && bp.readyLayer.playerSelfInfoItem != null
                    && bp.readyLayer.playerSelfInfoItem.battlePlayerData != null)
                {
                    string name = bp.readyLayer.playerSelfInfoItem.battlePlayerData.username;
                    if (!string.IsNullOrEmpty(name)) return name;
                }
                GameStatus gs = BattleManager.Instance != null ? BattleManager.Instance.currentGameStatus : null;
                if (gs != null)
                {
                    BattlePlayerData self = gs.GetSelfBattlePlayerData() ?? gs.GetMainPlayerData();
                    if (self != null && !string.IsNullOrEmpty(self.username)) return self.username;
                }
            }
            catch (Exception) { }
            return "当前编辑方";
        }

        static bool HasArenaDummy(GameStatus gs)
        {
            if (gs.battlePlayerDatas == null) return false;
            for (int i = 0; i < gs.battlePlayerDatas.Count; i++)
            {
                BattlePlayerData p = gs.battlePlayerDatas[i];
                if (p != null && string.Equals(p.uid, ArenaDummyUid, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }
    }
}
#endif
