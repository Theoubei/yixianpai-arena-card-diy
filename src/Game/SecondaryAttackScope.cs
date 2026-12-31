#if YX_GAME
using System;
using System.Reflection;
using ArenaCardDiy.Core;
using Proto;

namespace ArenaCardDiy.Game
{
    /// <summary>
    /// 2026-12-31 内部战斗入口桥接（由于 CardExecutionContext、BattleCharacter.CalculateAttack、
    /// BattleCharacter.ApplyDamage 与 CardActionBase.CheckHouZhao 在新版热更程序集中为 internal/private，
    /// 集中在此处缓存反射句柄，避免分散反射并确保嵌套/递归攻击上下文严格隔离）。
    /// </summary>
    internal sealed class SecondaryAttackScope
    {
        const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        const BindingFlags StaticFlags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;

        readonly MethodInfo _calculate;
        readonly MethodInfo _applyDamage;
        readonly MethodInfo _checkHouZhao;
        readonly FieldInfo _buffManagerField;
        readonly Type _contextType;
        readonly FieldInfo _sourceField;
        readonly FieldInfo _targetField;

        object _activeContext;
        ResolvedBattleOp _activeOp;

        internal SecondaryAttackScope()
        {
            Type actorType = typeof(BattleCharacter);
            _calculate = actorType.GetMethod("CalculateAttack", InstanceFlags);
            _applyDamage = actorType.GetMethod("ApplyDamage", InstanceFlags);
            _buffManagerField = actorType.GetField("<buffManager>k__BackingField", InstanceFlags);
            _checkHouZhao = typeof(CardActionBase).GetMethod("CheckHouZhao", StaticFlags);

            if (_calculate != null)
            {
                ParameterInfo[] ps = _calculate.GetParameters();
                if (ps != null && ps.Length >= 1)
                {
                    _contextType = ps[0].ParameterType;
                }
            }
            if (_contextType != null)
            {
                _sourceField = _contextType.GetField("src", InstanceFlags);
                _targetField = _contextType.GetField("dst", InstanceFlags);
            }
        }

        internal object GetBuffManager(BattleCharacter owner)
        {
            if (owner == null || _buffManagerField == null) return null;
            try { return _buffManagerField.GetValue(owner); }
            catch (Exception) { return null; }
        }

        internal object CreateContext(BattleCharacter src, BattleCharacter dst)
        {
            if (_contextType == null || _sourceField == null || _targetField == null) return null;
            object ctx = Activator.CreateInstance(_contextType);
            _sourceField.SetValue(ctx, src);
            _targetField.SetValue(ctx, dst);
            return ctx;
        }

        internal ResolvedBattleOp For(object context)
        {
            return context != null && context == _activeContext ? _activeOp : null;
        }

        internal bool Hit(object context, BattleCharacter src, BattleCharacter dst, ResolvedBattleOp op)
        {
            if (_calculate == null || context == null || src == null || dst == null || op == null) return false;
            object prevCtx = _activeContext;
            ResolvedBattleOp prevOp = _activeOp;
            _activeContext = context;
            _activeOp = op;
            try
            {
                _calculate.Invoke(src, new object[] { context, dst, op.Value });
                return true;
            }
            finally
            {
                _activeContext = prevCtx;
                _activeOp = prevOp;
            }
        }

        internal bool ApplyDamage(BattleCharacter src, BattleCharacter target, DamageInfo info, object context)
        {
            if (_applyDamage == null || src == null || target == null) return false;
            object execCtx = context ?? CreateContext(src, target);
            if (execCtx == null) return false;
            _applyDamage.Invoke(src, new object[] { target, info, execCtx });
            return true;
        }

        internal bool TryCheckHouZhao(object execContext, out bool result)
        {
            result = false;
            if (_checkHouZhao == null || execContext == null) return false;
            object r = _checkHouZhao.Invoke(null, new object[] { execContext });
            if (r is bool)
            {
                result = (bool)r;
                return true;
            }
            return false;
        }
    }
}
#endif
