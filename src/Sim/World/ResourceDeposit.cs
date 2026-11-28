using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Živé ložisko suroviny ve světě: kde leží, jakou surovinu dává
    /// a kolik jí zbývá. Na rozdíl od statické <see cref="MapDeposit"/>
    /// je to DYNAMICKÝ stav (zásoba ubývá těžbou) – patří do hashe i do snapshotu.
    /// </summary>
    /// <remarks>
    /// Ložisko má <see cref="EntityId"/> ze stejné řady jako jednotky. Stavitel
    /// si pak cíl těžby pamatuje jako obyčejné ID (CLAUDE.md, sekce 2:
    /// odkazy jen přes <see cref="EntityId"/>) a jedno ID nikdy neoznačuje
    /// dvě různé věci.
    /// </remarks>
    public sealed class ResourceDeposit
    {
        /// <summary>Vytvoří ložisko. Volá jen <see cref="World"/>.</summary>
        internal ResourceDeposit(EntityId id, string resourceId, TileCoord tile, int amount)
        {
            Id = id;
            ResourceId = resourceId;
            Tile = tile;
            Amount = amount;
        }

        /// <summary>Jedinečné ID ložiska (sdílená řada s jednotkami).</summary>
        public EntityId Id { get; }

        /// <summary>Id suroviny z <c>resources.json</c>.</summary>
        public string ResourceId { get; }

        /// <summary>Dlaždice, na které ložisko leží.</summary>
        public TileCoord Tile { get; }

        /// <summary>Zbývající zásoba. Mění ji jen simulace (těžba, úkol 4.1).</summary>
        public int Amount { get; internal set; }

        /// <summary>True, pokud je ložisko vytěžené.</summary>
        public bool IsDepleted => Amount <= 0;

        /// <summary>
        /// Přidá data ložiska do hashe stavu.
        /// DETERMINISMUS: stejné pořadí polí jako v <see cref="WriteTo"/>.
        /// </summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add(ResourceId);
            hasher.Add(Tile.X);
            hasher.Add(Tile.Y);
            hasher.Add(Amount);
        }

        /// <summary>
        /// Zapíše ložisko do snapshotu. Text (id suroviny) zapisuje
        /// <c>BinaryWriter</c> jako délku + bajty UTF-8 – na všech počítačích stejně.
        /// </summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id.Value);
            writer.Write(ResourceId);
            writer.Write(Tile.X);
            writer.Write(Tile.Y);
            writer.Write(Amount);
        }

        /// <summary>Načte ložisko ze snapshotu – přesný opak <see cref="WriteTo"/>.</summary>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static ResourceDeposit ReadFrom(BinaryReader reader, Map map)
        {
            var id = new EntityId(reader.ReadInt32());
            string resourceId = reader.ReadString();
            var tile = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
            int amount = reader.ReadInt32();

            if (!id.IsValid || resourceId.Length == 0 || !map.IsInside(tile) || amount < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatné ložisko " + id + ".");
            }

            return new ResourceDeposit(id, resourceId, tile, amount);
        }
    }
}
