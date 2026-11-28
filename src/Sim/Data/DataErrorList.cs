using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Sběrný seznam chyb při načítání dat. Načítání při chybě nekončí,
    /// pokračuje a sbírá další chyby; výjimka se vyhodí až na konci fáze
    /// (<see cref="ThrowIfAny"/>).
    /// </summary>
    internal sealed class DataErrorList
    {
        private readonly List<string> errors = new List<string>();

        /// <summary>Počet dosud nalezených chyb.</summary>
        public int Count => errors.Count;

        /// <summary>Přidá chybu. <paramref name="location"/> je soubor (příp. s cestou k poli).</summary>
        public void Add(string location, string message)
        {
            errors.Add(location + ": " + message);
        }

        /// <summary>Vyhodí <see cref="GameDataException"/>, pokud byla nalezena aspoň jedna chyba.</summary>
        public void ThrowIfAny()
        {
            if (errors.Count > 0)
            {
                throw new GameDataException(errors.ToArray());
            }
        }
    }
}
