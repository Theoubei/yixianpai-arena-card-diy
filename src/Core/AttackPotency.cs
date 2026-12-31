namespace ArenaCardDiy.Core
{
    /// <summary>
    /// 原生 CalculateAttack 计算破绽和虚弱时，分别读取受击方和攻击方的 BuffType.YinFuYuJian 百分数（默认 40）。
    /// 只在当前攻击的这一次查询对中叠加自定义倍率增减，不改角色状态，叠加和取整完全由游戏原生一次完成。
    /// </summary>
    public sealed class AttackPotency
    {
        readonly object _source;
        readonly object _target;
        readonly long _weakness;
        readonly long _exposure;
        object _pending;
        long _delta;
        bool _reading;
        bool _hasOriginal;

        public AttackPotency(object source, object target, long weakness, long exposure)
        {
            _source = source;
            _target = target;
            _weakness = weakness;
            _exposure = exposure;
        }

        public void Observe(object manager, bool weakness, bool active)
        {
            _reading = false;
            _delta = weakness ? _weakness : _exposure;
            _pending = active && _delta != 0 && manager == (weakness ? _source : _target)
                ? manager : null;
        }

        public bool HasRate(object manager, bool present)
        {
            if (manager == null || manager != _pending) return present;
            _hasOriginal = present;
            _reading = true;
            return true;
        }

        public int ReadRate(object manager, int original)
        {
            if (!_reading || manager != _pending) return original;
            _pending = null;
            _reading = false;
            long value = (_hasOriginal ? original : 40) + _delta;
            if (value < -int.MaxValue) return -int.MaxValue;
            return value > int.MaxValue ? int.MaxValue : (int)value;
        }
    }
}
