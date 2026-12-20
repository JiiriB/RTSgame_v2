using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Komponenta následování (úkol 5.5): jednotka následuje spřátelenou jednotku
    /// (vlastní nebo spojeneckou) – jde k ní, drží se u ní a nikoho nenapadá.
    /// Je na entitě jen po dobu následování (<see cref="Entity.Follow"/>);
    /// null = jednotka nikoho nenásleduje.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Stejně jako ostatní komponenty (<see cref="Gatherer"/>, <see cref="Combatant"/>)
    /// drží jen data – logiku má <see cref="Systems.FollowSystem"/>. Cíl je jen
    /// <see cref="EntityId"/> (CLAUDE.md, „Serializovatelný stav“): když cíl zemře,
    /// ID přestane existovat a systém to pozná přes <c>World.TryGetEntity</c>.
    /// </para>
    /// <para>
    /// <b>Proč si komponenta pamatuje číslo rozkazu a cílová místa.</b> Za pohybujícím
    /// se cílem se cesta přeplánovává, ale podle zadání jde o STÁLE STEJNÝ rozkaz:
    /// číslo rozkazu (<see cref="OrderId"/>) řídí přednost podle pravidla B a nesmí
    /// se s každým přeplánováním zhoršovat. Skupina cílových míst
    /// (<see cref="ArrivalGroupId"/>, <see cref="SlotCount"/>, <see cref="SlotSpacing"/>)
    /// zase zajistí, že se jednotky jednoho příkazu kolem cíle rozmístí do společné
    /// mřížky i po přeplánování.
    /// </para>
    /// </remarks>
    public sealed class Follower
    {
        /// <summary>Vytvoří komponentu. Volá jen <see cref="Systems.FollowSystem"/> a načtení.</summary>
        internal Follower(EntityId targetId, Fix targetRadius, FixVec2 targetPosition, int orderId, int arrivalGroupId, int slotCount, Fix slotSpacing)
        {
            TargetId = targetId;
            TargetRadius = targetRadius;
            LastKnown = targetPosition;
            Goal = targetPosition;
            OrderId = orderId;
            ArrivalGroupId = arrivalGroupId;
            SlotCount = slotCount;
            SlotSpacing = slotSpacing;
        }

        /// <summary>Následovaná jednotka.</summary>
        public EntityId TargetId { get; }

        /// <summary>
        /// Kolizní poloměr cíle (u jednotky se nemění). Pamatuje si ho, aby šlo i po smrti
        /// cíle změřit vzdálenost od okraje k okraji k místu smrti – kdo je u něj blíž
        /// než <see cref="Data.MovementRules.FollowDistance"/>, už tam „je“ a nikam nejde.
        /// </summary>
        public Fix TargetRadius { get; }

        /// <summary>
        /// Poslední známá pozice cíle (aktualizuje se každý krok po pohybu a před
        /// soubojem). Když cíl zemře, je to přesně místo jeho smrti – tam jednotka dojde.
        /// </summary>
        public FixVec2 LastKnown { get; internal set; }

        /// <summary>
        /// Pozice cíle, ke které byla vydána poslední cesta. Podle ní se pozná,
        /// že se cíl od posledního plánování posunul (přeplánování až po posunu
        /// aspoň o dlaždici).
        /// </summary>
        public FixVec2 Goal { get; private set; }

        /// <summary>
        /// Nejbližší krok, ve kterém se smí cesta naplánovat znovu
        /// (<see cref="Data.MovementRules.FollowRepathIntervalTicks"/> po posledním plánování).
        /// </summary>
        public int NextRepathTick { get; private set; }

        /// <summary>Číslo rozkazu následování (<see cref="Entity.MoveOrderId"/>) – při přeplánování se nemění.</summary>
        public int OrderId { get; }

        /// <summary>Skupina cílových míst kolem cíle (jedna na příkaz, u bodu shromáždění skupina budovy).</summary>
        public int ArrivalGroupId { get; }

        /// <summary>Počet cílových míst skupiny.</summary>
        public int SlotCount { get; }

        /// <summary>Rozteč cílových míst skupiny.</summary>
        public Fix SlotSpacing { get; }

        /// <summary>Zapamatuje si, ke které pozici cíle byla vydána cesta a od kdy se smí plánovat znovu.</summary>
        internal void MarkIssued(FixVec2 goal, int nextRepathTick)
        {
            Goal = goal;
            NextRepathTick = nextRepathTick;
        }

        /// <summary>Přidá data komponenty do hashe (pořadí jako ve <see cref="WriteTo"/>).</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(TargetId);
            hasher.Add(TargetRadius);
            hasher.Add(LastKnown);
            hasher.Add(Goal);
            hasher.Add(NextRepathTick);
            hasher.Add(OrderId);
            hasher.Add(ArrivalGroupId);
            hasher.Add(SlotCount);
            hasher.Add(SlotSpacing);
        }

        /// <summary>Zapíše komponentu do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(TargetId.Value);
            writer.Write(TargetRadius.Raw);
            writer.Write(LastKnown.X.Raw);
            writer.Write(LastKnown.Y.Raw);
            writer.Write(Goal.X.Raw);
            writer.Write(Goal.Y.Raw);
            writer.Write(NextRepathTick);
            writer.Write(OrderId);
            writer.Write(ArrivalGroupId);
            writer.Write(SlotCount);
            writer.Write(SlotSpacing.Raw);
        }

        /// <summary>
        /// Načte komponentu ze snapshotu a ověří ji: cíl je platné ID s rozumným poloměrem, body leží na mapě,
        /// rozkaz i skupina míst jsou kladné a mřížka míst má smysl.
        /// </summary>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static Follower ReadFrom(BinaryReader reader, Map map)
        {
            var target = new EntityId(reader.ReadInt32());
            Fix targetRadius = Fix.FromRaw(reader.ReadInt64());
            var lastKnown = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            var goal = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            int nextRepath = reader.ReadInt32();
            int orderId = reader.ReadInt32();
            int arrivalGroup = reader.ReadInt32();
            int slotCount = reader.ReadInt32();
            Fix spacing = Fix.FromRaw(reader.ReadInt64());

            bool valid = target.IsValid
                && targetRadius >= Fix.Zero && targetRadius <= Data.DataLimits.MaxCollisionRadius
                && map.IsInside(lastKnown) && map.IsInside(goal)
                && nextRepath >= 0
                && orderId > 0 && arrivalGroup > 0
                && slotCount > 0 && spacing > Fix.Zero;
            if (!valid)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný stav následování jednotky.");
            }

            var follower = new Follower(target, targetRadius, lastKnown, orderId, arrivalGroup, slotCount, spacing);
            follower.MarkIssued(goal, nextRepath);
            return follower;
        }
    }
}
