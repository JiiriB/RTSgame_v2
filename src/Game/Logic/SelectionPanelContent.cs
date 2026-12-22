using System.Collections.Generic;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Obsah spodního panelu (úkol 6.4) – výsledek <see cref="SelectionPanelBuilder.Describe"/>.
    /// Vyplněná je jen část podle <see cref="Kind"/>.
    /// </summary>
    public sealed class SelectionPanelContent
    {
        /// <summary>Prázdný panel (nic vybráno).</summary>
        public static readonly SelectionPanelContent Empty = new SelectionPanelContent { LayoutKey = "none" };

        /// <summary>Co panel ukazuje.</summary>
        public SelectionPanelKind Kind { get; init; }

        /// <summary>Jedna jednotka (<see cref="SelectionPanelKind.SingleUnit"/>).</summary>
        public UnitPanelInfo? Unit { get; init; }

        /// <summary>Budova (<see cref="SelectionPanelKind.Building"/>).</summary>
        public BuildingPanelInfo? Building { get; init; }

        /// <summary>Ikony mřížky (<see cref="SelectionPanelKind.UnitGrid"/>), nejvýš <see cref="SelectionPanelBuilder.MaxGridEntries"/>.</summary>
        public IReadOnlyList<UnitGridEntry> Grid { get; init; } = new List<UnitGridEntry>();

        /// <summary>Kolik vybraných jednotek se do mřížky nevešlo (ukáže se „+N“).</summary>
        public int GridOverflow { get; init; }

        /// <summary>Nabídka staveb – neprázdná, když je ve výběru vlastní stavitel.</summary>
        public IReadOnlyList<BuildOption> BuildOptions { get; init; } = new List<BuildOption>();

        /// <summary>
        /// Klíč rozložení: mění se, jen když je potřeba ovládací prvky přestavět
        /// (jiný výběr, jiná fronta, jiné schopnosti). Při stejném klíči zobrazení
        /// jen přepíše čísla a pruhy – vytvářet prvky Godotu každý snímek by bylo drahé.
        /// </summary>
        public string LayoutKey { get; init; } = string.Empty;
    }
}
