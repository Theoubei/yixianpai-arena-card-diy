using System.Collections.Generic;

namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 减伤次数盾跟踪器（纯 Core，可在 TestHost 中独立单测验证）：
    /// 支持多层叠加、按次数消耗、回合末/开始倒计时过期以及最低 1 点伤害保底。
    /// </summary>
    public sealed class DamageReduceTracker
    {
        sealed class Entry
        {
            public object Owner;
            public int RemainingCharges;
            public int ReduceAmount;
            public int RemainingTurns;
        }

        readonly List<Entry> _entries = new List<Entry>();

        public int Count { get { return _entries.Count; } }

        public void Clear()
        {
            _entries.Clear();
        }

        public void Add(object owner, int charges, int reduceAmount, int durationTurns)
        {
            if (owner == null || charges <= 0 || reduceAmount <= 0) return;
            int dur = durationTurns > 0 ? durationTurns : 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry ex = _entries[i];
                if (ex.Owner == owner && ex.ReduceAmount == reduceAmount && ex.RemainingTurns == dur)
                {
                    ex.RemainingCharges += charges;
                    return;
                }
            }
            var e = new Entry();
            e.Owner = owner;
            e.RemainingCharges = charges;
            e.ReduceAmount = reduceAmount;
            e.RemainingTurns = dur;
            _entries.Add(e);
        }

        public void AppendHudLines(object owner, List<string> lines)
        {
            if (owner == null || lines == null) return;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.Owner != owner || e.RemainingCharges <= 0) continue;
                lines.Add("下" + e.RemainingCharges.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + "次受伤-" + e.ReduceAmount.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        /// <summary>
        /// 对受击方的一次原始伤害应用并消耗所有激活的减伤次数盾，返回减伤后的伤害（最低为 1）。
        /// 若无生效护盾则返回原伤害。
        /// </summary>
        public int Apply(object defender, int damage, out bool consumedAny)
        {
            consumedAny = false;
            if (defender == null || damage <= 0 || _entries.Count == 0) return damage;

            int totalReduce = 0;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry e = _entries[i];
                if (e.Owner != defender) continue;
                if (e.RemainingCharges <= 0)
                {
                    _entries.RemoveAt(i);
                    continue;
                }
                totalReduce += e.ReduceAmount;
                e.RemainingCharges--;
                consumedAny = true;
                if (e.RemainingCharges <= 0)
                {
                    _entries.RemoveAt(i);
                }
            }

            if (totalReduce <= 0) return damage;
            int reduced = damage - totalReduce;
            return reduced < 1 ? 1 : reduced;
        }

        public bool TickTurn(object owner)
        {
            bool changed = false;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry e = _entries[i];
                if (e.Owner != owner || e.RemainingTurns <= 0) continue;
                e.RemainingTurns--;
                if (e.RemainingTurns <= 0)
                {
                    _entries.RemoveAt(i);
                    changed = true;
                }
            }
            return changed;
        }

        public int GetSummaryForOwner(object owner, out int maxReduce, out int totalCharges)
        {
            maxReduce = 0;
            totalCharges = 0;
            int count = 0;
            for (int i = 0; i < _entries.Count; i++)
            {
                Entry e = _entries[i];
                if (e.Owner != owner || e.RemainingCharges <= 0) continue;
                count++;
                totalCharges += e.RemainingCharges;
                if (e.ReduceAmount > maxReduce) maxReduce = e.ReduceAmount;
            }
            return count;
        }
    }
}
