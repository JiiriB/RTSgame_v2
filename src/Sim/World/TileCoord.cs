using System;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Souřadnice jedné dlaždice mapy (celá čísla). Dlaždice (X, Y) pokrývá
    /// oblast ⟨X; X+1) × ⟨Y; Y+1) v souřadnicích <see cref="FixVec2"/>.
    /// </summary>
    /// <remarks>
    /// Osa Y roste „dolů“ po řádcích textového souboru mapy: první řádek
    /// mřížky je Y = 0. Prezentace ji mapuje na osu Z ve 3D.
    /// </remarks>
    public readonly struct TileCoord : IEquatable<TileCoord>
    {
        /// <summary>Sloupec (0 = levý okraj mapy).</summary>
        public readonly int X;

        /// <summary>Řádek (0 = první řádek mřížky v souboru).</summary>
        public readonly int Y;

        /// <summary>Vytvoří souřadnici dlaždice.</summary>
        public TileCoord(int x, int y)
        {
            X = x;
            Y = y;
        }

        /// <summary>
        /// Střed dlaždice jako <see cref="FixVec2"/> (X + ½, Y + ½) –
        /// typické místo, kam se postaví jednotka nebo ložisko.
        /// </summary>
        public FixVec2 Center => new FixVec2(Fix.FromInt(X) + Fix.Half, Fix.FromInt(Y) + Fix.Half);

        /// <summary>
        /// Dlaždice, na které leží bod. Zaokrouhluje DOLŮ (k −∞), ne k nule:
        /// bod −0,5 patří dlaždici −1 (mimo mapu), ne dlaždici 0.
        /// </summary>
        public static TileCoord FromPosition(FixVec2 position)
        {
            return new TileCoord(position.X.FloorToInt(), position.Y.FloorToInt());
        }

        /// <summary>Porovnání po složkách.</summary>
        public static bool operator ==(TileCoord a, TileCoord b) => a.X == b.X && a.Y == b.Y;

        /// <summary>Opak <see cref="op_Equality"/>.</summary>
        public static bool operator !=(TileCoord a, TileCoord b) => !(a == b);

        /// <inheritdoc />
        public bool Equals(TileCoord other) => this == other;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is TileCoord other && Equals(other);

        /// <summary>
        /// Hash pro slovníky (jen pro vyhledávání – NIKDY se nepoužívá
        /// v hashi stavu ani k určení pořadí).
        /// </summary>
        public override int GetHashCode() => unchecked((X * 397) ^ Y);

        /// <inheritdoc />
        public override string ToString() => "[" + X + ", " + Y + "]";
    }
}
