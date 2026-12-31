using System;
using System.Reflection;
using ArenaCardDiy.Core;

namespace ArenaCardDiy.Game
{
    // 一次同步攻击可能触发另一张牌或新的追击。只有同一个上下文才能读取该次攻击的参数。
    internal sealed class SecondaryAttackScope
    {
        const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        readonly MethodInfo _calculate;
        readonly Type _contextType;
        readonly FieldInfo _source, _target;
        object _activeContext;
        ResolvedBattleOp _activeOp;

        internal SecondaryAttackScope(Type actorType, Type contextType)
        {
            _calculate = actorType.GetMethod("CalculateAttack", Instance);
            if (_calculate == null) throw new MissingMethodException("BattleCharacter.CalculateAttack");
            // 普通 CLR 下跨程序集的 Type.GetType 可能找不到内部类型，可从方法签名取回。
            _contextType = contextType ?? _calculate.GetParameters()[0].ParameterType;
            _source = _contextType.GetField("src", Instance);
            _target = _contextType.GetField("dst", Instance);
            if (_source == null || _target == null) throw new MissingFieldException("CardExecutionContext.src/dst");
        }

        internal object CreateContext(object src, object dst)
        {
            // 与原生独立攻击一样只绑定双方，不继承外层牌格、卡面或本牌击伤记录。
            object context = Activator.CreateInstance(_contextType);
            _source.SetValue(context, src);
            _target.SetValue(context, dst);
            return context;
        }

        internal ResolvedBattleOp For(object context)
        {
            return context != null && context == _activeContext ? _activeOp : null;
        }

        internal void Hit(object context, object src, object dst, ResolvedBattleOp op)
        {
            object previousContext = _activeContext;
            ResolvedBattleOp previousOp = _activeOp;
            _activeContext = context;
            _activeOp = op;
            try
            {
                _calculate.Invoke(src, new object[] { context, dst, op.Value });
            }
            finally
            {
                _activeContext = previousContext;
                _activeOp = previousOp;
            }
        }
    }
}
