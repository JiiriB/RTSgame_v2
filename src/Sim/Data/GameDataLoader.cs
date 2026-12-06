using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Načte a zvaliduje herní data ze složky <c>data/</c>.
    /// Při jakékoli chybě vyhodí <see cref="GameDataException"/> se seznamem
    /// všech chyb – hra se s neplatnými daty nespustí (CLAUDE.md, sekce 5).
    /// </summary>
    /// <remarks>
    /// <para>Očekávaná struktura:</para>
    /// <code>
    /// data/resources.json
    /// data/combat.json
    /// data/movement.json
    /// data/deposits.json
    /// data/match.json
    /// data/abilities/&lt;id&gt;.json
    /// data/races/&lt;rasa&gt;/race.json
    /// data/races/&lt;rasa&gt;/units/&lt;id&gt;.json
    /// data/races/&lt;rasa&gt;/buildings/&lt;id&gt;.json
    /// </code>
    /// <para>
    /// Načítání probíhá ve dvou fázích: (1) každý soubor zvlášť – syntaxe JSON,
    /// typy, rozsahy, neznámá pole; (2) odkazy mezi soubory
    /// (<see cref="GameDataValidator"/>). Druhá fáze běží jen po bezchybné první.
    /// </para>
    /// <para>
    /// Načítání dat není součástí simulačního kroku – proběhne jednou při startu.
    /// Práce se soubory je tu proto v pořádku.
    /// </para>
    /// </remarks>
    public static class GameDataLoader
    {
        /// <summary>Soubor se surovinami.</summary>
        public const string ResourcesFile = "resources.json";

        /// <summary>Soubor s pravidly souboje.</summary>
        public const string CombatFile = "combat.json";

        /// <summary>Soubor s pravidly pohybu (typy terénu, způsoby pohybu, násobitele rychlosti).</summary>
        public const string MovementFile = "movement.json";

        /// <summary>Soubor s typy ložisek surovin a pravidlem férovosti startů.</summary>
        public const string DepositsFile = "deposits.json";

        /// <summary>Soubor s volbami nastavení zápasu (bohatost, startovní suroviny).</summary>
        public const string MatchFile = "match.json";

        /// <summary>Složka se schopnostmi.</summary>
        public const string AbilitiesDirectory = "abilities";

        /// <summary>Složka s rasami.</summary>
        public const string RacesDirectory = "races";

        /// <summary>Soubor s definicí rasy uvnitř složky rasy.</summary>
        public const string RaceFile = "race.json";

        /// <summary>Podsložka s jednotkami rasy.</summary>
        public const string UnitsDirectory = "units";

        /// <summary>Podsložka s budovami rasy.</summary>
        public const string BuildingsDirectory = "buildings";

        /// <summary>Přípona datových souborů.</summary>
        private const string JsonExtension = ".json";

        /// <summary>
        /// Načte data ze složky <paramref name="dataDirectory"/>.
        /// </summary>
        /// <returns>Zvalidovaná data.</returns>
        /// <exception cref="DirectoryNotFoundException">Když složka neexistuje.</exception>
        /// <exception cref="GameDataException">Když data obsahují chyby (všechny najednou).</exception>
        public static GameData Load(string dataDirectory)
        {
            if (!Directory.Exists(dataDirectory))
            {
                throw new DirectoryNotFoundException("Složka s daty neexistuje: " + dataDirectory);
            }

            var errors = new DataErrorList();

            // --- Fáze 1: jednotlivé soubory ---
            List<ResourceDef> resources = ReadFile(dataDirectory, ResourcesFile, errors, ParseResources)
                ?? new List<ResourceDef>();
            CombatRules? combat = ReadFile(dataDirectory, CombatFile, errors, CombatRules.Parse);
            MovementRules? movement = ReadFile(dataDirectory, MovementFile, errors, MovementRules.Parse);
            DepositsFileContent? deposits = ReadFile(dataDirectory, DepositsFile, errors, ParseDeposits);
            List<DepositTypeDef> depositTypes = deposits?.Types ?? new List<DepositTypeDef>();
            MatchOptions? match = ReadFile(dataDirectory, MatchFile, errors, MatchOptions.Parse);

            var abilities = new List<AbilityDef>();
            string abilitiesPath = Path.Combine(dataDirectory, AbilitiesDirectory);
            if (Directory.Exists(abilitiesPath))
            {
                foreach (string name in ListJsonFiles(abilitiesPath))
                {
                    string relative = AbilitiesDirectory + "/" + name + JsonExtension;
                    AbilityDef? ability = ReadFile(dataDirectory, relative, errors, r => AbilityDef.Parse(r, relative, name));
                    if (ability != null)
                    {
                        abilities.Add(ability);
                    }
                }
            }

            var races = new List<RaceDef>();
            var units = new List<UnitDef>();
            var buildings = new List<BuildingDef>();
            ReadRaces(dataDirectory, errors, races, units, buildings);

            errors.ThrowIfAny();

            // --- Fáze 2: odkazy mezi soubory ---
            GameDataValidator.Validate(resources, combat!, movement!, depositTypes, races, units, buildings, abilities, errors);
            errors.ThrowIfAny();

            return new GameData(resources, combat!, movement!, depositTypes, deposits!.StartFairness!, match!, races, units, buildings, abilities);
        }

        private static void ReadRaces(
            string dataDirectory,
            DataErrorList errors,
            List<RaceDef> races,
            List<UnitDef> units,
            List<BuildingDef> buildings)
        {
            string racesPath = Path.Combine(dataDirectory, RacesDirectory);
            if (!Directory.Exists(racesPath))
            {
                errors.Add(RacesDirectory + "/", "složka s rasami chybí.");
                return;
            }

            foreach (string raceId in ListSubdirectories(racesPath))
            {
                string raceFolder = RacesDirectory + "/" + raceId;
                if (!DataFormat.IsValidId(raceId))
                {
                    errors.Add(raceFolder + "/", "název složky rasy musí být platné id (malá písmena, číslice, _).");
                    continue;
                }

                string raceFile = raceFolder + "/" + RaceFile;
                RaceDef? race = ReadFile(dataDirectory, raceFile, errors, r => RaceDef.Parse(r, raceFile, raceId));
                if (race != null)
                {
                    races.Add(race);
                }

                string unitsFolder = raceFolder + "/" + UnitsDirectory;
                foreach (string unitId in ListJsonFiles(Path.Combine(dataDirectory, unitsFolder)))
                {
                    string relative = unitsFolder + "/" + unitId + JsonExtension;
                    UnitDef? unit = ReadFile(dataDirectory, relative, errors, r => UnitDef.Parse(r, relative, unitId, raceId));
                    if (unit != null)
                    {
                        units.Add(unit);
                    }
                }

                string buildingsFolder = raceFolder + "/" + BuildingsDirectory;
                foreach (string buildingId in ListJsonFiles(Path.Combine(dataDirectory, buildingsFolder)))
                {
                    string relative = buildingsFolder + "/" + buildingId + JsonExtension;
                    BuildingDef? building = ReadFile(dataDirectory, relative, errors, r => BuildingDef.Parse(r, relative, buildingId, raceId));
                    if (building != null)
                    {
                        buildings.Add(building);
                    }
                }
            }
        }

        private static List<ResourceDef> ParseResources(JsonObjectReader reader)
        {
            var resources = new List<ResourceDef>();
            foreach (JsonObjectReader item in reader.ReadObjectList("resources"))
            {
                resources.Add(ResourceDef.Parse(item));
            }

            if (resources.Count == 0 && reader.Has("resources"))
            {
                reader.AddError("resources", "seznam surovin nesmí být prázdný.");
            }

            reader.EnsureNoUnknownKeys();
            return resources;
        }

        private static DepositsFileContent ParseDeposits(JsonObjectReader reader)
        {
            var content = new DepositsFileContent();
            foreach (JsonObjectReader item in reader.ReadObjectList("deposit_types"))
            {
                content.Types.Add(DepositTypeDef.Parse(item));
            }

            JsonObjectReader? fairness = reader.ReadObject("start_fairness");
            content.StartFairness = fairness == null ? null : StartFairnessRule.Parse(fairness);
            reader.EnsureNoUnknownKeys();
            return content;
        }

        /// <summary>Obsah <c>deposits.json</c> (jen pro předání z čtení do <see cref="GameData"/>).</summary>
        private sealed class DepositsFileContent
        {
            /// <summary>Typy ložisek v pořadí ze souboru.</summary>
            public List<DepositTypeDef> Types { get; } = new List<DepositTypeDef>();

            /// <summary>Pravidlo férovosti startů; null, když sekce chybí (to je chyba).</summary>
            public StartFairnessRule? StartFairness { get; set; }
        }

        /// <summary>
        /// Přečte jeden JSON soubor a předá jeho kořenový objekt funkci
        /// <paramref name="parse"/>. Chybějící soubor nebo neplatný JSON se zapíše
        /// jako chyba a vrátí se <c>null</c>.
        /// </summary>
        /// <remarks>
        /// JSON se čte přísně podle normy: žádné komentáře, žádné čárky navíc.
        /// Soubory tak přečte jakýkoli nástroj (Python skripty v <c>tools/</c>, editory).
        /// <c>File.ReadAllText</c> sám rozpozná a odstraní případný UTF-8 BOM.
        /// </remarks>
        internal static T? ReadFile<T>(string dataDirectory, string relativePath, DataErrorList errors, Func<JsonObjectReader, T> parse)
            where T : class
        {
            string fullPath = Path.Combine(dataDirectory, relativePath);
            if (!File.Exists(fullPath))
            {
                errors.Add(relativePath, "soubor chybí.");
                return null;
            }

            try
            {
                using JsonDocument document = JsonDocument.Parse(File.ReadAllText(fullPath));
                return parse(new JsonObjectReader(document.RootElement, relativePath, errors));
            }
            catch (JsonException exception)
            {
                long line = (exception.LineNumber ?? 0) + 1;
                errors.Add(relativePath, "neplatný JSON na řádku " + line + ": " + exception.Message);
                return null;
            }
        }

        /// <summary>
        /// Názvy <c>*.json</c> souborů ve složce (bez přípony), seřazené ordinal.
        /// Neexistující složka = prázdný seznam.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: <c>Directory.GetFiles</c> NEZARUČUJE pořadí – závisí
        /// na souborovém systému (NTFS vrací abecedně, ext4 v pořadí hashů).
        /// Bez seřazení by se lišilo pořadí chybových hlášek a potenciálně
        /// i čehokoli, co by se z pořadí načtení odvozovalo.
        /// </remarks>
        private static List<string> ListJsonFiles(string directory)
        {
            var names = new List<string>();
            if (!Directory.Exists(directory))
            {
                return names;
            }

            foreach (string path in Directory.GetFiles(directory))
            {
                string fileName = Path.GetFileName(path);
                if (fileName.EndsWith(JsonExtension, StringComparison.Ordinal))
                {
                    names.Add(fileName.Substring(0, fileName.Length - JsonExtension.Length));
                }
            }

            names.Sort(string.CompareOrdinal);
            return names;
        }

        /// <summary>Názvy podsložek seřazené ordinal (viz <see cref="ListJsonFiles"/>).</summary>
        private static List<string> ListSubdirectories(string directory)
        {
            var names = new List<string>();
            foreach (string path in Directory.GetDirectories(directory))
            {
                names.Add(Path.GetFileName(path));
            }

            names.Sort(string.CompareOrdinal);
            return names;
        }
    }
}
