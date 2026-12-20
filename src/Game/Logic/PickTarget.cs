using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Na co hráč klikl: jednotka, budova, ložisko, nebo nic (zem).
    /// Obsahuje jen to, co hráč VIDÍ – vlastníka a polohu podle zobrazení
    /// (u budovy v mlze podle znalosti týmu), ne podle skutečnosti.
    /// </summary>
    public readonly struct PickTarget
    {
        /// <summary>Klik na zem – žádný objekt.</summary>
        public static readonly PickTarget None = default;

        /// <summary>Vytvoří cíl.</summary>
        public PickTarget(PickKind kind, EntityId id, int ownerId, FixVec2 center, bool underConstruction)
        {
            Kind = kind;
            Id = id;
            OwnerId = ownerId;
            Center = center;
            UnderConstruction = underConstruction;
        }

        /// <summary>Druh cíle.</summary>
        public PickKind Kind { get; }

        /// <summary>Id objektu.</summary>
        public EntityId Id { get; }

        /// <summary>Vlastník (u ložiska <see cref="KnownObject.NoOwner"/>).</summary>
        public int OwnerId { get; }

        /// <summary>Střed objektu (značka odezvy, cíl pohybu u objektů, kam se jen dojde).</summary>
        public FixVec2 Center { get; }

        /// <summary>Budova ještě není hotová (základy nebo rozestavěná).</summary>
        public bool UnderConstruction { get; }

        /// <summary>Cíl pro jednotku.</summary>
        public static PickTarget ForUnit(Entity unit) => new PickTarget(PickKind.Unit, unit.Id, unit.OwnerId, unit.Position, false);

        /// <summary>Cíl pro budovu nebo ložisko tak, jak ho kreslí zobrazení.</summary>
        public static PickTarget ForStatic(StaticObjectInfo info)
        {
            // Střed obdélníku: roh + polovina rozměru (celočíselně ve fixed-pointu, přesně).
            var center = new FixVec2(
                Fix.FromInt(info.Origin.X) + Fix.FromFraction(info.Width, 2),
                Fix.FromInt(info.Origin.Y) + Fix.FromFraction(info.Height, 2));
            PickKind kind = info.Kind == KnownObjectKind.Building ? PickKind.Building : PickKind.Deposit;
            return new PickTarget(kind, info.Id, info.OwnerId, center, kind == PickKind.Building && info.State != BuildingState.Complete);
        }
    }
}
