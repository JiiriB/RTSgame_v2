using System;
using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Výjimka při načítání herních dat. Obsahuje VŠECHNY nalezené chyby
    /// najednou (ne jen první), aby šlo opravit data jedním průchodem.
    /// Podle CLAUDE.md (sekce 5) chyba v datech zastaví start hry.
    /// </summary>
    public sealed class GameDataException : Exception
    {
        /// <summary>Vytvoří výjimku se seznamem chyb ve tvaru „soubor: pole: popis“.</summary>
        public GameDataException(IReadOnlyList<string> errors)
            : base("Chyby v herních datech (" + errors.Count + "):\n  " + string.Join("\n  ", errors))
        {
            Errors = errors;
        }

        /// <summary>Jednotlivé chyby ve tvaru „soubor: pole: popis“.</summary>
        public IReadOnlyList<string> Errors { get; }
    }
}
