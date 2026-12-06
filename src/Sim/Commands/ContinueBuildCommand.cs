using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „pokračujte ve stavbě této budovy“ (úkol 4.3): stavitelé jdou
    /// k vlastní rozestavěné budově a staví. Tak se dokončí opuštěná stavba
    /// a tak se ke stavbě přidávají další stavitelé (každý ji zrychlí).
    /// </summary>
    public sealed class ContinueBuildCommand : Command
    {
        private readonly EntityId[] unitIds;

        /// <summary>Vytvoří příkaz.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitIds">Vybraní stavitelé.</param>
        /// <param name="siteId">Rozestavěná budova.</param>
        public ContinueBuildCommand(int playerId, int tick, IReadOnlyList<EntityId> unitIds, EntityId siteId)
            : base(playerId, tick)
        {
            this.unitIds = CommandUnits.Copy(unitIds);
            SiteId = siteId;
        }

        /// <summary>Vybraní stavitelé.</summary>
        public IReadOnlyList<EntityId> UnitIds => unitIds;

        /// <summary>Rozestavěná budova.</summary>
        public EntityId SiteId { get; }

        /// <summary>Platný, když budova je vlastní, nedokončená a ve výběru je stavitel, který ji umí postavit.</summary>
        public override bool IsValid(World world)
        {
            return unitIds.Length > 0 && unitIds.Length <= MoveCommand.MaxUnits
                && TryGetSite(world, out Building? site) && Builders(world, site!).Count > 0;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            TryGetSite(world, out Building? site);
            ConstructionSystem.AssignContinue(world, Builders(world, site!), site!);
        }

        /// <inheritdoc/>
        internal override void OnRejected(World world)
        {
            if (World.IsValidPlayer(PlayerId))
            {
                world.Notify(PlayerId, NotificationKind.CommandRejected, BuildProblem.NoSite, BuildProblemText.Describe(BuildProblem.NoSite));
            }
        }

        /// <summary>Vlastní nedokončená budova <see cref="SiteId"/>.</summary>
        private bool TryGetSite(World world, out Building? site)
        {
            return world.TryGetBuilding(SiteId, out site) && site.OwnerId == PlayerId && !site.IsComplete;
        }

        /// <summary>Vlastní stavitelé z výběru, kteří typ stavby umí postavit, seřazení podle ID.</summary>
        private List<Entity> Builders(World world, Building site)
        {
            return CommandUnits.SortedOwn(world, unitIds, PlayerId, unit => unit.Constructor != null && unit.Constructor.CanBuildType(site.Type.Id));
        }
    }
}
