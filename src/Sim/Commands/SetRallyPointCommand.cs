using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „nastav této budově bod shromáždění“ (úkol 4.4): na zem, na ložisko,
    /// nebo „žádný“ (zrušení). Bod jde dát i do mlhy války. Nové jednotky z budovy
    /// pak po vzniku dostanou rozkaz podle bodu (<see cref="Systems.ProductionSystem"/>);
    /// už vyrobené jednotky se změna netýká.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ložisko se ověřuje podle ZNALOSTI týmu (jako u <see cref="GatherCommand"/>):
    /// hráč může kliknout jen na ložisko, které zná. Bod na ložisku je jeho střed
    /// a zůstává tam i poté, co ložisko zmizí – pak se chová jako bod na zemi.
    /// </para>
    /// <para>
    /// Každé nastavení bodu dostane novou skupinu cílových míst (z řady čísel
    /// rozkazů): jednotky poslané na nový bod se rozmísťují zvlášť od těch,
    /// které už stojí u starého.
    /// </para>
    /// </remarks>
    public sealed class SetRallyPointCommand : Command
    {
        /// <summary>Bod shromáždění na zemi (i v mlze).</summary>
        public SetRallyPointCommand(int playerId, int tick, EntityId buildingId, FixVec2 point)
            : this(playerId, tick, buildingId, RallyTarget.Ground, point, EntityId.None)
        {
        }

        /// <summary>Bod shromáždění na ložisku, které tým hráče zná.</summary>
        public SetRallyPointCommand(int playerId, int tick, EntityId buildingId, EntityId depositId)
            : this(playerId, tick, buildingId, RallyTarget.Deposit, FixVec2.Zero, depositId)
        {
        }

        private SetRallyPointCommand(int playerId, int tick, EntityId buildingId, RallyTarget target, FixVec2 point, EntityId depositId)
            : base(playerId, tick)
        {
            BuildingId = buildingId;
            Target = target;
            Point = point;
            DepositId = depositId;
        }

        /// <summary>Kam bod míří.</summary>
        public enum RallyTarget
        {
            /// <summary>Zrušení bodu.</summary>
            None,

            /// <summary>Bod na zemi.</summary>
            Ground,

            /// <summary>Bod na ložisku.</summary>
            Deposit,
        }

        /// <summary>Budova.</summary>
        public EntityId BuildingId { get; }

        /// <summary>Druh bodu.</summary>
        public RallyTarget Target { get; }

        /// <summary>Bod na zemi (jen pro <see cref="RallyTarget.Ground"/>).</summary>
        public FixVec2 Point { get; }

        /// <summary>Ložisko (jen pro <see cref="RallyTarget.Deposit"/>).</summary>
        public EntityId DepositId { get; }

        /// <summary>Příkaz, který bod shromáždění zruší („žádný“).</summary>
        public static SetRallyPointCommand Clear(int playerId, int tick, EntityId buildingId)
        {
            return new SetRallyPointCommand(playerId, tick, buildingId, RallyTarget.None, FixVec2.Zero, EntityId.None);
        }

        /// <summary>
        /// Platný, když budova patří hráči a něco vyrábí, a bod leží na mapě,
        /// případně ložisko tým zná.
        /// </summary>
        public override bool IsValid(World world)
        {
            if (!World.IsValidPlayer(PlayerId) || !world.TryGetBuilding(BuildingId, out Building? building)
                || building.OwnerId != PlayerId || building.Type.Produces.Count == 0)
            {
                return false;
            }

            return Target switch
            {
                RallyTarget.None => true,
                RallyTarget.Ground => world.IsInsideWorld(Point),
                _ => KnownDeposit(world) != null,
            };
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            world.TryGetBuilding(BuildingId, out Building? building);
            if (Target == RallyTarget.None)
            {
                building!.ClearRallyPoint();
                return;
            }

            FixVec2 point = Point;
            EntityId depositId = EntityId.None;
            if (Target == RallyTarget.Deposit)
            {
                KnownObject deposit = KnownDeposit(world)!;
                depositId = deposit.Id;

                // Střed ložiska: levý horní roh + polovina rozměrů (celočíselně ve fixed-pointu).
                point = new FixVec2(
                    Fix.FromInt(deposit.Origin.X) + Fix.FromFraction(deposit.Width, 2),
                    Fix.FromInt(deposit.Origin.Y) + Fix.FromFraction(deposit.Height, 2));
            }

            // DETERMINISMUS: skupina míst z řady čísel rozkazů – příkazy se vykonávají
            // v pevném pořadí, takže čísla jsou na všech počítačích stejná.
            building!.SetRallyPoint(point, depositId, world.AllocateMoveOrderId());
        }

        /// <summary>Ložisko, jak ho zná tým hráče, nebo null.</summary>
        private KnownObject? KnownDeposit(World world)
        {
            KnownObject? known = world.Fog.GetKnowledge(world.TeamOf(PlayerId)).Find(DepositId);
            return known != null && known.Kind == KnownObjectKind.Deposit ? known : null;
        }
    }
}
