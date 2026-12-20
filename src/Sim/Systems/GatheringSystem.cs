using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems
{
    /// <summary>
    /// Těžba surovin (úkol 4.2, CLAUDE.md „Ekonomika“): stavitel jde k ložisku,
    /// těží ze sousední dlaždice, plný náklad odnese do nejbližšího skladu,
    /// který surovinu přijímá, a vrátí se.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Stavový automat.</b> Každý stavitel je v jedné fázi
    /// (<see cref="GatherPhase"/>) a systém ho každý krok posune podle pravidel:
    /// </para>
    /// <code>
    ///   ToDeposit ──dorazil──▶ Gathering ──plný náklad──▶ ToStorage ──odevzdal──┐
    ///       ▲                       │ ložisko zmizelo / vyčerpáno                │
    ///       │                       ▼                                            │
    ///       └──── volné místo ── hledání dalšího ložiska ◀─────────────────────────┘
    ///                              │ žádné volné, ale plné v dohledu → WaitingForSlot
    ///                              └ žádné → s nákladem ToStorage (bez ložiska) → odevzdá → Idle u skladu
    ///                                        bez nákladu → jde ke skladu → Idle u skladu
    ///                                        bez skladu → Idle na místě i s nákladem
    /// </code>
    /// <para>
    /// <b>Nemá co těžit (úkol 4.5, rozhodnuto 12/2026).</b> Když stavitel po
    /// vyčerpání ložiska nenajde v dohledu další ložisko stejné suroviny, nejdřív
    /// odnese náklad (i částečný) do nejbližšího vlastního skladu, pak u skladu
    /// čeká na příkaz; hráč dostane JEDNU hlášku. Cesta „naposledy do skladu“ je
    /// fáze <see cref="GatherPhase.ToStorage"/> s prázdným
    /// <see cref="Gatherer.DepositId"/> – po odevzdání se nikam nevrací.
    /// </para>
    /// <para>
    /// <b>Pohyb dělá pohybový systém.</b> Těžba jen vydá stejný rozkaz, jaký by
    /// vydal hráč (<see cref="MoveOrderPlanner.Issue"/>), a čeká, až jednotka
    /// zastaví. Těžící stavitel tedy STOJÍ (nemá rozkaz) – a stojící jednotky
    /// uhýbají procházejícím spojencům a vracejí se na stanoviště (úkol 3.4).
    /// Těží se jen, když stavitel stojí na dlaždici sousedící s ložiskem;
    /// odsunutý stavitel tak těžbu přeruší sám a po návratu v ní pokračuje.
    /// </para>
    /// <para>
    /// <b>Rezervace míst (<c>max_workers</c>).</b> Stavitel, který k ložisku jde
    /// nebo u něj těží, drží „pracovní dlaždici“ (<see cref="Gatherer.WorkTile"/>).
    /// Počet rezervací ložiska nesmí překročit <c>max_workers</c> a dva stavitelé
    /// nedostanou stejnou dlaždici. Rezervace se neukládají zvlášť – odvozují se
    /// z fází stavitelů (jeden zdroj pravdy, snapshot nemůže být nesouhlasný).
    /// </para>
    /// <para>
    /// <b>Znalost, ne skutečnost.</b> Rozhodování (existuje ložisko? kde jsou
    /// ložiska v dohledu? je dlaždice volná?) se řídí znalostí týmu. Stavitel
    /// poslaný ke stromu vykácenému v mlze k němu dojde, uvidí, že tam není,
    /// a teprve pak hledá jiný. Skutečné ložisko se čte jen při samotné těžbě –
    /// tehdy je stavitel u něj a vidí ho.
    /// </para>
    /// <para>
    /// DETERMINISMUS: stavitelé se zpracovávají v pořadí <c>EntityId</c>;
    /// znalost se prochází v pořadí ID; shodu vzdáleností rozhoduje nižší ID
    /// (ložiska, sklady) nebo pevné pořadí dlaždic (pracovní místa). Vše
    /// celočíselně / ve fixed-pointu.
    /// </para>
    /// </remarks>
    public static class GatheringSystem
    {
        /// <summary>
        /// Kolikrát po sobě smí stavitel nedojít, kam šel (cesta zablokovaná,
        /// místo nedosažitelné), než úkol vzdá a zůstane stát. Pojistka proti
        /// věčnému zkoušení – žádné čekání nesmí být nekonečné.
        /// </summary>
        public const int MaxRetries = 3;

        /// <summary>Výsledek pokusu o rezervaci místa u ložiska.</summary>
        private enum ReserveResult
        {
            /// <summary>Místo rezervováno, stavitel jde (nebo už stojí) na pracovní dlaždici.</summary>
            Reserved,

            /// <summary>Ložisko má plno (<c>max_workers</c> nebo všechny dosažitelné dlaždice obsazené).</summary>
            Full,

            /// <summary>K ložisku se stavitel nedostane (žádná sousední dlaždice není dosažitelná).</summary>
            Unreachable,
        }

        /// <summary>
        /// Jeden krok těžby pro všechny stavitele s úkolem. Volá se po pohybu
        /// (stavitel, který právě dorazil, začne těžit v tomtéž kroku) a před
        /// viditelností.
        /// </summary>
        public static void Step(World world)
        {
            IReadOnlyList<Entity> entities = world.Entities;

            // DETERMINISMUS: pevné pořadí podle ID. Těžba entity nevytváří ani
            // neruší, seznam se během kroku nemění.
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                Gatherer? gatherer = entity.Gatherer;
                if (gatherer == null || gatherer.Phase == GatherPhase.Idle)
                {
                    continue;
                }

                switch (gatherer.Phase)
                {
                    case GatherPhase.ToDeposit:
                        StepToDeposit(world, entity, gatherer);
                        break;
                    case GatherPhase.Gathering:
                        StepGathering(world, entity, gatherer);
                        break;
                    case GatherPhase.ToStorage:
                        StepToStorage(world, entity, gatherer);
                        break;
                    case GatherPhase.WaitingForSlot:
                        StepWaiting(world, entity, gatherer);
                        break;
                }
            }
        }

        /// <summary>
        /// Příkaz k těžbě (<see cref="Commands.GatherCommand"/>): stavitelé
        /// <paramref name="units"/> (seřazení podle ID) začnou těžit ložisko
        /// <paramref name="deposit"/>, jak ho zná jejich tým.
        /// </summary>
        /// <remarks>
        /// Těžba ruší rozdělanou stavbu (stavitel dělá vždy jen jednu práci).
        /// Kdo nese jinou surovinu, než ložisko dává, náklad vysype (začíná
        /// novou práci). Kdo nese plný náklad stejné suroviny, nejdřív ho
        /// odnese a pak jde k ložisku. Ostatní si rezervují místo; když je
        /// ložisko plné, jdou k nejbližšímu volnému ložisku stejné suroviny
        /// v dohledu, jinak čekají u plného (rozhodnutí úkolu 4.2).
        /// </remarks>
        internal static void Assign(World world, IReadOnlyList<Entity> units, KnownObject deposit)
        {
            DepositTypeDef type = deposit.DepositType!;
            foreach (Entity entity in units)
            {
                Gatherer gatherer = entity.Gatherer!;
                entity.Constructor?.ClearTask();
                entity.Combatant?.ClearOrder();
                entity.Follow = null;
                gatherer.ClearTask();
                if (gatherer.CarriedAmount > 0 && gatherer.CarriedResource != type.Yields)
                {
                    gatherer.DropCargo();
                }

                gatherer.ResourceId = type.ResourceId;
                gatherer.DepositId = deposit.Id;
                if (gatherer.CarriedAmount >= gatherer.CarryCapacity)
                {
                    GoDeliver(world, entity, gatherer);
                }
                else
                {
                    GoToDeposit(world, entity, gatherer, deposit);
                }
            }
        }

        /// <summary>Stavitel jde na pracovní dlaždici: dorazil-li, začne těžit; jinak čeká, nebo zkusí znovu.</summary>
        private static void StepToDeposit(World world, Entity entity, Gatherer gatherer)
        {
            KnownObject? deposit = KnownDeposit(world, entity, gatherer);
            if (deposit == null)
            {
                OnDepositLost(world, entity, gatherer);
                return;
            }

            if (entity.HasMoveTarget || entity.HasHome)
            {
                // Ještě jde (nebo ho odsunul spojenec a vrací se) – nic nedělat.
                return;
            }

            if (IsAdjacent(TileCoord.FromPosition(entity.Position), deposit.Origin, deposit.Width, deposit.Height))
            {
                gatherer.Phase = GatherPhase.Gathering;
                StepGathering(world, entity, gatherer);
                return;
            }

            // Zastavil jinde (cesta zablokovaná, místo obsazené): zkusit znovu, nejvýš MaxRetries×.
            if (CountRetry(gatherer))
            {
                GoToDeposit(world, entity, gatherer, deposit);
            }
        }

        /// <summary>
        /// Těžba: stojí-li stavitel u ložiska, přičte zlomek a celé suroviny
        /// přesune z ložiska do nákladu. Plný náklad → do skladu; vyčerpané
        /// ložisko → zmizí / zůstane a stavitel hledá další.
        /// </summary>
        private static void StepGathering(World world, Entity entity, Gatherer gatherer)
        {
            KnownObject? known = KnownDeposit(world, entity, gatherer);
            if (known == null)
            {
                OnDepositLost(world, entity, gatherer);
                return;
            }

            if (entity.HasMoveTarget)
            {
                return;
            }

            if (!IsAdjacent(TileCoord.FromPosition(entity.Position), known.Origin, known.Width, known.Height))
            {
                // Odsunutý spojencem: dokud se vrací na stanoviště, netěží. Odsunul-li
                // ho spojenec, který přicházel (stanoviště nevzniklo, pravidlo 4.8),
                // nebo musel odejít z plochy stavby, zvolí si pracovní dlaždici znovu
                // (ta původní mohla zmizet pod budovou).
                if (!entity.HasHome)
                {
                    GoToDeposit(world, entity, gatherer, known);
                }

                return;
            }

            // Stojí u ložiska, takže ho vidí: znalost odpovídá skutečnosti.
            if (!world.TryGetDeposit(known.Id, out ResourceDeposit? deposit))
            {
                OnDepositLost(world, entity, gatherer);
                return;
            }

            if (gatherer.CarriedAmount > 0 && gatherer.CarriedResource != deposit.Type.Yields)
            {
                gatherer.DropCargo();
            }

            // Zlomkové těžení: rychlost stavitele × násobič ložiska (fixed-point).
            // Celá surovina se přesune, až zlomek dosáhne 1.
            Fix progress = gatherer.Progress + (gatherer.GatherRate * deposit.Type.GatherMultiplier);
            bool changed = false;
            while (progress >= Fix.One && gatherer.CarriedAmount < gatherer.CarryCapacity && deposit.Amount > 0)
            {
                progress -= Fix.One;
                deposit.Amount--;
                gatherer.CarriedAmount++;
                gatherer.CarriedResource = deposit.Type.Yields;
                changed = true;
            }

            gatherer.Progress = progress >= Fix.One ? Fix.Zero : progress;
            if (changed)
            {
                gatherer.Retries = 0;
                world.OnDepositAmountChanged(deposit);
            }

            if (deposit.IsDepleted)
            {
                // Vyčerpáno: 1×1 zmizí (otevře cestu), 3×3 zůstane a dál blokuje.
                // Tým těžícího to vidí hned – stavitel stojí vedle.
                gatherer.Progress = Fix.Zero;
                if (deposit.Type.OnDepleted == DepositDepletion.Remove)
                {
                    world.RemoveDeposit(deposit.Id);
                }

                OnDepositLost(world, entity, gatherer);
                return;
            }

            if (gatherer.CarriedAmount >= gatherer.CarryCapacity)
            {
                gatherer.Progress = Fix.Zero;
                GoDeliver(world, entity, gatherer);
            }
        }

        /// <summary>
        /// Cesta do skladu: jakmile stavitel stojí na dlaždici sousedící se
        /// skladem (i za chůze), odevzdá náklad – surovina se hráči přičte
        /// teprve teď – a vrátí se k ložisku.
        /// </summary>
        private static void StepToStorage(World world, Entity entity, Gatherer gatherer)
        {
            if (!world.TryGetBuilding(gatherer.StorageId, out Building? storage) || !CanStore(world, entity, gatherer, storage))
            {
                // Sklad zmizel (zbořen, předán): najít jiný.
                GoDeliver(world, entity, gatherer);
                return;
            }

            if (IsAdjacent(TileCoord.FromPosition(entity.Position), storage.Origin, storage.Width, storage.Height))
            {
                Deliver(world, entity, gatherer);
                return;
            }

            if (!entity.HasMoveTarget && !entity.HasHome && CountRetry(gatherer))
            {
                GoDeliver(world, entity, gatherer);
            }
        }

        /// <summary>Čekání u plného ložiska: jakmile se uvolní místo, stavitel ho obsadí.</summary>
        private static void StepWaiting(World world, Entity entity, Gatherer gatherer)
        {
            KnownObject? deposit = KnownDeposit(world, entity, gatherer);
            if (deposit == null)
            {
                OnDepositLost(world, entity, gatherer);
                return;
            }

            if (TryReserve(world, entity, gatherer, deposit) == ReserveResult.Unreachable)
            {
                gatherer.ClearTask();
            }
        }

        /// <summary>
        /// Odevzdá náklad hráči a pošle stavitele zpět: k jeho ložisku, a když
        /// to už podle znalosti neexistuje, k nejbližšímu ložisku stejné suroviny
        /// v dohledu. Byla-li to poslední cesta (stavitel nemá co těžit, prázdné
        /// <see cref="Gatherer.DepositId"/>), zůstane stát u skladu.
        /// </summary>
        private static void Deliver(World world, Entity entity, Gatherer gatherer)
        {
            world.GetResources(entity.OwnerId).Add(gatherer.CarriedResource, gatherer.CarriedAmount);
            gatherer.DropCargo();
            gatherer.StorageId = EntityId.None;
            gatherer.Retries = 0;
            entity.Stop();

            if (!gatherer.DepositId.IsValid)
            {
                // Hláška už přišla při rozhodnutí (GiveUp) – tady jen konec práce.
                gatherer.ClearTask();
                return;
            }

            KnownObject? deposit = KnownDeposit(world, entity, gatherer);
            if (deposit != null)
            {
                GoToDeposit(world, entity, gatherer, deposit);
            }
            else
            {
                OnDepositLost(world, entity, gatherer);
            }
        }

        /// <summary>
        /// Rezervuje místo u ložiska; plné → jiné volné ložisko stejné suroviny
        /// v dohledu → čekání u plného; nedosažitelné → jiné ložisko, jinak konec.
        /// </summary>
        private static void GoToDeposit(World world, Entity entity, Gatherer gatherer, KnownObject deposit)
        {
            ReserveResult result = TryReserve(world, entity, gatherer, deposit);
            if (result == ReserveResult.Reserved)
            {
                return;
            }

            FindNearestDeposits(world, entity, gatherer.ResourceId, out KnownObject? free, out _);
            if (free != null && TryReserve(world, entity, gatherer, free) == ReserveResult.Reserved)
            {
                return;
            }

            if (result == ReserveResult.Full)
            {
                Wait(world, entity, gatherer, deposit);
            }
            else
            {
                gatherer.ClearTask();
            }
        }

        /// <summary>
        /// Ložisko stavitele zmizelo nebo je vyčerpané (podle znalosti týmu).
        /// Stavitel hledá nejbližší ložisko STEJNÉ suroviny jen v okruhu svého
        /// dohledu od aktuální pozice; plný náklad nejdřív odnese. Když nenajde
        /// nic, odnese náklad do skladu a čeká u něj (<see cref="GiveUp"/>).
        /// </summary>
        private static void OnDepositLost(World world, Entity entity, Gatherer gatherer)
        {
            FindNearestDeposits(world, entity, gatherer.ResourceId, out KnownObject? free, out KnownObject? full);
            KnownObject? next = free ?? full;
            if (next == null)
            {
                GiveUp(world, entity, gatherer);
                return;
            }

            gatherer.DepositId = next.Id;
            if (gatherer.CarriedAmount >= gatherer.CarryCapacity)
            {
                GoDeliver(world, entity, gatherer);
            }
            else if (free != null)
            {
                GoToDeposit(world, entity, gatherer, free);
            }
            else
            {
                Wait(world, entity, gatherer, next);
            }
        }

        /// <summary>
        /// Stavitel nemá co těžit (úkol 4.5): hláška hráči (jednou – stavitel
        /// pak už nemá úkol, takže se rozhodnutí neopakuje) a:
        /// <list type="bullet">
        /// <item>s nákladem (plným i částečným) jde do nejbližšího vlastního skladu,
        /// který surovinu přijímá, odevzdá a zůstane u něj stát;</item>
        /// <item>bez nákladu jde rovnou ke skladu a čeká tam na příkaz;</item>
        /// <item>bez vhodného skladu zůstane stát na místě i s nákladem
        /// (PROVIZORNÍ) – hláška to uvede.</item>
        /// </list>
        /// </summary>
        private static void GiveUp(World world, Entity entity, Gatherer gatherer)
        {
            Building? storage = FindStorage(world, entity, gatherer);
            TileCoord? tile = storage == null ? null : ChooseRingTile(world, entity, storage.Origin, storage.Width, storage.Height, null);
            if (storage == null || tile == null)
            {
                gatherer.ClearTask();
                world.Notify(entity.OwnerId, NotificationKind.NothingToGatherNoStorage, BuildProblem.None, "Stavitel nemá co těžit a nemá kam odnést náklad.");
                return;
            }

            world.Notify(entity.OwnerId, NotificationKind.NothingToGather, BuildProblem.None, "Stavitel nemá co těžit.");
            bool atStorage = IsAdjacent(TileCoord.FromPosition(entity.Position), storage.Origin, storage.Width, storage.Height);
            if (gatherer.CarriedAmount == 0)
            {
                gatherer.ClearTask();
                if (!atStorage)
                {
                    IssueMove(world, entity, tile.Value);
                }

                return;
            }

            // Poslední cesta do skladu: bez ložiska, po odevzdání se nikam nevrací (Deliver).
            gatherer.DepositId = EntityId.None;
            gatherer.Phase = GatherPhase.ToStorage;
            gatherer.StorageId = storage.Id;
            gatherer.WorkTile = default;
            gatherer.Progress = Fix.Zero;
            if (atStorage)
            {
                Deliver(world, entity, gatherer);
                return;
            }

            IssueMove(world, entity, tile.Value);
        }

        /// <summary>
        /// Pošle stavitele s nákladem do nejbližšího vlastního skladu, který
        /// surovinu přijímá. Bez skladu zůstane stát (náklad si nechá).
        /// </summary>
        private static void GoDeliver(World world, Entity entity, Gatherer gatherer)
        {
            Building? storage = FindStorage(world, entity, gatherer);
            TileCoord? tile = storage == null ? null : ChooseRingTile(world, entity, storage.Origin, storage.Width, storage.Height, null);
            if (storage == null || tile == null)
            {
                gatherer.ClearTask();
                return;
            }

            gatherer.Phase = GatherPhase.ToStorage;
            gatherer.StorageId = storage.Id;
            gatherer.WorkTile = default;
            if (IsAdjacent(TileCoord.FromPosition(entity.Position), storage.Origin, storage.Width, storage.Height))
            {
                Deliver(world, entity, gatherer);
                return;
            }

            IssueMove(world, entity, tile.Value);
        }

        /// <summary>
        /// Čeká u plného ložiska: dojde k němu (na nejbližší sousední dlaždici,
        /// i obsazenou – pohyb ho zastaví vedle) a čeká na uvolnění místa.
        /// </summary>
        private static void Wait(World world, Entity entity, Gatherer gatherer, KnownObject deposit)
        {
            TileCoord? tile = ChooseRingTile(world, entity, deposit.Origin, deposit.Width, deposit.Height, null);
            if (tile == null)
            {
                gatherer.ClearTask();
                return;
            }

            gatherer.Phase = GatherPhase.WaitingForSlot;
            gatherer.DepositId = deposit.Id;
            gatherer.ResourceId = deposit.DepositType!.ResourceId;
            gatherer.WorkTile = default;
            if (!IsAdjacent(TileCoord.FromPosition(entity.Position), deposit.Origin, deposit.Width, deposit.Height))
            {
                IssueMove(world, entity, tile.Value);
            }
        }

        /// <summary>
        /// Pokusí se rezervovat pracovní dlaždici u ložiska. Při úspěchu nastaví
        /// fázi a pošle stavitele na dlaždici (stojí-li už na ní, rovnou těží).
        /// </summary>
        private static ReserveResult TryReserve(World world, Entity entity, Gatherer gatherer, KnownObject deposit)
        {
            List<TileCoord> reserved = ReservedTiles(world, deposit.Id, entity);
            if (reserved.Count >= deposit.DepositType!.MaxWorkers)
            {
                return ReserveResult.Full;
            }

            TileCoord? tile = ChooseRingTile(world, entity, deposit.Origin, deposit.Width, deposit.Height, reserved);
            if (tile == null)
            {
                // Žádná volná dlaždice: buď jsou všechny dosažitelné rezervované (plno),
                // nebo není dosažitelná žádná.
                return ChooseRingTile(world, entity, deposit.Origin, deposit.Width, deposit.Height, null) == null
                    ? ReserveResult.Unreachable
                    : ReserveResult.Full;
            }

            gatherer.DepositId = deposit.Id;
            gatherer.ResourceId = deposit.DepositType.ResourceId;
            gatherer.WorkTile = tile.Value;
            gatherer.StorageId = EntityId.None;
            if (!entity.HasMoveTarget && TileCoord.FromPosition(entity.Position) == tile.Value)
            {
                gatherer.Phase = GatherPhase.Gathering;
            }
            else
            {
                gatherer.Phase = GatherPhase.ToDeposit;
                IssueMove(world, entity, tile.Value);
            }

            return ReserveResult.Reserved;
        }

        /// <summary>
        /// Najde v dohledu stavitele nejbližší ložisko suroviny
        /// <paramref name="resourceId"/>, jak ho zná tým: <paramref name="free"/>
        /// s volným místem, <paramref name="full"/> nejbližší plné (pro čekání).
        /// </summary>
        /// <remarks>
        /// „V dohledu“ stejně jako u mlhy války: aspoň jedna dlaždice ložiska má
        /// střed v kruhu o poloměru <c>sight_range</c> kolem středu dlaždice
        /// stavitele. Vzdálenost = nejbližší dlaždice ložiska (celočíselně,
        /// v dlaždicích²). Shodu rozhoduje nižší ID (znalost je seřazená).
        /// VÝKON: prochází celou znalost týmu a pro každého kandidáta všechny
        /// stavitele (rezervace); volá se jen při změně ložiska, ne každý krok.
        /// </remarks>
        private static void FindNearestDeposits(World world, Entity entity, string resourceId, out KnownObject? free, out KnownObject? full)
        {
            free = null;
            full = null;
            long freeDistance = long.MaxValue;
            long fullDistance = long.MaxValue;
            TileCoord from = TileCoord.FromPosition(entity.Position);
            long sightRaw = entity.SightRange.Raw;
            long limit = sightRaw * sightRaw;

            foreach (KnownObject known in world.Fog.GetKnowledge(world.TeamOf(entity.OwnerId)).Objects)
            {
                if (!known.IsGatherableDeposit || known.DepositType!.ResourceId != resourceId)
                {
                    continue;
                }

                long distance = NearestTileDistanceSquared(from, known.Origin, known.Width, known.Height);
                if (distance * Fix.Scale * Fix.Scale > limit)
                {
                    continue;
                }

                List<TileCoord> reserved = ReservedTiles(world, known.Id, entity);
                bool hasRoom = reserved.Count < known.DepositType.MaxWorkers
                    && ChooseRingTile(world, entity, known.Origin, known.Width, known.Height, reserved) != null;
                if (hasRoom && distance < freeDistance)
                {
                    free = known;
                    freeDistance = distance;
                }
                else if (!hasRoom && distance < fullDistance
                    && ChooseRingTile(world, entity, known.Origin, known.Width, known.Height, null) != null)
                {
                    full = known;
                    fullDistance = distance;
                }
            }
        }

        /// <summary>
        /// Nejbližší vlastní sklad, který přijímá nesenou (nebo těženou) surovinu.
        /// Vzdálenost k nejbližší dlaždici budovy; shodu rozhoduje nižší ID.
        /// </summary>
        private static Building? FindStorage(World world, Entity entity, Gatherer gatherer)
        {
            TileCoord from = TileCoord.FromPosition(entity.Position);
            Building? best = null;
            long bestDistance = long.MaxValue;
            foreach (Building building in world.Buildings)
            {
                if (!CanStore(world, entity, gatherer, building))
                {
                    continue;
                }

                long distance = NearestTileDistanceSquared(from, building.Origin, building.Width, building.Height);
                if (distance < bestDistance)
                {
                    best = building;
                    bestDistance = distance;
                }
            }

            return best;
        }

        /// <summary>
        /// Může stavitel odevzdat náklad do budovy? Vlastní HOTOVÁ budova, sklad,
        /// který surovinu přijímá (<c>accepts</c>), a surovina je v sadě hráče.
        /// </summary>
        private static bool CanStore(World world, Entity entity, Gatherer gatherer, Building building)
        {
            string resource = gatherer.CarriedAmount > 0 ? gatherer.CarriedResource : gatherer.ResourceId;
            return building.OwnerId == entity.OwnerId
                && building.IsComplete
                && building.Type.AcceptsResource(resource)
                && world.GetResources(entity.OwnerId).Has(resource);
        }

        /// <summary>
        /// Vybere dlaždici sousedící s obdélníkem (8-okolí), na kterou stavitel
        /// může dojít: průchozí terén pro jeho způsob pohybu, žádný známý objekt,
        /// stejná oblast dosažitelnosti, není v <paramref name="reserved"/>.
        /// Ze vhodných ta nejbližší ke staviteli.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: dlaždice se procházejí v pevném pořadí (řádky shora,
        /// v řádku zleva) a nahrazují jen OSTŘE bližší – shoda vždy vyjde stejně.
        /// </remarks>
        /// <returns>Dlaždice, nebo null, když žádná nevyhovuje.</returns>
        private static TileCoord? ChooseRingTile(World world, Entity entity, TileCoord origin, int width, int height, List<TileCoord>? reserved)
        {
            Map map = world.Map;
            int[] known = world.KnownObstacles(world.TeamOf(entity.OwnerId));
            TileCoord from = TileCoord.FromPosition(entity.Position);
            FixVec2 position = entity.Position;
            TileCoord? best = null;
            long bestDistance = long.MaxValue;

            for (int y = origin.Y - 1; y <= origin.Y + height; y++)
            {
                for (int x = origin.X - 1; x <= origin.X + width; x++)
                {
                    bool inside = x >= origin.X && x < origin.X + width && y >= origin.Y && y < origin.Y + height;
                    var tile = new TileCoord(x, y);
                    if (inside
                        || !map.IsInside(tile)
                        || !map.IsPassable(entity.MovementIndex, x, y)
                        || known[(y * map.Width) + x] != ObstacleLayer.Empty
                        || (reserved != null && reserved.Contains(tile))
                        || !map.Regions.AreConnected(entity.MovementIndex, from, tile))
                    {
                        continue;
                    }

                    FixVec2 offset = tile.Center - position;
                    long distance = (offset.X.Raw * offset.X.Raw) + (offset.Y.Raw * offset.Y.Raw);
                    if (distance < bestDistance)
                    {
                        best = tile;
                        bestDistance = distance;
                    }
                }
            }

            return best;
        }

        /// <summary>
        /// Pracovní dlaždice, které u ložiska drží ostatní stavitelé (kromě
        /// <paramref name="self"/>). Odvozuje se z fází stavitelů v pořadí ID.
        /// </summary>
        /// <remarks>VÝKON: prochází všechny entity; volá se jen při rezervaci, ne každý krok.</remarks>
        private static List<TileCoord> ReservedTiles(World world, EntityId depositId, Entity self)
        {
            var tiles = new List<TileCoord>();
            foreach (Entity other in world.Entities)
            {
                Gatherer? gatherer = other.Gatherer;
                if (other != self && gatherer != null && gatherer.HoldsSlot && gatherer.DepositId == depositId)
                {
                    tiles.Add(gatherer.WorkTile);
                }
            }

            return tiles;
        }

        /// <summary>
        /// Ložisko stavitele, jak ho zná jeho tým – jen pokud ještě existuje
        /// a má zásobu. Null = zmizelo nebo je vyčerpané (podle znalosti).
        /// </summary>
        private static KnownObject? KnownDeposit(World world, Entity entity, Gatherer gatherer)
        {
            KnownObject? known = world.Fog.GetKnowledge(world.TeamOf(entity.OwnerId)).Find(gatherer.DepositId);
            return known != null && known.IsGatherableDeposit ? known : null;
        }

        /// <summary>Vydá staviteli rozkaz k pohybu na střed dlaždice – stejně jako hráčův rozkaz.</summary>
        private static void IssueMove(World world, Entity entity, TileCoord tile)
        {
            MoveOrderPlanner.Issue(world, new[] { entity }, tile.Center);
        }

        /// <summary>Započítá neúspěšný pokus; po <see cref="MaxRetries"/> úkol zruší.</summary>
        /// <returns>True, pokud se má zkusit znovu.</returns>
        private static bool CountRetry(Gatherer gatherer)
        {
            gatherer.Retries++;
            if (gatherer.Retries > MaxRetries)
            {
                gatherer.ClearTask();
                return false;
            }

            return true;
        }

        /// <summary>Leží dlaždice v 8-okolí obdélníku (sousedí s ním, ale není v něm)?</summary>
        private static bool IsAdjacent(TileCoord tile, TileCoord origin, int width, int height)
        {
            bool nearby = tile.X >= origin.X - 1 && tile.X <= origin.X + width
                && tile.Y >= origin.Y - 1 && tile.Y <= origin.Y + height;
            bool inside = tile.X >= origin.X && tile.X < origin.X + width
                && tile.Y >= origin.Y && tile.Y < origin.Y + height;
            return nearby && !inside;
        }

        /// <summary>Čtverec vzdálenosti (v dlaždicích²) od dlaždice k nejbližší dlaždici obdélníku.</summary>
        private static long NearestTileDistanceSquared(TileCoord from, TileCoord origin, int width, int height)
        {
            long dx = from.X < origin.X ? origin.X - from.X : (from.X >= origin.X + width ? from.X - (origin.X + width - 1) : 0);
            long dy = from.Y < origin.Y ? origin.Y - from.Y : (from.Y >= origin.Y + height ? from.Y - (origin.Y + height - 1) : 0);
            return (dx * dx) + (dy * dy);
        }
    }
}
