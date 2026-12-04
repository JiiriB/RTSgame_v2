using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Objekt dynamické vrstvy tak, jak si ho tým PAMATUJE (naposledy viděný
    /// stav): ID, typ, poloha a zásoba v okamžiku, kdy ho tým viděl naposledy.
    /// Objekt už ve skutečnosti nemusí existovat (strom vykácený v mlze).
    /// </summary>
    /// <remarks>
    /// Zatím jsou dynamickou vrstvou jen ložiska; budovy (úkol 4.2) přibudou
    /// jako další druh objektu se stejnými pravidly. Je to stav simulace –
    /// je v hashi i ve snapshotu (CLAUDE.md: „Znalost týmů je součást stavu“).
    /// </remarks>
    public sealed class KnownObject
    {
        /// <summary>Vytvoří záznam. Volá jen <see cref="TeamKnowledge"/>.</summary>
        internal KnownObject(EntityId id, DepositTypeDef type, TileCoord origin, int amount)
        {
            Id = id;
            Type = type;
            Origin = origin;
            Amount = amount;
        }

        /// <summary>ID objektu (stejné jako ve skutečnosti).</summary>
        public EntityId Id { get; }

        /// <summary>Typ ložiska.</summary>
        public DepositTypeDef Type { get; }

        /// <summary>Levý horní roh.</summary>
        public TileCoord Origin { get; }

        /// <summary>Šířka v dlaždicích.</summary>
        public int Width => Type.Width;

        /// <summary>Výška v dlaždicích.</summary>
        public int Height => Type.Height;

        /// <summary>Zásoba, jakou tým viděl naposledy.</summary>
        public int Amount { get; internal set; }

        /// <summary>Přidá záznam do hashe. DETERMINISMUS: stejné pořadí jako <see cref="WriteTo"/>.</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add(Type.Id);
            hasher.Add(Origin.X);
            hasher.Add(Origin.Y);
            hasher.Add(Amount);
        }

        /// <summary>Zapíše záznam do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id.Value);
            writer.Write(Type.Id);
            writer.Write(Origin.X);
            writer.Write(Origin.Y);
            writer.Write(Amount);
        }

        /// <summary>Načte záznam ze snapshotu – přesný opak <see cref="WriteTo"/>.</summary>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static KnownObject ReadFrom(BinaryReader reader, Map map)
        {
            var id = new EntityId(reader.ReadInt32());
            string typeId = reader.ReadString();
            var origin = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
            int amount = reader.ReadInt32();

            DepositTypeDef? type = map.FindDepositType(typeId);
            if (!id.IsValid || type == null || amount < 0
                || !map.IsInside(origin)
                || !map.IsInside(origin.X + type.Width - 1, origin.Y + type.Height - 1))
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný zapamatovaný objekt " + id + ".");
            }

            return new KnownObject(id, type, origin, amount);
        }
    }
}
