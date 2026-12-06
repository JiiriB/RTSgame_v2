using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Komponenta těžby stavitele (úkol 4.2): co umí (rychlost těžby, nosnost),
    /// co nese a jakou práci právě dělá. Mají ji jen jednotky s rolí
    /// <c>builder</c>; ostatní jednotky mají <see cref="Entity.Gatherer"/> null.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Vzor <b>entity-component</b>: data jedné mechaniky jsou pohromadě ve
    /// vlastní třídě, entita jen drží odkaz. Systém (<see cref="Systems.GatheringSystem"/>)
    /// pak pracuje jen s entitami, které komponentu mají.
    /// </para>
    /// <para>
    /// Vše je stav hry (hash, snapshot): uložená hra uprostřed cesty se sklizní
    /// musí po načtení dojít do stejného skladu se stejným nákladem.
    /// Odkazy na ložisko a sklad jsou <see cref="EntityId"/>, ne objekty
    /// (CLAUDE.md, „Serializovatelný stav“).
    /// </para>
    /// <para>
    /// <b>Proč zlomek <see cref="Progress"/>.</b> Těžba je pomalejší než jedna
    /// surovina za krok (2 / s = 1/5 za krok, u dřeva ještě × 4/5). Každý krok
    /// se proto přičte zlomek a celá surovina se z ložiska vezme, až zlomek
    /// dosáhne 1. Vše ve fixed-pointu – žádný float, výsledek je všude stejný.
    /// </para>
    /// </remarks>
    public sealed class Gatherer
    {
        /// <summary>Nejdelší id suroviny, které snapshot přijme (pojistka proti poškozenému souboru).</summary>
        private const int MaxResourceIdLength = 64;

        /// <summary>Vytvoří komponentu stavitele s parametry z dat jednotky.</summary>
        internal Gatherer(Fix gatherRate, int carryCapacity)
        {
            GatherRate = gatherRate;
            CarryCapacity = carryCapacity;
        }

        /// <summary>Rychlost těžby v surovinách za krok (<c>gather_rate</c>), před násobičem ložiska.</summary>
        public Fix GatherRate { get; }

        /// <summary>Kolik suroviny stavitel unese (<c>carry_capacity</c>).</summary>
        public int CarryCapacity { get; }

        /// <summary>Fáze práce.</summary>
        public GatherPhase Phase { get; internal set; }

        /// <summary>
        /// Ložisko, u kterého stavitel pracuje (nebo ke kterému se po odnesení
        /// nákladu vrátí); <see cref="EntityId.None"/> bez úkolu.
        /// </summary>
        public EntityId DepositId { get; internal set; }

        /// <summary>
        /// Surovina, kterou stavitel těží (<c>resource</c> ložiska). Podle ní
        /// hledá další ložisko, když to současné zmizí. Prázdné bez úkolu.
        /// </summary>
        public string ResourceId { get; internal set; } = string.Empty;

        /// <summary>Pracovní dlaždice u ložiska (rezervovaná) ve fázích <see cref="GatherPhase.ToDeposit"/> a <see cref="GatherPhase.Gathering"/>.</summary>
        public TileCoord WorkTile { get; internal set; }

        /// <summary>Sklad, kam nese náklad (fáze <see cref="GatherPhase.ToStorage"/>); jinak <see cref="EntityId.None"/>.</summary>
        public EntityId StorageId { get; internal set; }

        /// <summary>Surovina, kterou nese (<c>yields</c> ložiska); prázdné, když nic nenese.</summary>
        public string CarriedResource { get; internal set; } = string.Empty;

        /// <summary>Kolik suroviny nese (0 až <see cref="CarryCapacity"/>).</summary>
        public int CarriedAmount { get; internal set; }

        /// <summary>Rozpracovaný zlomek další suroviny (0 ≤ Progress &lt; 1).</summary>
        public Fix Progress { get; internal set; }

        /// <summary>
        /// Kolikrát po sobě se stavitel nedostal tam, kam šel (cíl nedosažitelný,
        /// cesta zablokovaná). Po <see cref="Systems.GatheringSystem.MaxRetries"/>
        /// pokusech to vzdá. Úspěšná těžba či odevzdání počítadlo vynuluje.
        /// </summary>
        public int Retries { get; internal set; }

        /// <summary>True, pokud stavitel drží rezervaci místa u ložiska (jde k němu nebo těží).</summary>
        public bool HoldsSlot => Phase == GatherPhase.ToDeposit || Phase == GatherPhase.Gathering;

        /// <summary>Zruší úkol (příkaz k pohybu, zastavení) – náklad si stavitel nechá.</summary>
        internal void ClearTask()
        {
            Phase = GatherPhase.Idle;
            DepositId = EntityId.None;
            ResourceId = string.Empty;
            WorkTile = default;
            StorageId = EntityId.None;
            Progress = Fix.Zero;
            Retries = 0;
        }

        /// <summary>Vysype náklad (stavitel začíná těžit jinou surovinu).</summary>
        internal void DropCargo()
        {
            CarriedResource = string.Empty;
            CarriedAmount = 0;
        }

        /// <summary>Přidá data komponenty do hashe (pořadí jako ve <see cref="WriteTo"/>).</summary>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(GatherRate);
            hasher.Add(CarryCapacity);
            hasher.Add((int)Phase);
            hasher.Add(DepositId);
            hasher.Add(ResourceId);
            hasher.Add(WorkTile.X);
            hasher.Add(WorkTile.Y);
            hasher.Add(StorageId);
            hasher.Add(CarriedResource);
            hasher.Add(CarriedAmount);
            hasher.Add(Progress);
            hasher.Add(Retries);
        }

        /// <summary>Zapíše komponentu do snapshotu.</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(GatherRate.Raw);
            writer.Write(CarryCapacity);
            writer.Write((byte)Phase);
            writer.Write(DepositId.Value);
            writer.Write(ResourceId);
            writer.Write(WorkTile.X);
            writer.Write(WorkTile.Y);
            writer.Write(StorageId.Value);
            writer.Write(CarriedResource);
            writer.Write(CarriedAmount);
            writer.Write(Progress.Raw);
            writer.Write(Retries);
        }

        /// <summary>
        /// Načte komponentu ze snapshotu a ověří vnitřní soulad (fáze odpovídá
        /// vyplněným polím, náklad v mezích nosnosti).
        /// </summary>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static Gatherer ReadFrom(BinaryReader reader, Map map)
        {
            var gatherer = new Gatherer(Fix.FromRaw(reader.ReadInt64()), reader.ReadInt32())
            {
                Phase = (GatherPhase)reader.ReadByte(),
                DepositId = new EntityId(reader.ReadInt32()),
                ResourceId = reader.ReadString(),
                WorkTile = new TileCoord(reader.ReadInt32(), reader.ReadInt32()),
                StorageId = new EntityId(reader.ReadInt32()),
                CarriedResource = reader.ReadString(),
                CarriedAmount = reader.ReadInt32(),
                Progress = Fix.FromRaw(reader.ReadInt64()),
                Retries = reader.ReadInt32(),
            };

            bool valid = gatherer.GatherRate > Fix.Zero && gatherer.GatherRate <= DataLimits.MaxGatherRate
                && gatherer.CarryCapacity >= 1 && gatherer.CarryCapacity <= DataLimits.MaxResourceAmount
                && gatherer.Phase >= GatherPhase.Idle && gatherer.Phase <= GatherPhase.WaitingForSlot
                && gatherer.ResourceId.Length <= MaxResourceIdLength
                && gatherer.CarriedResource.Length <= MaxResourceIdLength
                && gatherer.CarriedAmount >= 0 && gatherer.CarriedAmount <= gatherer.CarryCapacity
                && (gatherer.CarriedAmount > 0) == (gatherer.CarriedResource.Length > 0)
                && gatherer.Progress >= Fix.Zero && gatherer.Progress < Fix.One
                && gatherer.Retries >= 0
                && (gatherer.Phase == GatherPhase.Idle) == (gatherer.ResourceId.Length == 0)
                && (gatherer.Phase == GatherPhase.ToStorage) == gatherer.StorageId.IsValid
                && (!gatherer.HoldsSlot || (gatherer.DepositId.IsValid && map.IsInside(gatherer.WorkTile)));
            if (!valid)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný stav těžby stavitele.");
            }

            return gatherer;
        }
    }
}
