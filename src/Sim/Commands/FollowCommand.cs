using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Příkaz „tyto jednotky, následujte tuto spřátelenou jednotku“ (úkol 5.5).
    /// Jednotky jdou k cíli, drží se u něj a nikoho nenapadají, dokud cíl žije
    /// nebo dokud hráč nedá jiný příkaz (<see cref="FollowSystem"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Cíl</b> je vlastní nebo spojenecká jednotka. Nepřítel, budova, ložisko,
    /// neexistující objekt ani jednotka sama sobě cílem být nemůže – takový příkaz
    /// se odmítne s hláškou (<see cref="NotificationKind.CommandRejected"/>).
    /// Spřátelenou jednotku tým vidí vždy, takže ověření nic neprozradí z mlhy.
    /// </para>
    /// <para>
    /// Je-li cíl sám ve výběru, přeskočí se (nenásleduje sám sebe); ostatní jednotky
    /// výběru ho následují. Výběr, ve kterém je jen cíl, je neplatný.
    /// </para>
    /// <para>
    /// Jeden příkaz = jeden rozkaz (<see cref="Entity.MoveOrderId"/>) a jedna skupina
    /// cílových míst: jednotky se kolem cíle rozmístí jako skupina (PROVIZORNÍ).
    /// </para>
    /// </remarks>
    public sealed class FollowCommand : Command
    {
        private readonly EntityId[] unitIds;

        /// <summary>Vytvoří příkaz k následování jednotky <paramref name="targetId"/> jednotkami <paramref name="unitIds"/>.</summary>
        /// <param name="playerId">Hráč, který příkaz vydal.</param>
        /// <param name="tick">Krok, ve kterém se příkaz vykoná.</param>
        /// <param name="unitIds">Vybrané jednotky (pořadí ani duplicity nevadí).</param>
        /// <param name="targetId">Cíl: vlastní nebo spojenecká jednotka.</param>
        public FollowCommand(int playerId, int tick, IReadOnlyList<EntityId> unitIds, EntityId targetId)
            : base(playerId, tick)
        {
            this.unitIds = CommandUnits.Copy(unitIds);
            TargetId = targetId;
        }

        /// <summary>Vytvoří příkaz k následování pro jednu jednotku.</summary>
        public FollowCommand(int playerId, int tick, EntityId unitId, EntityId targetId)
            : this(playerId, tick, new[] { unitId }, targetId)
        {
        }

        /// <summary>Vybrané jednotky.</summary>
        public IReadOnlyList<EntityId> UnitIds => unitIds;

        /// <summary>Následovaná jednotka.</summary>
        public EntityId TargetId { get; }

        /// <summary>
        /// Platný, když cíl je živá vlastní nebo spojenecká jednotka a ve výběru je aspoň
        /// jedna vlastní jednotka, která není cílem. Počet jednotek je omezen jako
        /// u <see cref="MoveCommand"/>.
        /// </summary>
        public override bool IsValid(World world)
        {
            if (!HasValidSelection(world) || !world.TryGetEntity(TargetId, out Entity? target))
            {
                return false;
            }

            foreach (EntityId id in unitIds)
            {
                if (world.TryGetEntity(id, out Entity? unit) && unit.OwnerId == PlayerId && FollowSystem.CanFollow(world, unit, target))
                {
                    return true;
                }
            }

            return false;
        }

        /// <inheritdoc/>
        internal override void Execute(World world)
        {
            Entity target = world.GetEntity(TargetId);

            // DETERMINISMUS: jednotky seřazené podle ID, bez duplicit.
            List<Entity> units = CommandUnits.SortedOwn(world, unitIds, PlayerId, unit => FollowSystem.CanFollow(world, unit, target));
            FollowSystem.Assign(world, units, target);
        }

        /// <summary>
        /// Odmítnutí s hláškou hráči – jen když ve výběru jsou vlastní jednotky (chyba je
        /// v cíli). Výběr bez vlastních jednotek je chyba klienta, hlášku nedostane.
        /// </summary>
        internal override void OnRejected(World world)
        {
            if (!HasValidSelection(world))
            {
                return;
            }

            world.Notify(PlayerId, NotificationKind.CommandRejected, TargetId, "Nelze následovat: " + Reason(world) + ".");
        }

        /// <summary>Má výběr správnou velikost a aspoň jednu vlastní jednotku?</summary>
        private bool HasValidSelection(World world)
        {
            if (unitIds.Length == 0 || unitIds.Length > MoveCommand.MaxUnits || !World.IsValidPlayer(PlayerId))
            {
                return false;
            }

            foreach (EntityId id in unitIds)
            {
                if (world.TryGetEntity(id, out Entity? unit) && unit.OwnerId == PlayerId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Proč cíl nejde následovat (text hlášky).</summary>
        private string Reason(World world)
        {
            if (!world.TryGetEntity(TargetId, out Entity? target))
            {
                return "cílem může být jen vlastní nebo spojenecká jednotka";
            }

            if (!world.AreAllies(PlayerId, target.OwnerId))
            {
                return "nepřítele nelze následovat";
            }

            return "jednotka nemůže následovat sama sebe";
        }
    }
}
