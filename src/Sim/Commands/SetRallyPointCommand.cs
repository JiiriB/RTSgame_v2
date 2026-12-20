using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Combat;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „nastav této budově bod shromáždění“ (úkol 4.4): na zem, na ložisko,
    /// na objekt (úkol 5.4), nebo „žádný“ (zrušení). Bod jde dát i do mlhy války.
    /// Nové jednotky z budovy pak po vzniku dostanou rozkaz podle bodu
    /// (<see cref="Systems.ProductionSystem"/>); už vyrobené jednotky se změna netýká.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ložisko se ověřuje podle ZNALOSTI týmu (jako u <see cref="GatherCommand"/>):
    /// hráč může kliknout jen na ložisko, které zná. Bod na ložisku je jeho střed
    /// a zůstává tam i poté, co ložisko zmizí – pak se chová jako bod na zemi.
    /// </para>
    /// <para>
    /// <b>Bod na objektu (úkol 5.4)</b> – <see cref="OnObject"/> – se vyhodnotí podle
    /// ZNALOSTI týmu hráče (jen to, co tým vidí nebo naposledy viděl):
    /// <list type="bullet">
    /// <item>nepřátelská budova, kterou tým zná (i v mlze), nebo nepřátelská jednotka,
    /// kterou tým právě vidí → bod na objektu: nové bojové jednotky na něj zaútočí
    /// (útok za pohybu s cílem bodu, viz <see cref="Systems.ProductionSystem"/>);</item>
    /// <item>vlastní nebo spojenecká budova → bod na zemi v jejím středu (jednotka
    /// dojde co nejblíž a zůstane stát);</item>
    /// <item>vlastní nebo spojenecká jednotka (úkol 5.5) → bod na objektu: nové
    /// jednotky (i stavitelé) ji následují (<see cref="FollowCommand"/>), bod se s ní
    /// posouvá a po její smrti zůstane jako bod na zemi v místě smrti;</item>
    /// <item>ložisko → jako <see cref="RallyTarget.Deposit"/>;</item>
    /// <item>cokoli, co tým nezná (nikdy neviděl, nepřátelská jednotka v mlze) → příkaz
    /// se odmítne. Hráč na takový objekt ani nemůže kliknout, odmítnutí nic neprozradí.</item>
    /// </list>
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

        private SetRallyPointCommand(int playerId, int tick, EntityId buildingId, RallyTarget target, FixVec2 point, EntityId objectId)
            : base(playerId, tick)
        {
            BuildingId = buildingId;
            Target = target;
            Point = point;
            DepositId = objectId;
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

            /// <summary>Bod na objektu – jednotce, budově nebo ložisku (úkol 5.4).</summary>
            Object,
        }

        /// <summary>Budova.</summary>
        public EntityId BuildingId { get; }

        /// <summary>Druh bodu.</summary>
        public RallyTarget Target { get; }

        /// <summary>Bod na zemi (jen pro <see cref="RallyTarget.Ground"/>).</summary>
        public FixVec2 Point { get; }

        /// <summary>Ložisko (pro <see cref="RallyTarget.Deposit"/>), nebo objekt (pro <see cref="RallyTarget.Object"/>).</summary>
        public EntityId DepositId { get; }

        /// <summary>
        /// Příkaz, který bod shromáždění nastaví na objekt <paramref name="objectId"/> –
        /// jednotku, budovu nebo ložisko (úkol 5.4; vyhodnocení viz poznámky ke třídě).
        /// </summary>
        public static SetRallyPointCommand OnObject(int playerId, int tick, EntityId buildingId, EntityId objectId)
        {
            return new SetRallyPointCommand(playerId, tick, buildingId, RallyTarget.Object, FixVec2.Zero, objectId);
        }

        /// <summary>Příkaz, který bod shromáždění zruší („žádný“).</summary>
        public static SetRallyPointCommand Clear(int playerId, int tick, EntityId buildingId)
        {
            return new SetRallyPointCommand(playerId, tick, buildingId, RallyTarget.None, FixVec2.Zero, EntityId.None);
        }

        /// <summary>
        /// Platný, když budova patří hráči a něco vyrábí, a bod leží na mapě,
        /// případně ložisko / objekt tým zná.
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
                RallyTarget.Deposit => KnownDeposit(world) != null,
                _ => TryResolveObject(world, out _, out _, out _),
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
            EntityId targetId = EntityId.None;
            if (Target == RallyTarget.Deposit)
            {
                KnownObject deposit = KnownDeposit(world)!;
                depositId = deposit.Id;
                point = CombatGeometry.RectCenter(deposit.Origin, deposit.Width, deposit.Height);
            }
            else if (Target == RallyTarget.Object)
            {
                TryResolveObject(world, out point, out depositId, out targetId);
            }

            // DETERMINISMUS: skupina míst z řady čísel rozkazů – příkazy se vykonávají
            // v pevném pořadí, takže čísla jsou na všech počítačích stejná.
            building!.SetRallyPoint(point, depositId, world.AllocateMoveOrderId(), targetId);
        }

        /// <summary>
        /// Vyhodnotí bod na objektu podle znalosti týmu (viz poznámky ke třídě).
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="point">Bod shromáždění (střed objektu, u jednotky její pozice).</param>
        /// <param name="depositId">Ložisko, je-li objekt ložisko, jinak <see cref="EntityId.None"/>.</param>
        /// <param name="targetId">Nepřátelský objekt nebo spřátelená jednotka (bod na objektu), jinak <see cref="EntityId.None"/> = bod na zemi.</param>
        /// <returns>False, pokud tým objekt nezná – příkaz je neplatný.</returns>
        private bool TryResolveObject(World world, out FixVec2 point, out EntityId depositId, out EntityId targetId)
        {
            point = FixVec2.Zero;
            depositId = EntityId.None;
            targetId = EntityId.None;
            int team = world.TeamOf(PlayerId);

            // Jednotka: vlastní a spojenecké tým vidí vždy, nepřátelskou jen v dohledu
            // (jednotky si tým v mlze nepamatuje – znalost obsahuje jen budovy a ložiska).
            if (world.TryGetEntity(DepositId, out Entity? unit))
            {
                bool ally = world.AreAllies(PlayerId, unit.OwnerId);
                if (!ally && !TargetSearch.IsVisibleTo(world, team, unit))
                {
                    return false;
                }

                point = unit.Position;
                // Bod na objektu i u spřátelené jednotky (úkol 5.5 – následování).
                targetId = unit.Id;
                return true;
            }

            // Budova nebo ložisko: podle znalosti týmu (nepřátelská budova i v mlze,
            // jak ji tým naposledy viděl).
            KnownObject? known = world.Fog.GetKnowledge(team).Find(DepositId);
            if (known == null)
            {
                return false;
            }

            point = CombatGeometry.RectCenter(known.Origin, known.Width, known.Height);
            if (known.Kind == KnownObjectKind.Deposit)
            {
                depositId = known.Id;
            }
            else if (known.Kind == KnownObjectKind.Building && !world.AreAllies(PlayerId, known.OwnerId))
            {
                targetId = known.Id;
            }

            return true;
        }

        /// <summary>Ložisko, jak ho zná tým hráče, nebo null.</summary>
        private KnownObject? KnownDeposit(World world)
        {
            KnownObject? known = world.Fog.GetKnowledge(world.TeamOf(PlayerId)).Find(DepositId);
            return known != null && known.Kind == KnownObjectKind.Deposit ? known : null;
        }
    }
}
