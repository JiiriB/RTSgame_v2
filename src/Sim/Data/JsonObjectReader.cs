using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Čtení jednoho JSON objektu z datového souboru s validací.
    /// Každá metoda <c>Read…</c> přečte pole, zkontroluje typ a rozsah
    /// a při chybě ji zapíše do <see cref="DataErrorList"/> (s umístěním)
    /// a vrátí náhradní hodnotu – čtení tak pokračuje a sbírá další chyby.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Kontrola neznámých klíčů: čtečka si pamatuje, na které klíče se kód
    /// ptal. <see cref="EnsureNoUnknownKeys"/> pak ohlásí všechny ostatní –
    /// typicky překlep („max_hpp“), který by jinak tiše propadl a pole by
    /// dostalo výchozí hodnotu. Proto MUSÍ každá metoda <c>Parse</c> skončit
    /// voláním <see cref="EnsureNoUnknownKeys"/>.
    /// </para>
    /// <para>
    /// DETERMINISMUS: čísla se čtou jen jako celá (<c>TryGetInt64</c>), nikdy
    /// přes <c>GetDouble</c>. Desetinné číslo v JSON (<c>1.5</c>) je chyba –
    /// zlomky se zapisují jako text „3/2“ (viz <see cref="DataFormat.TryParseFix"/>).
    /// </para>
    /// </remarks>
    internal sealed class JsonObjectReader
    {
        /// <summary>Hláška pro desetinná čísla – vysvětluje, jak to zapsat správně.</summary>
        private const string NoDecimalsMessage =
            "desetinná čísla nejsou povolena (determinismus) – zapiš zlomek jako text, např. \"3/2\".";

        private readonly JsonElement element;
        private readonly DataErrorList errors;
        private readonly bool isObject;

        /// <summary>
        /// Klíče, na které se kód ptal. HashSet je tu v pořádku – používá se
        /// jen na test „obsahuje?“, nikdy se přes něj neiteruje.
        /// </summary>
        private readonly HashSet<string> knownKeys = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>
        /// Vytvoří čtečku nad prvkem <paramref name="element"/>. Pokud prvek není
        /// objekt, zapíše chybu a všechna čtení vrátí náhradní hodnoty bez dalších chyb.
        /// </summary>
        internal JsonObjectReader(JsonElement element, string location, DataErrorList errors)
        {
            this.element = element;
            this.errors = errors;
            Location = location;
            isObject = element.ValueKind == JsonValueKind.Object;

            if (!isObject)
            {
                errors.Add(location, "očekáván JSON objekt { … }.");
            }
        }

        /// <summary>Umístění objektu pro chybové hlášky, např. „races/elves/race.json: visual“.</summary>
        public string Location { get; }

        /// <summary>Zapíše chybu pole <paramref name="key"/> tohoto objektu.</summary>
        public void AddError(string key, string message)
        {
            errors.Add(Location, key + ": " + message);
        }

        /// <summary>
        /// True, pokud pole existuje (a není <c>null</c>). Pole tím označí
        /// jako známé – nebude hlášeno jako neznámé.
        /// </summary>
        public bool Has(string key)
        {
            knownKeys.Add(key);
            return TryGetRaw(key, out _);
        }

        /// <summary>Přečte povinný neprázdný text.</summary>
        public string ReadString(string key)
        {
            if (!TryGet(key, required: true, out JsonElement value))
            {
                return string.Empty;
            }

            if (value.ValueKind != JsonValueKind.String)
            {
                AddError(key, "očekáván text v uvozovkách.");
                return string.Empty;
            }

            string text = value.GetString() ?? string.Empty;
            if (text.Length == 0)
            {
                AddError(key, "text nesmí být prázdný.");
            }

            return text;
        }

        /// <summary>Přečte nepovinný text; chybějící pole = <c>null</c>.</summary>
        public string? ReadOptionalString(string key)
        {
            return Has(key) ? ReadString(key) : null;
        }

        /// <summary>Přečte povinné id (snake_case, viz <see cref="DataFormat.IsValidId"/>).</summary>
        public string ReadId(string key)
        {
            string id = ReadString(key);
            if (id.Length > 0 && !DataFormat.IsValidId(id))
            {
                AddError(key, InvalidIdMessage(id));
            }

            return id;
        }

        /// <summary>
        /// Přečte jednu z povolených textových hodnot a vrátí odpovídající
        /// hodnotu výčtu. Porovnává se přesně (ordinal, rozlišuje velikost písmen).
        /// </summary>
        public T ReadEnum<T>(string key, IReadOnlyList<KeyValuePair<string, T>> options)
            where T : struct
        {
            string text = ReadString(key);
            foreach (KeyValuePair<string, T> option in options)
            {
                if (string.Equals(option.Key, text, StringComparison.Ordinal))
                {
                    return option.Value;
                }
            }

            if (text.Length > 0)
            {
                var allowed = new List<string>();
                foreach (KeyValuePair<string, T> option in options)
                {
                    allowed.Add(option.Key);
                }

                AddError(key, "neznámá hodnota \"" + text + "\", povoleno: " + string.Join(", ", allowed) + ".");
            }

            return options[0].Value;
        }

        /// <summary>Přečte povinné celé číslo v intervalu ⟨<paramref name="min"/>; <paramref name="max"/>⟩.</summary>
        public int ReadInt(string key, int min, int max)
        {
            return TryGet(key, required: true, out JsonElement value) ? ConvertInt(key, value, min, max) : min;
        }

        /// <summary>Přečte nepovinné celé číslo; chybějící pole = <paramref name="defaultValue"/>.</summary>
        public int ReadOptionalInt(string key, int defaultValue, int min, int max)
        {
            return TryGet(key, required: false, out JsonElement value) ? ConvertInt(key, value, min, max) : defaultValue;
        }

        /// <summary>
        /// Přečte povinné číslo <see cref="Fix"/>: buď celé číslo (<c>2</c>),
        /// nebo zlomek jako text (<c>"3/10"</c>).
        /// </summary>
        public Fix ReadFix(string key, Fix min, Fix max)
        {
            return TryGet(key, required: true, out JsonElement value) ? ConvertFix(key, value, min, max) : min;
        }

        /// <summary>Přečte nepovinné číslo <see cref="Fix"/>; chybějící pole = <paramref name="defaultValue"/>.</summary>
        public Fix ReadOptionalFix(string key, Fix defaultValue, Fix min, Fix max)
        {
            return TryGet(key, required: false, out JsonElement value) ? ConvertFix(key, value, min, max) : defaultValue;
        }

        /// <summary>Přečte povinnou logickou hodnotu (<c>true</c> / <c>false</c>).</summary>
        public bool ReadBool(string key)
        {
            if (!TryGet(key, required: true, out JsonElement value))
            {
                return false;
            }

            if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False)
            {
                AddError(key, "očekáváno true nebo false.");
                return false;
            }

            return value.GetBoolean();
        }

        /// <summary>
        /// Přečte povinné pole id (<c>["a", "b"]</c>, může být prázdné).
        /// Pořadí se zachová (např. pořadí tlačítek výroby), duplicity jsou chyba.
        /// </summary>
        public IReadOnlyList<string> ReadIdList(string key)
        {
            var result = new List<string>();
            if (!TryGet(key, required: true, out JsonElement value))
            {
                return result;
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                AddError(key, "očekáván seznam [ … ].");
                return result;
            }

            foreach (JsonElement item in value.EnumerateArray())
            {
                string? id = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
                if (id == null || !DataFormat.IsValidId(id))
                {
                    AddError(key, InvalidIdMessage(id ?? item.GetRawText()));
                }
                else if (result.Contains(id))
                {
                    AddError(key, "id \"" + id + "\" je v seznamu dvakrát.");
                }
                else
                {
                    result.Add(id);
                }
            }

            return result;
        }

        /// <summary>Přečte povinný vnořený objekt; při chybě vrátí <c>null</c>.</summary>
        public JsonObjectReader? ReadObject(string key)
        {
            if (!TryGet(key, required: true, out JsonElement value))
            {
                return null;
            }

            if (value.ValueKind != JsonValueKind.Object)
            {
                AddError(key, "očekáván objekt { … }.");
                return null;
            }

            return new JsonObjectReader(value, Location + ": " + key, errors);
        }

        /// <summary>Přečte povinný seznam objektů (<c>[ {…}, {…} ]</c>).</summary>
        public IReadOnlyList<JsonObjectReader> ReadObjectList(string key)
        {
            var result = new List<JsonObjectReader>();
            if (!TryGet(key, required: true, out JsonElement value))
            {
                return result;
            }

            if (value.ValueKind != JsonValueKind.Array)
            {
                AddError(key, "očekáván seznam [ … ].");
                return result;
            }

            int index = 0;
            foreach (JsonElement item in value.EnumerateArray())
            {
                result.Add(new JsonObjectReader(item, Location + ": " + key + "[" + index + "]", errors));
                index++;
            }

            return result;
        }

        /// <summary>
        /// Přečte povinný objekt typu „id → celé číslo“ (např. cenu
        /// <c>{"wealth": 100, "wood": 50}</c>). Výsledek je seřazený podle id.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, int>> ReadIntMap(string key, int min, int max)
        {
            JsonObjectReader? map = ReadObject(key);
            return map == null ? Array.Empty<KeyValuePair<string, int>>() : map.ReadAllAsIntMap(min, max);
        }

        /// <summary>
        /// Přečte VŠECHNA pole tohoto objektu jako „id → celé číslo“.
        /// Výsledek je seřazený podle id (ordinal).
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: řadí se <c>string.CompareOrdinal</c> (podle kódů znaků).
        /// Řazení podle kultury (výchozí <c>string.Compare</c>) by mohlo dát
        /// na počítači s jiným jazykem systému jiné pořadí.
        /// </remarks>
        public IReadOnlyList<KeyValuePair<string, int>> ReadAllAsIntMap(int min, int max)
        {
            var result = new List<KeyValuePair<string, int>>();
            if (!isObject)
            {
                return result;
            }

            foreach (JsonProperty property in element.EnumerateObject())
            {
                knownKeys.Add(property.Name);
                if (!DataFormat.IsValidId(property.Name))
                {
                    AddError(property.Name, InvalidIdMessage(property.Name));
                    continue;
                }

                result.Add(new KeyValuePair<string, int>(property.Name, ConvertInt(property.Name, property.Value, min, max)));
            }

            // Duplicitní klíče ohlásí EnsureNoUnknownKeys; tady je jen vyřadíme
            // před řazením, aby bylo pořadí jednoznačné.
            result = RemoveDuplicateKeys(result);
            result.Sort((a, b) => string.CompareOrdinal(a.Key, b.Key));
            EnsureNoUnknownKeys();
            return result;
        }

        /// <summary>
        /// Přečte povinný objekt typu „id → objekt“ (např. řádky tabulky
        /// násobitelů). Pořadí podle dokumentu.
        /// </summary>
        public IReadOnlyList<KeyValuePair<string, JsonObjectReader>> ReadObjectMap(string key)
        {
            var result = new List<KeyValuePair<string, JsonObjectReader>>();
            JsonObjectReader? map = ReadObject(key);
            if (map == null || !map.isObject)
            {
                return result;
            }

            foreach (JsonProperty property in map.element.EnumerateObject())
            {
                map.knownKeys.Add(property.Name);
                result.Add(new KeyValuePair<string, JsonObjectReader>(
                    property.Name,
                    new JsonObjectReader(property.Value, map.Location + ": " + property.Name, errors)));
            }

            map.EnsureNoUnknownKeys();
            return result;
        }

        /// <summary>
        /// Zkontroluje, že objekt neobsahuje pole, na která se kód neptal
        /// (překlepy), a že žádné pole není uvedeno dvakrát.
        /// </summary>
        /// <remarks>
        /// Duplicitní klíče JSON formálně nezakazuje a System.Text.Json je toleruje –
        /// ale která hodnota „vyhraje“, je matoucí. Proto je to chyba.
        /// </remarks>
        public void EnsureNoUnknownKeys()
        {
            if (!isObject)
            {
                return;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!seen.Add(property.Name))
                {
                    AddError(property.Name, "pole je uvedeno dvakrát.");
                }
                else if (!knownKeys.Contains(property.Name))
                {
                    AddError(property.Name, "neznámé pole (překlep?).");
                }
            }
        }

        /// <summary>
        /// Zkontroluje, že id ze souboru odpovídá názvu souboru, rasa odpovídá
        /// složce a id začíná prefixem rasy (konvence <c>rasa_jednotka</c>).
        /// </summary>
        public void ValidateIdentity(string id, string race, string expectedId, string expectedRace)
        {
            if (id.Length > 0 && !string.Equals(id, expectedId, StringComparison.Ordinal))
            {
                AddError("id", "id \"" + id + "\" neodpovídá názvu souboru \"" + expectedId + ".json\".");
            }

            if (race.Length > 0 && !string.Equals(race, expectedRace, StringComparison.Ordinal))
            {
                AddError("race", "rasa \"" + race + "\" neodpovídá složce \"" + expectedRace + "\".");
            }

            if (id.Length > 0 && !id.StartsWith(expectedRace + "_", StringComparison.Ordinal))
            {
                AddError("id", "id musí začínat názvem rasy: \"" + expectedRace + "_…\".");
            }
        }

        private static string InvalidIdMessage(string id)
        {
            return "neplatné id \"" + id + "\" – povolena jsou malá písmena a–z, číslice a _, na začátku písmeno.";
        }

        private static List<KeyValuePair<string, int>> RemoveDuplicateKeys(List<KeyValuePair<string, int>> items)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var unique = new List<KeyValuePair<string, int>>(items.Count);
            foreach (KeyValuePair<string, int> item in items)
            {
                if (seen.Add(item.Key))
                {
                    unique.Add(item);
                }
            }

            return unique;
        }

        private bool TryGetRaw(string key, out JsonElement value)
        {
            if (isObject && element.TryGetProperty(key, out value) && value.ValueKind != JsonValueKind.Null)
            {
                return true;
            }

            value = default;
            return false;
        }

        private bool TryGet(string key, bool required, out JsonElement value)
        {
            knownKeys.Add(key);
            if (TryGetRaw(key, out value))
            {
                return true;
            }

            if (required && isObject)
            {
                AddError(key, "chybí povinné pole.");
            }

            return false;
        }

        private int ConvertInt(string key, JsonElement value, int min, int max)
        {
            if (value.ValueKind != JsonValueKind.Number)
            {
                AddError(key, "očekáváno celé číslo.");
                return min;
            }

            // TryGetInt64 uspěje jen pro celé číslo bez desetinné čárky a exponentu.
            if (!value.TryGetInt64(out long number))
            {
                AddError(key, NoDecimalsMessage);
                return min;
            }

            if (number < min || number > max)
            {
                AddError(key, "hodnota " + number.ToString(CultureInfo.InvariantCulture)
                    + " je mimo povolený rozsah " + min.ToString(CultureInfo.InvariantCulture)
                    + " až " + max.ToString(CultureInfo.InvariantCulture) + ".");
                return min;
            }

            return (int)number;
        }

        private Fix ConvertFix(string key, JsonElement value, Fix min, Fix max)
        {
            Fix result;
            if (value.ValueKind == JsonValueKind.Number)
            {
                if (!value.TryGetInt64(out long whole))
                {
                    AddError(key, NoDecimalsMessage);
                    return min;
                }

                if (!DataFormat.TryParseFix(whole.ToString(CultureInfo.InvariantCulture), out result))
                {
                    AddError(key, "číslo je příliš velké.");
                    return min;
                }
            }
            else if (value.ValueKind == JsonValueKind.String)
            {
                if (!DataFormat.TryParseFix(value.GetString() ?? string.Empty, out result))
                {
                    AddError(key, "neplatný zlomek \"" + value.GetString() + "\" – zapiš ho jako \"čitatel/jmenovatel\", např. \"3/10\".");
                    return min;
                }
            }
            else
            {
                AddError(key, "očekáváno celé číslo nebo zlomek jako text, např. \"3/10\".");
                return min;
            }

            if (result < min || result > max)
            {
                AddError(key, "hodnota " + result + " je mimo povolený rozsah " + min + " až " + max + ".");
                return min;
            }

            return result;
        }
    }
}
