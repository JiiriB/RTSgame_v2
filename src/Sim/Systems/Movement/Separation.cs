using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Odpuzování jednotek (separation): překrývající se jednotky se od sebe
    /// odsunou. Jednoduchá náhrada fyziky – jednotky se „prodírají“ davem,
    /// ale nestojí jedna v druhé.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Princip:</b> dvě jednotky se překrývají, když je vzdálenost středů
    /// menší než součet poloměrů. Překryv = (r₁ + r₂) − vzdálenost. Každá
    /// z dvojice se posune o 1/<see cref="MovementTuning.SeparationDivisor"/>
    /// překryvu směrem od druhé. Posuny od všech sousedů se sečtou a omezí
    /// na <see cref="MovementTuning.MaxSeparationPerTick"/>.
    /// </para>
    /// <para>
    /// <b>Dvě fáze („Jacobiho“ styl):</b> nejdřív se VŠEM jednotkám spočítá posun
    /// z pozic zachycených na začátku fáze, teprve potom se posuny provedou.
    /// Alternativa „posouvat hned“ (Gauss–Seidel) by byla také deterministická,
    /// ale výsledek by závisel na pořadí ID – jednotka s nižším ID by vždy
    /// „uhnula první“. Takhle dostane každá dvojice přesně opačné posuny
    /// a celé odpuzování nezávisí na pořadí zpracování. (Sčítání Fix je
    /// celočíselné, tedy přesně asociativní – na rozdíl od float.)
    /// </para>
    /// <para>
    /// Kolizní vrstvy (CLAUDE.md, sekce 4): letci se odpuzují jen od letců,
    /// pozemní a vodní jednotky jen od sebe navzájem.
    /// </para>
    /// <para>
    /// PROVIZORNÍ: všechny jednotky mají stejnou „váhu“ – stojící jednotka
    /// neuhýbá ochotněji než jdoucí a cizí jednotky se odpuzují stejně jako
    /// vlastní. Upřesní se s herním designem (např. „stojící spojenci uhnou“).
    /// </para>
    /// </remarks>
    internal static class Separation
    {
        /// <summary>
        /// Spočítá a provede odstrčení všech jednotek. Pozice v
        /// <see cref="NavigationRuntime.Positions"/> a mřížka musí být aktuální.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="navigation">Odvozená data pohybu (mřížka, pomocná pole).</param>
        /// <param name="maxRadius">Největší poloměr kolize mezi jednotkami (určuje dosah dotazu do mřížky).</param>
        public static void Apply(World world, NavigationRuntime navigation, Fix maxRadius)
        {
            IReadOnlyList<Entity> entities = world.Entities;
            FixVec2[] positions = navigation.Positions;
            FixVec2[] pushes = navigation.Pushes;
            SpatialGrid grid = navigation.Grid;

            // 1) Výpočet posunů – jen čte pozice, nic nemění.
            for (int i = 0; i < entities.Count; i++)
            {
                pushes[i] = ComputePush(entities, navigation, grid, positions, i, maxRadius);
            }

            // 2) Provedení. Každá jednotka mění jen svou pozici, takže pořadí už nehraje roli.
            for (int i = 0; i < entities.Count; i++)
            {
                if (pushes[i] == FixVec2.Zero)
                {
                    continue;
                }

                Entity entity = entities[i];
                entity.Position = TerrainCollision.Move(
                    world.Map,
                    entity.MovementIndex,
                    navigation.IsAirLayer(entity.MovementIndex),
                    entity.Position,
                    entity.Position + pushes[i]);
            }
        }

        /// <summary>Součet odstrčení jednotky <paramref name="index"/> od všech překrývajících se sousedů.</summary>
        private static FixVec2 ComputePush(IReadOnlyList<Entity> entities, NavigationRuntime navigation, SpatialGrid grid, FixVec2[] positions, int index, Fix maxRadius)
        {
            Entity self = entities[index];
            if (self.CollisionRadius == Fix.Zero)
            {
                return FixVec2.Zero;
            }

            bool selfAir = navigation.IsAirLayer(self.MovementIndex);
            FixVec2 position = positions[index];
            FixVec2 push = FixVec2.Zero;

            grid.GetCellRange(position, self.CollisionRadius + maxRadius, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int other in grid.GetCell(cx, cy))
                    {
                        if (other == index)
                        {
                            continue;
                        }

                        Entity neighbour = entities[other];
                        if (navigation.IsAirLayer(neighbour.MovementIndex) != selfAir)
                        {
                            continue;
                        }

                        Fix minDistance = self.CollisionRadius + neighbour.CollisionRadius;
                        FixVec2 delta = position - positions[other];
                        long distanceSquaredRaw = RawLengthSquared(delta);
                        if (distanceSquaredRaw >= minDistance.Raw * minDistance.Raw)
                        {
                            continue;
                        }

                        Fix distance = delta.Length();
                        Fix overlap = minDistance - distance;
                        FixVec2 away = distanceSquaredRaw == 0
                            ? CoincidentDirection(self.Id, neighbour.Id)
                            : delta.Normalized();

                        push += away * (overlap / MovementTuning.SeparationDivisor);
                    }
                }
            }

            // Omezení délky posunu – směr zůstane, zkrátí se jen délka.
            Fix max = MovementTuning.MaxSeparationPerTick;
            if (RawLengthSquared(push) > max.Raw * max.Raw)
            {
                push = push.Normalized() * max;
            }

            return push;
        }

        /// <summary>
        /// Směr odstrčení pro dvě jednotky na PŘESNĚ stejném místě (nulový
        /// vektor mezi nimi nemá směr). Úhel se odvodí z dvojice ID, takže
        /// je na všech počítačích stejný; jednotka s nižším ID jde opačným
        /// směrem než ta s vyšším – dvojice se rozestoupí symetricky.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: žádná náhoda ani pořadí zpracování – jen ID.
        /// Násobení velkými prvočísly „rozhází“ úhly, aby se hromádka jednotek
        /// na jednom bodě rozestoupila do různých stran, ne všechny po jedné přímce.
        /// </remarks>
        private static FixVec2 CoincidentDirection(EntityId self, EntityId other)
        {
            const uint MixA = 73_856_093;
            const uint MixB = 19_349_663;

            int lower = Math.Min(self.Value, other.Value);
            int higher = Math.Max(self.Value, other.Value);
            uint mixed = unchecked(((uint)lower * MixA) ^ ((uint)higher * MixB));

            // FullTurn je mocnina dvou, takže maska = zbytek po dělení počtem úhlů.
            int angle = (int)(mixed & (FixMath.FullTurn - 1));
            FixVec2 direction = FixVec2.FromAngle(angle);
            return self.Value < other.Value ? -direction : direction;
        }

        /// <summary>
        /// Druhá mocnina délky v surových jednotkách (škála 1024²) – přesně,
        /// bez zaokrouhlení, které dělá <see cref="FixVec2.LengthSquared"/>.
        /// Na mapě 1024 × 1024 nejvýš ~2,2 · 10¹², do <c>long</c> se vejde.
        /// </summary>
        internal static long RawLengthSquared(FixVec2 v)
        {
            return checked(v.X.Raw * v.X.Raw + v.Y.Raw * v.Y.Raw);
        }
    }
}
