using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Výsledek kliknutí: Commandy pro simulaci a údaje pro okamžitou odezvu
    /// (značka na zemi v místě <see cref="Marker"/> v barvě podle <see cref="Kind"/>).
    /// </summary>
    public sealed class IssuedOrder
    {
        /// <summary>Žádný rozkaz.</summary>
        public static readonly IssuedOrder Nothing = new IssuedOrder(OrderKind.None, FixVec2.Zero, new List<Command>());

        /// <summary>Vytvoří rozkaz.</summary>
        public IssuedOrder(OrderKind kind, FixVec2 marker, List<Command> commands)
        {
            Kind = kind;
            Marker = marker;
            Commands = commands;
        }

        /// <summary>Druh rozkazu.</summary>
        public OrderKind Kind { get; }

        /// <summary>Kde ukázat značku odezvy.</summary>
        public FixVec2 Marker { get; }

        /// <summary>Commandy k odeslání (prázdné = nic).</summary>
        public IReadOnlyList<Command> Commands { get; }
    }
}
