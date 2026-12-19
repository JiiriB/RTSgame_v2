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
    /// a zničení budovy. Běží hned po pohybu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Fáze kroku</b> (pořadí je pevné):
    /// 1) regenerace a odpočet cooldownu všech jednotek – PŘED útoky, aby výsledek
    ///    nezávisel na tom, kdo je v seznamu dřív;
    /// 2) prostorová mřížka z pozic PO pohybu (hledání cílů);
    /// 3) každá jednotka v pořadí ID: najde / ověří cíl, je-li v dostřelu, zastaví
    ///    a udeří (když jí doběhl cooldown), jinak se zařadí k pronásledování;
    /// 4) cesty za cíli – po skupinách se stejným cílem (jeden flow field pro celou
    ///    skupinu místo stovek A*);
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

            // 3) Jednotky. Klíč skupiny pronásledování: (cíl, vlastník) – jeden rozkaz
            // smí mít jen jednotky jednoho hráče (hledání cesty plánuje podle znalosti týmu).
            var chases = new SortedDictionary<long, List<Entity>>();
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                if (entity.Combatant != null)
                {
                    StepUnit(world, entity, entity.Combatant, chases);
                }
            }

            // 4) Cesty za cíli.
            foreach (KeyValuePair<long, List<Entity>> chase in chases)
            {
                IssueChase(world, chase.Value);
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
            var chasers = new List<Entity>(units.Count);
            foreach (Entity unit in units)
            {
                // Útok ruší práci stavitele (těžbu, stavbu) i předchozí útok; náklad zůstává.
                unit.Gatherer?.ClearTask();
                unit.Constructor?.ClearTask();
                Combatant combatant = unit.Combatant!;
                combatant.ClearOrder();
                combatant.SetTarget(AttackMode.Commanded, targetId, targetPosition);
                if (IsTargetInRange(world, unit, targetId))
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

        /// <summary>Regenerace životů (<c>hp_regen</c> za krok, nejvýš na <c>max_hp</c>) a odpočet cooldownu.</summary>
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

            Fix maxHp = Fix.FromInt(entity.UnitType!.MaxHp);
            if (combatant.Hp < maxHp)
            {
                combatant.Hp = Fix.Min(maxHp, combatant.Hp + entity.UnitType.HpRegen);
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
        private static void StepUnit(World world, Entity entity, Combatant combatant, SortedDictionary<long, List<Entity>> chases)
        {
            UnitDef type = entity.UnitType!;

            // Jednotka zasažená smrtelně v tomto kroku ještě udeří (současnost útoků –
            // i když si cíl teprve vybírá, rozhoduje stav na začátku kroku), ale nic,
            // co by přežilo krok, nezačíná: neplánuje cestu, nereaguje na ztrátu cíle.
            bool dying = combatant.Hp <= Fix.Zero;

            if (!combatant.HasTarget)
            {
                // Hlídané místo platí, dokud se tam jednotka nevrátí (nebo nezastaví jinde).
                if (combatant.HasGuard && !entity.HasMoveTarget)
                {
                    combatant.ClearGuard();
                }

                if (!CanAutoAcquire(entity, combatant))
                {
                    return;
                }

                // Hlídané místo = stanoviště (jednotka právě uhýbá spojenci), jinak kde stojí.
                FixVec2 guard = entity.HasHome ? entity.Home : entity.Position;
                if (!TargetSearch.TryFind(world, entity, guard, out EntityId found, out FixVec2 foundPosition))
                {
                    return;
                }

                combatant.SetGuard(guard);
                combatant.SetTarget(AttackMode.Auto, found, foundPosition);
            }

            TargetStatus status = Resolve(world, entity, combatant, out Entity? targetUnit, out Building? targetBuilding, out KnownObject? knownBuilding);
            if (status != TargetStatus.Valid)
            {
                if (!dying)
                {
                    OnTargetLost(world, entity, combatant, status);
                }

                return;
            }

            // Automatický útok: cíl utekl za limit od hlídaného místa → nechat ho být.
            if (combatant.Mode == AttackMode.Auto && !IsWithinLeash(world, combatant, targetUnit, knownBuilding))
            {
                if (!dying)
                {
                    OnTargetLost(world, entity, combatant, TargetStatus.Gone);
                }

                return;
            }

            bool inRange = targetUnit != null
                ? CombatGeometry.IsUnitInRange(entity, targetUnit, type.AttackRange)
                : CombatGeometry.IsRectInRange(entity, knownBuilding!.Origin, knownBuilding.Width, knownBuilding.Height, type.AttackRange);

            if (inRange)
            {
                // V dostřelu se nehýbe – pokračující rozkaz by ho tlačil do cíle.
                if (entity.HasMoveTarget)
                {
                    entity.Stop();
                }

                if (combatant.CooldownLeft == 0)
                {
                    // Budova v mlze (znalost ji drží, skutečnost ještě neověřená) se nebije.
                    if (targetUnit != null)
                    {
                        Strike(world, type, targetUnit);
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
        /// Smí si jednotka sama najít cíl? Jen stojící bojová jednotka bez úkolu:
        /// stavitelé útočí jen na příkaz (rozhodnuto 12/2026), jdoucí jednotka nikdy
        /// (pravidlo 4.5a – pohyb bez útoku; útok za pohybu je úkol 5.3).
        /// </summary>
        private static bool CanAutoAcquire(Entity entity, Combatant combatant)
        {
            UnitDef type = entity.UnitType!;
            return combatant.Mode == AttackMode.None
                && !entity.HasMoveTarget
                && type.Role != UnitRole.Builder
                && type.Damage > 0;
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

            if (world.TryGetEntity(combatant.TargetId, out Entity? unit))
            {
                if (unit.Combatant == null || unit.Combatant.Hp <= Fix.Zero
                    || world.AreAllies(entity.OwnerId, unit.OwnerId)
                    || !TargetRules.CanTargetUnit(world.Map, entity, unit))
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

        /// <summary>Je cíl automatického útoku nejvýš <see cref="CombatRules.AutoChaseDistance"/> od hlídaného místa?</summary>
        private static bool IsWithinLeash(World world, Combatant combatant, Entity? targetUnit, KnownObject? knownBuilding)
        {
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
        /// </summary>
        private static void OnTargetLost(World world, Entity entity, Combatant combatant, TargetStatus status)
        {
            AttackMode mode = combatant.Mode;
            FixVec2 lastSeen = combatant.TargetLastSeen;
            combatant.ClearTarget();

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

            if (TargetSearch.TryFind(world, entity, combatant.Guard, out EntityId next, out FixVec2 nextPosition))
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

        /// <summary>Úder na jednotku: odečte poškození podle tabulky útok × brnění.</summary>
        private static void Strike(World world, UnitDef attacker, Entity target)
        {
            UnitDef defender = target.UnitType!;
            int damage = world.Map.Combat.ComputeDamage(attacker.Damage, attacker.DamageType, defender.Armor, defender.ArmorType);
            target.Combatant!.Hp -= Fix.FromInt(damage);
        }

        /// <summary>Úder na budovu: přičte utržené poškození (nejvýš <c>max_hp</c> – víc nemá smysl a nepřeteče).</summary>
        private static void Strike(World world, UnitDef attacker, Building target)
        {
            int damage = world.Map.Combat.ComputeDamage(attacker.Damage, attacker.DamageType, target.Type.Armor, target.Type.ArmorType);
            target.DamageTaken = (int)System.Math.Min((long)target.DamageTaken + damage, target.Type.MaxHp);
        }

        /// <summary>Je cíl s ID <paramref name="targetId"/> (jednotka nebo budova podle znalosti) v dostřelu?</summary>
        private static bool IsTargetInRange(World world, Entity unit, EntityId targetId)
        {
            if (world.TryGetEntity(targetId, out Entity? target))
            {
                return IsInRange(unit, target);
            }

            KnownObject? known = world.Fog.GetKnowledge(world.TeamOf(unit.OwnerId)).Find(targetId);
            return known != null
                && CombatGeometry.IsRectInRange(unit, known.Origin, known.Width, known.Height, unit.UnitType!.AttackRange);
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
