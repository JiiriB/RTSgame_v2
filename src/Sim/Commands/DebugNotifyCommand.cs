using System;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Ladicí příkaz: pošle hráči ukázkovou hlášku daného druhu – bez toho by se např.
    /// „Stavitel nemá co těžit“ dala v HUD zkontrolovat až po vytěžení celého dolu.
    /// </summary>
    /// <remarks>Hlášky jsou výstup kroku, ne stav – tento příkaz hash stavu nemění.</remarks>
    public sealed class DebugNotifyCommand : DebugCommand
    {
        /// <summary>Vytvoří příkaz.</summary>
        public DebugNotifyCommand(int playerId, int tick, NotificationKind kind)
            : base(playerId, tick)
        {
            Kind = kind;
        }

        /// <summary>Druh hlášky.</summary>
        public NotificationKind Kind { get; }

        /// <inheritdoc/>
        protected override bool AreParametersValid(World world) => Enum.IsDefined(Kind);

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            switch (Kind)
            {
                case NotificationKind.CommandRejected:
                    world.Notify(PlayerId, Kind, BuildProblem.NotEnoughResources, "Stavbu nelze zadat: {0}", BuildProblemText.Describe(BuildProblem.NotEnoughResources));
                    break;
                case NotificationKind.BuildNotStarted:
                    world.Notify(PlayerId, Kind, BuildProblem.NotEnoughResources, "Stavba nebyla zahájena: {0}", BuildProblemText.Describe(BuildProblem.NotEnoughResources));
                    break;
                case NotificationKind.BuildCompleted:
                    world.Notify(PlayerId, Kind, "Stavba dokončena: {0}.", "ukázka");
                    break;
                case NotificationKind.ProductionBlocked:
                    world.Notify(PlayerId, Kind, ProductionProblem.NoExit, ProductionProblemText.Describe(ProductionProblem.NoExit));
                    break;
                case NotificationKind.UnitProduced:
                    world.Notify(PlayerId, Kind, "Jednotka vyrobena: {0}.", "ukázka");
                    break;
                case NotificationKind.NothingToGather:
                    // Se skutečným stavitelem – klik na hlášku ho má vybrat.
                    world.Notify(PlayerId, Kind, FirstUnit(world, buildersOnly: true), "Stavitel nemá co těžit.");
                    break;
                case NotificationKind.NothingToGatherNoStorage:
                    world.Notify(PlayerId, Kind, FirstUnit(world, buildersOnly: true), "Stavitel nemá co těžit a nemá kam odnést náklad.");
                    break;
                case NotificationKind.BuildingDestroyed:
                    world.Notify(PlayerId, Kind, "Budova byla zničena: {0}.", "ukázka");
                    break;
                case NotificationKind.PlayerDefeated:
                    world.Notify(PlayerId, Kind, "Ukázka: hráč byl poražen.");
                    break;
                case NotificationKind.MatchWon:
                    world.Notify(PlayerId, Kind, "Vítězství!");
                    break;
                case NotificationKind.MatchLost:
                    world.Notify(PlayerId, Kind, "Porážka.");
                    break;
                case NotificationKind.AttackEvaded:
                    world.Notify(PlayerId, Kind, FirstUnit(world, buildersOnly: false), "Útok minul.");
                    break;
                case NotificationKind.AbilityCast:
                    world.Notify(PlayerId, Kind, FirstUnit(world, buildersOnly: false), "{0} seslána.", "ukázka");
                    break;
                case NotificationKind.AbilityCancelled:
                    world.Notify(PlayerId, Kind, FirstUnit(world, buildersOnly: false), "{0} nebyla seslána: cíl zmizel.", "ukázka");
                    break;
            }
        }

        /// <summary>První vlastní jednotka (nejnižší <see cref="EntityId"/>), nebo žádná.</summary>
        private EntityId FirstUnit(World world, bool buildersOnly)
        {
            foreach (Entity entity in world.Entities)
            {
                if (entity.OwnerId == PlayerId && (!buildersOnly || entity.Constructor != null))
                {
                    return entity.Id;
                }
            }

            return EntityId.None;
        }
    }
}
