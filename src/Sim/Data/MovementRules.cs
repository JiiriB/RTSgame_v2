using System;
using System.Collections.Generic;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Pravidla pohybu z <c>data/movement.json</c>: typy terénu, způsoby pohybu
    /// a tabulka násobitelů rychlosti (způsob pohybu × terén, v procentech;
    /// 0 = neprůchozí). CLAUDE.md, sekce 4 „Terén a způsoby pohybu“.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Simulace pracuje s INDEXY (pořadí v souboru), ne s textovými id:
    /// mapa ukládá pro každou dlaždici jeden bajt = index terénu a dotaz
    /// „jak rychle jde pozemní jednotka po mělké vodě“ je jen čtení z pole.
    /// Textová id slouží k načítání a validaci.
    /// </para>
    /// <para>
    /// Tabulka musí být ÚPLNÁ (každý způsob pohybu × každý terén). Kdyby
    /// chybějící buňka tiše znamenala „neprůchozí“, překlep v id terénu
    /// by udělal z části mapy zeď a nikdo by nevěděl proč.
    /// </para>
    /// </remarks>
    public sealed class MovementRules
    {
        /// <summary>
        /// Nejvýš 256 typů terénu: mapa ukládá index terénu do jednoho bajtu
        /// (1024 × 1024 dlaždic = 1 MB místo 4 MB s <c>int</c>).
        /// </summary>
        public const int MaxTerrainTypes = byte.MaxValue + 1;

        /// <summary>Násobitel rychlosti, který znamená „neprůchozí“.</summary>
        public const int ImpassablePercent = 0;

        /// <summary>Velikost tabulky znak → terén (všechny znaky ASCII).</summary>
        private const int AsciiTableSize = 128;

        /// <summary>Hodnota v tabulce znaků pro „žádný terén“.</summary>
        private const int NoTerrain = -1;

        /// <summary>Násobitele v řádcích po způsobech pohybu: <c>[pohyb · početTerénů + terén]</c>.</summary>
        private readonly int[] speedPercent;

        /// <summary>Znak (ASCII) → index terénu, nebo <see cref="NoTerrain"/>.</summary>
        private readonly int[] terrainBySymbol;

        private MovementRules(IReadOnlyList<TerrainTypeDef> terrainTypes, IReadOnlyList<MovementTypeDef> movementTypes, int[] speedPercent)
        {
            TerrainTypes = terrainTypes;
            MovementTypes = movementTypes;
            this.speedPercent = speedPercent;

            terrainBySymbol = new int[AsciiTableSize];
            Array.Fill(terrainBySymbol, NoTerrain);
            for (int i = 0; i < terrainTypes.Count; i++)
            {
                char symbol = terrainTypes[i].Symbol;
                if (symbol > '\0' && symbol < AsciiTableSize)
                {
                    terrainBySymbol[symbol] = i;
                }
            }
        }

        /// <summary>Typy terénu v pořadí ze souboru. Index v seznamu = hodnota v mapě.</summary>
        public IReadOnlyList<TerrainTypeDef> TerrainTypes { get; }

        /// <summary>Způsoby pohybu v pořadí ze souboru.</summary>
        public IReadOnlyList<MovementTypeDef> MovementTypes { get; }

        /// <summary>
        /// Násobitel rychlosti v procentech pro způsob pohybu a terén
        /// (100 = plná rychlost, 50 = poloviční, 0 = neprůchozí).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatný index.</exception>
        public int GetSpeedPercent(int movementIndex, int terrainIndex)
        {
            if ((uint)movementIndex >= (uint)MovementTypes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(movementIndex));
            }

            if ((uint)terrainIndex >= (uint)TerrainTypes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(terrainIndex));
            }

            return speedPercent[movementIndex * TerrainTypes.Count + terrainIndex];
        }

        /// <summary>True, pokud může způsob pohybu vstoupit na daný terén (násobitel &gt; 0).</summary>
        public bool IsPassable(int movementIndex, int terrainIndex)
        {
            return GetSpeedPercent(movementIndex, terrainIndex) > ImpassablePercent;
        }

        /// <summary>Index typu terénu podle id, nebo −1, když neexistuje.</summary>
        public int IndexOfTerrain(string id)
        {
            for (int i = 0; i < TerrainTypes.Count; i++)
            {
                if (string.Equals(TerrainTypes[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Index způsobu pohybu podle id, nebo −1, když neexistuje.</summary>
        public int IndexOfMovement(string id)
        {
            for (int i = 0; i < MovementTypes.Count; i++)
            {
                if (string.Equals(MovementTypes[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Najde typ terénu podle znaku v textové mapě.
        /// </summary>
        /// <returns>True a index terénu, pokud znak nějakému terénu patří.</returns>
        public bool TryGetTerrainBySymbol(char symbol, out int terrainIndex)
        {
            terrainIndex = symbol < AsciiTableSize ? terrainBySymbol[symbol] : NoTerrain;
            return terrainIndex != NoTerrain;
        }

        /// <summary>
        /// Přečte celý <c>movement.json</c>. Ověří jedinečnost id a znaků
        /// a ÚPLNOST tabulky <c>speed_percent</c>.
        /// </summary>
        internal static MovementRules Parse(JsonObjectReader reader)
        {
            var terrainTypes = new List<TerrainTypeDef>();
            foreach (JsonObjectReader item in reader.ReadObjectList("terrain_types"))
            {
                TerrainTypeDef terrain = TerrainTypeDef.Parse(item);
                if (ContainsTerrain(terrainTypes, terrain.Id))
                {
                    reader.AddError("terrain_types", "terén \"" + terrain.Id + "\" je uveden dvakrát.");
                    continue;
                }

                foreach (TerrainTypeDef other in terrainTypes)
                {
                    if (terrain.Symbol != '\0' && other.Symbol == terrain.Symbol)
                    {
                        reader.AddError("terrain_types", "znak \"" + terrain.Symbol + "\" používá terén \"" + other.Id + "\" i \"" + terrain.Id + "\".");
                    }
                }

                terrainTypes.Add(terrain);
            }

            var movementTypes = new List<MovementTypeDef>();
            foreach (JsonObjectReader item in reader.ReadObjectList("movement_types"))
            {
                MovementTypeDef movement = MovementTypeDef.Parse(item);
                if (ContainsMovement(movementTypes, movement.Id))
                {
                    reader.AddError("movement_types", "způsob pohybu \"" + movement.Id + "\" je uveden dvakrát.");
                    continue;
                }

                movementTypes.Add(movement);
            }

            if (terrainTypes.Count == 0)
            {
                reader.AddError("terrain_types", "seznam nesmí být prázdný.");
            }
            else if (terrainTypes.Count > MaxTerrainTypes)
            {
                reader.AddError("terrain_types", "nejvýš " + MaxTerrainTypes + " typů terénu (mapa je ukládá do jednoho bajtu).");
            }

            if (movementTypes.Count == 0)
            {
                reader.AddError("movement_types", "seznam nesmí být prázdný.");
            }

            int[] table = ParseSpeedTable(reader, terrainTypes, movementTypes);
            reader.EnsureNoUnknownKeys();
            return new MovementRules(terrainTypes, movementTypes, table);
        }

        /// <summary>
        /// Přečte tabulku <c>speed_percent</c> do pole a ohlásí chybějící
        /// řádky, chybějící buňky a odkazy na neznámé typy.
        /// </summary>
        private static int[] ParseSpeedTable(JsonObjectReader reader, List<TerrainTypeDef> terrainTypes, List<MovementTypeDef> movementTypes)
        {
            int terrainCount = terrainTypes.Count;
            var table = new int[movementTypes.Count * terrainCount];
            var rowsSeen = new HashSet<string>(StringComparer.Ordinal);

            foreach (KeyValuePair<string, JsonObjectReader> row in reader.ReadObjectMap("speed_percent"))
            {
                int movementIndex = IndexOf(movementTypes, row.Key);
                rowsSeen.Add(row.Key);
                if (movementIndex < 0)
                {
                    reader.AddError("speed_percent", "řádek \"" + row.Key + "\" není mezi movement_types.");
                }

                var columnsSeen = new HashSet<string>(StringComparer.Ordinal);
                foreach (KeyValuePair<string, int> cell in row.Value.ReadAllAsIntMap(0, DataLimits.MaxPercent))
                {
                    columnsSeen.Add(cell.Key);
                    int terrainIndex = IndexOf(terrainTypes, cell.Key);
                    if (terrainIndex < 0)
                    {
                        row.Value.AddError(cell.Key, "není mezi terrain_types.");
                    }
                    else if (movementIndex >= 0)
                    {
                        table[movementIndex * terrainCount + terrainIndex] = cell.Value;
                    }
                }

                foreach (TerrainTypeDef terrain in terrainTypes)
                {
                    if (!columnsSeen.Contains(terrain.Id))
                    {
                        row.Value.AddError(terrain.Id, "chybí násobitel pro terén \"" + terrain.Id + "\" (neprůchozí = 0).");
                    }
                }
            }

            foreach (MovementTypeDef movement in movementTypes)
            {
                if (!rowsSeen.Contains(movement.Id))
                {
                    reader.AddError("speed_percent", "chybí řádek pro způsob pohybu \"" + movement.Id + "\".");
                }
            }

            return table;
        }

        private static bool ContainsTerrain(List<TerrainTypeDef> list, string id) => IndexOf(list, id) >= 0;

        private static bool ContainsMovement(List<MovementTypeDef> list, string id) => IndexOf(list, id) >= 0;

        private static int IndexOf(List<TerrainTypeDef> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }

        private static int IndexOf(List<MovementTypeDef> list, string id)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i].Id, id, StringComparison.Ordinal))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
