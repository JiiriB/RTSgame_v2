using System;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Převod bodu z prezentace (float, kam hráč klikl) na fixed-point pro Command.
    /// </summary>
    /// <remarks>
    /// DETERMINISMUS: float se tu smí použít, protože převod proběhne JEN na počítači
    /// hráče, který kliká. Do simulace (a po síti k ostatním) jde už hotové celé číslo
    /// <see cref="Fix.Raw"/> uvnitř Commandu – všichni dostanou bit po bitu stejný bod.
    /// Kdyby se float převáděl až v simulaci na každém počítači, mohl by se lišit
    /// zaokrouhlením (to je přesně chyba, které pravidla v sekci 1 brání).
    /// </remarks>
    public static class FixConvert
    {
        /// <summary>Float (dlaždice) → <see cref="Fix"/>, zaokrouhleno na nejbližší 1/1024.</summary>
        public static Fix FromFloat(float value) => Fix.FromRaw((long)MathF.Round(value * Fix.Scale));

        /// <summary>
        /// Bod kliknutí na zemi → bod uvnitř mapy (klik za okraj mapy míří na okraj).
        /// </summary>
        public static FixVec2 GroundPoint(float x, float z, Map map)
        {
            long maxX = ((long)map.Width * Fix.Scale) - 1;
            long maxY = ((long)map.Height * Fix.Scale) - 1;
            return new FixVec2(
                Fix.FromRaw(Math.Clamp(FromFloat(x).Raw, 0, maxX)),
                Fix.FromRaw(Math.Clamp(FromFloat(z).Raw, 0, maxY)));
        }
    }
}
