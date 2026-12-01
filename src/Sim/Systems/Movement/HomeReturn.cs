using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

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
    /// 3) Jinak ubrat jeden krok z limitu (na nule to jednotka vzdá a zůstane,
    ///    kde je) a udělat krok k domovu vlastní rychlostí, přímo – odstrčení
    ///    bývá jen o pár dlaždic, cesta A* by byla zbytečná.
    /// </para>
    /// <para>
    /// <b>Proč „měkký“ návrat.</b> Krok domů smí vést do malého překryvu se
    /// sousedem; dav pak rozestoupí odpuzování (<see cref="Separation"/>) –
    /// stojící jednotky se odpuzují symetricky. Stanoviště tvoří původní
    /// rozestavění bez překryvů, takže tah „každý ke svému místu“ + odpuzování
    /// dav postupně vrátí. První verze zakazovala krok do překryvu („tvrdý“
    /// návrat) – v plné chodbě, kde jsou uhnuté jednotky namačkané, pak
    /// zakázala krok skoro všem a dav se zasekl (každý čekal na jiného).
    /// </para>
    /// <para>
    /// <b>Časový limit</b> (<see cref="MovementTuning.ReturnTimeoutTicks"/>)
    /// zaručí, že návrat vždy skončí – i když stanoviště mezitím obsadil
    /// jiný dav a jednotka se tam nikdy nedostane.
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

            if (IsAnyMoverNear(world, navigation, index, entity, reachMargin, maxRadius))
            {
                // Čeká se na průchod, ne na trvalou překážku – limit se obnoví.
                entity.RestoreReturnTime(MovementTuning.ReturnTimeoutTicks);
                return;
            }

            entity.SpendReturnTime();
            if (!entity.HasHome)
            {
                return;
            }

            Fix speed = entity.MoveSpeed;
            FixVec2 desired = Separation.RawLengthSquared(toHome) <= speed.Raw * speed.Raw
                ? entity.Home
                : position + toHome.Normalized() * speed;
            FixVec2 moved = TerrainCollision.Move(world.Map, entity.MovementIndex, navigation.IsAirLayer(entity.MovementIndex), position, desired);
            entity.Position = moved;
            if (moved == entity.Home)
            {
                entity.ClearHome();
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
