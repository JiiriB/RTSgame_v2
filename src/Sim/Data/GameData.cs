using System;
using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Všechna načtená a zvalidovaná herní data: suroviny, pravidla souboje
    /// a pohybu, typy ložisek, volby zápasu, rasy, jednotky, budovy, schopnosti. Po načtení neměnná – sdílí je
    /// simulace i prezentace. Vytváří ji <see cref="GameDataLoader"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Data NEJSOU součástí stavu simulace (neukládají se do snapshotu, nejsou
    /// v hashi stavu) – jsou to „pravidla hry“, ne „stav hry“. Všichni hráči
    /// ale musí mít data stejná, jinak dojde k desyncu (úkol pro síťovou vrstvu:
    /// porovnat hash dat při připojení).
    /// </para>
    /// <para>
    /// DETERMINISMUS: seznamy jsou seřazené podle id (ordinal), slovníky
    /// slouží jen k vyhledávání. Suroviny zůstávají v pořadí ze souboru
    /// (to je pořadí zobrazení v HUD).
    /// </para>
    /// </remarks>
    public sealed class GameData
    {
        private readonly Dictionary<string, ResourceDef> resourcesById;
        private readonly Dictionary<string, RaceDef> racesById;
        private readonly Dictionary<string, UnitDef> unitsById;
        private readonly Dictionary<string, BuildingDef> buildingsById;
        private readonly Dictionary<string, AbilityDef> abilitiesById;
        private readonly Dictionary<string, DepositTypeDef> depositTypesById;

        /// <summary>Sestaví data. Předpokládá, že validace prošla (id jsou jedinečná).</summary>
        internal GameData(
            IReadOnlyList<ResourceDef> resources,
            CombatRules combat,
            MovementRules movement,
            List<DepositTypeDef> depositTypes,
            StartFairnessRule startFairness,
            MatchOptions match,
            List<RaceDef> races,
            List<UnitDef> units,
            List<BuildingDef> buildings,
            List<AbilityDef> abilities)
        {
            races.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            units.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            buildings.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            abilities.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            depositTypes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            DepositTypes = depositTypes;
            depositTypesById = Index(depositTypes, d => d.Id);

            Resources = resources;
            StartFairness = startFairness;
            Match = match;
            Combat = combat;
            Movement = movement;
            Races = races;
            Units = units;
            Buildings = buildings;
            Abilities = abilities;

            resourcesById = Index(resources, r => r.Id);
            racesById = Index(races, r => r.Id);
            unitsById = Index(units, u => u.Id);
            buildingsById = Index(buildings, b => b.Id);
            abilitiesById = Index(abilities, a => a.Id);

            // Úkol 5.2: jednotky dostanou přímo definice svých schopností (pořadí jako
            // v datech) – simulace pak za běhu nehledá schopnosti podle textu.
            foreach (UnitDef unit in units)
            {
                var defs = new AbilityDef[unit.Abilities.Count];
                for (int i = 0; i < defs.Length; i++)
                {
                    defs[i] = abilitiesById[unit.Abilities[i]];
                }

                unit.AbilityDefs = defs;
            }
        }

        /// <summary>Suroviny v pořadí z <c>resources.json</c>.</summary>
        public IReadOnlyList<ResourceDef> Resources { get; }

        /// <summary>Pravidla souboje (typy útoku a brnění, násobitele).</summary>
        public CombatRules Combat { get; }

        /// <summary>Pravidla pohybu (typy terénu, způsoby pohybu, násobitele rychlosti).</summary>
        public MovementRules Movement { get; }

        /// <summary>Typy ložisek surovin seřazené podle id.</summary>
        public IReadOnlyList<DepositTypeDef> DepositTypes { get; }

        /// <summary>Parametry kontroly férovosti startů (validace mapy, varování).</summary>
        public StartFairnessRule StartFairness { get; }

        /// <summary>Volby nastavení zápasu (bohatost surovin, startovní suroviny).</summary>
        public MatchOptions Match { get; }

        /// <summary>Rasy seřazené podle id.</summary>
        public IReadOnlyList<RaceDef> Races { get; }

        /// <summary>Jednotky všech ras seřazené podle id.</summary>
        public IReadOnlyList<UnitDef> Units { get; }

        /// <summary>Budovy všech ras seřazené podle id.</summary>
        public IReadOnlyList<BuildingDef> Buildings { get; }

        /// <summary>Schopnosti seřazené podle id.</summary>
        public IReadOnlyList<AbilityDef> Abilities { get; }

        /// <summary>Vrátí surovinu podle id.</summary>
        /// <exception cref="KeyNotFoundException">Když neexistuje.</exception>
        public ResourceDef GetResource(string id) => Get(resourcesById, id, "Surovina");

        /// <summary>Vrátí typ ložiska podle id.</summary>
        /// <exception cref="KeyNotFoundException">Když neexistuje.</exception>
        public DepositTypeDef GetDepositType(string id) => Get(depositTypesById, id, "Typ ložiska");

        /// <summary>Vrátí rasu podle id.</summary>
        /// <exception cref="KeyNotFoundException">Když neexistuje.</exception>
        public RaceDef GetRace(string id) => Get(racesById, id, "Rasa");

        /// <summary>Vrátí jednotku podle id.</summary>
        /// <exception cref="KeyNotFoundException">Když neexistuje.</exception>
        public UnitDef GetUnit(string id) => Get(unitsById, id, "Jednotka");

        /// <summary>Vrátí budovu podle id.</summary>
        /// <exception cref="KeyNotFoundException">Když neexistuje.</exception>
        public BuildingDef GetBuilding(string id) => Get(buildingsById, id, "Budova");

        /// <summary>Vrátí schopnost podle id.</summary>
        /// <exception cref="KeyNotFoundException">Když neexistuje.</exception>
        public AbilityDef GetAbility(string id) => Get(abilitiesById, id, "Schopnost");

        /// <summary>
        /// Jednotky dané rasy seřazené podle id (nový seznam).
        /// </summary>
        public List<UnitDef> GetUnitsOfRace(string raceId)
        {
            var result = new List<UnitDef>();
            foreach (UnitDef unit in Units)
            {
                if (unit.Race == raceId)
                {
                    result.Add(unit);
                }
            }

            return result;
        }

        /// <summary>
        /// Budovy dané rasy seřazené podle id (nový seznam).
        /// </summary>
        public List<BuildingDef> GetBuildingsOfRace(string raceId)
        {
            var result = new List<BuildingDef>();
            foreach (BuildingDef building in Buildings)
            {
                if (building.Race == raceId)
                {
                    result.Add(building);
                }
            }

            return result;
        }

        private static Dictionary<string, T> Index<T>(IReadOnlyList<T> items, Func<T, string> getId)
        {
            // Ordinal: id se porovnávají přesně podle znaků, nezávisle na jazyce systému.
            var index = new Dictionary<string, T>(StringComparer.Ordinal);
            foreach (T item in items)
            {
                index.Add(getId(item), item);
            }

            return index;
        }

        private static T Get<T>(Dictionary<string, T> index, string id, string kind)
        {
            return index.TryGetValue(id, out T? item)
                ? item
                : throw new KeyNotFoundException(kind + " \"" + id + "\" neexistuje.");
        }
    }
}
