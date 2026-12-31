using ArenaCardDiy.Core;
using Xunit;

namespace ArenaCardDiy.Tests
{
    public sealed class AttackPotencyTests
    {
        [Theory]
        [InlineData(100, 50, false, 20, 210)]
        [InlineData(100, 30, true, 20, 70)]
        [InlineData(7, 0, false, 20, 11)]
        [InlineData(100, 0, true, -15, 75)]
        public void DeltaJoinsOtherPercentagesBeforeTheSingleRounding(
            int attack, int other, bool weakness, int delta, int expected)
        {
            var src = new object();
            var dst = new object();
            var rates = new AttackPotency(src, dst, weakness ? delta : 0, weakness ? 0 : delta);
            var side = weakness ? src : dst;
            rates.Observe(side, weakness, true);
            Assert.True(rates.HasRate(side, false));
            int rate = rates.ReadRate(side, 0);
            Assert.Equal(40 + delta, rate);
            Assert.Equal(expected, attack * (100 + other + (weakness ? -rate : rate)) / 100);
            Assert.False(rates.HasRate(side, false));
            Assert.Equal(0, rates.ReadRate(side, 0));
        }

        [Fact]
        public void RealRateAndBothSidesOfSelfAttackAreIndependent()
        {
            var actor = new object();
            var rates = new AttackPotency(actor, actor, -15, 20);
            rates.Observe(actor, false, true);
            Assert.True(rates.HasRate(actor, true));
            Assert.Equal(80, rates.ReadRate(actor, 60));
            rates.Observe(actor, true, true);
            Assert.True(rates.HasRate(actor, true));
            Assert.Equal(45, rates.ReadRate(actor, 60));
            Assert.Equal(60, rates.ReadRate(actor, 60));
        }

        [Fact]
        public void NoDebuffImmuneOrWrongOwnerNeverManufacturesAStatus()
        {
            var src = new object();
            var dst = new object();
            var rates = new AttackPotency(src, dst, 10, 20);
            rates.Observe(dst, false, false);
            Assert.False(rates.HasRate(dst, false));
            rates.Observe(src, true, true);
            rates.Observe(src, true, false);
            Assert.False(rates.HasRate(src, false));
            rates.Observe(dst, false, true);
            Assert.False(rates.HasRate(src, false));
            Assert.True(rates.HasRate(dst, false));
            Assert.Equal(12, rates.ReadRate(src, 12));
            Assert.Equal(60, rates.ReadRate(dst, 0));
        }

        [Fact]
        public void NestedHitCannotOverwriteOuterRead()
        {
            var src = new object();
            var dst = new object();
            var outer = new AttackPotency(src, dst, 0, 20);
            var inner = new AttackPotency(dst, src, 0, -15);
            outer.Observe(dst, false, true);
            Assert.True(outer.HasRate(dst, false));
            inner.Observe(src, false, true);
            Assert.True(inner.HasRate(src, false));
            Assert.Equal(25, inner.ReadRate(src, 0));
            Assert.Equal(60, outer.ReadRate(dst, 0));
        }
    }
}
