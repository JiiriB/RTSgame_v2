using Rts.Sim.Core;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Jednotka promítnutá na obrazovku – podklad pro výběr myší (<see cref="ObjectPicker"/>).
    /// Promítnutí (3D → pixely) dělá kamera Godotu, výběr z hotových čísel je čistá logika.
    /// </summary>
    public readonly struct ScreenUnit
    {
        /// <summary>Vytvoří záznam.</summary>
        public ScreenUnit(EntityId id, int ownerId, string unitTypeId, float x, float y, float radiusPixels, float depth)
        {
            Id = id;
            OwnerId = ownerId;
            UnitTypeId = unitTypeId;
            X = x;
            Y = y;
            RadiusPixels = radiusPixels;
            Depth = depth;
        }

        /// <summary>Jednotka.</summary>
        public EntityId Id { get; }

        /// <summary>Vlastník.</summary>
        public int OwnerId { get; }

        /// <summary>Typ jednotky z dat (pro dvojklik „všechny stejného typu“), nebo prázdný.</summary>
        public string UnitTypeId { get; }

        /// <summary>Střed těla na obrazovce v pixelech.</summary>
        public float X { get; }

        /// <summary>Střed těla na obrazovce v pixelech (osa dolů).</summary>
        public float Y { get; }

        /// <summary>Poloměr „klikací“ plochy v pixelech.</summary>
        public float RadiusPixels { get; }

        /// <summary>Vzdálenost od kamery – při překryvu vyhraje bližší.</summary>
        public float Depth { get; }
    }
}
