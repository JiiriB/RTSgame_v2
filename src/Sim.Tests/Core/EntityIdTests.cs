using Rts.Sim.Core;
using Xunit;

namespace Rts.Sim.Tests.Core
{
    /// <summary>
    /// Testy typu <see cref="EntityId"/>.
    /// </summary>
    public class EntityIdTests
    {
        /// <summary>
        /// Výchozí hodnota struktury je <see cref="EntityId.None"/> a není platná.
        /// Důležité: neinicializované pole „cíl útoku“ tak znamená „žádný cíl“,
        /// ne „entita 0“.
        /// </summary>
        [Fact]
        public void Default_IsNoneAndInvalid()
        {
            Assert.Equal(EntityId.None, default(EntityId));
            Assert.False(default(EntityId).IsValid);
            Assert.True(new EntityId(1).IsValid);
        }

        /// <summary>Rovnost a řazení podle hodnoty – na řazení stojí pevné pořadí iterace.</summary>
        [Fact]
        public void EqualityAndOrdering_FollowValue()
        {
            Assert.Equal(new EntityId(5), new EntityId(5));
            Assert.True(new EntityId(5) != new EntityId(6));
            Assert.True(new EntityId(5) < new EntityId(6));
            Assert.True(new EntityId(6) > new EntityId(5));
            Assert.True(new EntityId(5).CompareTo(new EntityId(6)) < 0);
        }
    }
}
