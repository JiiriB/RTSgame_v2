using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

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
    /// <para>
    /// <b>Schopnosti (úkol 5.2)</b> – stav patří sem, protože schopnosti jsou
    /// součást souboje: mana (<see cref="Mana"/>), cooldown každé schopnosti
    /// (<see cref="AbilityCooldowns"/>, index = pořadí v <c>abilities</c> typu),
    /// rozpracované léčení každou aurou (<see cref="AuraProgress"/>, index =
    /// <see cref="Map.AuraAbilities"/>) a čekající seslání (<see cref="PendingAbility"/>).
    /// Pole mají pevnou délku danou daty – snapshot ji kontroluje.
    /// </para>
    /// </remarks>
    public sealed class Combatant
    {
        /// <summary>Žádné čekající seslání (<see cref="PendingAbility"/>).</summary>
        public const int NoAbility = -1;

        /// <summary>Cooldown každé schopnosti typu jednotky (kroky do připravenosti).</summary>
        private readonly int[] abilityCooldowns;

        /// <summary>Rozpracované léčení každou aurou mapy (kroky v dosahu od posledního léčení).</summary>
        private readonly int[] auraProgress;

        /// <summary>
        /// Vytvoří komponentu jednotky typu <paramref name="type"/> s plnými životy,
        /// počáteční manou <paramref name="startingMana"/> a se všemi schopnostmi
        /// připravenými. Volá jen <see cref="World"/>.
        /// </summary>
        /// <param name="type">Typ jednotky.</param>
        /// <param name="auraCount">Počet druhů aur na mapě (<see cref="Map.AuraAbilities"/>).</param>
        /// <param name="startingMana">Počáteční mana (<see cref="CombatRules.StartingMana"/>, rozhodnuto 12/2026: 50 % zaokrouhleno dolů).</param>
        internal Combatant(UnitDef type, int auraCount, int startingMana)
        {
            Hp = Fix.FromInt(type.MaxHp);
            Mana = Fix.FromInt(startingMana);
            abilityCooldowns = new int[type.AbilityDefs.Count];
            auraProgress = new int[auraCount];
            PendingAbility = NoAbility;
        }

        /// <summary>
        /// Aktuální mana (0 ≤ Mana ≤ <c>max_mana</c>, úkol 5.2). <see cref="Fix"/> jako
        /// životy – <c>mana_regen</c> může být zlomek za krok. Cena schopnosti je celá.
        /// </summary>
        public Fix Mana { get; internal set; }

        /// <summary>
        /// Kolik kroků zbývá, než bude schopnost s daným indexem (pořadí v <c>abilities</c>
        /// typu jednotky) znovu připravená; 0 = připravená. Odpočítává se v souboji ve fázi
        /// „regenerace a cooldowny“ (úkol 5.2).
        /// </summary>
        public IReadOnlyList<int> AbilityCooldowns => abilityCooldowns;

        /// <summary>
        /// Rozpracované léčení aurou (úkol 5.2): pro každou auru mapy
        /// (<see cref="Map.AuraAbilities"/>) počet kroků, které jednotka v kuse strávila
        /// v jejím dosahu od posledního vyléčení. Při dosažení <c>interval</c> se jednotka
        /// vyléčí a počítadlo začne od nuly; mimo dosah se vynuluje.
        /// </summary>
        public IReadOnlyList<int> AuraProgress => auraProgress;

        /// <summary>
        /// Schopnost čekající na seslání (index v <c>abilities</c> typu), nebo
        /// <see cref="NoAbility"/>. Nastavená právě tehdy, když <see cref="Mode"/> je
        /// <see cref="AttackMode.Ability"/> – cíl je pak <see cref="TargetId"/>.
        /// </summary>
        public int PendingAbility { get; private set; }

        /// <summary>Nastaví cooldown schopnosti s indexem <paramref name="index"/> (po seslání).</summary>
        internal void SetAbilityCooldown(int index, int ticks) => abilityCooldowns[index] = ticks;

        /// <summary>Nastaví rozpracované léčení aurou s indexem <paramref name="auraIndex"/>.</summary>
        internal void SetAuraProgress(int auraIndex, int ticks) => auraProgress[auraIndex] = ticks;

        /// <summary>Odečte jeden krok ze všech běžících cooldownů schopností.</summary>
        internal void CoolAbilities()
        {
            for (int i = 0; i < abilityCooldowns.Length; i++)
            {
                if (abilityCooldowns[i] > 0)
                {
                    abilityCooldowns[i]--;
                }
            }
        }

        /// <summary>Začne sesílat schopnost <paramref name="abilityIndex"/> na cíl <paramref name="targetId"/>.</summary>
        internal void SetAbilityTarget(int abilityIndex, EntityId targetId, FixVec2 targetPosition)
        {
            SetTarget(AttackMode.Ability, targetId, targetPosition);
            PendingAbility = abilityIndex;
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

        /// <summary>
        /// True, pokud jednotka plní rozkaz útoku za pohybu (úkol 5.3): jde k
        /// <see cref="AttackMoveGoal"/> a cestou napadá nepřátele. Rozkaz trvá, dokud
        /// jednotka nedojde (nezastaví bez cíle), nebo nedostane jiný příkaz.
        /// </summary>
        public bool HasAttackMove { get; private set; }

        /// <summary>Cílový bod útoku za pohybu (bod z příkazu), nebo nula bez <see cref="HasAttackMove"/>.</summary>
        public FixVec2 AttackMoveGoal { get; private set; }

        /// <summary>
        /// Cíl, který jednotka při útoku za pohybu pustila kvůli limitu pronásledování,
        /// nebo <see cref="EntityId.None"/>. Do konce rozkazu ho při výběru cíle přeskakuje
        /// (pokud sám neútočí na její tým) – jinak by se za ním hned znovu rozběhla
        /// a „kmitala“ mezi trasou a cílem.
        /// </summary>
        public EntityId IgnoredTarget { get; private set; }

        /// <summary>
        /// Cíl bodu shromáždění (úkol 5.4): nepřátelská jednotka nebo budova, ke které
        /// jednotka při útoku za pohybu jde, nebo <see cref="EntityId.None"/>. Má
        /// přednost před ostatními nepřáteli, kdykoli ho tým vidí (budovu zná) –
        /// rozhodnuto 12/2026; nevztahuje se na něj limit pronásledování.
        /// </summary>
        public EntityId AttackMoveObjective { get; private set; }

        /// <summary>Zapamatuje si cíl puštěný kvůli limitu pronásledování (útok za pohybu).</summary>
        internal void IgnoreTarget(EntityId targetId) => IgnoredTarget = targetId;

        /// <summary>
        /// Začne útok za pohybu k bodu <paramref name="goal"/>, volitelně s cílem
        /// bodu shromáždění <paramref name="objective"/> (úkol 5.4).
        /// </summary>
        internal void SetAttackMove(FixVec2 goal, EntityId objective = default)
        {
            HasAttackMove = true;
            AttackMoveGoal = goal;
            AttackMoveObjective = objective;
        }

        /// <summary>Změní cílový bod běžícího útoku za pohybu (poslední známé místo cíle bodu shromáždění).</summary>
        internal void SetAttackMoveGoal(FixVec2 goal) => AttackMoveGoal = goal;

        /// <summary>Zapomene cíl bodu shromáždění (byl zničen) – dál je to obyčejný útok za pohybu.</summary>
        internal void ClearAttackMoveObjective() => AttackMoveObjective = EntityId.None;

        /// <summary>Ukončí útok za pohybu (jednotka došla, nebo dostala jiný příkaz).</summary>
        internal void ClearAttackMove()
        {
            HasAttackMove = false;
            AttackMoveGoal = FixVec2.Zero;
            IgnoredTarget = EntityId.None;
            AttackMoveObjective = EntityId.None;
        }

        /// <summary>Začne útočit na <paramref name="targetId"/> z důvodu <paramref name="mode"/>.</summary>
        internal void SetTarget(AttackMode mode, EntityId targetId, FixVec2 targetPosition)
        {
            Mode = mode;
            PendingAbility = NoAbility;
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

        /// <summary>Přestane útočit / sesílat (cíl mrtvý, ztracený, mimo limit, schopnost seslaná). Hlídané místo zůstává.</summary>
        internal void ClearTarget()
        {
            Mode = AttackMode.None;
            PendingAbility = NoAbility;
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
            ClearAttackMove();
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
            hasher.Add(Mana);
            hasher.Add(PendingAbility);
            hasher.Add(HasAttackMove);
            hasher.Add(AttackMoveGoal);
            hasher.Add(IgnoredTarget);
            hasher.Add(AttackMoveObjective);
            hasher.Add(abilityCooldowns.Length);
            foreach (int cooldown in abilityCooldowns)
            {
                hasher.Add(cooldown);
            }

            hasher.Add(auraProgress.Length);
            foreach (int progress in auraProgress)
            {
                hasher.Add(progress);
            }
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
            writer.Write(Mana.Raw);
            writer.Write(PendingAbility);
            writer.Write(HasAttackMove);
            writer.Write(AttackMoveGoal.X.Raw);
            writer.Write(AttackMoveGoal.Y.Raw);
            writer.Write(IgnoredTarget.Value);
            writer.Write(AttackMoveObjective.Value);
            writer.Write(abilityCooldowns.Length);
            foreach (int cooldown in abilityCooldowns)
            {
                writer.Write(cooldown);
            }

            writer.Write(auraProgress.Length);
            foreach (int progress in auraProgress)
            {
                writer.Write(progress);
            }
        }

        /// <summary>
        /// Načte komponentu ze snapshotu a ověří vnitřní soulad: životy a mana v mezích,
        /// cíl právě tehdy, když jednotka útočí, body na mapě, délky polí schopností
        /// a aur podle dat, čekající seslání jen u aktivní schopnosti.
        /// </summary>
        /// <param name="reader">Zdroj dat.</param>
        /// <param name="map">Mapa (kontrola bodů, seznam aur).</param>
        /// <param name="type">Typ jednotky (životy, mana, schopnosti).</param>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static Combatant ReadFrom(BinaryReader reader, Map map, UnitDef type)
        {
            int maxHp = type.MaxHp;
            // Mana se přepíše hodnotou ze snapshotu – počáteční hodnota tu nehraje roli.
            var combatant = new Combatant(type, map.AuraAbilities.Count, 0)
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
            combatant.Mana = Fix.FromRaw(reader.ReadInt64());
            int pending = reader.ReadInt32();
            bool hasAttackMove = reader.ReadBoolean();
            var attackMoveGoal = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            var ignored = new EntityId(reader.ReadInt32());
            var objective = new EntityId(reader.ReadInt32());
            ReadCounters(reader, combatant.abilityCooldowns, i => Data.DataLimits.MaxDurationTicks);
            ReadCounters(reader, combatant.auraProgress, i => AuraInterval(map.AuraAbilities[i]) - 1);

            bool validAbility = mode == AttackMode.Ability
                ? pending >= 0 && pending < type.AbilityDefs.Count && type.AbilityDefs[pending].Type == AbilityType.Active
                : pending == NoAbility;
            bool valid = combatant.Hp > Fix.Zero && combatant.Hp <= Fix.FromInt(maxHp)
                && combatant.Mana >= Fix.Zero && combatant.Mana <= Fix.FromInt(type.MaxMana)
                && validAbility
                && mode <= AttackMode.AttackMove
                && (hasAttackMove
                    ? map.IsInside(attackMoveGoal) && ignored.Value >= 0 && objective.Value >= 0
                    : attackMoveGoal == FixVec2.Zero && ignored == EntityId.None && objective == EntityId.None)
                && (mode != AttackMode.AttackMove || (hasAttackMove && hasGuard))
                && combatant.CooldownLeft >= 0 && combatant.CooldownLeft <= Data.DataLimits.MaxDurationTicks
                && nextChase >= 0
                && (mode == AttackMode.None
                    ? target == EntityId.None && lastSeen == FixVec2.Zero && chaseGoal == FixVec2.Zero && nextChase == 0
                    : target.IsValid && map.IsInside(lastSeen))
                && (hasGuard ? map.IsInside(guard) : guard == FixVec2.Zero)
                && (mode != AttackMode.Auto || hasGuard)
                && (mode != AttackMode.Ability || !hasGuard);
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
            combatant.PendingAbility = pending;
            combatant.HasAttackMove = hasAttackMove;
            combatant.AttackMoveGoal = attackMoveGoal;
            combatant.IgnoredTarget = ignored;
            combatant.AttackMoveObjective = objective;
            return combatant;
        }

        /// <summary>Interval léčení aury (jediný efekt <c>heal</c>; validace dat to zaručuje).</summary>
        internal static int AuraInterval(AbilityDef aura) => aura.Effects[0].Interval;

        /// <summary>
        /// Načte pole počítadel ze snapshotu: délka musí odpovídat datům a každá hodnota
        /// být v ⟨0; <paramref name="maxOf"/>(i)⟩.
        /// </summary>
        private static void ReadCounters(BinaryReader reader, int[] target, Func<int, int> maxOf)
        {
            int length = reader.ReadInt32();
            if (length != target.Length)
            {
                throw new InvalidDataException("Snapshot: počet schopností nebo aur jednotky neodpovídá datům.");
            }

            for (int i = 0; i < length; i++)
            {
                int value = reader.ReadInt32();
                if (value < 0 || value > maxOf(i))
                {
                    throw new InvalidDataException("Snapshot obsahuje neplatný cooldown schopnosti nebo průběh léčení aurou.");
                }

                target[i] = value;
            }
        }
    }
}
