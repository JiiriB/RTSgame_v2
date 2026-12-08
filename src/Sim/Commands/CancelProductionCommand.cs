using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „zruš tuto položku fronty výroby“ (úkol 4.4). Vrátí se 100 % ceny
    /// (rozhodnuto); zrušení rozpracované položky zahodí její průběh a další
    /// položka začne od nuly.
    /// </summary>
    /// <remarks>
    /// Položka se určuje svým číslem (<see cref="ProductionItem.Id"/>), ne indexem:
    /// v lockstepu se příkaz vykoná o pár kroků později a mezitím se první položka
    /// mohla dokončit – index by pak zrušil jinou jednotku, než na kterou hráč
    /// klikl. Položka, která mezitím vznikla, už zrušit nejde (příkaz je neplatný).
    /// </remarks>
    public sealed class CancelProductionCommand : Command
    {
        /// <summary>Vytvoří příkaz ke zrušení položky.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="buildingId">Vlastní budova s frontou.</param>
        /// <param name="itemId">Číslo položky fronty.</param>
        public CancelProductionCommand(int playerId, int tick, EntityId buildingId, int itemId)
            : base(playerId, tick)
        {
            BuildingId = buildingId;
            ItemId = itemId;
        }

        /// <summary>Budova s frontou.</summary>
        public EntityId BuildingId { get; }

        /// <summary>Číslo rušené položky.</summary>
        public int ItemId { get; }

        /// <summary>Platný, když budova patří hráči a položka ve frontě ještě je.</summary>
        public override bool IsValid(World world)
        {
            return World.IsValidPlayer(PlayerId)
                && world.TryGetBuilding(BuildingId, out Building? building)
                && building.OwnerId == PlayerId
                && building.IndexOfItem(ItemId) >= 0;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            world.TryGetBuilding(BuildingId, out Building? building);
            ProductionSystem.Cancel(world, building!, building!.IndexOfItem(ItemId));
        }
    }
}
