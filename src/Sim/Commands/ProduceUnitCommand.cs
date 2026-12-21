using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „zařaď do fronty výroby této budovy jednotku tohoto typu“ (úkol 4.4).
    /// Při vykonání se odečte CELÁ cena (všech 6 surovin) a populace se rezervuje.
    /// </summary>
    /// <remarks>
    /// Kontrola (<see cref="Check"/>) je stejná pro prezentaci (zašedlé tlačítko
    /// s důvodem) i simulaci, která ji v kroku vykonání provede znovu – mezitím
    /// mohl hráč suroviny utratit jinde. Odmítnutí ohlásí hláškou
    /// <see cref="NotificationKind.CommandRejected"/> s důvodem.
    /// </remarks>
    public sealed class ProduceUnitCommand : Command
    {
        /// <summary>Vytvoří příkaz k výrobě.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="buildingId">Vlastní hotová budova, která jednotku vyrábí.</param>
        /// <param name="unitTypeId">Id jednotky z <c>produces</c> budovy.</param>
        public ProduceUnitCommand(int playerId, int tick, EntityId buildingId, string unitTypeId)
            : base(playerId, tick)
        {
            BuildingId = buildingId;
            UnitTypeId = unitTypeId ?? string.Empty;
        }

        /// <summary>Budova, do jejíž fronty se jednotka zařadí.</summary>
        public EntityId BuildingId { get; }

        /// <summary>Id vyráběné jednotky.</summary>
        public string UnitTypeId { get; }

        /// <summary>Proč příkaz nejde vykonat, nebo <see cref="ProductionProblem.None"/>.</summary>
        public ProductionProblem Check(World world) => ProductionSystem.CheckEnqueue(world, PlayerId, BuildingId, UnitTypeId);

        /// <inheritdoc/>
        public override bool IsValid(World world) => Check(world) == ProductionProblem.None;

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            world.TryGetBuilding(BuildingId, out Building? building);
            UnitDef unitType = world.Map.FindUnitType(UnitTypeId)!;
            ProductionSystem.Enqueue(world, building!, unitType);
        }

        /// <summary>Odmítnutí oznámí hráči i s důvodem.</summary>
        internal override void OnRejected(World world)
        {
            if (World.IsValidPlayer(PlayerId))
            {
                ProductionProblem problem = Check(world);
                world.Notify(PlayerId, NotificationKind.CommandRejected, problem, "Výrobu nelze zadat: {0}", ProductionProblemText.Describe(problem));
            }
        }
    }
}
