using Godot;
using Rts.Sim;

namespace Rts.Game
{
    /// <summary>
    /// Kořenový uzel hlavní scény (<c>scenes/Main.tscn</c>).
    /// Zatím jen ověřuje, že Godot projekt vidí knihovnu simulace.
    /// Později bude vlastnit instanci simulace a předávat její stav
    /// prezentačním uzlům (pouze ke čtení – viz CLAUDE.md, sekce 2).
    /// </summary>
    public partial class Main : Node3D
    {
        /// <summary>
        /// Godot volá <c>_Ready</c> jednou, když je uzel i jeho potomci
        /// připraveni ve stromu scény. Vypíše do konzole editoru, že je
        /// simulace připojena.
        /// </summary>
        public override void _Ready()
        {
            GD.Print($"RTS prototyp: simulace '{SimAssembly.Name}' je připojena.");
        }
    }
}
