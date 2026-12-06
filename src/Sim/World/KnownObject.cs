using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Objekt dynamické vrstvy tak, jak si ho tým PAMATUJE (naposledy viděný
    /// stav): ID, druh, typ, poloha a zásoba (u ložiska) či vlastník (u budovy)
    /// v okamžiku, kdy ho tým viděl naposledy. Objekt už ve skutečnosti nemusí
    /// existovat (strom vykácený v mlze, zničená budova).
    /// </summary>
    /// <remarks>
    /// Dynamickou vrstvu tvoří ložiska a budovy (od úkolu 4.2). Oba druhy mají
    /// stejná pravidla – obdélník dlaždic, který blokuje pohyb a nehýbe se –
    /// takže jim stačí jeden záznam s polem <see cref="Kind"/>. Je to stav
    /// simulace – je v hashi i ve snapshotu (CLAUDE.md: „Znalost týmů je
    /// součást stavu“).
    /// </remarks>
    public sealed class KnownObject
    {
        /// <summary>Hodnota <see cref="OwnerId"/> u ložiska (ložiska nikomu nepatří).</summary>
        public const int NoOwner = -1;

        /// <summary>Záznam o ložisku. Volá jen <see cref="TeamKnowledge"/>.</summary>
        internal KnownObject(EntityId id, DepositTypeDef type, TileCoord origin, int amount)
        {
            Id = id;
            Kind = KnownObjectKind.Deposit;
            DepositType = type;
            Origin = origin;
            Width = type.Width;
            Height = type.Height;
            Amount = amount;
            OwnerId = NoOwner;
        }

        /// <summary>Záznam o budově. Volá jen <see cref="TeamKnowledge"/>.</summary>
        internal KnownObject(EntityId id, BuildingDef type, TileCoord origin, int ownerId)
        {
            Id = id;
            Kind = KnownObjectKind.Building;
            BuildingType = type;
            Origin = origin;
            Width = type.Width;
            Height = type.Height;
            OwnerId = ownerId;
        }

        /// <summary>ID objektu (stejné jako ve skutečnosti).</summary>
        public EntityId Id { get; }

        /// <summary>Druh objektu: ložisko, nebo budova.</summary>
        public KnownObjectKind Kind { get; }

        /// <summary>Typ ložiska; null u budovy.</summary>
        public DepositTypeDef? DepositType { get; }

        /// <summary>Typ budovy; null u ložiska.</summary>
        public BuildingDef? BuildingType { get; }

        /// <summary>Levý horní roh.</summary>
        public TileCoord Origin { get; }

        /// <summary>Šířka v dlaždicích.</summary>
        public int Width { get; }

        /// <summary>Výška v dlaždicích.</summary>
        public int Height { get; }

        /// <summary>
        /// Zásoba ložiska, jak ji tým viděl naposledy (0 = vyčerpané ložisko,
        /// které zůstalo stát). U budovy vždy 0.
        /// </summary>
        public int Amount { get; internal set; }

        /// <summary>Vlastník budovy, jak ho tým viděl naposledy; <see cref="NoOwner"/> u ložiska.</summary>
        public int OwnerId { get; internal set; }

        /// <summary>True, pokud zapamatovaný objekt zabírá dlaždici <paramref name="tile"/>.</summary>
        public bool Covers(TileCoord tile)
        {
            return tile.X >= Origin.X && tile.X < Origin.X + Width
                && tile.Y >= Origin.Y && tile.Y < Origin.Y + Height;
        }

        /// <summary>True, pokud jde o ložisko s nenulovou zapamatovanou zásobou (dá se z něj těžit).</summary>
        public bool IsGatherableDeposit => Kind == KnownObjectKind.Deposit && Amount > 0;

        /// <summary>Přidá záznam do hashe (pořadí jako ve <see cref="WriteTo"/>).</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add((int)Kind);
            hasher.Add(TypeId);
            hasher.Add(Origin.X);
            hasher.Add(Origin.Y);
            hasher.Add(Amount);
            hasher.Add(OwnerId);
        }

        /// <summary>Zapíše záznam do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id.Value);
            writer.Write((byte)Kind);
            writer.Write(TypeId);
            writer.Write(Origin.X);
            writer.Write(Origin.Y);
            writer.Write(Amount);
            writer.Write(OwnerId);
        }

        /// <summary>Načte záznam ze snapshotu; typ se dohledá v typech ložisek či budov mapy.</summary>
        /// <exception cref="InvalidDataException">Při neznámém druhu či typu nebo poloze mimo mapu.</exception>
        internal static KnownObject ReadFrom(BinaryReader reader, Map map)
        {
            var id = new EntityId(reader.ReadInt32());
            var kind = (KnownObjectKind)reader.ReadByte();
            string typeId = reader.ReadString();
            var origin = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
            int amount = reader.ReadInt32();
            int ownerId = reader.ReadInt32();

            KnownObject? known = null;
            if (kind == KnownObjectKind.Deposit && ownerId == NoOwner && amount >= 0)
            {
                DepositTypeDef? type = map.FindDepositType(typeId);
                known = type == null ? null : new KnownObject(id, type, origin, amount);
            }
            else if (kind == KnownObjectKind.Building && World.IsValidPlayer(ownerId) && amount == 0)
            {
                BuildingDef? type = map.FindBuildingType(typeId);
                known = type == null ? null : new KnownObject(id, type, origin, ownerId);
            }

            if (known == null || !id.IsValid
                || !map.IsInside(origin)
                || !map.IsInside(origin.X + known.Width - 1, origin.Y + known.Height - 1))
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný zapamatovaný objekt " + id + ".");
            }

            return known;
        }

        /// <summary>Id typu (ložiska nebo budovy) – do hashe a snapshotu.</summary>
        private string TypeId => DepositType?.Id ?? BuildingType!.Id;
    }
}
