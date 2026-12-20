using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Jedna budova nebo ložisko tak, jak ho má prezentace nakreslit
    /// (z pohledu týmu – viz <see cref="StaticObjectCollector"/>).
    /// </summary>
    public readonly struct StaticObjectInfo
    {
        /// <summary>Vytvoří záznam.</summary>
        public StaticObjectInfo(KnownObjectKind kind, TileCoord origin, int width, int height, VisualDef visual, int ownerId, BuildingState state, int progressPercent, bool depleted)
        {
            Kind = kind;
            Origin = origin;
            Width = width;
            Height = height;
            Visual = visual;
            OwnerId = ownerId;
            State = state;
            ProgressPercent = progressPercent;
            Depleted = depleted;
        }

        /// <summary>Budova, nebo ložisko.</summary>
        public KnownObjectKind Kind { get; }

        /// <summary>Levý horní roh v dlaždicích.</summary>
        public TileCoord Origin { get; }

        /// <summary>Šířka v dlaždicích.</summary>
        public int Width { get; }

        /// <summary>Výška (hloubka) v dlaždicích.</summary>
        public int Height { get; }

        /// <summary>Zástupný tvar a barva z dat.</summary>
        public VisualDef Visual { get; }

        /// <summary>Vlastník budovy, u ložiska <see cref="KnownObject.NoOwner"/>.</summary>
        public int OwnerId { get; }

        /// <summary>Stav budovy (základy / rozestavěná / hotová). Ložisko: <see cref="BuildingState.Complete"/>.</summary>
        public BuildingState State { get; }

        /// <summary>Průběh stavby 0–100 %. Nepřátelská budova v mlze: 100.</summary>
        public int ProgressPercent { get; }

        /// <summary>Vyčerpané trvalé ložisko (3 × 3, zůstává a blokuje).</summary>
        public bool Depleted { get; }
    }
}
