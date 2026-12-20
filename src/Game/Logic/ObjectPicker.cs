using System;
using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Výběr objektu myší (úkol 6.2): jednotka pod kurzorem, jednotky v obdélníku,
    /// budova nebo ložisko na dlaždici.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Jednotky se vybírají <b>v prostoru obrazovky</b>: každá je kruh kolem svého
    /// promítnutého středu. Kdyby se paprsek myši protnul se zemí a hledala se
    /// jednotka u průsečíku, klik na hlavu vysoké jednotky by se trefil do země
    /// ZA ní (kamera je šikmo). Budovy a ložiska jsou velké a nízké, u nich stačí
    /// dlaždice pod kurzorem.
    /// </para>
    /// <para>
    /// Vybírá se jen z toho, co je nakreslené – co hráč nevidí, nejde vybrat ani
    /// zadat jako cíl (rozhodnuto 12/2026).
    /// </para>
    /// </remarks>
    public static class ObjectPicker
    {
        /// <summary>Tolerance kliknutí kolem jednotky v pixelech (malé jednotky jdou trefit i oddálené).</summary>
        public const float ClickTolerancePixels = 6f;

        /// <summary>
        /// Jednotka pod kurzorem: ta, jejíž kruh (+ tolerance) bod obsahuje
        /// a je k bodu nejblíž; při stejné vzdálenosti bližší ke kameře.
        /// </summary>
        /// <returns>Id jednotky, nebo neplatné id.</returns>
        public static EntityId PickUnit(IReadOnlyList<ScreenUnit> units, float x, float y)
        {
            EntityId best = default;
            float bestDistance = float.MaxValue;
            float bestDepth = float.MaxValue;
            foreach (ScreenUnit unit in units)
            {
                float dx = unit.X - x;
                float dy = unit.Y - y;
                float distance = MathF.Sqrt((dx * dx) + (dy * dy));
                if (distance > unit.RadiusPixels + ClickTolerancePixels)
                {
                    continue;
                }

                if (distance < bestDistance || (distance == bestDistance && unit.Depth < bestDepth))
                {
                    best = unit.Id;
                    bestDistance = distance;
                    bestDepth = unit.Depth;
                }
            }

            return best;
        }

        /// <summary>
        /// Jednotky hráča <paramref name="ownerId"/>, jejichž střed leží v obdélníku
        /// (rohy v libovolném pořadí – táhnout jde všemi směry).
        /// </summary>
        public static List<EntityId> UnitsInRectangle(IReadOnlyList<ScreenUnit> units, int ownerId, float x0, float y0, float x1, float y1)
        {
            float minX = MathF.Min(x0, x1);
            float maxX = MathF.Max(x0, x1);
            float minY = MathF.Min(y0, y1);
            float maxY = MathF.Max(y0, y1);
            var result = new List<EntityId>();
            foreach (ScreenUnit unit in units)
            {
                if (unit.OwnerId == ownerId && unit.X >= minX && unit.X <= maxX && unit.Y >= minY && unit.Y <= maxY)
                {
                    result.Add(unit.Id);
                }
            }

            return result;
        }

        /// <summary>
        /// Vlastní jednotky stejného typu jako <paramref name="like"/>, které jsou na obrazovce
        /// (dvojklik). Seznam <paramref name="units"/> už obsahuje jen jednotky v okně.
        /// </summary>
        public static List<EntityId> SameType(IReadOnlyList<ScreenUnit> units, ScreenUnit like)
        {
            var result = new List<EntityId>();
            foreach (ScreenUnit unit in units)
            {
                if (unit.OwnerId == like.OwnerId && string.Equals(unit.UnitTypeId, like.UnitTypeId, StringComparison.Ordinal))
                {
                    result.Add(unit.Id);
                }
            }

            return result;
        }

        /// <summary>Budova nebo ložisko na dlaždici (z nakreslených objektů).</summary>
        /// <returns>False, když na dlaždici nic není.</returns>
        public static bool TryPickStatic(IReadOnlyList<StaticObjectInfo> shown, int tileX, int tileY, out StaticObjectInfo found)
        {
            foreach (StaticObjectInfo info in shown)
            {
                if (info.Covers(tileX, tileY))
                {
                    found = info;
                    return true;
                }
            }

            found = default;
            return false;
        }
    }
}
