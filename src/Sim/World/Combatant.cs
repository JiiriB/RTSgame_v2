using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Komponenta souboje (úkol 5.1): životy jednotky a stav jejího útoku –
    /// na co útočí, proč, kdy smí udeřit znovu a kam se po automatickém útoku
    /// vrátit. Má ji každá jednotka s typem z dat (i stavitel – útočí na příkaz).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Stejně jako <see cref="Gatherer"/> a <see cref="Constructor"/> jde
    /// o „komponentu“ (vzor entity-component): data jedné mechaniky pohromadě,
    /// s vlastním hashem a snapshotem. Logiku má <see cref="Systems.CombatSystem"/>.
    /// </para>
    /// <para>
    /// Cíl je jen <see cref="EntityId"/>, nikdy odkaz na objekt (CLAUDE.md,
    /// „Serializovatelný stav“). Když cíl zemře, ID prostě přestane existovat –
    /// systém to pozná přes <c>World.TryGetEntity</c> a nic nezůstane viset.
    /// </para>
    /// <para>
    /// Životy jsou <see cref="Fix"/>, ne celé číslo: regenerace je zlomek za krok
    /// (<c>hp_regen</c> 1/10). Poškození je vždy celé.
    /// </para>
    /// </remarks>
    public sealed class Combatant
    {
        /// <summary>Vytvoří komponentu s plnými životy <paramref name="maxHp"/>. Volá jen <see cref="World"/>.</summary>
        internal Combatant(int maxHp)
        {
            Hp = Fix.FromInt(maxHp);
        }

        /// <summary>Aktuální životy (0 &lt; Hp ≤ <c>max_hp</c>; jednotka s Hp ≤ 0 na konci souboje zemře).</summary>
        public Fix Hp { get; internal set; }

        /// <summary>Proč jednotka útočí; <see cref="AttackMode.None"/> = neútočí.</summary>
        public AttackMode Mode { get; private set; }

        /// <summary>Cíl útoku (jednotka nebo budova), nebo <see cref="EntityId.None"/>.</summary>
        public EntityId TargetId { get; private set; }

        /// <summary>
        /// Kolik kroků ještě musí uplynout, než jednotka smí znovu udeřit
        /// (<c>attack_cooldown</c> po každém útoku). Běží vždy, i bez cíle –
        /// přepnutím cíle se cooldown „neresetuje“.
        /// </summary>
        public int CooldownLeft { get; internal set; }

        /// <summary>
        /// Kde tým útočníka cíl naposledy viděl (střed jednotky / budovy). Když cíl
        /// zmizí v mlze, jednotka na příkaz hráče dojde sem (úkol 5.1, PROVIZORNÍ).
        /// </summary>
        public FixVec2 TargetLastSeen { get; internal set; }

        /// <summary>
        /// Bod, ke kterému byla vydána poslední cesta za cílem, nebo nula. Podle
        /// něj se pozná, že se cíl od posledního plánování posunul (přeplánování).
        /// </summary>
        public FixVec2 ChaseGoal { get; private set; }

        /// <summary>
        /// Nejbližší krok, ve kterém se smí znovu naplánovat cesta za cílem
        /// (<see cref="Data.CombatRules.RepathIntervalTicks"/> po posledním plánování).
        /// 0 = hned. Hledání cesty je drahé – bez intervalu by stovky jednotek
        /// honících pohyblivý cíl hledaly cestu každý krok.
        /// </summary>
        public int NextChaseTick { get; private set; }

        /// <summary>True, pokud má jednotka hlídané místo (automatický útok, návrat).</summary>
        public bool HasGuard { get; private set; }

        /// <summary>
        /// Hlídané místo: kde jednotka stála, když si sama našla cíl. Automatický
        /// útok pronásleduje jen cíle do <see cref="Data.CombatRules.AutoChaseDistance"/>
        /// od tohoto místa a pak se sem jednotka vrátí. Nula bez <see cref="HasGuard"/>.
        /// </summary>
        public FixVec2 Guard { get; private set; }

        /// <summary>True, pokud jednotka právě na něco útočí.</summary>
        public bool HasTarget => Mode != AttackMode.None;

        /// <summary>Začne útočit na <paramref name="targetId"/> z důvodu <paramref name="mode"/>.</summary>
        internal void SetTarget(AttackMode mode, EntityId targetId, FixVec2 targetPosition)
        {
            Mode = mode;
            TargetId = targetId;
            TargetLastSeen = targetPosition;
            ChaseGoal = FixVec2.Zero;
            NextChaseTick = 0;
        }

        /// <summary>Zapamatuje si, kam byla vydána cesta za cílem a od kdy se smí plánovat znovu.</summary>
        internal void MarkChaseIssued(FixVec2 goal, int nextChaseTick)
        {
            ChaseGoal = goal;
            NextChaseTick = nextChaseTick;
        }

        /// <summary>Přestane útočit (cíl mrtvý, ztracený, mimo limit). Hlídané místo zůstává.</summary>
        internal void ClearTarget()
        {
            Mode = AttackMode.None;
            TargetId = EntityId.None;
            TargetLastSeen = FixVec2.Zero;
            ChaseGoal = FixVec2.Zero;
            NextChaseTick = 0;
        }

        /// <summary>Nastaví hlídané místo (automatický útok začíná).</summary>
        internal void SetGuard(FixVec2 guard)
        {
            HasGuard = true;
            Guard = guard;
        }

        /// <summary>Zapomene hlídané místo (jednotka je zpět, nebo dostala jiný rozkaz).</summary>
        internal void ClearGuard()
        {
            HasGuard = false;
            Guard = FixVec2.Zero;
        }

        /// <summary>
        /// Příkaz hráče (pohyb, zastavení, těžba, stavba, nový útok) ruší útok
        /// i hlídané místo. Cooldown běží dál – jinak by šlo útočit rychleji
        /// rychlým střídáním příkazů.
        /// </summary>
        internal void ClearOrder()
        {
            ClearTarget();
            ClearGuard();
        }

        /// <summary>Přidá data komponenty do hashe (pořadí jako ve <see cref="WriteTo"/>).</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Hp);
            hasher.Add((int)Mode);
            hasher.Add(TargetId);
            hasher.Add(CooldownLeft);
            hasher.Add(TargetLastSeen);
            hasher.Add(ChaseGoal);
            hasher.Add(NextChaseTick);
            hasher.Add(HasGuard);
            hasher.Add(Guard);
        }

        /// <summary>Zapíše komponentu do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Hp.Raw);
            writer.Write((byte)Mode);
            writer.Write(TargetId.Value);
            writer.Write(CooldownLeft);
            writer.Write(TargetLastSeen.X.Raw);
            writer.Write(TargetLastSeen.Y.Raw);
            writer.Write(ChaseGoal.X.Raw);
            writer.Write(ChaseGoal.Y.Raw);
            writer.Write(NextChaseTick);
            writer.Write(HasGuard);
            writer.Write(Guard.X.Raw);
            writer.Write(Guard.Y.Raw);
        }

        /// <summary>
        /// Načte komponentu ze snapshotu a ověří vnitřní soulad: životy v mezích,
        /// cíl právě tehdy, když jednotka útočí, body na mapě.
        /// </summary>
        /// <param name="reader">Zdroj dat.</param>
        /// <param name="map">Mapa (kontrola bodů).</param>
        /// <param name="maxHp">Maximální životy typu jednotky.</param>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static Combatant ReadFrom(BinaryReader reader, Map map, int maxHp)
        {
            var combatant = new Combatant(maxHp)
            {
                Hp = Fix.FromRaw(reader.ReadInt64()),
            };

            var mode = (AttackMode)reader.ReadByte();
            var target = new EntityId(reader.ReadInt32());
            combatant.CooldownLeft = reader.ReadInt32();
            var lastSeen = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            var chaseGoal = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            int nextChase = reader.ReadInt32();
            bool hasGuard = reader.ReadBoolean();
            var guard = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));

            bool valid = combatant.Hp > Fix.Zero && combatant.Hp <= Fix.FromInt(maxHp)
                && mode <= AttackMode.Auto
                && combatant.CooldownLeft >= 0 && combatant.CooldownLeft <= Data.DataLimits.MaxDurationTicks
                && nextChase >= 0
                && (mode == AttackMode.None
                    ? target == EntityId.None && lastSeen == FixVec2.Zero && chaseGoal == FixVec2.Zero && nextChase == 0
                    : target.IsValid && map.IsInside(lastSeen))
                && (hasGuard ? map.IsInside(guard) : guard == FixVec2.Zero)
                && (mode != AttackMode.Auto || hasGuard);
            if (!valid)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný stav souboje jednotky.");
            }

            combatant.Mode = mode;
            combatant.TargetId = target;
            combatant.TargetLastSeen = lastSeen;
            combatant.ChaseGoal = chaseGoal;
            combatant.NextChaseTick = nextChase;
            combatant.HasGuard = hasGuard;
            combatant.Guard = guard;
            return combatant;
        }
    }
}
