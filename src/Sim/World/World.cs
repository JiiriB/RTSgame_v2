using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Celý stav simulace v jednom objektu: číslo kroku, generátor náhody,
    /// všechny entity a ložiska surovin. Co tu není, není ve hře – a co tu je,
    /// musí být v hashi i ve snapshotu. Výjimkou je <see cref="Map"/>: statický
    /// vstup zápasu, který se do hashe ani snapshotu nedává (CLAUDE.md, sekce 4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Úložiště entit = dvě struktury se stejným obsahem:
    /// <list type="bullet">
    /// <item><c>entities</c> – seznam seřazený podle <see cref="EntityId"/>.
    /// Slouží k ITERACI. ID se přidělují vzestupně, takže nová entita
    /// patří vždy na konec a seznam zůstává seřazený bez řazení.</item>
    /// <item><c>byId</c> – slovník ID → entita. Slouží POUZE k vyhledávání
    /// (O(1)), nikdy se přes něj neiteruje.</item>
    /// </list>
    /// </para>
    /// <para>
    /// DETERMINISMUS: pořadí iterace <c>Dictionary</c> není zaručené (závisí
    /// na historii vkládání a mazání), proto se přes slovník nikdy neiteruje.
    /// Alternativa <c>SortedDictionary</c> by byla také správná, ale je to
    /// strom – iterace i vyhledávání jsou pomalejší (O(log n), špatná práce
    /// s cache procesoru), což by se u ~1 600 jednotek každý krok projevilo.
    /// </para>
    /// <para>
    /// Ložiska surovin mají vlastní seznam se stejným principem (seřazený
    /// seznam + slovník jen pro hledání), ale ID berou ze SPOLEČNÉ řady
    /// s jednotkami – jedno ID tak nikdy neoznačuje dvě věci.
    /// </para>
    /// </remarks>
    public sealed class World
    {
        /// <summary>Značka na začátku snapshotu („RTSW“) – rozpozná cizí soubor.</summary>
        private const int SnapshotMagic = 0x57535452;

        /// <summary>
        /// Verze formátu snapshotu. Při každé změně uložených dat se zvýší,
        /// aby šlo staré uložené hry rozpoznat (a případně převést).
        /// Verze 2: přibyl otisk mapy a ložiska surovin.
        /// </summary>
        private const int SnapshotVersion = 2;

        private readonly List<Entity> entities = new List<Entity>();
        private readonly Dictionary<EntityId, Entity> byId = new Dictionary<EntityId, Entity>();
        private readonly List<ResourceDeposit> deposits = new List<ResourceDeposit>();
        private readonly Dictionary<EntityId, ResourceDeposit> depositsById = new Dictionary<EntityId, ResourceDeposit>();

        /// <summary>Hodnota ID, která se přidělí příští nové entitě nebo ložisku.</summary>
        private int nextEntityId = 1;

        /// <summary>
        /// Vytvoří svět na kroku 0: generátor náhody ze seedu zápasu, mapa
        /// a ložiska surovin podle mapy. Jednotky zatím žádné.
        /// </summary>
        /// <remarks>
        /// Ložiska dostanou ID 1, 2, 3… v pořadí ze souboru mapy – dřív než
        /// jakákoli jednotka. DETERMINISMUS: stejná mapa = stejná ID ložisek.
        /// </remarks>
        /// <param name="seed">Seed zápasu.</param>
        /// <param name="map">Mapa zápasu (herní vrstva).</param>
        public World(ulong seed, Map map)
            : this(SimRandom.FromSeed(seed), map)
        {
            foreach (MapDeposit deposit in map.Deposits)
            {
                AddDeposit(new ResourceDeposit(AllocateId(), deposit.ResourceId, deposit.Tile, deposit.Amount));
            }
        }

        private World(SimRandom random, Map map)
        {
            Random = random;
            Map = map ?? throw new ArgumentNullException(nameof(map));
        }

        /// <summary>
        /// Herní vrstva mapy (terén, starty, oblasti dosažitelnosti).
        /// Neměnná, není v hashi ani ve snapshotu.
        /// </summary>
        public Map Map { get; }

        /// <summary>
        /// Číslo kroku, který se bude provádět jako příští. Na začátku 0;
        /// každé <see cref="Simulation.Step"/> ho zvýší o 1.
        /// </summary>
        public int CurrentTick { get; internal set; }

        /// <summary>Jediný zdroj náhody simulace. Jeho stav je součástí stavu světa.</summary>
        public SimRandom Random { get; private set; }

        /// <summary>
        /// Všechny entity seřazené vzestupně podle <see cref="EntityId"/>.
        /// Jen pro čtení – v tomto pořadí je zpracovávají všechny systémy.
        /// </summary>
        public IReadOnlyList<Entity> Entities => entities;

        /// <summary>Ložiska surovin seřazená vzestupně podle <see cref="EntityId"/>.</summary>
        public IReadOnlyList<ResourceDeposit> Deposits => deposits;

        /// <summary>
        /// Vytvoří novou entitu s dalším volným ID a přidá ji do světa.
        /// </summary>
        /// <remarks>
        /// Volají ho systémy simulace a příprava zápasu (počáteční jednotky
        /// z nastavení zápasu). Prezentace ho volat nesmí – mimo přípravu
        /// zápasu se stav mění jen přes Commandy.
        /// </remarks>
        /// <param name="ownerId">Hráč, kterému entita patří.</param>
        /// <param name="position">Počáteční pozice v dlaždicích.</param>
        /// <param name="moveSpeed">Rychlost v dlaždicích za krok (z herních dat).</param>
        /// <returns>Nově vytvořená entita.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Pro zápornou rychlost nebo pozici mimo svět.</exception>
        public Entity CreateEntity(int ownerId, FixVec2 position, Fix moveSpeed)
        {
            if (moveSpeed < Fix.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(moveSpeed), "Rychlost nesmí být záporná.");
            }

            if (!IsInsideWorld(position))
            {
                throw new ArgumentOutOfRangeException(nameof(position), "Pozice je mimo svět.");
            }

            var entity = new Entity(AllocateId(), ownerId, position, moveSpeed);
            Add(entity);
            return entity;
        }

        /// <summary>
        /// Najde entitu podle ID.
        /// </summary>
        /// <returns>True a entitu, pokud existuje; jinak false.</returns>
        public bool TryGetEntity(EntityId id, [MaybeNullWhen(false)] out Entity entity)
        {
            return byId.TryGetValue(id, out entity);
        }

        /// <summary>
        /// Najde ložisko suroviny podle ID.
        /// </summary>
        /// <returns>True a ložisko, pokud existuje; jinak false.</returns>
        public bool TryGetDeposit(EntityId id, [MaybeNullWhen(false)] out ResourceDeposit deposit)
        {
            return depositsById.TryGetValue(id, out deposit);
        }

        /// <summary>
        /// Vrátí entitu podle ID. Použij jen tam, kde entita existovat MUSÍ
        /// (např. v <c>Execute</c> po úspěšné validaci) – jinak <see cref="TryGetEntity"/>.
        /// </summary>
        /// <exception cref="KeyNotFoundException">Když entita neexistuje (chyba v kódu simulace).</exception>
        public Entity GetEntity(EntityId id)
        {
            return byId.TryGetValue(id, out Entity? entity)
                ? entity
                : throw new KeyNotFoundException("Entita " + id + " neexistuje.");
        }

        /// <summary>
        /// True, pokud bod leží uvnitř světa = na mapě
        /// (0 ≤ X &lt; šířka, 0 ≤ Y &lt; výška, viz <see cref="GameWorld.Map.IsInside(FixVec2)"/>).
        /// </summary>
        public bool IsInsideWorld(FixVec2 point) => Map.IsInside(point);

        /// <summary>
        /// Spočítá 64bitový hash celého dynamického stavu (FNV-1a).
        /// Dvě simulace se stejným hashem jsou (s pravděpodobností hraničící
        /// s jistotou) ve stejném stavu. Používá se pro test determinismu
        /// a pro detekci desyncu v multiplayeru.
        /// </summary>
        /// <remarks>
        /// Obsah: číslo kroku, příští ID, stav generátoru náhody, počet entit
        /// a každá entita v pořadí ID, pak počet ložisek a každé ložisko v pořadí ID.
        /// Počty jsou v hashi kvůli jednoznačnosti – bez nich by se teoreticky
        /// mohly „slít“ hranice mezi daty různých entit.
        /// Statická mapa (terén) v hashi NENÍ (CLAUDE.md, sekce 4 „Hash stavu“):
        /// nemění se, takže by jen zdržovala. Shodu map hlídá <see cref="GameWorld.Map.Fingerprint"/>.
        /// DETERMINISMUS: iterují se seřazené seznamy, ne slovníky.
        /// </remarks>
        public ulong ComputeHash()
        {
            var hasher = new StateHasher();
            hasher.Add(CurrentTick);
            hasher.Add(nextEntityId);
            hasher.Add(Random.State);
            hasher.Add(entities.Count);

            foreach (Entity entity in entities)
            {
                entity.AddToHash(ref hasher);
            }

            hasher.Add(deposits.Count);
            foreach (ResourceDeposit deposit in deposits)
            {
                deposit.AddToHash(ref hasher);
            }

            return hasher.Value;
        }

        /// <summary>
        /// Uloží celý stav světa do proudu (snapshot – uložení hry).
        /// </summary>
        /// <remarks>
        /// <c>BinaryWriter</c> zapisuje čísla vždy v pořadí little-endian,
        /// takže soubor je stejný na všech počítačích. Odvozená data
        /// (slovníky pro hledání) se neukládají – po načtení se přepočítají.
        /// Mapa se neukládá celá, jen její otisk: snapshot jde načíst jen
        /// se stejnou mapou.
        /// </remarks>
        public void WriteSnapshot(BinaryWriter writer)
        {
            writer.Write(SnapshotMagic);
            writer.Write(SnapshotVersion);
            writer.Write(Map.Fingerprint);
            writer.Write(CurrentTick);
            writer.Write(nextEntityId);
            writer.Write(Random.State);
            writer.Write(entities.Count);

            foreach (Entity entity in entities)
            {
                entity.WriteTo(writer);
            }

            writer.Write(deposits.Count);
            foreach (ResourceDeposit deposit in deposits)
            {
                deposit.WriteTo(writer);
            }
        }

        /// <summary>
        /// Načte svět ze snapshotu vytvořeného <see cref="WriteSnapshot"/>.
        /// Výsledek má stejný <see cref="ComputeHash"/> jako uložený svět
        /// a dál se vyvíjí naprosto stejně.
        /// </summary>
        /// <param name="reader">Zdroj dat snapshotu.</param>
        /// <param name="map">Mapa zápasu – musí být stejná jako při uložení.</param>
        /// <exception cref="InvalidDataException">Pro poškozený nebo cizí soubor nebo jinou mapu.</exception>
        public static World ReadSnapshot(BinaryReader reader, Map map)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            if (reader.ReadInt32() != SnapshotMagic)
            {
                throw new InvalidDataException("Nejde o snapshot světa.");
            }

            int version = reader.ReadInt32();
            if (version != SnapshotVersion)
            {
                throw new InvalidDataException("Nepodporovaná verze snapshotu: " + version + ".");
            }

            if (reader.ReadUInt64() != map.Fingerprint)
            {
                // Pokračovat na jiné mapě by znamenalo jednotky ve skalách
                // a ložiska na nesmyslných místech – raději odmítnout hned.
                throw new InvalidDataException("Snapshot patří k jiné mapě (nesouhlasí otisk mapy).");
            }

            int tick = reader.ReadInt32();
            int nextId = reader.ReadInt32();
            ulong randomState = reader.ReadUInt64();
            int count = reader.ReadInt32();

            if (tick < 0 || nextId < 1 || count < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou hlavičku.");
            }

            var world = new World(SimRandom.FromState(randomState), map)
            {
                CurrentTick = tick,
                nextEntityId = nextId,
            };

            EntityId previous = EntityId.None;
            for (int i = 0; i < count; i++)
            {
                Entity entity = Entity.ReadFrom(reader);

                // Kontrola, že seznam zůstane seřazený a ID nepřesahují nextEntityId –
                // jinak by se porušilo pravidlo pevného pořadí iterace.
                if (entity.Id.Value <= previous.Value || entity.Id.Value >= nextId || !map.IsInside(entity.Position))
                {
                    throw new InvalidDataException("Snapshot má entity v neplatném pořadí nebo mimo mapu.");
                }

                world.Add(entity);
                previous = entity.Id;
            }

            int depositCount = reader.ReadInt32();
            if (depositCount < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný počet ložisek.");
            }

            previous = EntityId.None;
            for (int i = 0; i < depositCount; i++)
            {
                ResourceDeposit deposit = ResourceDeposit.ReadFrom(reader, map);

                // Stejná kontrola pořadí jako u entit; navíc ID nesmí patřit
                // zároveň entitě (řada ID je společná).
                if (deposit.Id.Value <= previous.Value || deposit.Id.Value >= nextId || world.byId.ContainsKey(deposit.Id))
                {
                    throw new InvalidDataException("Snapshot má ložiska v neplatném pořadí.");
                }

                world.AddDeposit(deposit);
                previous = deposit.Id;
            }

            return world;
        }

        /// <summary>
        /// Přidělí další volné ID (společná řada pro entity i ložiska).
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: ID se přidělují vzestupně, takže přidání nového
        /// objektu na konec seznamu zachová seřazení podle ID.
        /// </remarks>
        private EntityId AllocateId()
        {
            var id = new EntityId(nextEntityId);
            nextEntityId = checked(nextEntityId + 1);
            return id;
        }

        /// <summary>Přidá entitu do obou úložišť (seznam i slovník).</summary>
        private void Add(Entity entity)
        {
            entities.Add(entity);
            byId.Add(entity.Id, entity);
        }

        /// <summary>Přidá ložisko do obou úložišť (seznam i slovník).</summary>
        private void AddDeposit(ResourceDeposit deposit)
        {
            deposits.Add(deposit);
            depositsById.Add(deposit.Id, deposit);
        }
    }
}
