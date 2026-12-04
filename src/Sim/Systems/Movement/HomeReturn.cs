using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Návrat uhnuté jednotky na stanoviště (úkol 3.4): stojící jednotka, která
    /// uhnula procházejícímu spojenci, se po jeho průchodu vrátí, kde stála.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Jeden krok návratu:
    /// 1) Je jednotka doma (blíž než <see cref="MovementTuning.HomeTolerance"/>)? Stanoviště zapomenout.
    /// 2) Prochází kolem ještě nějaká JDOUCÍ jednotka (blíž než součet poloměrů
    ///    + <see cref="MovementTuning.ReturnClearance"/>)? Počkat – nevracet se
    ///    procházejícím pod nohy. Časový limit se přitom obnoví na plný.
    /// 3) Jinak udělat krok k domovu vlastní rychlostí, přímo – odstrčení
    ///    bývá jen o pár dlaždic, cesta A* by byla zbytečná. Když se jednotka
    ///    k domovu nepřiblíží (blokuje ji terén nebo jednotky), ubere se jeden
    ///    krok z limitu návratu (4.9); na nule to vzdá a zůstane, kde je.
    /// </para>
    /// <para>
    /// <b>Proč „měkký“ návrat.</b> Krok domů smí vést do malého překryvu
    /// s TRVALE STOJÍCÍM sousedem; dav pak rozestoupí odpuzování (<see cref="Separation"/>) –
    /// stojící jednotky se odpuzují symetricky. Stanoviště tvoří původní
    /// rozestavění bez překryvů, takže tah „každý ke svému místu“ + odpuzování
    /// dav postupně vrátí. První verze zakazovala krok do překryvu („tvrdý“
    /// návrat) – v plné chodbě, kde jsou uhnuté jednotky namačkané, pak
    /// zakázala krok skoro všem a dav se zasekl (každý čekal na jiného).
    /// Do jednotek, které jdou nebo samy ještě ČEKAJÍ na procházející (jsou
    /// pořád tlačené řetězem uhýbání), je ale návrat tvrdý
    /// (<see cref="BlockingMode.ReturnHome"/>, úkol 3.5): uhýbání a návraty by
    /// jinak šly proti sobě a sloupec spojenců v plné chodbě by se neposunul.
    /// Vůči ostatním vracejícím se jednotkám zůstává měkký – desítky jednotek
    /// vracejících se plnou chodbou se jinak zaklínily a návrat vzdaly
    /// (obojí zjištěno ladicím výpisem).
    /// </para>
    /// <para>
    /// <b>Kdy se jednotka nevrací</b> (CLAUDE.md, pravidla 4.8–4.9):
    /// odsunul ji spojenec, který PŘICHÁZÍ (stanoviště ani nevznikne, viz
    /// <see cref="YieldPass.RememberHome"/>); je od stanoviště dál než limit
    /// z dat (4.8a, 30 dlaždic); nebo vypršel limit návratu (4.9). Ve všech
    /// případech se novým stanovištěm stane aktuální pozice – jednotka bez
    /// stanoviště prostě stojí, kde je.
    /// </para>
    /// <para>
    /// <b>Časové limity</b> – dvě nezávislé pojistky:
    /// 4.9 – návrat smí být ZABLOKOVANÝ nejvýš
    /// <see cref="MovementTuning.ReturnTimeoutTicks"/> kroků (10 s); volná chůze
    /// domů limit neubírá; čekání na procházející spojence návratem není
    /// a po něm začíná návrat s plným limitem. 4.9a – tvrdý strop <see cref="MovementTuning.HardWaitCapTicks"/>
    /// (2 min) na celou dobu se stanovištěm, VČETNĚ čekání. Návrat tak vždy
    /// skončí – i když stanoviště mezitím obsadil jiný dav, nebo když vedle
    /// jednotky trvale stojí skupina tlačící do nepřátel.
    /// </para>
    /// <para>
    /// Jednotka při návratu dál „stojí“ (nemá rozkaz): procházejícím spojencům
    /// znovu uhne a nepřátele dál blokuje.
    /// </para>
    /// <para>
    /// DETERMINISMUS: volá se v řízení v pořadí EntityId a čte aktuální
    /// pozice – pořadí je pevné, takže výsledek je všude stejný.
    /// </para>
    /// </remarks>
    internal static class HomeReturn
    {
        /// <summary>Jeden krok návratu jednotky <paramref name="index"/> (má stanoviště a nemá rozkaz).</summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu (mřížka z pozic na začátku kroku).</param>
        /// <param name="index">Index jednotky.</param>
        /// <param name="entity">Jednotka.</param>
        /// <param name="reachMargin">Rezerva dosahu dotazu do mřížky: jak daleko se jiné jednotky mohly od začátku kroku posunout.</param>
        /// <param name="maxRadius">Největší poloměr kolize.</param>
        public static void Step(World world, NavigationRuntime navigation, int index, Entity entity, Fix reachMargin, Fix maxRadius)
        {
            FixVec2 position = entity.Position;
            FixVec2 toHome = entity.Home - position;
            Fix tolerance = MovementTuning.HomeTolerance;

            // Pravidlo 4.8a: odsunutá příliš daleko (limit v datech) se nevrací –
            // novým stanovištěm je aktuální pozice. Pravidlo 4.9a: po tvrdém
            // stropu se nečeká ani na procházející – nikdy se nečeká donekonečna.
            entity.CountHomeTick();
            Fix maxDistance = world.Map.Movement.MaxReturnDistance;
            if (Separation.RawLengthSquared(toHome) > maxDistance.Raw * maxDistance.Raw
                || entity.HomeTicks > MovementTuning.HardWaitCapTicks)
            {
                entity.ClearHome();
                return;
            }
            if (Separation.RawLengthSquared(toHome) <= tolerance.Raw * tolerance.Raw)
            {
                // Doma: dosednout PŘESNĚ na stanoviště a pak ho zapomenout.
                // Kdyby jednotka zůstala o kousek vedle, mohla by dál přesahovat
                // do souseda a šťouchat ho, aniž by sama měla stanoviště –
                // soused by si pak svoje místo nezapamatoval a pomalu se posouval
                // (zjištěno ladicím výpisem v testu plné chodby).
                entity.Position = entity.Home;
                entity.ClearHome();
                return;
            }

            if (entity.MoveSpeed == Fix.Zero)
            {
                // Nepohyblivá jednotka se vrátit nemůže.
                entity.ClearHome();
                return;
            }

            if (navigation.ReturnWaiting[index])
            {
                // Čeká se na průchod – to ještě není návrat (4.9). Po průchodu
                // začne návrat znovu s plným limitem; čekání hlídá strop 4.9a výše.
                entity.RestoreReturnTime(MovementTuning.ReturnTimeoutTicks);
                return;
            }

            Fix speed = entity.MoveSpeed;
            FixVec2 desired = Separation.RawLengthSquared(toHome) <= speed.Raw * speed.Raw
                ? entity.Home
                : position + toHome.Normalized() * speed;
            bool air = navigation.IsAirLayer(entity.MovementIndex);
            FixVec2 moved = TerrainCollision.Move(world.Map, world.Obstacles.Tiles, entity.MovementIndex, air, position, desired);

            // Přímou cestu domů zastavil terén (jednotku vytlačili za roh skály):
            // jít po cestě A* na její další dlaždici. Cesta se neukládá – počítá
            // se jen v tomto vzácném případě, takže stav (a snapshot) se nemění.
            // Bez toho jednotka u rohu jen pomalu klouzala podél stěny, až návrat
            // vzdala (zjištěno ladicím výpisem: 1 dlaždici od ústí chodby).
            if (!air && Separation.RawLengthSquared(moved - position) * MovementTuning.BlockedProgressDivisor * MovementTuning.BlockedProgressDivisor < Separation.RawLengthSquared(desired - position))
            {
                TileCoord start = TileCoord.FromPosition(position);
                PathResult path = navigation.Pathfinder.FindPath(entity.MovementIndex, start, TileCoord.FromPosition(entity.Home), world.KnownObstacles(world.TeamOf(entity.OwnerId)));
                if (path.Found && path.Waypoints.Count > 1)
                {
                    FixVec2 toWaypoint = path.Waypoints[1].Center - position;
                    if (toWaypoint != FixVec2.Zero)
                    {
                        desired = Separation.RawLengthSquared(toWaypoint) <= speed.Raw * speed.Raw
                            ? path.Waypoints[1].Center
                            : position + toWaypoint.Normalized() * speed;
                        moved = TerrainCollision.Move(world.Map, world.Obstacles.Tiles, entity.MovementIndex, air, position, desired);
                        toHome = toWaypoint;
                    }
                }
            }

            // Do jednotek, které jdou nebo ještě čekají na procházející, se návrat
            // nezanoří (BlockingMode.ReturnHome) – jinak by se uhnutá jednotka
            // vracela do souseda, který ještě uhýbá, a v plné chodbě by uhýbání
            // a návraty šly proti sobě (sloupec spojenců se nikdy neposunul –
            // zjištěno ladicím výpisem). (Zkoušeno i „krok domů nesmí zvětšit
            // celkový překryv“: zablokovalo návraty v plné chodbě i ve shluku.)
            Fix reach = entity.CollisionRadius + maxRadius + speed + reachMargin;
            moved = UnitBlocking.Clip(world, navigation, index, position, moved, BlockingMode.ReturnHome, reach, null);

            // Pravidlo 4.9: limit 10 s se ubírá jen v krocích, kdy je cesta domů
            // ZABLOKOVANÁ (jednotka se k domovu nepřiblížila aspoň o čtvrtinu
            // rychlosti). Dlouhá, ale volná cesta zpět ho nevyčerpá – jinak by
            // jednotky v plné chodbě, zdržované davem dalších vracejících se,
            // zůstaly pár dlaždic od stanoviště (ověřeno testem plné chodby,
            // rozhodnutí vývojáře 12/2026). Když limit dojde, stanoviště se
            // zapomene a jednotka zůstane stát, kde je.
            if (FixVec2.Dot(moved - position, toHome.Normalized()) * MovementTuning.BlockedProgressDivisor < speed)
            {
                entity.SpendReturnTime();
                if (!entity.HasHome)
                {
                    return;
                }
            }

            entity.Position = moved;
            if (moved == entity.Home)
            {
                entity.ClearHome();
            }
        }

        /// <summary>
        /// Pro každou jednotku se stanovištěm předem určí, zda čeká na procházející
        /// jednotky (<see cref="NavigationRuntime.ReturnWaiting"/>). Volá se na
        /// začátku kroku, před řízením.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS a nezávislost na pořadí: příznak se spočítá pro všechny
        /// ze stavu na začátku kroku, ne až během řízení, kdy se jednotky
        /// postupně posouvají. Podle něj se pak řídí tvrdost návratu ostatních
        /// (<see cref="BlockingMode.ReturnHome"/>).
        /// </remarks>
        public static void ComputeWaiting(World world, NavigationRuntime navigation, Fix maxRadius)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            List<int> queue = navigation.WaitingQueue;
            queue.Clear();

            // 1) Semínka: uhnuté jednotky, kolem kterých prochází jdoucí jednotka.
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                bool seed = entity.HasHome && !entity.HasMoveTarget
                    && IsAnyMoverNear(world, navigation, i, entity, Fix.Zero, maxRadius);
                navigation.ReturnWaiting[i] = seed;
                if (seed)
                {
                    queue.Add(i);
                }
            }

            // 2) Šíření po dotecích (průchod do šířky): čeká i uhnutá jednotka,
            // které se dotýká jiná čekající. Celý shluk vytlačených jednotek
            // tak čeká jako celek, dokud skupina neprojde – jinak by se jeho
            // vzdálené části vracely do jednotek, které řetěz uhýbání pořád
            // tlačí, a uhýbání s návraty by se rušily (zjištěno ladicím výpisem).
            // Výsledná množina je uzávěr po dotecích – nezávisí na pořadí.
            Fix slack = MovementTuning.ArrivalContactSlack;
            for (int q = 0; q < queue.Count; q++)
            {
                int current = queue[q];
                Entity waiting = entities[current];
                bool selfAir = navigation.IsAirLayer(waiting.MovementIndex);
                navigation.Grid.GetCellRange(waiting.Position, waiting.CollisionRadius + maxRadius + slack, out int minX, out int minY, out int maxX, out int maxY);
                for (int cy = minY; cy <= maxY; cy++)
                {
                    for (int cx = minX; cx <= maxX; cx++)
                    {
                        foreach (int other in navigation.Grid.GetCell(cx, cy))
                        {
                            Entity neighbour = entities[other];
                            if (navigation.ReturnWaiting[other] || !neighbour.HasHome || neighbour.HasMoveTarget
                                || navigation.IsAirLayer(neighbour.MovementIndex) != selfAir)
                            {
                                continue;
                            }

                            Fix contact = waiting.CollisionRadius + neighbour.CollisionRadius + slack;
                            if (Separation.RawLengthSquared(waiting.Position - neighbour.Position) <= contact.Raw * contact.Raw)
                            {
                                navigation.ReturnWaiting[other] = true;
                                queue.Add(other);
                            }
                        }
                    }
                }
            }
        }

        /// <summary>Je v blízkosti jednotky nějaká jdoucí jednotka (ve stejné vrstvě kolizí)?</summary>
        private static bool IsAnyMoverNear(World world, NavigationRuntime navigation, int index, Entity entity, Fix reachMargin, Fix maxRadius)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            bool selfAir = navigation.IsAirLayer(entity.MovementIndex);
            Fix clearance = MovementTuning.ReturnClearance;
            navigation.Grid.GetCellRange(entity.Position, entity.CollisionRadius + maxRadius + clearance + reachMargin, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in navigation.Grid.GetCell(cx, cy))
                    {
                        Entity mover = entities[other];
                        if (other == index || !mover.HasMoveTarget || navigation.IsAirLayer(mover.MovementIndex) != selfAir)
                        {
                            continue;
                        }

                        Fix distance = entity.CollisionRadius + mover.CollisionRadius + clearance;
                        if (Separation.RawLengthSquared(entity.Position - mover.Position) < distance.Raw * distance.Raw)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }
    }
}
