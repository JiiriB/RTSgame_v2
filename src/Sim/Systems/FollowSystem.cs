using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Combat;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Následování spřátelené jednotky (úkol 5.5, <see cref="Commands.FollowCommand"/>):
    /// jednotka jde k cíli, u něj zastaví a znovu vyrazí, až se cíl vzdálí. Nikoho
    /// nenapadá. Když cíl zemře, dojde na místo jeho smrti (kdo je u něj blíž než
    /// <c>follow.distance_tiles</c>, už tam je) a stane se z ní obyčejná stojící
    /// jednotka. Sleduje i bod shromáždění na spřátelené jednotce.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Žádný vlastní pohyb.</b> Následování jen VYDÁVÁ rozkazy k pohybu
    /// (<see cref="MoveOrderPlanner.IssueFollow"/>) – stejně jako pronásledování
    /// v souboji. Jednotka proto dodržuje všechna standardní pravidla pohybu
    /// (hledání cesty podle znalosti týmu, uhýbání, pravidlo B, 5.0, nepřátelé
    /// blokují tvrdě, pojistky 4.9a…) a nic z toho se tu neopakuje.
    /// </para>
    /// <para>
    /// <b>Hystereze „stůj–jdi“.</b> Jdoucí jednotka zastaví, když je od cíle nejvýš
    /// <see cref="MovementRules.FollowDistance"/> (2 dlaždice od okraje k okraji);
    /// stojící vyrazí, až je cíl dál než <see cref="MovementRules.FollowResumeDistance"/>
    /// (4). Kdyby obě hranice byly stejné, jednotka na hranici by každý krok střídala
    /// „stůj“ a „jdi“ (kmitání) – cíl se pohne o kousek, jednotka vyrazí, hned dojde…
    /// Stejný princip má termostat (topí od 20 °C, vypne až při 22 °C).
    /// </para>
    /// <para>
    /// <b>Přeplánování.</b> Za pohybujícím se cílem se nová cesta vydá nejdřív po
    /// <see cref="MovementRules.FollowRepathIntervalTicks"/> krocích a jen když se cíl
    /// od posledního plánování posunul aspoň o dlaždici (jako pronásledování v 5.1).
    /// Stojící jednotka navíc vyrazí jen tehdy, když se cíl od posledního plánování
    /// posunul: když jednotka už došla, kam mohla (cíl je nedosažitelný – letec nad
    /// vodou – nebo je jednotka ve vnějším kruhu velké skupiny), opakované hledání
    /// stejné cesty by nic nezměnilo a jen stálo výkon.
    /// </para>
    /// <para>
    /// <b>Pořadí v kroku.</b> Běží po pohybu a před soubojem: poslední známá pozice
    /// cíle je pak přesně ta, na které ho souboj případně zabije (souboj jednotkami
    /// nehýbe) – následovníci i bod shromáždění skončí přesně v místě smrti.
    /// Smrt cíle se pozná až v dalším kroku (cíl zmizí na konci souboje).
    /// </para>
    /// <para>
    /// DETERMINISMUS: jednotky v pořadí ID, skupiny přeplánování a konce následování
    /// v <see cref="SortedDictionary{TKey, TValue}"/> (seřazené klíče); jednotky
    /// v seznamech jsou v pořadí ID, protože se přidávají v pořadí zpracování.
    /// </para>
    /// </remarks>
    public static class FollowSystem
    {
        /// <summary>
        /// O kolik se musí cíl posunout od bodu, ke kterému vede cesta, aby se cesta
        /// naplánovala znovu (1 dlaždice) – stejně jako u pronásledování v souboji.
        /// </summary>
        private static readonly Fix RetargetDistance = Fix.One;

        /// <summary>
        /// Jeden krok následování. Volá ho <see cref="Simulation.Step"/> po pohybu
        /// a před soubojem.
        /// </summary>
        public static void Step(World world)
        {
            TrackFriendlyRallyTargets(world);

            MovementRules rules = world.Map.Movement;
            var repaths = new SortedDictionary<int, List<Entity>>();
            var ends = new SortedDictionary<(int Owner, long X, long Y), List<Entity>>();
            IReadOnlyList<Entity> entities = world.Entities;
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                Follower? follow = entity.Follow;
                if (follow == null)
                {
                    continue;
                }

                if (!TryGetTarget(world, entity, follow, out Entity? target))
                {
                    // Cíl zemřel (nebo přestal být spřátelený): jít na místo, kde byl
                    // naposledy, a tam zůstat stát jako obyčejná jednotka. Kdo je u místa
                    // smrti blíž než distance_tiles, tam už „je“ – zastaví a hned je z něj
                    // stojící jednotka (k potvrzení; jinak by se tlačil do vraha, který
                    // na místě stojí, a jako jdoucí jednotka by se nebránil – pravidlo 4.5a).
                    entity.Follow = null;
                    if (IsAtDeathPlace(rules, entity, follow))
                    {
                        if (entity.HasMoveTarget)
                        {
                            entity.Stop();
                        }

                        entity.ClearHome();
                    }
                    else
                    {
                        AddTo(ends, (entity.OwnerId, follow.LastKnown.X.Raw, follow.LastKnown.Y.Raw), entity);
                    }

                    continue;
                }

                follow.LastKnown = target.Position;
                if (NeedsPath(world, rules, entity, follow, target))
                {
                    AddTo(repaths, follow.OrderId, entity);
                }
            }

            foreach (KeyValuePair<int, List<Entity>> group in repaths)
            {
                IssuePath(world, group.Value);
            }

            // Konec následování: obyčejný rozkaz k pohybu (bez útoku, 4.5a). Po příchodu
            // je z jednotky stojící jednotka – stanoviště = kde zastaví, platí automatický útok.
            foreach (KeyValuePair<(int Owner, long X, long Y), List<Entity>> end in ends)
            {
                var point = new FixVec2(Fix.FromRaw(end.Key.X), Fix.FromRaw(end.Key.Y));
                MoveOrderPlanner.Issue(world, end.Value, point);
            }
        }

        /// <summary>
        /// Následování na příkaz hráče: jednotky <paramref name="units"/> (seřazené podle
        /// ID, bez cíle samotného) začnou následovat <paramref name="target"/>. Jeden
        /// rozkaz a jedna skupina cílových míst pro všechny.
        /// </summary>
        internal static void Assign(World world, IReadOnlyList<Entity> units, Entity target)
        {
            // DETERMINISMUS: číslo rozkazu z řady čísel rozkazů – příkazy se vykonávají
            // v pevném pořadí, takže čísla jsou na všech počítačích stejná.
            int orderId = world.AllocateMoveOrderId();
            var arrival = new SharedArrival(orderId, units.Count, SlotSpacing(units));
            foreach (Entity unit in units)
            {
                ClearOtherOrders(unit);
                unit.Follow = new Follower(target.Id, target.CollisionRadius, target.Position, orderId, arrival.GroupId, arrival.SlotCount, arrival.Spacing);
            }

            Start(world, units, target, orderId, arrival);
        }

        /// <summary>
        /// Bod shromáždění na spřátelené jednotce (úkol 5.5): nově vyrobená jednotka
        /// <paramref name="unit"/> ji začne následovat – s VLASTNÍM rozkazem (přednost
        /// podle pravidla B se řídí pořadím výroby, jako v 4.4), ale se společnými
        /// cílovými místy budovy <paramref name="arrival"/>.
        /// </summary>
        internal static void AssignRally(World world, Entity unit, Entity target, SharedArrival arrival)
        {
            int orderId = world.AllocateMoveOrderId();
            ClearOtherOrders(unit);
            unit.Follow = new Follower(target.Id, target.CollisionRadius, target.Position, orderId, arrival.GroupId, arrival.SlotCount, arrival.Spacing);
            Start(world, new[] { unit }, target, orderId, arrival);
        }

        /// <summary>
        /// Smí jednotka <paramref name="unit"/> následovat jednotku <paramref name="target"/>?
        /// Cíl musí být spřátelený (vlastní nebo spojenecký), živý a jiný než ona sama.
        /// </summary>
        public static bool CanFollow(World world, Entity unit, Entity target)
        {
            return unit.Id != target.Id && world.AreAllies(unit.OwnerId, target.OwnerId) && IsAlive(target);
        }

        /// <summary>
        /// Následování začíná: kdo je u cíle (nejvýš <see cref="MovementRules.FollowDistance"/>),
        /// zastaví a stojí; ostatní dostanou společnou cestu k cíli.
        /// </summary>
        private static void Start(World world, IReadOnlyList<Entity> units, Entity target, int orderId, SharedArrival arrival)
        {
            MovementRules rules = world.Map.Movement;
            var walkers = new List<Entity>(units.Count);
            foreach (Entity unit in units)
            {
                if (CombatGeometry.IsUnitInRange(unit, target, rules.FollowDistance))
                {
                    unit.Stop();
                }
                else
                {
                    walkers.Add(unit);
                }

                unit.Follow!.MarkIssued(target.Position, world.CurrentTick + rules.FollowRepathIntervalTicks);
            }

            if (walkers.Count > 0)
            {
                MoveOrderPlanner.IssueFollow(world, walkers, target.Position, orderId, arrival);
            }
        }

        /// <summary>
        /// Rozhodne, zda jednotka potřebuje novou cestu k cíli. Jdoucí jednotka u cíle
        /// rovnou zastaví (to se tu provede, cesta se nevydává).
        /// </summary>
        /// <remarks>
        /// <list type="bullet">
        /// <item>Jde a je u cíle (≤ <c>distance_tiles</c>) → zastaví. <see cref="Entity.Arrive"/>
        /// (ne <see cref="Entity.Stop"/>): jednotka si nechá číslo rozkazu, takže další
        /// jednotky téhož příkazu, které se jí dotknou, zastaví také (záloha 3.9).</item>
        /// <item>Jde a cíl se posunul aspoň o dlaždici → po intervalu nová cesta.</item>
        /// <item>Stojí a uhnula procházejícímu spojenci (má stanoviště) → stanoviště
        /// zapomene (jejím „stanovištěm“ je cíl) a není-li u cíle, znovu k němu dojde.</item>
        /// <item>Stojí a cíl je dál než <c>resume_tiles</c> a od posledního plánování
        /// se posunul → po intervalu nová cesta.</item>
        /// </list>
        /// </remarks>
        private static bool NeedsPath(World world, MovementRules rules, Entity entity, Follower follow, Entity target)
        {
            bool near = CombatGeometry.IsUnitInRange(entity, target, rules.FollowDistance);
            bool intervalPassed = world.CurrentTick >= follow.NextRepathTick;
            bool targetMoved = !CombatGeometry.IsWithin(follow.Goal, target.Position, RetargetDistance);

            if (entity.HasMoveTarget)
            {
                if (near)
                {
                    entity.Arrive(keepSlot: false);
                    return false;
                }

                return targetMoved && intervalPassed;
            }

            if (entity.HasHome)
            {
                // Odsunutá jednotka čeká na interval (mezitím ji vrací běžný návrat
                // na stanoviště) – jinak by se po každém šťouchnutí hned hledala cesta.
                if (!intervalPassed)
                {
                    return false;
                }

                entity.ClearHome();
                return !near;
            }

            return targetMoved && intervalPassed
                && !CombatGeometry.IsUnitInRange(entity, target, rules.FollowResumeDistance);
        }

        /// <summary>
        /// Vydá jednotkám jednoho rozkazu následování (stejný cíl, stejná cílová místa)
        /// společnou cestu k aktuální pozici cíle a zapamatuje si, kam a kdy.
        /// </summary>
        private static void IssuePath(World world, List<Entity> units)
        {
            Follower first = units[0].Follow!;
            FixVec2 goal = first.LastKnown;
            var arrival = new SharedArrival(first.ArrivalGroupId, first.SlotCount, first.SlotSpacing);
            MoveOrderPlanner.IssueFollow(world, units, goal, first.OrderId, arrival);
            int next = world.CurrentTick + world.Map.Movement.FollowRepathIntervalTicks;
            foreach (Entity unit in units)
            {
                unit.Follow!.MarkIssued(goal, next);
            }
        }

        /// <summary>
        /// Najde cíl následování: existuje, žije a je pořád spřátelený. Spřátelenou
        /// jednotku tým vidí vždy, takže viditelnost se neověřuje.
        /// </summary>
        private static bool TryGetTarget(World world, Entity entity, Follower follow, [NotNullWhen(true)] out Entity? target)
        {
            return world.TryGetEntity(follow.TargetId, out target)
                && world.AreAllies(entity.OwnerId, target.OwnerId)
                && IsAlive(target);
        }

        /// <summary>
        /// Je jednotka u místa smrti cíle – od okraje k okraji (s poloměrem cíle, který
        /// si následování pamatuje) nejvýš <see cref="MovementRules.FollowDistance"/>?
        /// </summary>
        private static bool IsAtDeathPlace(MovementRules rules, Entity entity, Follower follow)
        {
            Fix reach = rules.FollowDistance + entity.CollisionRadius + follow.TargetRadius;
            return CombatGeometry.IsWithin(entity.Position, follow.LastKnown, reach);
        }

        /// <summary>Žije jednotka? (Jednotka bez souboje – testy pohybu – žije vždy.)</summary>
        private static bool IsAlive(Entity unit) => unit.Combatant == null || unit.Combatant.Hp > Fix.Zero;

        /// <summary>
        /// Bod shromáždění na spřátelené jednotce se posouvá s ní (spřátelenou jednotku
        /// tým vidí vždy). Tady – po pohybu a před soubojem – proto, aby po smrti cíle
        /// zůstal bod přesně v místě smrti. Bod na nepřátelském objektu sleduje
        /// <see cref="ProductionSystem"/> (5.4).
        /// </summary>
        private static void TrackFriendlyRallyTargets(World world)
        {
            // DETERMINISMUS: budovy v pořadí ID.
            foreach (Building building in world.Buildings)
            {
                if (building.RallyTargetId.IsValid
                    && world.TryGetEntity(building.RallyTargetId, out Entity? unit)
                    && world.AreAllies(building.OwnerId, unit.OwnerId))
                {
                    building.MoveRallyPoint(unit.Position);
                }
            }
        }

        /// <summary>Následování ruší práci stavitele (těžbu, stavbu) i útok; náklad zůstává.</summary>
        private static void ClearOtherOrders(Entity unit)
        {
            unit.Gatherer?.ClearTask();
            unit.Constructor?.ClearTask();
            unit.Combatant?.ClearOrder();
        }

        /// <summary>Rozteč cílových míst skupiny: 2 × největší poloměr + mezera (jako u rozkazu k pohybu).</summary>
        private static Fix SlotSpacing(IReadOnlyList<Entity> units)
        {
            Fix maxRadius = Fix.Zero;
            foreach (Entity unit in units)
            {
                maxRadius = Fix.Max(maxRadius, unit.CollisionRadius);
            }

            return (maxRadius * 2) + MovementTuning.SlotGap;
        }

        /// <summary>Přidá jednotku do skupiny s klíčem <paramref name="key"/> (založí ji, pokud chybí).</summary>
        private static void AddTo<TKey>(SortedDictionary<TKey, List<Entity>> groups, TKey key, Entity entity)
            where TKey : notnull
        {
            if (!groups.TryGetValue(key, out List<Entity>? group))
            {
                group = new List<Entity>();
                groups.Add(key, group);
            }

            group.Add(entity);
        }
    }
}
