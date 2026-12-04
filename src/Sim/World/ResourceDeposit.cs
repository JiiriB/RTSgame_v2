using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Živé ložisko suroviny ve světě: jakého je typu, kde leží, kolik dlaždic
    /// zabírá a kolik suroviny zbývá. Na rozdíl od statické <see cref="MapDeposit"/>
    /// je to DYNAMICKÝ stav (zásoba ubývá těžbou, ložisko může zmizet) –
    /// patří do hashe i do snapshotu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ložisko má <see cref="EntityId"/> ze stejné řady jako jednotky. Stavitel
    /// si pak cíl těžby pamatuje jako obyčejné ID (CLAUDE.md, sekce 2:
    /// odkazy jen přes <see cref="EntityId"/>) a jedno ID nikdy neoznačuje
    /// dvě různé věci. ID se nikdy znovu nepoužije – znalost týmu díky tomu
    /// pozná, že zapamatovaný objekt zmizel, už podle toho, že na jeho místě
    /// je jiné ID (nebo žádné).
    /// </para>
    /// <para>
    /// Ložisko je obdélník <see cref="Width"/> × <see cref="Height"/> dlaždic
    /// s levým horním rohem <see cref="Origin"/>. Všechny jeho dlaždice blokují
    /// pohyb pozemních, vodních i hybridních jednotek (CLAUDE.md, „Ložiska surovin“).
    /// </para>
    /// </remarks>
    public sealed class ResourceDeposit
    {
        /// <summary>Vytvoří ložisko. Volá jen <see cref="World"/>.</summary>
        internal ResourceDeposit(EntityId id, DepositTypeDef type, TileCoord origin, int amount)
        {
            Id = id;
            Type = type;
            Origin = origin;
            Amount = amount;
        }

        /// <summary>Jedinečné ID ložiska (sdílená řada s jednotkami).</summary>
        public EntityId Id { get; }

        /// <summary>Typ ložiska z <c>deposits.json</c>.</summary>
        public DepositTypeDef Type { get; }

        /// <summary>Id suroviny z <c>resources.json</c>.</summary>
        public string ResourceId => Type.ResourceId;

        /// <summary>Levý horní roh (dlaždice s nejmenším X a Y).</summary>
        public TileCoord Origin { get; }

        /// <summary>Šířka v dlaždicích (z typu).</summary>
        public int Width => Type.Width;

        /// <summary>Výška v dlaždicích (z typu).</summary>
        public int Height => Type.Height;

        /// <summary>Zbývající zásoba. Mění ji jen simulace (těžba, úkol 4.1).</summary>
        public int Amount { get; internal set; }

        /// <summary>True, pokud je ložisko vytěžené.</summary>
        public bool IsDepleted => Amount <= 0;

        /// <summary>Leží dlaždice uvnitř ložiska?</summary>
        public bool Covers(TileCoord tile)
        {
            return tile.X >= Origin.X && tile.X < Origin.X + Width
                && tile.Y >= Origin.Y && tile.Y < Origin.Y + Height;
        }

        /// <summary>
        /// Přidá data ložiska do hashe stavu.
        /// DETERMINISMUS: stejné pořadí polí jako v <see cref="WriteTo"/>.
        /// </summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add(Type.Id);
            hasher.Add(Origin.X);
            hasher.Add(Origin.Y);
            hasher.Add(Amount);
        }

        /// <summary>
        /// Zapíše ložisko do snapshotu. Typ se ukládá jen jako id – data typu
        /// (velikost, surovina) jsou pravidla hry, ne stav. Text zapisuje
        /// <c>BinaryWriter</c> jako délku + bajty UTF-8 – na všech počítačích stejně.
        /// </summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id.Value);
            writer.Write(Type.Id);
            writer.Write(Origin.X);
            writer.Write(Origin.Y);
            writer.Write(Amount);
        }

        /// <summary>Načte ložisko ze snapshotu – přesný opak <see cref="WriteTo"/>.</summary>
        /// <exception cref="InvalidDataException">Při neplatných datech (neznámý typ, ložisko mimo mapu).</exception>
        internal static ResourceDeposit ReadFrom(BinaryReader reader, Map map)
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
                throw new InvalidDataException("Snapshot obsahuje neplatné ložisko " + id + ".");
            }

            return new ResourceDeposit(id, type, origin, amount);
        }
    }
}
