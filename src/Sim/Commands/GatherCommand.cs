using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „tito stavitelé, těžte toto ložisko“ (úkol 4.2). Stavitelé
    /// dojdou k ložisku, těží, nosí náklad do nejbližšího skladu a vracejí
    /// se – dokud nedostanou jiný příkaz nebo ložisko nezmizí
    /// (<see cref="GatheringSystem"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ložisko se ověřuje podle ZNALOSTI týmu hráče, ne podle skutečnosti:
    /// hráč může kliknout jen na ložisko, které zná, a odmítnutí příkazu nesmí
    /// prozradit, co se děje v mlze. Ložisko vykácené v mlze je tedy pořád
    /// platný cíl – stavitelé k němu dojdou, uvidí, že tam není, a hledají jiné.
    /// </para>
    /// <para>
    /// Jednotky, které nejsou stavitelé (nemají komponentu těžby), se
    /// ignorují; příkaz je platný, když je ve výběru aspoň jeden vlastní stavitel.
    /// </para>
    /// </remarks>
    public sealed class GatherCommand : Command
    {
        private readonly EntityId[] unitIds;

        /// <summary>Vytvoří příkaz k těžbě pro stavitele <paramref name="unitIds"/>.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitIds">Vybrané jednotky (pořadí ani duplicity nevadí).</param>
        /// <param name="depositId">Ložisko, které mají těžit.</param>
        public GatherCommand(int playerId, int tick, IReadOnlyList<EntityId> unitIds, EntityId depositId)
            : base(playerId, tick)
        {
            if (unitIds == null)
            {
                throw new ArgumentNullException(nameof(unitIds));
            }

            // Kopie: Command je neměnný, volající může svůj seznam dál měnit.
            this.unitIds = new EntityId[unitIds.Count];
            for (int i = 0; i < this.unitIds.Length; i++)
            {
                this.unitIds[i] = unitIds[i];
            }

            DepositId = depositId;
        }

        /// <summary>Vytvoří příkaz k těžbě pro jednoho stavitele.</summary>
        public GatherCommand(int playerId, int tick, EntityId unitId, EntityId depositId)
            : this(playerId, tick, new[] { unitId }, depositId)
        {
        }

        /// <summary>Vybrané jednotky.</summary>
        public IReadOnlyList<EntityId> UnitIds => unitIds;

        /// <summary>Ložisko, které mají stavitelé těžit.</summary>
        public EntityId DepositId { get; }

        /// <summary>
        /// Platný, když tým hráče ložisko zná a podle znalosti v něm něco je,
        /// a ve výběru je aspoň jeden vlastní stavitel. Počet jednotek je
        /// omezen jako u <see cref="MoveCommand"/>.
        /// </summary>
        public override bool IsValid(World world)
        {
            if (unitIds.Length == 0 || unitIds.Length > MoveCommand.MaxUnits || !World.IsValidPlayer(PlayerId)
                || KnownDeposit(world) == null)
            {
                return false;
            }

            foreach (EntityId id in unitIds)
            {
                if (IsOwnBuilder(world, id))
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            // DETERMINISMUS: stavitelé seřazení podle ID a bez duplicit – na pořadí
            // záleží (kdo dřív, ten dřív rezervuje místo u ložiska).
            var sortedIds = new int[unitIds.Length];
            for (int i = 0; i < sortedIds.Length; i++)
            {
                sortedIds[i] = unitIds[i].Value;
            }

            Array.Sort(sortedIds);
            var builders = new List<Entity>(sortedIds.Length);
            for (int i = 0; i < sortedIds.Length; i++)
            {
                if ((i == 0 || sortedIds[i] != sortedIds[i - 1]) && IsOwnBuilder(world, new EntityId(sortedIds[i])))
                {
                    builders.Add(world.GetEntity(new EntityId(sortedIds[i])));
                }
            }

            GatheringSystem.Assign(world, builders, KnownDeposit(world)!);
        }

        /// <summary>Ložisko, jak ho zná tým hráče, nebo null (neznámé / podle znalosti vyčerpané).</summary>
        private KnownObject? KnownDeposit(World world)
        {
            KnownObject? known = world.Fog.GetKnowledge(world.TeamOf(PlayerId)).Find(DepositId);
            return known != null && known.IsGatherableDeposit ? known : null;
        }

        /// <summary>
        /// Je jednotka vlastním stavitelem hráče, který surovinu ložiska umí těžit
        /// (<c>can_gather</c>, úkol 4.4)? Entita bez typu z dat umí vše.
        /// </summary>
        private bool IsOwnBuilder(World world, EntityId id)
        {
            if (!world.TryGetEntity(id, out Entity? unit) || unit.OwnerId != PlayerId || unit.Gatherer == null)
            {
                return false;
            }

            KnownObject? deposit = KnownDeposit(world);
            return unit.UnitType == null || deposit == null || unit.UnitType.CanGatherResource(deposit.DepositType!.ResourceId);
        }
    }
}
