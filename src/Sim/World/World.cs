using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Celý stav simulace v jednom objektu: číslo kroku, generátor náhody
    /// a všechny entity. Co tu není, není ve hře – a co tu je, musí být
    /// v hashi i ve snapshotu.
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
    /// </remarks>
    public sealed class World
    {
        /// <summary>
        /// PROVIZORNÍ: největší povolená souřadnice v dlaždicích, dokud neexistuje
        /// mapa (úkol 2.2). Odpovídá největší povolené mapě 1024×1024
        /// (CLAUDE.md, sekce 1). Po přidání mapy se nahradí rozměry mapy.
        /// </summary>
        public const int MaxCoordinateTiles = 1024;

        /// <summary>Značka na začátku snapshotu („RTSW“) – rozpozná cizí soubor.</summary>
        private const int SnapshotMagic = 0x57535452;

        /// <summary>
        /// Verze formátu snapshotu. Při každé změně uložených dat se zvýší,
        /// aby šlo staré uložené hry rozpoznat (a případně převést).
        /// </summary>
        private const int SnapshotVersion = 1;

        private readonly List<Entity> entities = new List<Entity>();
        private readonly Dictionary<EntityId, Entity> byId = new Dictionary<EntityId, Entity>();

        /// <summary>Hodnota ID, která se přidělí příští nové entitě.</summary>
        private int nextEntityId = 1;

        /// <summary>
        /// Vytvoří prázdný svět na kroku 0 s generátorem náhody ze seedu zápasu.
        /// </summary>
        public World(ulong seed)
            : this(SimRandom.FromSeed(seed))
        {
        }

        private World(SimRandom random)
        {
            Random = random;
        }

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

            // DETERMINISMUS: ID se přidělují vzestupně, takže přidání na konec
            // zachová seřazení seznamu podle ID.
            var entity = new Entity(new EntityId(nextEntityId), ownerId, position, moveSpeed);
            nextEntityId = checked(nextEntityId + 1);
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
        /// True, pokud bod leží uvnitř světa (PROVIZORNĚ čtverec
        /// 0 až <see cref="MaxCoordinateTiles"/>; později rozměry mapy).
        /// </summary>
        public static bool IsInsideWorld(FixVec2 point)
        {
            Fix max = Fix.FromInt(MaxCoordinateTiles);
            return point.X >= Fix.Zero && point.Y >= Fix.Zero && point.X <= max && point.Y <= max;
        }

        /// <summary>
        /// Spočítá 64bitový hash celého dynamického stavu (FNV-1a).
        /// Dvě simulace se stejným hashem jsou (s pravděpodobností hraničící
        /// s jistotou) ve stejném stavu. Používá se pro test determinismu
        /// a pro detekci desyncu v multiplayeru.
        /// </summary>
        /// <remarks>
        /// Obsah: číslo kroku, příští ID, stav generátoru náhody, počet entit
        /// a pak každá entita v pořadí ID. Počet entit je v hashi kvůli
        /// jednoznačnosti – bez něj by se teoreticky mohly „slít“ hranice
        /// mezi daty různých entit.
        /// DETERMINISMUS: iteruje se seřazený seznam, ne slovník.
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

            return hasher.Value;
        }

        /// <summary>
        /// Uloží celý stav světa do proudu (snapshot – uložení hry).
        /// </summary>
        /// <remarks>
        /// <c>BinaryWriter</c> zapisuje čísla vždy v pořadí little-endian,
        /// takže soubor je stejný na všech počítačích. Odvozená data
        /// (slovník <c>byId</c>) se neukládají – po načtení se přepočítají.
        /// </remarks>
        public void WriteSnapshot(BinaryWriter writer)
        {
            writer.Write(SnapshotMagic);
            writer.Write(SnapshotVersion);
            writer.Write(CurrentTick);
            writer.Write(nextEntityId);
            writer.Write(Random.State);
            writer.Write(entities.Count);

            foreach (Entity entity in entities)
            {
                entity.WriteTo(writer);
            }
        }

        /// <summary>
        /// Načte svět ze snapshotu vytvořeného <see cref="WriteSnapshot"/>.
        /// Výsledek má stejný <see cref="ComputeHash"/> jako uložený svět
        /// a dál se vyvíjí naprosto stejně.
        /// </summary>
        /// <exception cref="InvalidDataException">Pro poškozený nebo cizí soubor.</exception>
        public static World ReadSnapshot(BinaryReader reader)
        {
            if (reader.ReadInt32() != SnapshotMagic)
            {
                throw new InvalidDataException("Nejde o snapshot světa.");
            }

            int version = reader.ReadInt32();
            if (version != SnapshotVersion)
            {
                throw new InvalidDataException("Nepodporovaná verze snapshotu: " + version + ".");
            }

            int tick = reader.ReadInt32();
            int nextId = reader.ReadInt32();
            ulong randomState = reader.ReadUInt64();
            int count = reader.ReadInt32();

            if (tick < 0 || nextId < 1 || count < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou hlavičku.");
            }

            var world = new World(SimRandom.FromState(randomState))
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
                if (entity.Id.Value <= previous.Value || entity.Id.Value >= nextId)
                {
                    throw new InvalidDataException("Snapshot má entity v neplatném pořadí.");
                }

                world.Add(entity);
                previous = entity.Id;
            }

            return world;
        }

        /// <summary>Přidá entitu do obou úložišť (seznam i slovník).</summary>
        private void Add(Entity entity)
        {
            entities.Add(entity);
            byId.Add(entity.Id, entity);
        }
    }
}
