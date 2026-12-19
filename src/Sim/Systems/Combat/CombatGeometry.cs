using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Systems.Combat
{
    /// <summary>
    /// Geometrie souboje (úkol 5.1): je cíl v dostřelu, jak daleko je budova.
    /// Vše celočíselně v surových jednotkách <see cref="Fix"/> (1/1024 dlaždice).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Dostřel se měří od okraje k okraji</b> (rozhodnutí úkolu 5.1, k potvrzení):
    /// mezera mezi kolizními kruhy útočníka a cíle, u budovy mezera mezi kruhem
    /// útočníka a obdélníkem budovy. Proč ne od středu ke středu: velká jednotka
    /// nebo budova by pak byla pro bojovníka zblízka (dostřel 1) nedosažitelná –
    /// její střed je dál než 1 dlaždice od jakéhokoli místa, kam může útočník dojít.
    /// Měří se vodorovně (2D), výška letu se nepočítá (CLAUDE.md „Cíle útoku“).
    /// </para>
    /// <para>
    /// Porovnávají se DRUHÉ MOCNINY vzdáleností – odmocnina (i celočíselná)
    /// je zbytečná práce. Největší hodnota: (2²⁰)² × 2 ≈ 2,2 × 10¹² – v <c>long</c>
    /// s velkou rezervou (CLAUDE.md, „Fixed-point“).
    /// </para>
    /// </remarks>
    public static class CombatGeometry
    {
        /// <summary>
        /// Je jednotka <paramref name="target"/> v dostřelu <paramref name="range"/>
        /// útočníka <paramref name="attacker"/>? Vzdálenost středů ≤ dostřel + oba poloměry.
        /// </summary>
        public static bool IsUnitInRange(Entity attacker, Entity target, Fix range)
        {
            long reach = range.Raw + attacker.CollisionRadius.Raw + target.CollisionRadius.Raw;
            return DistanceSquaredRaw(attacker.Position, target.Position) <= reach * reach;
        }

        /// <summary>
        /// Je obdélník budovy v dostřelu <paramref name="range"/> útočníka?
        /// Vzdálenost středu útočníka k nejbližšímu bodu obdélníku ≤ dostřel + poloměr útočníka.
        /// </summary>
        public static bool IsRectInRange(Entity attacker, TileCoord origin, int width, int height, Fix range)
        {
            long reach = range.Raw + attacker.CollisionRadius.Raw;
            return DistanceSquaredToRectRaw(attacker.Position, origin, width, height) <= reach * reach;
        }

        /// <summary>
        /// Druhá mocnina vzdálenosti bodu od obdélníku dlaždic (0 uvnitř), v surových
        /// jednotkách². Obdélník sahá od levého horního rohu dlaždice <paramref name="origin"/>
        /// po pravý dolní roh dlaždice <c>origin + (width − 1, height − 1)</c>.
        /// </summary>
        /// <remarks>
        /// Princip: nejbližší bod obdélníku k bodu P dostaneme „sevřením“ (clamp)
        /// každé souřadnice P do rozsahu obdélníku na dané ose.
        /// </remarks>
        public static long DistanceSquaredToRectRaw(FixVec2 point, TileCoord origin, int width, int height)
        {
            long minX = (long)origin.X * Fix.Scale;
            long minY = (long)origin.Y * Fix.Scale;
            long maxX = (long)(origin.X + width) * Fix.Scale;
            long maxY = (long)(origin.Y + height) * Fix.Scale;
            long dx = point.X.Raw < minX ? minX - point.X.Raw : (point.X.Raw > maxX ? point.X.Raw - maxX : 0);
            long dy = point.Y.Raw < minY ? minY - point.Y.Raw : (point.Y.Raw > maxY ? point.Y.Raw - maxY : 0);
            return (dx * dx) + (dy * dy);
        }

        /// <summary>Druhá mocnina vzdálenosti dvou bodů v surových jednotkách².</summary>
        public static long DistanceSquaredRaw(FixVec2 a, FixVec2 b)
        {
            long dx = a.X.Raw - b.X.Raw;
            long dy = a.Y.Raw - b.Y.Raw;
            return (dx * dx) + (dy * dy);
        }

        /// <summary>Je vzdálenost bodů nejvýš <paramref name="distance"/>?</summary>
        public static bool IsWithin(FixVec2 a, FixVec2 b, Fix distance)
        {
            return DistanceSquaredRaw(a, b) <= distance.Raw * distance.Raw;
        }

        /// <summary>Střed obdélníku dlaždic (geometrický, ve fixed-pointu).</summary>
        public static FixVec2 RectCenter(TileCoord origin, int width, int height)
        {
            return new FixVec2(
                Fix.FromRaw(((2L * origin.X) + width) * Fix.Scale / 2),
                Fix.FromRaw(((2L * origin.Y) + height) * Fix.Scale / 2));
        }
    }
}
