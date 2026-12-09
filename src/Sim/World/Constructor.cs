using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Komponenta stavby stavitele (úkol 4.3): co umí postavit a jakou stavbu
    /// právě dělá. Mají ji jen jednotky s rolí <c>builder</c>, stejně jako
    /// komponentu těžby (<see cref="Gatherer"/>); stavitel ale vždy dělá jen
    /// jednu práci – zadání stavby ruší těžbu a naopak.
    /// </summary>
    /// <remarks>
    /// Stavba má tři fáze stavitele: cesta na místo (<see cref="ConstructPhase.ToSite"/>),
    /// stavění (<see cref="ConstructPhase.Building"/>) a čekání u stavby, na které
    /// už staví nejvíc stavitelů (<see cref="ConstructPhase.Waiting"/>, úkol 4.5).
    /// Dokud stavba není zahájená,
    /// stavitel zná jen plánovaný typ a místo (<see cref="BuildingTypeId"/>,
    /// <see cref="SiteOrigin"/>); po zahájení ji odkazuje přes <see cref="SiteId"/>
    /// (<see cref="EntityId"/>, ne objekt – CLAUDE.md, „Serializovatelný stav“).
    /// </remarks>
    public sealed class Constructor
    {
        /// <summary>Nejvíc budov v <c>can_build</c> a nejdelší id, které snapshot přijme (pojistka).</summary>
        private const int MaxSnapshotListLength = 64;

        private readonly string[] canBuild;

        /// <summary>Vytvoří komponentu se seznamem budov, které stavitel umí postavit.</summary>
        internal Constructor(IReadOnlyList<string> canBuild)
        {
            this.canBuild = new string[canBuild.Count];
            for (int i = 0; i < this.canBuild.Length; i++)
            {
                this.canBuild[i] = canBuild[i];
            }
        }

        /// <summary>Id budov, které stavitel umí postavit (<c>can_build</c> z dat).</summary>
        public IReadOnlyList<string> CanBuild => canBuild;

        /// <summary>Fáze práce.</summary>
        public ConstructPhase Phase { get; internal set; }

        /// <summary>Typ stavěné budovy; prázdné bez úkolu.</summary>
        public string BuildingTypeId { get; internal set; } = string.Empty;

        /// <summary>Levý horní roh plochy stavby.</summary>
        public TileCoord SiteOrigin { get; internal set; }

        /// <summary>Zahájená stavba, u které stavitel pracuje; <see cref="EntityId.None"/>, dokud není zahájená.</summary>
        public EntityId SiteId { get; internal set; }

        /// <summary>Dlaždice u plochy, na kterou stavitel jde / kde staví (každý stavitel jinou).</summary>
        public TileCoord WorkTile { get; internal set; }

        /// <summary>Kolikrát po sobě stavitel nedošel, kam šel (pojistka jako u těžby).</summary>
        public int Retries { get; internal set; }

        /// <summary>True, pokud je stavitel u zahájené stavby – staví, nebo čeká na místo.</summary>
        public bool IsAtSite => Phase == ConstructPhase.Building || Phase == ConstructPhase.Waiting;

        /// <summary>True, pokud umí postavit budovu <paramref name="buildingId"/>.</summary>
        public bool CanBuildType(string buildingId)
        {
            foreach (string id in canBuild)
            {
                if (id == buildingId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Zruší úkol (jiný příkaz, konec stavby, stavba nezahájena).</summary>
        internal void ClearTask()
        {
            Phase = ConstructPhase.Idle;
            BuildingTypeId = string.Empty;
            SiteOrigin = default;
            SiteId = EntityId.None;
            WorkTile = default;
            Retries = 0;
        }

        /// <summary>Přidá data komponenty do hashe (pořadí jako ve <see cref="WriteTo"/>).</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(canBuild.Length);
            foreach (string id in canBuild)
            {
                hasher.Add(id);
            }

            hasher.Add((int)Phase);
            hasher.Add(BuildingTypeId);
            hasher.Add(SiteOrigin.X);
            hasher.Add(SiteOrigin.Y);
            hasher.Add(SiteId);
            hasher.Add(WorkTile.X);
            hasher.Add(WorkTile.Y);
            hasher.Add(Retries);
        }

        /// <summary>Zapíše komponentu do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(canBuild.Length);
            foreach (string id in canBuild)
            {
                writer.Write(id);
            }

            writer.Write((byte)Phase);
            writer.Write(BuildingTypeId);
            writer.Write(SiteOrigin.X);
            writer.Write(SiteOrigin.Y);
            writer.Write(SiteId.Value);
            writer.Write(WorkTile.X);
            writer.Write(WorkTile.Y);
            writer.Write(Retries);
        }

        /// <summary>Načte komponentu ze snapshotu a ověří vnitřní soulad.</summary>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static Constructor ReadFrom(BinaryReader reader, Map map)
        {
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxSnapshotListLength)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný seznam can_build.");
            }

            var ids = new string[count];
            for (int i = 0; i < count; i++)
            {
                ids[i] = reader.ReadString();
            }

            var constructor = new Constructor(ids)
            {
                Phase = (ConstructPhase)reader.ReadByte(),
                BuildingTypeId = reader.ReadString(),
                SiteOrigin = new TileCoord(reader.ReadInt32(), reader.ReadInt32()),
                SiteId = new EntityId(reader.ReadInt32()),
                WorkTile = new TileCoord(reader.ReadInt32(), reader.ReadInt32()),
                Retries = reader.ReadInt32(),
            };

            bool idle = constructor.Phase == ConstructPhase.Idle;
            bool valid = constructor.Phase >= ConstructPhase.Idle && constructor.Phase <= ConstructPhase.Waiting
                && Array.TrueForAll(ids, id => id.Length <= MaxSnapshotListLength && map.FindBuildingType(id) != null)
                && idle == (constructor.BuildingTypeId.Length == 0)
                && (idle || (map.FindBuildingType(constructor.BuildingTypeId) != null && map.IsInside(constructor.SiteOrigin) && map.IsInside(constructor.WorkTile)))
                && (!constructor.IsAtSite || constructor.SiteId.IsValid)
                && constructor.Retries >= 0;
            if (!valid)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný stav stavby stavitele.");
            }

            return constructor;
        }
    }
}
