using System;
using System.Reflection;
using ArenaCardDiy.Core;
using ArenaCardDiy.Game;
using Xunit;

namespace ArenaCardDiy.Tests
{
    public sealed class SecondaryAttackScopeTests
    {
        sealed class Context
        {
            internal Actor src = null;
            internal Actor dst = null;
        }

        sealed class Actor
        {
            internal Action<Context, Actor, int> OnCalculate;

            void CalculateAttack(Context context, Actor target, int attack)
            {
                OnCalculate(context, target, attack);
            }
        }

        [Fact]
        public void EachHitPassesUnscaledAttackAndBindsOnlyItsOwnContext()
        {
            var scope = new SecondaryAttackScope(typeof(Actor), typeof(Context));
            var src = new Actor();
            var dst = new Actor();
            var op = new ResolvedBattleOp { Value = 7, Count = 2, TargetEnemy = true,
                IgnoreDef = true, JianYiMult = 3, QiShiMult = 2 };
            var context = scope.CreateContext(src, dst);
            var unrelated = scope.CreateContext(src, dst);
            int calls = 0;
            src.OnCalculate = (current, target, attack) =>
            {
                calls++;
                Assert.Same(context, current);
                Assert.Same(src, current.src);
                Assert.Same(dst, current.dst);
                Assert.Same(dst, target);
                Assert.Equal(7, attack);
                Assert.Same(op, scope.For(current));
                Assert.Null(scope.For(unrelated));
                Assert.Null(scope.For(null));
            };
            for (int i = 0; i < op.Count; i++)
            {
                scope.Hit(context, src, dst, op);
                Assert.Null(scope.For(context));
            }
            Assert.Equal(2, calls);
        }

        [Fact]
        public void FailedNestedHitRestoresOuterAttackAndNeverRetriesDamage()
        {
            var scope = new SecondaryAttackScope(typeof(Actor), null);
            var src = new Actor();
            var dst = new Actor();
            var outer = scope.CreateContext(src, dst);
            var inner = scope.CreateContext(dst, dst);
            var first = new ResolvedBattleOp { TargetEnemy = true, Value = 6 };
            var second = new ResolvedBattleOp { TargetEnemy = false, Value = 4 };
            int attempts = 0;
            dst.OnCalculate = (current, target, attack) =>
            {
                attempts++;
                Assert.Same(dst, current.src);
                Assert.Same(dst, current.dst);
                Assert.Same(second, scope.For(current));
                Assert.Null(scope.For(outer));
                throw new InvalidOperationException("nested");
            };
            src.OnCalculate = (current, target, attack) =>
            {
                var nested = Assert.Throws<TargetInvocationException>(() => scope.Hit(inner, dst, dst, second));
                Assert.Equal("nested", nested.InnerException.Message);
                Assert.Null(scope.For(inner));
                Assert.Same(first, scope.For(current));
                throw new InvalidOperationException("outer");
            };
            var failure = Assert.Throws<TargetInvocationException>(() => scope.Hit(outer, src, dst, first));
            Assert.Equal("outer", failure.InnerException.Message);
            Assert.Equal(1, attempts);
            Assert.Null(scope.For(outer));
            Assert.Null(scope.For(inner));
        }
    }
}
