using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Systems;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Budova na mapě: blokuje své dlaždice, vidí do okolí a hotová může
    /// sloužit jako sklad surovin (<see cref="BuildingDef.Accepts"/>).
    /// Stavba (úkol 4.3) prochází stavy <see cref="BuildingState"/>:
    /// základy → ve stavbě → hotová. Hotová budova vyrábí jednotky z fronty
    /// výroby a má bod shromáždění (úkol 4.4). Od úkolu 5.1 má životy a dá se zničit.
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
        /// <summary>Fronta výroby: první položka se právě vyrábí.</summary>
        private readonly List<ProductionItem> queue = new List<ProductionItem>();

        /// <summary>Vytvoří budovu. Volá jen <see cref="World"/> (vytvoření, načtení).</summary>
        internal Building(EntityId id, int ownerId, BuildingDef type, TileCoord origin, BuildingState state, int buildProgress, IReadOnlyList<ResourceAmount> paidCost)
        {
            Id = id;
            OwnerId = ownerId;
            Type = type;
            Origin = origin;
            State = state;
            BuildProgress = buildProgress;
            PaidCost = CostRecord.Copy(paidCost);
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
        /// Odvedená práce na stavbě v jednotkách 1/60 „kroku práce“ (úkol 4.5):
        /// stavitelé u stavby přidají za krok 60 / 30 / 20 / 15 / 12 jednotek
        /// (<see cref="ConstructionSystem.WorkPerTick"/>). Hotovo při
        /// <see cref="RequiredWork"/> = <c>build_time</c> × 60; u hotové budovy právě tolik.
        /// </summary>
        public int BuildProgress { get; internal set; }

        /// <summary>Práce potřebná k dokončení: <c>build_time</c> × <see cref="ConstructionSystem.WorkUnitsPerTick"/>.</summary>
        public int RequiredWork => Type.BuildTime * ConstructionSystem.WorkUnitsPerTick;

        /// <summary>
        /// Skutečně zaplacená cena stavby (úkol 4.5) – z ní se počítá vrácení
        /// 50 % při zrušení. Budova postavená mimo stavbu (start zápasu, testy)
        /// nic nezaplatila: prázdný seznam.
        /// </summary>
        public IReadOnlyList<ResourceAmount> PaidCost { get; }

        /// <summary>
        /// POMOCNÉ POČITADLO kroku stavby (ne stav): kolik stavitelů drží místo
        /// na stavbě. <see cref="ConstructionSystem"/> ho během kroku naplní
        /// a na jeho konci vynuluje – mezi kroky je vždy 0, proto není v hashi
        /// ani ve snapshotu.
        /// </summary>
        internal int SlotHoldersThisTick { get; set; }

        /// <summary>
        /// Utržené poškození (úkol 5.1). Životy se z něj ODVOZUJÍ
        /// (<see cref="GetHp"/>), takže se nikde neukládají dvakrát: životy
        /// rozestavěné budovy rostou s průběhem stavby samy, poškození zůstává.
        /// </summary>
        public int DamageTaken { get; internal set; }

        /// <summary>
        /// Nejvyšší životy budovy v tomto okamžiku (úkol 5.1, rozhodnuto 12/2026):
        /// hotová budova <c>max_hp</c>; rozestavěná začíná na
        /// <see cref="CombatRules.ConstructionStartHpPercent"/> % <c>max_hp</c> (aspoň 1)
        /// a roste úměrně odvedené práci; základy 0 (nejdou napadnout – ještě neblokují plochu).
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: celočíselně, zaokrouhlení dolů. Největší mezivýsledek
        /// max_hp × práce ≈ 10⁶ × 2,2 × 10⁶ = 2,2 × 10¹² – vejde se do <c>long</c>.
        /// </remarks>
        public int CurrentMaxHp(CombatRules rules)
        {
            switch (State)
            {
                case BuildingState.Complete:
                    return Type.MaxHp;
                case BuildingState.Foundation:
                    return 0;
                default:
                    long start = Math.Max(1L, (long)Type.MaxHp * rules.ConstructionStartHpPercent / PercentBase);
                    long grown = (Type.MaxHp - start) * BuildProgress / RequiredWork;
                    return (int)(start + grown);
            }
        }

        /// <summary>Aktuální životy: <see cref="CurrentMaxHp"/> − <see cref="DamageTaken"/> (≤ 0 = zničená).</summary>
        public int GetHp(CombatRules rules) => CurrentMaxHp(rules) - DamageTaken;

        /// <summary>Procenta: 100 = celé.</summary>
        private const int PercentBase = 100;

        /// <summary>Pomocné počitadlo kroku (ne stav): kolik stavitelů čeká u stavby na místo.</summary>
        internal int WaitersThisTick { get; set; }

        /// <summary>Pomocné počitadlo kroku (ne stav): kolik stavitelů v tomto kroku skutečně staví.</summary>
        internal int WorkersThisTick { get; set; }

        /// <summary>Fronta výroby (úkol 4.4) – první položka se vyrábí, ostatní čekají.</summary>
        public IReadOnlyList<ProductionItem> ProductionQueue => queue;

        /// <summary>
        /// Kolik kroků se už vyrábí první položka fronty. Hotovo při
        /// <c>build_time</c> jednotky; pak jednotka vznikne, jakmile může
        /// vyjít (<see cref="Hold"/>). 0 při prázdné frontě.
        /// </summary>
        public int ProductionProgress { get; internal set; }

        /// <summary>Číslo, které dostane příští položka fronty (<see cref="ProductionItem.Id"/>).</summary>
        public int NextProductionItemId { get; private set; } = 1;

        /// <summary>Proč hotová jednotka čeká v budově (hláška jen jednou), nebo <see cref="ProductionHold.None"/>.</summary>
        public ProductionHold Hold { get; internal set; }

        /// <summary>True, pokud má budova nastavený bod shromáždění.</summary>
        public bool HasRallyPoint { get; private set; }

        /// <summary>Bod shromáždění (platný, jen když <see cref="HasRallyPoint"/>); jinak nula.</summary>
        public FixVec2 RallyPoint { get; private set; }

        /// <summary>
        /// Ložisko, na kterém bod shromáždění leží (stavitel ho začne těžit),
        /// nebo <see cref="EntityId.None"/> = bod na zemi.
        /// </summary>
        public EntityId RallyDepositId { get; private set; }

        /// <summary>
        /// Objekt (nepřátelská jednotka nebo budova), na který bod shromáždění ukazuje
        /// (úkol 5.4), nebo <see cref="EntityId.None"/>. <see cref="RallyPoint"/> je pak
        /// jeho poslední známé místo: dokud ho tým vidí (budovu zná), posouvá se s ním
        /// (<see cref="Systems.ProductionSystem"/>); po zničení cíle se ID zapomene a bod
        /// zůstane jako bod na zemi v místě cíle.
        /// Od úkolu 5.5 to může být i vlastní nebo spojenecká JEDNOTKA – nové jednotky
        /// ji pak následují (<see cref="Systems.FollowSystem"/>); bod se s ní posouvá
        /// a po její smrti zůstane jako bod na zemi v místě smrti.
        /// </summary>
        public EntityId RallyTargetId { get; private set; }

        /// <summary>
        /// Skupina cílových míst jednotek poslaných na bod shromáždění
        /// (<see cref="Entity.ArrivalGroupId"/>). Přidělí se při nastavení bodu –
        /// jednotky téhož bodu se rozmístí do společné šestiúhelníkové mřížky,
        /// i když každá má vlastní rozkaz. 0 bez bodu.
        /// </summary>
        public int RallyArrivalGroup { get; private set; }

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

        /// <summary>Zařadí jednotku na konec fronty se zaplacenou cenou <paramref name="paidCost"/> (odečítá volající).</summary>
        internal ProductionItem Enqueue(UnitDef unitType, IReadOnlyList<ResourceAmount> paidCost)
        {
            var item = new ProductionItem(NextProductionItemId, unitType, paidCost);
            NextProductionItemId = checked(NextProductionItemId + 1);
            queue.Add(item);
            return item;
        }

        /// <summary>Index položky s číslem <paramref name="itemId"/>, nebo −1.</summary>
        public int IndexOfItem(int itemId)
        {
            for (int i = 0; i < queue.Count; i++)
            {
                if (queue[i].Id == itemId)
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Odebere položku na indexu <paramref name="index"/>. Byla-li první
        /// (rozpracovaná), další položka začíná od nuly a čekání se ruší.
        /// </summary>
        internal ProductionItem RemoveItemAt(int index)
        {
            ProductionItem item = queue[index];
            queue.RemoveAt(index);
            if (index == 0)
            {
                ProductionProgress = 0;
                Hold = ProductionHold.None;
            }

            return item;
        }

        /// <summary>
        /// Nastaví bod shromáždění (na zemi, na ložisku, nebo na nepřátelském objektu
        /// <paramref name="targetId"/>) se skupinou cílových míst.
        /// </summary>
        internal void SetRallyPoint(FixVec2 point, EntityId depositId, int arrivalGroup, EntityId targetId = default)
        {
            HasRallyPoint = true;
            RallyPoint = point;
            RallyDepositId = depositId;
            RallyArrivalGroup = arrivalGroup;
            RallyTargetId = targetId;
        }

        /// <summary>Posune bod shromáždění na objektu na jeho poslední známé místo.</summary>
        internal void MoveRallyPoint(FixVec2 point) => RallyPoint = point;

        /// <summary>Cíl bodu shromáždění byl zničen – bod zůstane jako bod na zemi v jeho místě.</summary>
        internal void ClearRallyTarget() => RallyTargetId = EntityId.None;

        /// <summary>Zruší bod shromáždění.</summary>
        internal void ClearRallyPoint()
        {
            HasRallyPoint = false;
            RallyPoint = FixVec2.Zero;
            RallyDepositId = EntityId.None;
            RallyArrivalGroup = 0;
            RallyTargetId = EntityId.None;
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
            hasher.Add(DamageTaken);
            CostRecord.AddToHash(ref hasher, PaidCost);

            // Výroba a bod shromáždění (úkol 4.4).
            hasher.Add(queue.Count);
            foreach (ProductionItem item in queue)
            {
                hasher.Add(item.Id);
                hasher.Add(item.UnitType.Id);
                CostRecord.AddToHash(ref hasher, item.PaidCost);
            }

            hasher.Add(ProductionProgress);
            hasher.Add(NextProductionItemId);
            hasher.Add((int)Hold);
            hasher.Add(HasRallyPoint);
            hasher.Add(RallyPoint);
            hasher.Add(RallyDepositId);
            hasher.Add(RallyArrivalGroup);
            hasher.Add(RallyTargetId);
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
            writer.Write(DamageTaken);
            CostRecord.Write(writer, PaidCost);

            writer.Write(queue.Count);
            foreach (ProductionItem item in queue)
            {
                writer.Write(item.Id);
                writer.Write(item.UnitType.Id);
                CostRecord.Write(writer, item.PaidCost);
            }

            writer.Write(ProductionProgress);
            writer.Write(NextProductionItemId);
            writer.Write((byte)Hold);
            writer.Write(HasRallyPoint);
            writer.Write(RallyPoint.X.Raw);
            writer.Write(RallyPoint.Y.Raw);
            writer.Write(RallyDepositId.Value);
            writer.Write(RallyArrivalGroup);
            writer.Write(RallyTargetId.Value);
        }

        /// <summary>
        /// Načte budovu ze snapshotu – typ budovy i vyráběných jednotek se dohledá
        /// v typech mapy. Kontroluje vnitřní soulad fronty a bodu shromáždění
        /// (čísel skupin cílových míst kontroluje <see cref="World"/>).
        /// </summary>
        /// <param name="reader">Zdroj dat snapshotu.</param>
        /// <param name="map">Mapa s typy budov a jednotek.</param>
        /// <param name="queueLimit">Nejdelší fronta výroby (<see cref="World.ProductionQueueLimit"/> ze snapshotu).</param>
        /// <exception cref="InvalidDataException">Při neznámém typu, neplatném hráči, poloze mimo mapu nebo nesouhlasné frontě.</exception>
        internal static Building ReadFrom(BinaryReader reader, Map map, int queueLimit)
        {
            var id = new EntityId(reader.ReadInt32());
            int ownerId = reader.ReadInt32();
            string typeId = reader.ReadString();
            var origin = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
            var state = (BuildingState)reader.ReadByte();
            int progress = reader.ReadInt32();
            int damage = reader.ReadInt32();
            IReadOnlyList<ResourceAmount> paid = CostRecord.Read(reader);

            BuildingDef? type = map.FindBuildingType(typeId);
            int required = type == null ? 0 : type.BuildTime * ConstructionSystem.WorkUnitsPerTick;
            if (!id.IsValid || type == null || !World.IsValidPlayer(ownerId)
                || !map.IsInside(origin)
                || !map.IsInside(origin.X + type.Width - 1, origin.Y + type.Height - 1)
                || state < BuildingState.Foundation || state > BuildingState.Complete
                || progress < 0 || progress > required
                || (state == BuildingState.Complete) != (progress == required)
                || (state == BuildingState.Foundation && progress != 0))
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou budovu " + id + ".");
            }

            var building = new Building(id, ownerId, type, origin, state, progress, paid)
            {
                DamageTaken = damage,
            };

            // Zničená budova (životy ≤ 0) zmizí ve stejném kroku – do snapshotu se nedostane.
            if (damage < 0 || (damage > 0 && building.GetHp(map.Combat) <= 0))
            {
                throw new InvalidDataException("Snapshot: budova " + id + " má neplatné poškození.");
            }

            int queueLength = reader.ReadInt32();
            if (queueLength < 0 || queueLength > queueLimit || (queueLength > 0 && state != BuildingState.Complete))
            {
                throw new InvalidDataException("Snapshot: budova " + id + " má neplatnou frontu výroby.");
            }

            int previousItem = 0;
            for (int i = 0; i < queueLength; i++)
            {
                int itemId = reader.ReadInt32();
                UnitDef? unitType = map.FindUnitType(reader.ReadString());
                IReadOnlyList<ResourceAmount> itemPaid = CostRecord.Read(reader);
                if (itemId <= previousItem || unitType == null || !Produces(type, unitType.Id))
                {
                    throw new InvalidDataException("Snapshot: budova " + id + " má neplatnou položku fronty výroby.");
                }

                building.queue.Add(new ProductionItem(itemId, unitType, itemPaid));
                previousItem = itemId;
            }

            building.ProductionProgress = reader.ReadInt32();
            building.NextProductionItemId = reader.ReadInt32();
            building.Hold = (ProductionHold)reader.ReadByte();
            int headTime = queueLength == 0 ? 0 : building.queue[0].UnitType.BuildTime;
            if (building.ProductionProgress < 0 || building.ProductionProgress > headTime
                || building.NextProductionItemId <= previousItem
                || building.Hold > ProductionHold.PopulationLimit
                || (building.Hold != ProductionHold.None && (queueLength == 0 || building.ProductionProgress != headTime)))
            {
                throw new InvalidDataException("Snapshot: budova " + id + " má nesouhlasný stav výroby.");
            }

            bool hasRally = reader.ReadBoolean();
            var rallyPoint = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            var rallyDeposit = new EntityId(reader.ReadInt32());
            int rallyGroup = reader.ReadInt32();
            var rallyTarget = new EntityId(reader.ReadInt32());
            bool rallyConsistent = hasRally
                ? map.IsInside(rallyPoint) && rallyDeposit.Value >= 0 && rallyGroup > 0 && rallyTarget.Value >= 0
                    && !(rallyDeposit.IsValid && rallyTarget.IsValid)
                : rallyPoint == FixVec2.Zero && rallyDeposit == EntityId.None && rallyGroup == 0 && rallyTarget == EntityId.None;
            if (!rallyConsistent)
            {
                throw new InvalidDataException("Snapshot: budova " + id + " má nesouhlasný bod shromáždění.");
            }

            if (hasRally)
            {
                building.SetRallyPoint(rallyPoint, rallyDeposit, rallyGroup, rallyTarget);
            }

            return building;
        }

        /// <summary>True, pokud typ budovy <paramref name="type"/> vyrábí jednotku <paramref name="unitId"/>.</summary>
        public static bool Produces(BuildingDef type, string unitId)
        {
            foreach (string produced in type.Produces)
            {
                if (string.Equals(produced, unitId, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
