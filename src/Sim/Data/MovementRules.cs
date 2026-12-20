using System;
using System.Collections.Generic;
using Rts.Sim.Core;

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

        /// <summary>Nejširší povolený požadavek na průchod (v dlaždicích) – pojistka proti nesmyslu v datech.</summary>
        private const int MaxPassageWidthTiles = 16;

        /// <summary>Horní mez vzdáleností skupinového pohybu v datech (dlaždice) – pojistka proti nesmyslu.</summary>
        private const int MaxGroupDistanceTiles = 256;

        /// <summary>Horní mez <c>group_yield.detect_ticks</c> (1 minuta) – pojistka proti nesmyslu.</summary>
        private const int MaxGroupYieldDetectTicks = 600;

        /// <summary>Horní mez <c>steering.lookahead_tiles</c> (dlaždice) – dál než pár dlaždic míření ztrácí smysl.</summary>
        private const int MaxSteerLookaheadTiles = 4;

        /// <summary>Horní mez vzdáleností následování v datech (dlaždice) – pojistka proti nesmyslu.</summary>
        private const int MaxFollowDistanceTiles = 64;

        /// <summary>Horní mez <c>follow.repath_interval_ticks</c> (1 minuta).</summary>
        private const int MaxFollowRepathTicks = 600;

        private MovementRules(IReadOnlyList<TerrainTypeDef> terrainTypes, IReadOnlyList<MovementTypeDef> movementTypes, int[] speedPercent, int passageMovementIndex, int minPassageWidth, GroupDistances group)
        {
            TerrainTypes = terrainTypes;
            MovementTypes = movementTypes;
            this.speedPercent = speedPercent;
            PassageMovementIndex = passageMovementIndex;
            MinPassageWidth = minPassageWidth;
            ArrivalRingExtra = Fix.FromInt(group.RingExtraTiles);
            ArrivingRadius = Fix.FromInt(group.ArrivingRadiusTiles);
            MaxReturnDistance = Fix.FromInt(group.MaxReturnDistanceTiles);
            GroupYieldDetectTicks = group.GroupYieldDetectTicks;
            SteerLookahead = group.SteerLookahead;
            FollowDistance = group.FollowDistance;
            FollowResumeDistance = group.FollowResume;
            FollowRepathIntervalTicks = group.FollowRepathTicks;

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
        /// Způsob pohybu, pro který se kontroluje šířka průchodů na mapách
        /// (pravidlo C, CLAUDE.md sekce Pohyb) – „pozemní průchod“ = <c>ground</c>.
        /// </summary>
        public int PassageMovementIndex { get; }

        /// <summary>
        /// Nejmenší šířka průchodu v dlaždicích (<c>MinPassageWidth</c>, 2).
        /// Užší průchod validace mapy ohlásí jako varování.
        /// </summary>
        public int MinPassageWidth { get; }

        /// <summary>
        /// Rezerva okruhu příchodu (pravidlo 3.7, <c>arrival.ring_extra_tiles</c>):
        /// jednotka dostane cílové místo, když je od společného cíle blíž než
        /// poloměr shluku + tato rezerva.
        /// </summary>
        public Fix ArrivalRingExtra { get; }

        /// <summary>
        /// R z pravidla 4.8 (<c>home_return.arriving_radius_tiles</c>): spojenec,
        /// jehož cíl je od stanoviště odsunuté jednotky blíž než R, „přichází“ –
        /// odsunutá jednotka se nevrací. Dál = „prochází“ – vrátí se.
        /// </summary>
        public Fix ArrivingRadius { get; }

        /// <summary>
        /// Limit vzdálenosti návratu (pravidlo 4.8a, <c>home_return.max_return_distance_tiles</c>):
        /// jednotka odsunutá dál od stanoviště se nevrací.
        /// </summary>
        public Fix MaxReturnDistance { get; }

        /// <summary>
        /// Úkol 5.0 A (<c>group_yield.detect_ticks</c>): po kolika krocích bez
        /// přiblížení k cíli se vzájemné zablokování dvou jednotek TÉHOŽ rozkazu
        /// rozsekne – jednotka s větší cenou cesty k cíli uhne té s menší.
        /// 0 = mechanismus vypnutý (jen pro měření a testy, ve hře vždy zapnutý).
        /// </summary>
        public int GroupYieldDetectTicks { get; }

        /// <summary>
        /// Úkol 5.0 B (<c>steering.lookahead_tiles</c>): jak daleko před svou
        /// skutečnou pozicí ve směru flow fieldu jednotka míří (dlaždice).
        /// 0 = vypnuto – míří na střed sousední dlaždice (chování před úkolem 5.0).
        /// </summary>
        public Fix SteerLookahead { get; }

        /// <summary>
        /// Úkol 5.5, PROVIZORNÍ (<c>follow.distance_tiles</c>): následující jednotka
        /// zastaví, když je od cíle nejvýš tak daleko (od okraje k okraji).
        /// </summary>
        public Fix FollowDistance { get; }

        /// <summary>
        /// Úkol 5.5, PROVIZORNÍ (<c>follow.resume_tiles</c>): stojící následující jednotka
        /// znovu vyrazí, až je cíl dál než tohle (od okraje k okraji). Vždy větší než
        /// <see cref="FollowDistance"/> – mezera (hystereze) brání kmitání „stůj–jdi“.
        /// </summary>
        public Fix FollowResumeDistance { get; }

        /// <summary>
        /// Úkol 5.5 (<c>follow.repath_interval_ticks</c>): nejkratší odstup (kroky) mezi
        /// dvěma přeplánováními cesty za pohybujícím se cílem následování.
        /// </summary>
        public int FollowRepathIntervalTicks { get; }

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

            // Pravidlo C: šířka průchodů – pro který způsob pohybu a kolik dlaždic.
            int passageMovement = 0;
            int passageWidth = 1;
            JsonObjectReader? passage = reader.ReadObject("min_passage_width");
            if (passage != null)
            {
                string movementId = passage.ReadId("movement");
                passageWidth = passage.ReadInt("tiles", 1, MaxPassageWidthTiles);
                passageMovement = IndexOf(movementTypes, movementId);
                if (passageMovement < 0)
                {
                    passage.AddError("movement", "způsob pohybu \"" + movementId + "\" není mezi movement_types.");
                    passageMovement = 0;
                }
                else if (!movementTypes[passageMovement].UsesPathfinding)
                {
                    passage.AddError("movement", "způsob pohybu \"" + movementId + "\" terén neomezuje – šířka průchodu pro něj nemá smysl.");
                }

                passage.EnsureNoUnknownKeys();
            }

            GroupDistances group = ParseGroupDistances(reader);
            reader.EnsureNoUnknownKeys();
            return new MovementRules(terrainTypes, movementTypes, table, passageMovement, passageWidth, group);
        }

        /// <summary>
        /// Přečte vzdálenosti skupinového pohybu: okruh příchodu (3.7), pravidla
        /// návratu na stanoviště (4.8, 4.8a), přednost ve skupině (5.0 A)
        /// míření podle pole (5.0 B) a následování (5.5). Všechny sekce jsou povinné.
        /// </summary>
        private static GroupDistances ParseGroupDistances(JsonObjectReader reader)
        {
            var result = new GroupDistances { RingExtraTiles = 1, ArrivingRadiusTiles = 1, MaxReturnDistanceTiles = 1 };
            JsonObjectReader? arrival = reader.ReadObject("arrival");
            if (arrival != null)
            {
                result.RingExtraTiles = arrival.ReadInt("ring_extra_tiles", 1, MaxGroupDistanceTiles);
                arrival.EnsureNoUnknownKeys();
            }

            JsonObjectReader? homeReturn = reader.ReadObject("home_return");
            if (homeReturn != null)
            {
                result.ArrivingRadiusTiles = homeReturn.ReadInt("arriving_radius_tiles", 0, MaxGroupDistanceTiles);
                result.MaxReturnDistanceTiles = homeReturn.ReadInt("max_return_distance_tiles", 1, MaxGroupDistanceTiles);
                homeReturn.EnsureNoUnknownKeys();
            }

            JsonObjectReader? groupYield = reader.ReadObject("group_yield");
            if (groupYield != null)
            {
                result.GroupYieldDetectTicks = groupYield.ReadInt("detect_ticks", 0, MaxGroupYieldDetectTicks);
                groupYield.EnsureNoUnknownKeys();
            }

            JsonObjectReader? steering = reader.ReadObject("steering");
            if (steering != null)
            {
                result.SteerLookahead = steering.ReadFix("lookahead_tiles", Fix.Zero, Fix.FromInt(MaxSteerLookaheadTiles));
                steering.EnsureNoUnknownKeys();
            }

            JsonObjectReader? follow = reader.ReadObject("follow");
            if (follow != null)
            {
                result.FollowDistance = follow.ReadFix("distance_tiles", Fix.Zero, Fix.FromInt(MaxFollowDistanceTiles));
                result.FollowResume = follow.ReadFix("resume_tiles", Fix.Zero, Fix.FromInt(MaxFollowDistanceTiles));
                result.FollowRepathTicks = follow.ReadInt("repath_interval_ticks", 1, MaxFollowRepathTicks);

                // Bez mezery mezi oběma hodnotami by jednotka na hranici kmitala „stůj–jdi“.
                if (result.FollowResume <= result.FollowDistance)
                {
                    follow.AddError("resume_tiles", "musí být větší než distance_tiles (mezera brání kmitání).");
                }

                follow.EnsureNoUnknownKeys();
            }

            return result;
        }

        /// <summary>Vzdálenosti skupinového pohybu v dlaždicích (jen pro předání z načítání do konstruktoru).</summary>
        private struct GroupDistances
        {
            public int RingExtraTiles;
            public int ArrivingRadiusTiles;
            public int MaxReturnDistanceTiles;
            public int GroupYieldDetectTicks;
            public Fix SteerLookahead;
            public Fix FollowDistance;
            public Fix FollowResume;
            public int FollowRepathTicks;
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
