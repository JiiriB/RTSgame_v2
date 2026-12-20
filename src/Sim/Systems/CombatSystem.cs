using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Combat;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Souboj (úkol 5.1): regenerace, automatické vyhledání cíle, pronásledování,
    /// útok s cooldownem, poškození podle tabulky útok × brnění, smrt jednotky
    /// a zničení budovy. Od úkolu 5.2 i schopnosti: mana, cooldowny, aury,
    /// vyhnutí a seslání aktivní schopnosti (<see cref="AbilityEffects"/>). Od úkolu 5.3
    /// útok za pohybu: jednotka s tímto rozkazem hledá cíl i za chůze a po boji
    /// pokračuje k cíli rozkazu. Běží hned po pohybu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Fáze kroku</b> (pořadí je pevné):
    /// 1) regenerace životů a many, odpočet cooldownu útoku i schopností všech
    ///    jednotek – PŘED útoky, aby výsledek nezávisel na tom, kdo je v seznamu dřív;
    /// 2) prostorová mřížka z pozic PO pohybu (hledání cílů, dosah aur);
    /// 2b) aury – léčení jednotek v dosahu (úkol 5.2), před údery: jednotka
    ///    s posledním životem dostane léčení dřív, než ji zasáhne úder;
    /// 3) každá jednotka v pořadí ID: najde / ověří cíl, je-li v dostřelu, zastaví
    ///    a udeří (když jí doběhl cooldown; na jednotku s vyhnutím se hází), nebo
    ///    sešle čekající schopnost; jinak se zařadí k pronásledování;
    /// 4) cesty za cíli – po skupinách se stejným cílem (jeden flow field pro celou
    ///    skupinu místo stovek A*); 4b) návrat k cíli útoku za pohybu – také
    ///    po skupinách (hráč, cílový bod);
    /// 5) smrt: jednotky s životy ≤ 0 zmizí, budovy s životy ≤ 0 se zničí.
    /// </para>
    /// <para>
    /// <b>Současnost útoků.</b> Mrtví se odstraňují až v 5. fázi. Jednotka zasažená
    /// smrtelně ve 3. fázi tak v tomtéž kroku ještě udeří – jako by všichni útočili
    /// současně. Kdyby se mazalo hned, při vzájemném zabití by vždy vyhrála
    /// jednotka s nižším ID (pořadí zpracování), což je nespravedlivé a zneužitelné.
    /// Na již mrtvý cíl se ale znovu neútočí (zbytečně by se plýtvalo údery).
    /// </para>
    /// <para>
    /// <b>Útok a pohyb.</b> Souboj nepohybuje jednotkami sám – pronásledování je
    /// běžný rozkaz k pohybu (<see cref="MoveOrderPlanner"/>), stejný, jaký by vydal
    /// hráč. Jednotka v dostřelu zastaví; pohyb pak řeší jen uhýbání a kolize.
    /// </para>
    /// <para>
    /// DETERMINISMUS: jednotky v pořadí ID, budovy v pořadí ID, skupiny
    /// pronásledování v <see cref="SortedDictionary{TKey, TValue}"/> (seřazené klíče),
    /// vše celočíselně / ve fixed-pointu.
    /// </para>
    /// </remarks>
    public static class CombatSystem
    {
        /// <summary>
        /// O kolik se musí cíl posunout od bodu, ke kterému vede cesta, aby se
        /// cesta naplánovala znovu (1 dlaždice). Menší posuny dohoní rozkaz sám –
        /// jednotka v dostřelu stejně zastaví.
        /// </summary>
        private static readonly Fix ChaseRetargetDistance = Fix.One;

        /// <summary>
        /// Jak blízko hlídaného místa musí jednotka být, aby se tam už nevracela
        /// (½ dlaždice): drobné odsunutí v boji návrat nevyvolá.
        /// </summary>
        private static readonly Fix GuardTolerance = Fix.Half;

        /// <summary>Výsledek ověření cíle v tomto kroku.</summary>
        private enum TargetStatus
        {
            /// <summary>Cíl existuje, je vidět a smí se na něj útočit.</summary>
            Valid,

            /// <summary>Cíl neexistuje, je mrtvý, je spojenec, nebo na něj jednotka útočit nesmí.</summary>
            Gone,

            /// <summary>Jednotka-cíl existuje, ale tým útočníka ji teď nevidí (zmizela v mlze).</summary>
            Hidden,
        }

        /// <summary>
        /// Jeden krok souboje. Volá ho <see cref="Simulation.Step"/> po pohybu
        /// a před těžbou.
        /// </summary>
        public static void Step(World world)
        {
            IReadOnlyList<Entity> entities = world.Entities;

            // 1) Regenerace a cooldown.
            for (int i = 0; i < entities.Count; i++)
            {
                RegenerateAndCool(entities[i]);
            }

            // 2) Mřížka pro hledání cílů (pozice po pohybu).
            BuildGrid(world);

            // 2b) Aury (úkol 5.2).
            AbilityEffects.ApplyAuras(world);

            // 3) Jednotky. Klíč skupiny pronásledování: (cíl, vlastník) – jeden rozkaz
            // smí mít jen jednotky jednoho hráče (hledání cesty plánuje podle znalosti týmu).
            var batches = new PathBatches();
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                if (entity.Combatant != null)
                {
                    StepUnit(world, entity, entity.Combatant, batches);
                }
            }

            // 4) Cesty za cíli.
            foreach (KeyValuePair<long, List<Entity>> chase in batches.Chases)
            {
                IssueChase(world, chase.Value);
            }

            // 4b) Návrat k cíli útoku za pohybu (úkol 5.3): kdo v tomto kroku dobojoval,
            // pokračuje k bodu z příkazu. Jednotky jednoho hráče se stejným cílem dostanou
            // jednu společnou cestu (jeden flow field) – stejně jako pronásledování.
            foreach (KeyValuePair<(int Owner, long X, long Y), List<Entity>> resume in batches.Resumes)
            {
                MoveOrderPlanner.Issue(world, resume.Value, resume.Value[0].Combatant!.AttackMoveGoal);
            }

            // 5) Smrt.
            RemoveDead(world);
        }

        /// <summary>
        /// Je cíl <paramref name="target"/> pro jednotku <paramref name="attacker"/>
        /// v dostřelu? (Pro jednotku i budovu; viz <see cref="CombatGeometry"/>.)
        /// </summary>
        public static bool IsInRange(Entity attacker, Entity target)
        {
            return attacker.UnitType != null && CombatGeometry.IsUnitInRange(attacker, target, attacker.UnitType.AttackRange);
        }

        /// <summary>Je budova v dostřelu jednotky <paramref name="attacker"/>?</summary>
        public static bool IsInRange(Entity attacker, Building target)
        {
            return attacker.UnitType != null
                && CombatGeometry.IsRectInRange(attacker, target.Origin, target.Width, target.Height, attacker.UnitType.AttackRange);
        }

        /// <summary>
        /// Útok na příkaz hráče (<see cref="Commands.AttackCommand"/>): jednotky
        /// <paramref name="units"/> (seřazené podle ID) začnou útočit na
        /// <paramref name="targetId"/>. Kdo je v dostřelu, zastaví; ostatní
        /// dostanou společnou cestu k cíli.
        /// </summary>
        internal static void AssignCommanded(World world, IReadOnlyList<Entity> units, EntityId targetId, FixVec2 targetPosition)
        {
            AssignInternal(world, units, AttackMode.Commanded, Combatant.NoAbility, targetId, targetPosition);
        }

        /// <summary>
        /// Seslání schopnosti na příkaz hráče (<see cref="Commands.UseAbilityCommand"/>,
        /// úkol 5.2): jednotka <paramref name="unit"/> půjde k cíli jako při útoku
        /// a v dosahu schopnosti ji sešle (fáze 3 souboje). Je-li cíl už v dosahu,
        /// zastaví a sešle v tomtéž kroku – seslání má tak jedinou cestu.
        /// </summary>
        internal static void AssignAbility(World world, Entity unit, int abilityIndex, EntityId targetId, FixVec2 targetPosition)
        {
            AssignInternal(world, new[] { unit }, AttackMode.Ability, abilityIndex, targetId, targetPosition);
        }

        /// <summary>Společná část útoku a seslání na příkaz: zruší práci, nastaví cíl, vydá cestu.</summary>
        private static void AssignInternal(World world, IReadOnlyList<Entity> units, AttackMode mode, int abilityIndex, EntityId targetId, FixVec2 targetPosition)
        {
            var chasers = new List<Entity>(units.Count);
            foreach (Entity unit in units)
            {
                // Útok ruší práci stavitele (těžbu, stavbu) i předchozí útok; náklad zůstává.
                unit.Gatherer?.ClearTask();
                unit.Constructor?.ClearTask();
                Combatant combatant = unit.Combatant!;
                combatant.ClearOrder();
                unit.Follow = null;
                if (mode == AttackMode.Ability)
                {
                    combatant.SetAbilityTarget(abilityIndex, targetId, targetPosition);
                }
                else
                {
                    combatant.SetTarget(mode, targetId, targetPosition);
                }

                if (IsTargetInRange(world, unit, targetId, RangeOf(unit, combatant)))
                {
                    unit.Stop();
                }
                else
                {
                    chasers.Add(unit);
                }
            }

            if (chasers.Count > 0)
            {
                IssueChase(world, chasers);
            }
        }

        /// <summary>
        /// Regenerace životů (<c>hp_regen</c> za krok, nejvýš na <c>max_hp</c>) a many
        /// (<c>mana_regen</c>, nejvýš na <c>max_mana</c>), odpočet cooldownu útoku
        /// i všech schopností (úkol 5.2).
        /// </summary>
        private static void RegenerateAndCool(Entity entity)
        {
            Combatant? combatant = entity.Combatant;
            if (combatant == null)
            {
                return;
            }

            if (combatant.CooldownLeft > 0)
            {
                combatant.CooldownLeft--;
            }

            combatant.CoolAbilities();

            UnitDef type = entity.UnitType!;
            Fix maxHp = Fix.FromInt(type.MaxHp);
            if (combatant.Hp < maxHp)
            {
                combatant.Hp = Fix.Min(maxHp, combatant.Hp + type.HpRegen);
            }

            Fix maxMana = Fix.FromInt(type.MaxMana);
            if (combatant.Mana < maxMana)
            {
                combatant.Mana = Fix.Min(maxMana, combatant.Mana + type.ManaRegen);
            }
        }

        /// <summary>Postaví mřížku souboje z aktuálních pozic (index = pořadí v <see cref="World.Entities"/>).</summary>
        private static void BuildGrid(World world)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            NavigationRuntime navigation = world.Navigation;
            navigation.EnsureCombatCapacity(entities.Count);
            FixVec2[] positions = navigation.CombatPositions;
            for (int i = 0; i < entities.Count; i++)
            {
                positions[i] = entities[i].Position;
            }

            navigation.CombatGrid.Build(positions, entities.Count);
        }

        /// <summary>Souboj jedné jednotky (fáze 3).</summary>
        private static void StepUnit(World world, Entity entity, Combatant combatant, PathBatches batches)
        {
            SortedDictionary<long, List<Entity>> chases = batches.Chases;
            UnitDef type = entity.UnitType!;

            // Jednotka zasažená smrtelně v tomto kroku ještě udeří (současnost útoků –
            // i když si cíl teprve vybírá, rozhoduje stav na začátku kroku), ale nic,
            // co by přežilo krok, nezačíná: neplánuje cestu, nereaguje na ztrátu cíle.
            bool dying = combatant.Hp <= Fix.Zero;

            // Cíl bodu shromáždění (úkol 5.4, rozhodnuto 12/2026) má přednost: kdykoli
            // ho tým vidí (budovu zná), jednotka útočí na něj – i když zrovna bojuje
            // s někým jiným. Ostatní nepřátele napadá jen, dokud cíl bodu nevidí.
            if (!dying && combatant.HasAttackMove && combatant.AttackMoveObjective.IsValid
                && combatant.TargetId != combatant.AttackMoveObjective
                && (combatant.Mode == AttackMode.None || combatant.Mode == AttackMode.AttackMove)
                && TryObjective(world, entity, combatant.AttackMoveObjective, out FixVec2 objectivePosition))
            {
                // Hlídané místo jen kvůli úplnosti stavu (režim útoku za pohybu ho má
                // vždy); na cíl bodu se limit pronásledování nevztahuje.
                combatant.SetGuard(entity.Position);
                combatant.SetTarget(AttackMode.AttackMove, combatant.AttackMoveObjective, objectivePosition);
            }

            if (!combatant.HasTarget)
            {
                // Hlídané místo platí, dokud se tam jednotka nevrátí (nebo nezastaví jinde).
                if (combatant.HasGuard && !entity.HasMoveTarget)
                {
                    combatant.ClearGuard();
                }

                // Útok za pohybu končí, když jednotka stojí a s nikým nebojuje – došla
                // do cíle (nebo rozkaz pohybu vzdala). Dál je to obyčejná stojící jednotka.
                if (combatant.HasAttackMove && !entity.HasMoveTarget)
                {
                    combatant.ClearAttackMove();
                }

                if (!CanAutoAcquire(entity, combatant))
                {
                    return;
                }

                // Útok za pohybu: hlídané místo = místo zpozorování (bod na trase, rozhodnuto
                // 12/2026); cíl se hledá v celém dohledu a limit hlídá, jak daleko jednotka
                // od tohoto místa odejde (IsWithinLeash). Stojící jednotka: hlídané místo =
                // stanoviště (jednotka právě uhýbá spojenci), jinak kde stojí; cíl musí být
                // v limitu od něj už při výběru (úkol 5.1, ochrana proti kmitání).
                bool attackMove = combatant.HasAttackMove;
                FixVec2 guard = attackMove ? entity.Position : entity.HasHome ? entity.Home : entity.Position;
                Fix? leash = attackMove ? null : world.Map.Combat.AutoChaseDistance;
                EntityId ignored = attackMove ? combatant.IgnoredTarget : EntityId.None;
                if (!TargetSearch.TryFind(world, entity, guard, leash, ignored, out EntityId found, out FixVec2 foundPosition))
                {
                    return;
                }

                combatant.SetGuard(guard);
                combatant.SetTarget(attackMove ? AttackMode.AttackMove : AttackMode.Auto, found, foundPosition);
            }

            TargetStatus status = Resolve(world, entity, combatant, out Entity? targetUnit, out Building? targetBuilding, out KnownObject? knownBuilding);
            if (status != TargetStatus.Valid)
            {
                if (!dying)
                {
                    OnTargetLost(world, entity, combatant, status, batches);
                }

                return;
            }

            // Automatický útok: cíl utekl za limit od hlídaného místa → nechat ho být.
            // Útok za pohybu: jednotka by odešla za limit od místa zpozorování → cíl pustit
            // a do konce rozkazu ho přeskakovat (pokud sám neútočí na náš tým).
            if ((combatant.Mode == AttackMode.Auto
                    || (combatant.Mode == AttackMode.AttackMove && combatant.TargetId != combatant.AttackMoveObjective))
                && !IsWithinLeash(world, entity, combatant, targetUnit, knownBuilding))
            {
                if (!dying)
                {
                    if (combatant.Mode == AttackMode.AttackMove)
                    {
                        combatant.IgnoreTarget(combatant.TargetId);
                    }

                    OnTargetLost(world, entity, combatant, TargetStatus.Gone, batches);
                }

                return;
            }

            Fix range = RangeOf(entity, combatant);
            bool inRange = targetUnit != null
                ? CombatGeometry.IsUnitInRange(entity, targetUnit, range)
                : CombatGeometry.IsRectInRange(entity, knownBuilding!.Origin, knownBuilding.Width, knownBuilding.Height, range);

            if (inRange)
            {
                // V dostřelu se nehýbe – pokračující rozkaz by ho tlačil do cíle.
                if (entity.HasMoveTarget)
                {
                    entity.Stop();
                }

                // Seslání schopnosti (úkol 5.2): cíl schopnosti je vždy jednotka (Resolve).
                // Sesílá i jednotka zasažená v tomto kroku – současnost jako u úderů.
                if (combatant.Mode == AttackMode.Ability)
                {
                    AbilityEffects.Cast(world, entity, targetUnit!);
                    return;
                }

                if (combatant.CooldownLeft == 0)
                {
                    // Budova v mlze (znalost ji drží, skutečnost ještě neověřená) se nebije.
                    if (targetUnit != null)
                    {
                        Strike(world, entity, targetUnit);
                        combatant.CooldownLeft = type.AttackCooldown;
                    }
                    else if (targetBuilding != null)
                    {
                        Strike(world, type, targetBuilding);
                        combatant.CooldownLeft = type.AttackCooldown;
                    }
                }

                return;
            }

            if (dying)
            {
                return;
            }

            // Mimo dostřel: pronásledovat. Nová cesta jen po intervalu a jen když
            // jednotka stojí nebo cíl od posledního plánování popošel.
            bool needsPath = !entity.HasMoveTarget
                || !CombatGeometry.IsWithin(combatant.ChaseGoal, combatant.TargetLastSeen, ChaseRetargetDistance);
            if (needsPath && world.CurrentTick >= combatant.NextChaseTick)
            {
                long key = ((long)combatant.TargetId.Value << 8) | (uint)entity.OwnerId;
                if (!chases.TryGetValue(key, out List<Entity>? group))
                {
                    group = new List<Entity>();
                    chases.Add(key, group);
                }

                group.Add(entity);
            }
        }

        /// <summary>
        /// Smí si jednotka sama najít cíl? Jednotka s útokem (poškození &gt; 0) bez cíle:
        /// <list type="bullet">
        /// <item>s rozkazem útoku za pohybu (úkol 5.3) vždy – i za chůze a i stavitel
        /// (útok za pohybu je příkaz hráče k útoku, rozhodnuto 12/2026);</item>
        /// <item>bez něj jen stojící bojová jednotka: stavitelé sami neútočí (útočí jen
        /// na příkaz, úkol 5.1), jdoucí jednotka s obyčejným rozkazem pohybu nikdy
        /// (pravidlo 4.5a – pohyb bez útoku).</item>
        /// </list>
        /// Jednotky bez útoku při útoku za pohybu jen jdou. Jednotka, která následuje
        /// spřátelenou jednotku (úkol 5.5), si cíl nehledá nikdy – ani za chůze, ani
        /// když u cíle stojí (upřednostňuje pohyb k cíli).
        /// </summary>
        private static bool CanAutoAcquire(Entity entity, Combatant combatant)
        {
            UnitDef type = entity.UnitType!;
            if (combatant.Mode != AttackMode.None || type.Damage <= 0 || entity.Follow != null)
            {
                return false;
            }

            if (combatant.HasAttackMove)
            {
                return true;
            }

            return !entity.HasMoveTarget && type.Role != UnitRole.Builder;
        }



        /// <summary>
        /// Ověří cíl jednotky. Jednotka-cíl: existuje, žije, je nepřítel, smí se na ni
        /// útočit a tým útočníka ji VIDÍ. Budova-cíl: řídí se ZNALOSTÍ týmu – budova
        /// v mlze, kterou tým zná, je platný cíl (jednotky k ní jdou); zda doopravdy
        /// stojí, se zjistí, až místo uvidí. Jinak by zastavení jednotek v mlze
        /// prozradilo, že budova zmizela.
        /// </summary>
        private static TargetStatus Resolve(World world, Entity entity, Combatant combatant, out Entity? targetUnit, out Building? targetBuilding, out KnownObject? knownBuilding)
        {
            targetUnit = null;
            targetBuilding = null;
            knownBuilding = null;
            int team = world.TeamOf(entity.OwnerId);

            bool ability = combatant.Mode == AttackMode.Ability;
            if (world.TryGetEntity(combatant.TargetId, out Entity? unit))
            {
                // Schopnost míří podle pravidla pro útok na dálku (úkol 5.2), běžný útok podle typu jednotky.
                bool allowed = ability ? TargetRules.CanAbilityTargetUnit(world.Map, entity, unit) : TargetRules.CanTargetUnit(world.Map, entity, unit);
                if (unit.Combatant == null || unit.Combatant.Hp <= Fix.Zero
                    || world.AreAllies(entity.OwnerId, unit.OwnerId)
                    || !allowed)
                {
                    return TargetStatus.Gone;
                }

                if (!TargetSearch.IsVisibleTo(world, team, unit))
                {
                    return TargetStatus.Hidden;
                }

                targetUnit = unit;
                combatant.TargetLastSeen = unit.Position;
                return TargetStatus.Valid;
            }

            // Schopnost na cíl míří jen na jednotky – budova (ani zničená jednotka) cílem není.
            if (ability)
            {
                return TargetStatus.Gone;
            }

            KnownObject? known = world.Fog.GetKnowledge(team).Find(combatant.TargetId);
            if (known == null || known.Kind != KnownObjectKind.Building
                || (known.OwnerId != KnownObject.NoOwner && world.AreAllies(entity.OwnerId, known.OwnerId))
                || !TargetRules.CanTargetBuilding(world.Map, entity))
            {
                return TargetStatus.Gone;
            }

            knownBuilding = known;
            combatant.TargetLastSeen = CombatGeometry.RectCenter(known.Origin, known.Width, known.Height);

            // Skutečná budova jen tehdy, když ji tým vidí (pak znalost = skutečnost).
            if (world.TryGetBuilding(combatant.TargetId, out Building? building) && building.IsPlaced
                && world.IsAnyTileVisible(team, building.Origin, building.Width, building.Height))
            {
                targetBuilding = building;
            }

            return TargetStatus.Valid;
        }

        /// <summary>
        /// Platí limit pronásledování?
        /// <list type="bullet">
        /// <item>Automatický útok: CÍL je nejvýš <see cref="CombatRules.AutoChaseDistance"/>
        /// od hlídaného místa (jednotka brání své místo).</item>
        /// <item>Útok za pohybu (úkol 5.3): JEDNOTKA je nejvýš
        /// <see cref="CombatRules.AttackMoveChaseDistance"/> od místa zpozorování – limit
        /// hlídá, jak daleko se odchýlí od trasy. Kdyby se měřil cíl, nepřítel na hranici
        /// dohledu (dál než limit) by nešel napadnout vůbec.</item>
        /// </list>
        /// </summary>
        private static bool IsWithinLeash(World world, Entity entity, Combatant combatant, Entity? targetUnit, KnownObject? knownBuilding)
        {
            if (combatant.Mode == AttackMode.AttackMove)
            {
                return CombatGeometry.IsWithin(combatant.Guard, entity.Position, world.Map.Combat.AttackMoveChaseDistance);
            }

            Fix leash = world.Map.Combat.AutoChaseDistance;
            if (targetUnit != null)
            {
                return CombatGeometry.IsWithin(combatant.Guard, targetUnit.Position, leash);
            }

            return CombatGeometry.DistanceSquaredToRectRaw(combatant.Guard, knownBuilding!.Origin, knownBuilding.Width, knownBuilding.Height)
                <= leash.Raw * leash.Raw;
        }

        /// <summary>
        /// Cíl zemřel, zmizel z dohledu nebo utekl za limit.
        /// Na příkaz hráče: cíl v mlze → dojde na místo, kde ho tým viděl naposledy
        /// (PROVIZORNÍ), mrtvý → zastaví a pak si jako stojící jednotka sám najde další.
        /// Automatický útok: zkusí jiný cíl v limitu od hlídaného místa, jinak se tam vrátí.
        /// Útok za pohybu (úkol 5.3): pokračuje k cíli rozkazu – i když cíl jen zmizel
        /// v mlze (zadání: „po zničení cíle nebo jeho ztrátě z dohledu pokračuje
        /// k původnímu cíli“). Další nepřítel v dohledu si ho za chůze najde sám
        /// (od příštího kroku, s novým místem zpozorování).
        /// </summary>
        private static void OnTargetLost(World world, Entity entity, Combatant combatant, TargetStatus status, PathBatches batches)
        {
            AttackMode mode = combatant.Mode;
            EntityId lostId = combatant.TargetId;
            FixVec2 lastSeen = combatant.TargetLastSeen;
            int abilityIndex = combatant.PendingAbility;
            combatant.ClearTarget();

            // Seslání schopnosti (úkol 5.2, PROVIZORNÍ): cíl zemřel nebo zmizel v mlze →
            // seslání se zruší a jednotka zastaví; nic se neodečetlo (platí se až při seslání).
            if (mode == AttackMode.Ability)
            {
                if (entity.HasMoveTarget)
                {
                    entity.Stop();
                }

                string name = entity.UnitType!.AbilityDefs[abilityIndex].Name;
                world.Notify(entity.OwnerId, NotificationKind.AbilityCancelled, entity.Id, name + " nebyla seslána: cíl zmizel.");
                return;
            }

            if (mode == AttackMode.Commanded)
            {
                if (status == TargetStatus.Hidden)
                {
                    MoveOrderPlanner.Issue(world, new[] { entity }, lastSeen);
                }
                else if (entity.HasMoveTarget)
                {
                    entity.Stop();
                }

                return;
            }

            if (mode == AttackMode.AttackMove)
            {
                // Cíl bodu shromáždění (úkol 5.4): zmizel v mlze → jít na místo, kde ho tým
                // viděl naposledy (uvidí-li ho cestou znovu, zaútočí); zničen → bod na zemi
                // v jeho místě – dojít tam a podle pravidel útoku za pohybu zůstat stát.
                if (lostId == combatant.AttackMoveObjective)
                {
                    if (status != TargetStatus.Hidden)
                    {
                        combatant.ClearAttackMoveObjective();
                    }

                    combatant.SetAttackMoveGoal(lastSeen);
                }

                // Pokračovat k cíli rozkazu: cestu vydá fáze 4b pro všechny najednou.
                combatant.ClearGuard();
                batches.AddResume(entity);
                return;
            }

            if (TargetSearch.TryFind(world, entity, combatant.Guard, world.Map.Combat.AutoChaseDistance, EntityId.None, out EntityId next, out FixVec2 nextPosition))
            {
                combatant.SetTarget(AttackMode.Auto, next, nextPosition);
                return;
            }

            if (!CombatGeometry.IsWithin(entity.Position, combatant.Guard, GuardTolerance))
            {
                MoveOrderPlanner.Issue(world, new[] { entity }, combatant.Guard);
            }
            else if (entity.HasMoveTarget)
            {
                entity.Stop();
            }
        }

        /// <summary>
        /// Je cíl bodu shromáždění <paramref name="objective"/> právě platný cíl útoku
        /// jednotky? Jednotka: žije, je nepřítel, smí se na ni útočit a tým ji VIDÍ.
        /// Budova: tým ji ZNÁ (i v mlze – jako u <c>AttackCommand</c>), je nepřátelská
        /// a jednotka smí útočit na budovy. Vrací i polohu cíle.
        /// </summary>
        private static bool TryObjective(World world, Entity entity, EntityId objective, out FixVec2 position)
        {
            position = FixVec2.Zero;
            int team = world.TeamOf(entity.OwnerId);
            if (world.TryGetEntity(objective, out Entity? unit))
            {
                if (unit.Combatant == null || unit.Combatant.Hp <= Fix.Zero
                    || world.AreAllies(entity.OwnerId, unit.OwnerId)
                    || !TargetRules.CanTargetUnit(world.Map, entity, unit)
                    || !TargetSearch.IsVisibleTo(world, team, unit))
                {
                    return false;
                }

                position = unit.Position;
                return true;
            }

            KnownObject? known = world.Fog.GetKnowledge(team).Find(objective);
            if (known == null || known.Kind != KnownObjectKind.Building
                || (known.OwnerId != KnownObject.NoOwner && world.AreAllies(entity.OwnerId, known.OwnerId))
                || !TargetRules.CanTargetBuilding(world.Map, entity))
            {
                return false;
            }

            position = CombatGeometry.RectCenter(known.Origin, known.Width, known.Height);
            return true;
        }

        /// <summary>
        /// Cesty k vydání na konci fáze 3, sesbírané po skupinách: pronásledování
        /// (klíč = cíl a vlastník) a návrat k cíli útoku za pohybu (klíč = vlastník
        /// a cílový bod). DETERMINISMUS: <see cref="SortedDictionary{TKey, TValue}"/>
        /// prochází klíče seřazené (n-tice se porovnávají po složkách) a jednotky
        /// v seznamech jsou v pořadí ID, protože se přidávají v pořadí zpracování.
        /// </summary>
        private sealed class PathBatches
        {
            /// <summary>Skupiny pronásledování.</summary>
            public SortedDictionary<long, List<Entity>> Chases { get; } = new SortedDictionary<long, List<Entity>>();

            /// <summary>Skupiny návratu k cíli útoku za pohybu.</summary>
            public SortedDictionary<(int Owner, long X, long Y), List<Entity>> Resumes { get; } = new SortedDictionary<(int Owner, long X, long Y), List<Entity>>();

            /// <summary>Zařadí jednotku k návratu k jejímu cíli útoku za pohybu.</summary>
            public void AddResume(Entity entity)
            {
                FixVec2 goal = entity.Combatant!.AttackMoveGoal;
                var key = (entity.OwnerId, goal.X.Raw, goal.Y.Raw);
                if (!Resumes.TryGetValue(key, out List<Entity>? group))
                {
                    group = new List<Entity>();
                    Resumes.Add(key, group);
                }

                group.Add(entity);
            }
        }

        /// <summary>
        /// Vydá skupině jednotek se stejným cílem jednu cestu k cíli (jako hráčův
        /// rozkaz k pohybu – velká skupina dostane společný flow field) a zapamatuje
        /// si, kam a kdy, kvůli intervalu přeplánování.
        /// </summary>
        private static void IssueChase(World world, List<Entity> units)
        {
            FixVec2 goal = units[0].Combatant!.TargetLastSeen;
            MoveOrderPlanner.Issue(world, units, goal);
            int next = world.CurrentTick + world.Map.Combat.RepathIntervalTicks;
            foreach (Entity unit in units)
            {
                unit.Combatant!.MarkChaseIssued(goal, next);
            }
        }

        /// <summary>
        /// Úder na jednotku: odečte poškození podle tabulky útok × brnění. Má-li cíl
        /// schopnost „Vyhnutí“, nejdřív se hodí, zda útok mine (úkol 5.2) – pak cíl
        /// neztratí nic a oba hráči dostanou hlášku pro efekt „minul“. Cooldown
        /// útočníka běží i po minutí (útok proběhl, jen netrefil).
        /// </summary>
        private static void Strike(World world, Entity attacker, Entity target)
        {
            if (AbilityEffects.RollEvade(world, target))
            {
                world.Notify(target.OwnerId, NotificationKind.AttackEvaded, target.Id, "Útok minul.");
                if (attacker.OwnerId != target.OwnerId)
                {
                    world.Notify(attacker.OwnerId, NotificationKind.AttackEvaded, target.Id, "Útok minul.");
                }

                return;
            }

            UnitDef type = attacker.UnitType!;
            UnitDef defender = target.UnitType!;
            DealDamage(target, world.Map.Combat.ComputeDamage(type.Damage, type.DamageType, defender.Armor, defender.ArmorType));
        }

        /// <summary>
        /// Jediná cesta poškození jednotky (údery, schopnosti; úkol 5.2): odečte celé
        /// poškození od životů. Pod nulu se smí – jednotka zemře na konci kroku.
        /// </summary>
        internal static void DealDamage(Entity target, int damage)
        {
            target.Combatant!.Hp -= Fix.FromInt(damage);
        }

        /// <summary>
        /// Dosah, který pro jednotku platí: při seslání schopnosti dosah schopnosti,
        /// jinak dostřel běžného útoku. Obojí se měří od okraje k okraji.
        /// </summary>
        private static Fix RangeOf(Entity unit, Combatant combatant)
        {
            return combatant.Mode == AttackMode.Ability
                ? unit.UnitType!.AbilityDefs[combatant.PendingAbility].Range
                : unit.UnitType!.AttackRange;
        }

        /// <summary>Úder na budovu: spočítá poškození a předá ho <see cref="DealDamage(Building, int)"/>.</summary>
        private static void Strike(World world, UnitDef attacker, Building target)
        {
            DealDamage(target, world.Map.Combat.ComputeDamage(attacker.Damage, attacker.DamageType, target.Type.Armor, target.Type.ArmorType));
        }

        /// <summary>
        /// Jediná cesta poškození budovy: přičte utržené poškození (nejvýš <c>max_hp</c> –
        /// víc nemá smysl a nepřeteče). Budovy se nevyhýbají.
        /// </summary>
        internal static void DealDamage(Building target, int damage)
        {
            target.DamageTaken = (int)System.Math.Min((long)target.DamageTaken + damage, target.Type.MaxHp);
        }

        /// <summary>Je cíl s ID <paramref name="targetId"/> (jednotka nebo budova podle znalosti) v dosahu <paramref name="range"/>?</summary>
        private static bool IsTargetInRange(World world, Entity unit, EntityId targetId, Fix range)
        {
            if (world.TryGetEntity(targetId, out Entity? target))
            {
                return CombatGeometry.IsUnitInRange(unit, target, range);
            }

            KnownObject? known = world.Fog.GetKnowledge(world.TeamOf(unit.OwnerId)).Find(targetId);
            return known != null
                && CombatGeometry.IsRectInRange(unit, known.Origin, known.Width, known.Height, range);
        }

        /// <summary>
        /// Fáze 5: jednotky s životy ≤ 0 zmizí, budovy s životy ≤ 0 se zničí
        /// (<see cref="World.DestroyBuilding"/> – fronta výroby se vrátí, stavitelé
        /// rozestavěné budovy zůstanou stát) a vlastník dostane hlášku.
        /// </summary>
        private static void RemoveDead(World world)
        {
            world.RemoveEntities(entity => entity.Combatant != null && entity.Combatant.Hp <= Fix.Zero);

            CombatRules rules = world.Map.Combat;
            List<Building>? destroyed = null;
            foreach (Building building in world.Buildings)
            {
                if (building.IsPlaced && building.DamageTaken > 0 && building.GetHp(rules) <= 0)
                {
                    (destroyed ??= new List<Building>()).Add(building);
                }
            }

            if (destroyed == null)
            {
                return;
            }

            // DETERMINISMUS: v pořadí ID (seznam budov je seřazený).
            foreach (Building building in destroyed)
            {
                world.DestroyBuilding(building.Id);
                world.Notify(building.OwnerId, NotificationKind.BuildingDestroyed, "Budova byla zničena: " + building.Type.Name + ".");
            }
        }
    }
}
