using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „postavte budovu tohoto typu s levým horním rohem tady“ (úkol 4.3).
    /// Stavitelé dojdou na místo; teprve tam se znovu zkontroluje místo
    /// a suroviny, odečte se cena a stavba začne (<see cref="ConstructionSystem"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Krok 1 – kontrola při zadání (<see cref="Check"/>) – se řídí znalostí
    /// týmu: budova se vejde, je na povoleném terénu, nepřekrývá ložisko ani
    /// budovu, jak je tým zná, a hráč má dost surovin. Prezentace ji volá před
    /// odesláním příkazu (zobrazí důvod hned); simulace ji provede znovu
    /// v kroku vykonání (mezitím se stav mohl změnit) a odmítnutí ohlásí
    /// hláškou <see cref="NotificationKind.CommandRejected"/>.
    /// </para>
    /// <para>Suroviny se při zadání NEODEČÍTAJÍ.</para>
    /// </remarks>
    public sealed class BuildCommand : Command
    {
        private readonly EntityId[] unitIds;

        /// <summary>Vytvoří příkaz ke stavbě.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitIds">Vybraní stavitelé (pořadí ani duplicity nevadí).</param>
        /// <param name="buildingTypeId">Id typu budovy z dat.</param>
        /// <param name="origin">Levý horní roh plochy budovy.</param>
        public BuildCommand(int playerId, int tick, IReadOnlyList<EntityId> unitIds, string buildingTypeId, TileCoord origin)
            : base(playerId, tick)
        {
            this.unitIds = CommandUnits.Copy(unitIds);
            BuildingTypeId = buildingTypeId ?? string.Empty;
            Origin = origin;
        }

        /// <summary>Příkaz ke stavbě pro jednoho stavitele.</summary>
        public BuildCommand(int playerId, int tick, EntityId unitId, string buildingTypeId, TileCoord origin)
            : this(playerId, tick, new[] { unitId }, buildingTypeId, origin)
        {
        }

        /// <summary>Vybraní stavitelé.</summary>
        public IReadOnlyList<EntityId> UnitIds => unitIds;

        /// <summary>Id typu budovy.</summary>
        public string BuildingTypeId { get; }

        /// <summary>Levý horní roh plochy budovy.</summary>
        public TileCoord Origin { get; }

        /// <summary>
        /// Krok 1: proč příkaz nejde vykonat, nebo <see cref="BuildProblem.None"/>.
        /// Ve výběru musí být vlastní stavitel, který budovu umí postavit (<c>can_build</c>).
        /// </summary>
        public BuildProblem Check(World world)
        {
            BuildingDef? type = world.Map.FindBuildingType(BuildingTypeId);
            if (type == null || unitIds.Length == 0 || unitIds.Length > MoveCommand.MaxUnits || !World.IsValidPlayer(PlayerId)
                || Builders(world, type).Count == 0)
            {
                return BuildProblem.NoBuilder;
            }

            return BuildPlacement.CheckOrder(world, PlayerId, type, Origin);
        }

        /// <inheritdoc/>
        public override bool IsValid(World world) => Check(world) == BuildProblem.None;

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            BuildingDef type = world.Map.FindBuildingType(BuildingTypeId)!;
            ConstructionSystem.AssignNew(world, Builders(world, type), type, Origin);
        }

        /// <summary>Odmítnutí oznámí hráči i s důvodem.</summary>
        internal override void OnRejected(World world)
        {
            if (World.IsValidPlayer(PlayerId))
            {
                BuildProblem problem = Check(world);
                world.Notify(PlayerId, NotificationKind.CommandRejected, problem, "Stavbu nelze zadat: {0}", BuildProblemText.Describe(problem));
            }
        }

        /// <summary>Vlastní stavitelé z výběru, kteří typ umí postavit, seřazení podle ID.</summary>
        private List<Entity> Builders(World world, BuildingDef type)
        {
            return CommandUnits.SortedOwn(world, unitIds, PlayerId, unit => unit.Constructor != null && unit.Constructor.CanBuildType(type.Id));
        }
    }
}
