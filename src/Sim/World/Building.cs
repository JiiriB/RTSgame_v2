using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Budova na mapě: blokuje své dlaždice, vidí do okolí a hotová může
    /// sloužit jako sklad surovin (<see cref="BuildingDef.Accepts"/>).
    /// Stavba (úkol 4.3) prochází stavy <see cref="BuildingState"/>:
    /// základy → ve stavbě → hotová. Životy a výroba přijdou později.
    /// </summary>
    /// <remarks>
    /// Stejně jako ložisko je to obdélník dlaždic s levým horním rohem
    /// <see cref="Origin"/>, zapsaný ve vrstvě skutečných překážek pod svým
    /// ID. ID je ze společné řady s jednotkami a ložisky (<see cref="World"/>),
    /// takže překážka jde k objektu vždy jednoznačně dohledat.
    /// Budova se nehýbe – průchodnost se mění jen jejím vznikem a zánikem.
    /// </remarks>
    public sealed class Building
    {
        /// <summary>Vytvoří budovu. Volá jen <see cref="World"/> (vytvoření, načtení).</summary>
        internal Building(EntityId id, int ownerId, BuildingDef type, TileCoord origin, BuildingState state, int buildProgress)
        {
            Id = id;
            OwnerId = ownerId;
            Type = type;
            Origin = origin;
            State = state;
            BuildProgress = buildProgress;
        }

        /// <summary>Jedinečné ID budovy (společná řada s jednotkami a ložisky).</summary>
        public EntityId Id { get; }

        /// <summary>Hráč, kterému budova patří (interní setter – převod při odchodu hráče).</summary>
        public int OwnerId { get; internal set; }

        /// <summary>Typ budovy z herních dat.</summary>
        public BuildingDef Type { get; }

        /// <summary>Levý horní roh budovy v dlaždicích.</summary>
        public TileCoord Origin { get; }

        /// <summary>Stav budovy (základy, ve stavbě, hotová).</summary>
        public BuildingState State { get; internal set; }

        /// <summary>
        /// Odvedená práce na stavbě v „krocích stavitele“: každý stavitel, který
        /// v kroku u stavby pracuje, přidá 1. Hotovo při <see cref="BuildingDef.BuildTime"/>.
        /// U hotové budovy = <see cref="BuildingDef.BuildTime"/>.
        /// </summary>
        public int BuildProgress { get; internal set; }

        /// <summary>True, pokud je budova dostavěná.</summary>
        public bool IsComplete => State == BuildingState.Complete;

        /// <summary>True, pokud budova blokuje své dlaždice (je ve vrstvě překážek) – vše kromě základů.</summary>
        public bool IsPlaced => State != BuildingState.Foundation;

        /// <summary>True, pokud se obdélník budovy překrývá s obdélníkem <paramref name="origin"/> × <paramref name="width"/> × <paramref name="height"/>.</summary>
        public bool Overlaps(TileCoord origin, int width, int height)
        {
            return origin.X < Origin.X + Width && Origin.X < origin.X + width
                && origin.Y < Origin.Y + Height && Origin.Y < origin.Y + height;
        }

        /// <summary>Šířka v dlaždicích (z typu).</summary>
        public int Width => Type.Width;

        /// <summary>Výška v dlaždicích (z typu).</summary>
        public int Height => Type.Height;

        /// <summary>
        /// Dlaždice, ze které budova „dívá“ (mlha války): dlaždice u středu
        /// obdélníku, u sudé velikosti ta vpravo dole od středu. Pevné
        /// pravidlo – kruh dohledu pak leží vždy stejně (DETERMINISMUS).
        /// </summary>
        public TileCoord ViewTile => new TileCoord(Origin.X + (Width / 2), Origin.Y + (Height / 2));

        /// <summary>True, pokud budova zabírá dlaždici <paramref name="tile"/>.</summary>
        public bool Covers(TileCoord tile)
        {
            return tile.X >= Origin.X && tile.X < Origin.X + Width
                && tile.Y >= Origin.Y && tile.Y < Origin.Y + Height;
        }

        /// <summary>Přidá data budovy do hashe stavu (pořadí jako ve <see cref="WriteTo"/>).</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add(OwnerId);
            hasher.Add(Type.Id);
            hasher.Add(Origin.X);
            hasher.Add(Origin.Y);
            hasher.Add((int)State);
            hasher.Add(BuildProgress);
        }

        /// <summary>Zapíše budovu do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id.Value);
            writer.Write(OwnerId);
            writer.Write(Type.Id);
            writer.Write(Origin.X);
            writer.Write(Origin.Y);
            writer.Write((byte)State);
            writer.Write(BuildProgress);
        }

        /// <summary>Načte budovu ze snapshotu – typ se dohledá v typech budov mapy.</summary>
        /// <exception cref="InvalidDataException">Při neznámém typu, neplatném hráči nebo poloze mimo mapu.</exception>
        internal static Building ReadFrom(BinaryReader reader, Map map)
        {
            var id = new EntityId(reader.ReadInt32());
            int ownerId = reader.ReadInt32();
            string typeId = reader.ReadString();
            var origin = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
            var state = (BuildingState)reader.ReadByte();
            int progress = reader.ReadInt32();

            BuildingDef? type = map.FindBuildingType(typeId);
            if (!id.IsValid || type == null || !World.IsValidPlayer(ownerId)
                || !map.IsInside(origin)
                || !map.IsInside(origin.X + type.Width - 1, origin.Y + type.Height - 1)
                || state < BuildingState.Foundation || state > BuildingState.Complete
                || progress < 0 || progress > type.BuildTime
                || (state == BuildingState.Complete) != (progress == type.BuildTime)
                || (state == BuildingState.Foundation && progress != 0))
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou budovu " + id + ".");
            }

            return new Building(id, ownerId, type, origin, state, progress);
        }
    }
}
