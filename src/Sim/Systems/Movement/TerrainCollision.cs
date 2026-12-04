using System;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Kolize s terénem: zajistí, že žádný posun jednotky (vlastní pohyb ani
    /// odstrčení jinou jednotkou) ji nedostane na dlaždici, kam její způsob
    /// pohybu nesmí. Tím je „uvíznutí ve skále“ vyloučené z principu,
    /// ne až kontrolou po faktu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Jednotka se vůči terénu bere jako BOD (svůj střed); poloměr kolize
    /// se uplatní jen mezi jednotkami. Vizuálně tak může jednotka u zdi
    /// zasahovat do skály o svůj poloměr. PROVIZORNÍ – stačí pro prototyp.
    /// </para>
    /// <para>
    /// Pravidlo rohů je stejné jako v grafu hledání cesty
    /// (<see cref="Pathfinding.MovementGrid"/>): šikmý přechod na sousední
    /// dlaždici je povolený, jen když jsou průchozí obě dlaždice, přes jejichž
    /// roh vede. Jinak by jednotka proklouzla mezi dvěma skalami, které se
    /// dotýkají rohem, a ocitla by se v jiné oblasti dosažitelnosti.
    /// Pokud se pravidlo změní tam, musí se změnit i tady.
    /// </para>
    /// <para>
    /// Překážky na dlaždicích (ložiska, později budovy) dostává třída jako pole
    /// <c>blocked</c> s jednou položkou na dlaždici (nenulová = blokováno).
    /// Pro skutečné kolize je to SKUTEČNOST (<see cref="ObstacleLayer"/>),
    /// pro plánování cesty ZNALOST týmu (<see cref="TeamKnowledge"/>) – stejný
    /// kód, jiný zdroj dat. <c>null</c> = žádné překážky, jen terén.
    /// </para>
    /// <para>
    /// Při nárazu jednotka „sklouzne“ podél překážky (wall sliding): zkusí
    /// zachovat aspoň pohyb po ose X, pak po ose Y. Bez toho by se jednotka,
    /// která do zdi narazí šikmo, úplně zastavila.
    /// </para>
    /// </remarks>
    internal static class TerrainCollision
    {
        /// <summary>
        /// Nejdelší dílčí krok (½ dlaždice). Delší posun (rychlost až 4 dlaždice
        /// za krok, DataLimits) se rozdělí na dílčí kroky, aby jednotka nikdy
        /// nepřeskočila celou dlaždici – každý dílčí krok tak změní dlaždici
        /// nejvýš o 1 v každé ose a pravidlo rohů jde ověřit.
        /// </summary>
        private const long MaxSubstepRaw = Fix.Scale / 2;

        /// <summary>
        /// Posune jednotku z <paramref name="from"/> směrem k <paramref name="to"/>,
        /// jak daleko to terén dovolí.
        /// </summary>
        /// <param name="map">Mapa.</param>
        /// <param name="blocked">Překážky na dlaždicích (skutečnost), nebo null.</param>
        /// <param name="movementIndex">Způsob pohybu jednotky.</param>
        /// <param name="ignoresTerrain">True pro letce – omezuje je jen okraj mapy.</param>
        /// <param name="from">Současná pozice.</param>
        /// <param name="to">Požadovaná pozice.</param>
        /// <returns>Nová pozice – vždy na mapě a (kromě letců) na průchozí dlaždici.</returns>
        public static FixVec2 Move(Map map, int[]? blocked, int movementIndex, bool ignoresTerrain, FixVec2 from, FixVec2 to)
        {
            to = ClampToMap(map, to);
            if (ignoresTerrain || from == to)
            {
                return to;
            }

            long dx = to.X.Raw - from.X.Raw;
            long dy = to.Y.Raw - from.Y.Raw;
            long longest = Math.Max(Math.Abs(dx), Math.Abs(dy));
            long steps = (longest + MaxSubstepRaw - 1) / MaxSubstepRaw;

            FixVec2 current = from;
            for (long k = 1; k <= steps; k++)
            {
                // Dílčí cíl se počítá vždy z původního úseku (ne přičítáním),
                // takže se zaokrouhlovací chyby nesčítají a poslední bod je přesně „to“.
                var next = new FixVec2(
                    Fix.FromRaw(from.X.Raw + dx * k / steps),
                    Fix.FromRaw(from.Y.Raw + dy * k / steps));

                FixVec2 moved = SingleStep(map, blocked, movementIndex, current, next);
                if (moved != next)
                {
                    // Náraz: zbytek pohybu by počítal s trasou, kterou jednotka nejde.
                    return moved;
                }

                current = next;
            }

            return current;
        }

        /// <summary>
        /// True, pokud jednotka smí přejít z dlaždice <paramref name="from"/>
        /// na sousední (nebo stejnou) dlaždici <paramref name="to"/>.
        /// </summary>
        /// <remarks>
        /// Používá se i při sledování cesty: z dlaždice, která je s další
        /// dlaždicí cesty „krokově sousední“, vede k libovolnému bodu té dlaždice
        /// přímka jen přes průchozí terén (dvě sousední dlaždice tvoří obdélník,
        /// šikmé s průchozími rohy čtverec 2 × 2 – obojí konvexní).
        /// </remarks>
        public static bool CanStep(Map map, int[]? blocked, int movementIndex, TileCoord from, TileCoord to)
        {
            if (from == to)
            {
                return true;
            }

            int dx = to.X - from.X;
            int dy = to.Y - from.Y;
            if (dx < -1 || dx > 1 || dy < -1 || dy > 1 || !map.IsInside(to) || !IsOpen(map, blocked, movementIndex, to.X, to.Y))
            {
                return false;
            }

            if (dx != 0 && dy != 0)
            {
                // Pravidlo rohů – obě dlaždice „přes roh“ musí být průchozí.
                return IsOpen(map, blocked, movementIndex, to.X, from.Y) && IsOpen(map, blocked, movementIndex, from.X, to.Y);
            }

            return true;
        }

        /// <summary>
        /// Jeden dílčí krok (nejvýš ½ dlaždice): celý, nebo po jedné ose, nebo nic.
        /// </summary>
        private static FixVec2 SingleStep(Map map, int[]? blocked, int movementIndex, FixVec2 from, FixVec2 to)
        {
            TileCoord fromTile = TileCoord.FromPosition(from);
            if (CanStep(map, blocked, movementIndex, fromTile, TileCoord.FromPosition(to)))
            {
                return to;
            }

            var slideX = new FixVec2(to.X, from.Y);
            if (slideX != from && CanStep(map, blocked, movementIndex, fromTile, TileCoord.FromPosition(slideX)))
            {
                return slideX;
            }

            var slideY = new FixVec2(from.X, to.Y);
            if (slideY != from && CanStep(map, blocked, movementIndex, fromTile, TileCoord.FromPosition(slideY)))
            {
                return slideY;
            }

            return from;
        }

        /// <summary>
        /// Ořízne bod na mapu: 0 ≤ X ≤ šířka − 1/1024 (pravý okraj už k mapě
        /// nepatří, viz <see cref="Map.IsInside(FixVec2)"/>).
        /// </summary>
        /// <summary>
        /// Je dlaždice (x, y) průchozí: terén to způsobu pohybu dovolí a nestojí
        /// na ní překážka? Dlaždice musí být na mapě.
        /// </summary>
        internal static bool IsOpen(Map map, int[]? blocked, int movementIndex, int x, int y)
        {
            return map.IsPassable(movementIndex, x, y)
                && (blocked == null || blocked[(y * map.Width) + x] == ObstacleLayer.Empty);
        }

        private static FixVec2 ClampToMap(Map map, FixVec2 point)
        {
            long maxX = map.Width * Fix.Scale - 1;
            long maxY = map.Height * Fix.Scale - 1;
            return new FixVec2(
                Fix.FromRaw(Math.Clamp(point.X.Raw, 0, maxX)),
                Fix.FromRaw(Math.Clamp(point.Y.Raw, 0, maxY)));
        }
    }
}
