namespace ArenaCardDiy.Core
{
    // 原生计算破绽和虚弱时分别读取受击方和攻击方的同一项百分数。
    // 只覆盖当前攻击的这一对查询，不改角色状态，叠加和取整仍由游戏完成。
    internal sealed class AttackPotency
    {
        readonly object _source, _target;
        readonly long _weakness, _exposure;
        object _pending;
        long _delta;
        bool _reading, _hasOriginal;

        internal AttackPotency(object source, object target, long weakness, long exposure)
        {
            _source = source;
            _target = target;
            _weakness = weakness;
            _exposure = exposure;
        }

        // 自伤时双方是同一人，按游戏正在检查的负面状态区分两次读取。
        internal void Observe(object manager, bool weakness, bool active)
        {
            _reading = false;
            _delta = weakness ? _weakness : _exposure;
            _pending = active && _delta != 0 && manager == (weakness ? _source : _target)
                ? manager : null;
        }

        internal bool HasRate(object manager, bool present)
        {
            if (manager == null || manager != _pending) return present;
            _hasOriginal = present;
            _reading = true;
            return true;
        }

        internal int ReadRate(object manager, int original)
        {
            if (!_reading || manager != _pending) return original;
            _pending = null;
            _reading = false;
            long value = (_hasOriginal ? original : 40) + _delta;
            // 原生虚弱分支还会对结果取负。
            if (value < -int.MaxValue) return -int.MaxValue;
            return value > int.MaxValue ? int.MaxValue : (int)value;
        }
    }
}
