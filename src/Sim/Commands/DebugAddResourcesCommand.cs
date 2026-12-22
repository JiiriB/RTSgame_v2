using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>Ladicí příkaz: přičte hráči <see cref="Amount"/> od každé suroviny jeho rasy.</summary>
    public sealed class DebugAddResourcesCommand : DebugCommand
    {
        /// <summary>Nejvyšší zásoba, kterou příkaz dovolí – pojistka proti přetečení <c>int</c>.</summary>
        public const int MaxStock = 1_000_000_000;

        /// <summary>Vytvoří příkaz.</summary>
        public DebugAddResourcesCommand(int playerId, int tick, int amount)
            : base(playerId, tick)
        {
            Amount = amount;
        }

        /// <summary>Kolik se přičte ke každé surovině.</summary>
        public int Amount { get; }

        /// <inheritdoc/>
        protected override bool AreParametersValid(World world)
        {
            if (Amount <= 0 || Amount > MaxStock)
            {
                return false;
            }

            foreach (int stock in world.GetResources(PlayerId).Amounts)
            {
                if (stock > MaxStock - Amount)
                {
                    return false;
                }
            }

            return true;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            PlayerResources resources = world.GetResources(PlayerId);
            foreach (string id in resources.ResourceIds)
            {
                resources.Add(id, Amount);
            }
        }
    }
}
