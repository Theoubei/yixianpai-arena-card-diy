#if YX_GAME
using System;
using System.Reflection;
using Proto;
using Yx.Shared;

namespace ArenaCardDiy.Game
{
    // CardExecutionContext and BattleBuffManager are internal to the game. Bind
    // only these native members, never a reconstructed player or a UI-side ID.
    internal static class NativeBattle
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        static FieldInfo s_source, s_target, s_slot;
        static PropertyInfo s_manager, s_enhancement;
        static MethodInfo s_setValue, s_checkHouZhao, s_checkXingWei;

        internal static SecondaryAttackScope BindSecondaryAttack()
        {
            // 开局和回合触发可能先于首次出牌，不能依赖 ReadCard 已被调用。
            return new SecondaryAttackScope(typeof(BattleCharacter), Type.GetType("CardExecutionContext"));
        }

        internal static bool ReadCard(HookContext hook, out BattleCharacter src, out BattleCharacter dst, out BattleCardInfo slot)
        {
            src = null;
            dst = null;
            slot = null;
            if (hook.Args == null || hook.Args.Length != 1 || hook.Args[0] == null) return false;
            object context = hook.Args[0];
            if (s_source == null)
            {
                Type type = context.GetType();
                s_source = type.GetField("src", Instance);
                s_target = type.GetField("dst", Instance);
                s_slot = type.GetField("battleCardInfo", Instance);
            }
            if (s_source == null || s_target == null || s_slot == null) return false;
            src = s_source.GetValue(context) as BattleCharacter;
            dst = s_target.GetValue(context) as BattleCharacter;
            slot = s_slot.GetValue(context) as BattleCardInfo;
            return src != null && dst != null && slot != null;
        }

        internal static bool CheckCondition(object context, bool star, bool fallback)
        {
            if (context == null) return fallback;
            // Native HouZhao can consume a charge or trigger a talent. Never
            // re-evaluate the condition if a native side effect already ran.
            if (star && s_checkXingWei == null)
                s_checkXingWei = typeof(CardActionBase).GetMethod("CheckXingWei", Static);
            if (!star && s_checkHouZhao == null)
                s_checkHouZhao = typeof(CardActionBase).GetMethod("CheckHouZhao", Static);
            MethodInfo method = star ? s_checkXingWei : s_checkHouZhao;
            return method == null ? fallback : (bool)method.Invoke(null, new object[] { context });
        }

        internal static object Manager(BattleCharacter owner)
        {
            if (owner == null) return null;
            if (s_manager == null) s_manager = typeof(BattleCharacter).GetProperty("buffManager", Instance);
            return s_manager == null ? null : s_manager.GetValue(owner, null);
        }

        internal static int Raw(BattleCharacter owner, BuffType type)
        {
            int value;
            if (owner == null || owner.battleTempData == null || owner.battleTempData.buffs == null ||
                !owner.battleTempData.buffs.TryGetValue((int)type, out value)) return 0;
            return value;
        }

        internal static bool HasBuff(this BattleCharacter owner, BuffType type)
        {
            return owner != null && owner.battleTempData != null && owner.battleTempData.buffs != null &&
                (owner.battleTempData.buffs.ContainsKey((int)type) || CustomCardBattleEngine.Alias(owner, type) > 0);
        }

        internal static int GetBuffValue(this BattleCharacter owner, BuffType type)
        {
            long sum = (long)Raw(owner, type) + CustomCardBattleEngine.Alias(owner, type);
            return sum > int.MaxValue ? int.MaxValue : (int)sum;
        }

        internal static void SetBuffValue(this BattleCharacter owner, BuffType type, int value)
        {
            object manager = Manager(owner);
            if (manager == null) throw new InvalidOperationException("无法访问练习场角色的状态管理器");
            // SetValue also removes zero stacks and sends the native change
            // notification. ModifyBuffValue would run extra triggers on restore.
            if (s_setValue == null) s_setValue = manager.GetType().GetMethod("SetValue", Instance);
            if (s_setValue == null) throw new MissingMethodException("BattleBuffManager.SetValue");
            s_setValue.Invoke(manager, new object[] { type, value });
        }

        internal static void RemoveBuff(this BattleCharacter owner, BuffType type)
        {
            owner.SetBuffValue(type, 0);
        }

        static int Debuffs(BattleCharacter owner, bool kinds)
        {
            if (owner == null || owner.battleTempData == null || owner.battleTempData.buffs == null) return 0;
            var buffs = owner.battleTempData.buffs;
            int[] keys = new int[buffs.Count];
            buffs.Keys.CopyTo(keys, 0);
            long total = 0;
            for (int i = 0; i < keys.Length; i++)
            {
                int count = buffs[keys[i]];
                if (count > 0 && ConfigManager.GetBuffCategory((BuffType)keys[i]) == BuffCategory.Negative)
                    total += kinds ? 1 : count;
            }
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        internal static int GetDebuffCount(this BattleCharacter owner) { return Debuffs(owner, false); }
        internal static int GetDebuffTypeCount(this BattleCharacter owner) { return Debuffs(owner, true); }

        internal static BattleCardInfo Slot(BattleCharacter owner, CardItem card)
        {
            if (owner == null || owner.battleTempData == null || card == null || card.cardInfo == null) return null;
            var slots = owner.battleTempData.battleCardInfos;
            int index = card.cardInfo.index;
            return slots != null && index >= 0 && index < slots.Count ? slots[index] : null;
        }

        internal static bool Skipped(BattleCharacter owner, CardItem card)
        {
            var slot = Slot(owner, card);
            return slot != null && slot.skip;
        }

        internal static void SwapGridCardIds(this BattleCharacter owner, int a, int b)
        {
            var deck = owner.GetBattleDeckCardItemList();
            var slots = owner.battleTempData.battleCardInfos;
            if (a < 0 || b < 0 || a == b || a >= deck.Count || b >= deck.Count ||
                slots == null || a >= slots.Count || b >= slots.Count) return;
            var left = slots[a];
            var right = slots[b];
            if (left == null || right == null || deck[a] == null || deck[b] == null) return;
            int id = left.id;
            bool used = left.hasUsed, skip = left.skip;
            left.id = right.id;
            left.hasUsed = right.hasUsed;
            left.skip = right.skip;
            right.id = id;
            right.hasUsed = used;
            right.skip = skip;
            Refresh(owner, deck[a], left);
            Refresh(owner, deck[b], right);
        }

        static void Refresh(BattleCharacter owner, CardItem card, BattleCardInfo slot)
        {
            var player = owner.battleTempData.playerData.publicData;
            // InitData 保留战斗卡面原有的招式强化。换位时须随牌重新匹配。
            if (s_enhancement == null) s_enhancement = typeof(CardItem).GetProperty("zhaoShiEnhancementId", Instance);
            var battle = owner.battleExecuter == null ? null : owner.battleExecuter.currentBattleResult;
            int enhancement = battle == null || player.lastRoundData == null ? 0 :
                FaZeModule.ResolveEnhancementId(player.lastRoundData.zhaoShiEnhancementIds, battle.round, slot.id);
            if (s_enhancement != null) s_enhancement.SetValue(card, enhancement, null);
            int skin = CardSkinModule.GetCardSkinInData(slot.id, player.cardSkins);
            card.InitData(slot.id, CardUseType.斗法阶段, skin, player.cardSkins);
            card.RefreshSpecialCard(player);
            card.SetGray(slot.skip);
        }
    }
}
#endif
