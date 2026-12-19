using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Herní vrstva mapy: rozměry, typ terénu každé dlaždice, startovní
    /// pozice hráčů a počáteční ložiska. Po vytvoření NEMĚNNÁ.
    /// Vytváří ji <see cref="MapLoader"/> ze souboru mapy.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Mapa NENÍ součástí dynamického stavu: není v hashi stavu
    /// (<see cref="World.ComputeHash"/>) ani ve snapshotu – je to vstup
    /// zápasu, stejně jako seed. Všichni hráči ji musí mít stejnou; snapshot
    /// si proto ukládá jen její otisk (<see cref="Fingerprint"/>).
    /// </para>
    /// <para>
    /// Grafická vrstva (povrch, dekorace) tu záměrně NENÍ (CLAUDE.md, sekce 4):
    /// simulace ji vůbec nenačítá, takže změna vzhledu mapy nemůže způsobit desync.
    /// </para>
    /// <para>
    /// Terén je uložený v jednorozměrném poli po řádcích:
    /// <c>index = y · Width + x</c>. Jeden souvislý blok paměti je pro procházení
    /// mapy výrazně rychlejší než pole polí (lepší využití cache procesoru).
    /// </para>
    /// </remarks>
    public sealed class Map
    {
        /// <summary>Nejmenší povolená strana mapy v dlaždicích (CLAUDE.md, sekce 4).</summary>
        public const int MinSideTiles = 128;

        /// <summary>
        /// Největší povolená strana mapy v dlaždicích (CLAUDE.md, sekce 1 a 4).
        /// Souřadnice pak jsou 0 až 1 048 576 surově a druhá mocnina vzdálenosti
        /// přes celou mapu (~2,2 · 10¹²) se do <c>long</c> vejde s velkou rezervou.
        /// </summary>
        public const int MaxSideTiles = 1024;

        /// <summary>Nejvyšší počet hráčů na mapě (4v4).</summary>
        public const int MaxPlayers = 8;

        /// <summary>Terén po řádcích: index typu terénu z <see cref="MovementRules.TerrainTypes"/>.</summary>
        private readonly byte[] terrain;

        /// <summary>
        /// Vytvoří mapu a předpočítá oblasti dosažitelnosti. Volá jen
        /// <see cref="MapLoader"/>, který vstup předem zvaliduje; kontroly tady
        /// jsou pojistka proti chybě v kódu.
        /// </summary>
        /// <exception cref="ArgumentException">Pro rozměry mimo povolený rozsah nebo nesouhlasnou velikost terénu.</exception>
        internal Map(
            string name,
            int width,
            int height,
            byte[] terrain,
            IReadOnlyList<TileCoord> startPositions,
            IReadOnlyList<MapDeposit> deposits,
            MovementRules movement,
            IReadOnlyList<DepositTypeDef> depositTypes,
            IReadOnlyList<BuildingDef> buildingTypes,
            IReadOnlyList<UnitDef> unitTypes,
            StartFairnessRule startFairness,
            CombatRules combat)
        {
            if (!IsValidSide(width) || !IsValidSide(height))
            {
                throw new ArgumentException("Rozměry mapy " + width + "×" + height + " jsou mimo povolený rozsah.");
            }

            if (terrain.Length != width * height)
            {
                throw new ArgumentException("Terén nemá velikost šířka × výška.", nameof(terrain));
            }

            Name = name;
            Width = width;
            Height = height;
            this.terrain = terrain;
            StartPositions = startPositions;
            Deposits = deposits;
            Movement = movement;
            DepositTypes = depositTypes;
            BuildingTypes = buildingTypes;
            UnitTypes = unitTypes;
            AuraAbilities = CollectAuras(unitTypes);
            Combat = combat;

            // Odvozená data: spočítají se vždy znovu ze stejného vstupu,
            // proto se nikam neukládají (CLAUDE.md, sekce 2).
            Regions = ReachabilityRegions.Compute(this);
            Fingerprint = ComputeFingerprint();
            PassageWarnings = PassageWidthCheck.Find(this);
            FairnessWarnings = StartFairnessCheck.Find(this, startFairness);
            var warnings = new List<MapWarning>(PassageWarnings);
            warnings.AddRange(FairnessWarnings);
            Warnings = warnings;
        }

        /// <summary>
        /// Všechna varování validace mapy: úzké průchody (pravidlo C) a pak
        /// nerovné starty (férovost). Mapa se s nimi načte, ale autor by je měl
        /// opravit. Odvozeno z mapy, není ve stavu hry.
        /// </summary>
        public IReadOnlyList<MapWarning> Warnings { get; }

        /// <summary>Varování pravidla C – průchody užší než minimální šířka.</summary>
        public IReadOnlyList<MapWarning> PassageWarnings { get; }

        /// <summary>Varování férovosti – suroviny v okruhu kolem startů se liší víc, než je povoleno.</summary>
        public IReadOnlyList<MapWarning> FairnessWarnings { get; }

        /// <summary>Zobrazovaný název mapy.</summary>
        public string Name { get; }

        /// <summary>Šířka v dlaždicích (osa X), 128 až 1024.</summary>
        public int Width { get; }

        /// <summary>Výška v dlaždicích (osa Y), 128 až 1024.</summary>
        public int Height { get; }

        /// <summary>Počet hráčů, pro které je mapa určena (= počet startovních pozic).</summary>
        public int PlayerCount => StartPositions.Count;

        /// <summary>Startovní dlaždice hráčů; index v seznamu = číslo hráče (od 0).</summary>
        public IReadOnlyList<TileCoord> StartPositions { get; }

        /// <summary>Počáteční ložiska v pořadí ze souboru mapy.</summary>
        public IReadOnlyList<MapDeposit> Deposits { get; }

        /// <summary>
        /// Typy ložisek z herních dat (seřazené podle id). Mapa je nese kvůli
        /// snapshotu: ložisko se ukládá jen s id typu a při načtení se typ najde tady.
        /// </summary>
        public IReadOnlyList<DepositTypeDef> DepositTypes { get; }

        /// <summary>Najde typ ložiska podle id, nebo null.</summary>
        public DepositTypeDef? FindDepositType(string id)
        {
            foreach (DepositTypeDef type in DepositTypes)
            {
                if (string.Equals(type.Id, id, StringComparison.Ordinal))
                {
                    return type;
                }
            }

            return null;
        }

        /// <summary>
        /// Typy budov z herních dat (úkol 4.2). Stejně jako u ložisek kvůli
        /// snapshotu: budova se ukládá jen s id typu a typ se najde tady.
        /// </summary>
        public IReadOnlyList<BuildingDef> BuildingTypes { get; }

        /// <summary>Najde typ budovy podle id, nebo null.</summary>
        public BuildingDef? FindBuildingType(string id)
        {
            foreach (BuildingDef type in BuildingTypes)
            {
                if (string.Equals(type.Id, id, StringComparison.Ordinal))
                {
                    return type;
                }
            }

            return null;
        }

        /// <summary>
        /// Typy jednotek z herních dat (úkol 4.4). Stejně jako u budov kvůli
        /// snapshotu: jednotka a položka fronty výroby se ukládají jen s id typu.
        /// </summary>
        public IReadOnlyList<UnitDef> UnitTypes { get; }

        /// <summary>Najde typ jednotky podle id, nebo null.</summary>
        public UnitDef? FindUnitType(string id)
        {
            foreach (UnitDef type in UnitTypes)
            {
                if (string.Equals(type.Id, id, StringComparison.Ordinal))
                {
                    return type;
                }
            }

            return null;
        }

        /// <summary>
        /// Všechny aury, které má některý typ jednotky (úkol 5.2), seřazené podle id.
        /// Index v seznamu je index počítadla léčení v
        /// <see cref="Combatant.AuraProgress"/> – každá jednotka má jedno počítadlo
        /// na každý druh aury. Odvozeno z typů jednotek, takže po načtení hry se
        /// stejnou mapou vyjde stejně.
        /// </summary>
        public IReadOnlyList<AbilityDef> AuraAbilities { get; }

        /// <summary>Index aury v <see cref="AuraAbilities"/>, nebo −1.</summary>
        public int IndexOfAura(AbilityDef ability)
        {
            for (int i = 0; i < AuraAbilities.Count; i++)
            {
                if (ReferenceEquals(AuraAbilities[i], ability))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>
        /// Sesbírá aury všech typů jednotek bez duplicit, seřazené podle id.
        /// DETERMINISMUS: řazení podle id (ordinal) – pořadí nezávisí na pořadí souborů.
        /// </summary>
        private static List<AbilityDef> CollectAuras(IReadOnlyList<UnitDef> unitTypes)
        {
            var auras = new List<AbilityDef>();
            foreach (UnitDef type in unitTypes)
            {
                foreach (AbilityDef ability in type.AbilityDefs)
                {
                    if (ability.Type == AbilityType.Aura && !auras.Contains(ability))
                    {
                        auras.Add(ability);
                    }
                }
            }

            auras.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return auras;
        }

        /// <summary>
        /// Pravidla souboje z herních dat (úkol 5.1): násobitele útok × brnění,
        /// vzorec poškození, životy stavby, limity pronásledování. Patří k mapě
        /// ze stejného důvodu jako typy jednotek – snapshot se načítá jen s mapou.
        /// </summary>
        public CombatRules Combat { get; }

        /// <summary>Pravidla pohybu, podle kterých se terén vykládá.</summary>
        public MovementRules Movement { get; }

        /// <summary>Předpočítané oblasti dosažitelnosti pro každý způsob pohybu s hledáním cesty.</summary>
        public ReachabilityRegions Regions { get; }

        /// <summary>
        /// 64bitový otisk herní vrstvy (rozměry, terén, starty, ložiska).
        /// Dvě mapy se stejným otiskem jsou pro simulaci totožné. Grafická
        /// vrstva v otisku není – její změna otisk nezmění.
        /// </summary>
        /// <remarks>
        /// Použití: snapshot si otisk uloží a při načtení odmítne jinou mapu;
        /// síťová vrstva jím před zápasem ověří, že všichni mají stejnou mapu.
        /// </remarks>
        public ulong Fingerprint { get; }

        /// <summary>True, pokud strana mapy leží v povoleném rozsahu 128 až 1024.</summary>
        public static bool IsValidSide(int tiles) => tiles >= MinSideTiles && tiles <= MaxSideTiles;

        /// <summary>True, pokud dlaždice (x, y) leží na mapě.</summary>
        public bool IsInside(int x, int y)
        {
            // Trik: (uint)x < (uint)Width pokryje i x < 0 – záporné číslo
            // se převodem na uint změní na obrovské kladné.
            return (uint)x < (uint)Width && (uint)y < (uint)Height;
        }

        /// <summary>True, pokud dlaždice leží na mapě.</summary>
        public bool IsInside(TileCoord tile) => IsInside(tile.X, tile.Y);

        /// <summary>
        /// True, pokud bod leží na mapě: 0 ≤ X &lt; Width a 0 ≤ Y &lt; Height.
        /// Pravý a dolní okraj už k mapě nepatří (bod X = Width by ležel
        /// na neexistující dlaždici Width).
        /// </summary>
        public bool IsInside(FixVec2 point)
        {
            return point.X >= Fix.Zero && point.Y >= Fix.Zero
                && point.X < Fix.FromInt(Width) && point.Y < Fix.FromInt(Height);
        }

        /// <summary>Index typu terénu na dlaždici (do <see cref="MovementRules.TerrainTypes"/>).</summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro dlaždici mimo mapu.</exception>
        public int GetTerrain(int x, int y)
        {
            if (!IsInside(x, y))
            {
                throw new ArgumentOutOfRangeException(nameof(x), "Dlaždice [" + x + ", " + y + "] je mimo mapu.");
            }

            return terrain[y * Width + x];
        }

        /// <summary>Typ terénu na dlaždici jako definice z dat.</summary>
        public TerrainTypeDef GetTerrainType(int x, int y) => Movement.TerrainTypes[GetTerrain(x, y)];

        /// <summary>Násobitel rychlosti v % pro způsob pohybu na dlaždici (0 = neprůchozí).</summary>
        public int GetSpeedPercent(int movementIndex, int x, int y)
        {
            return Movement.GetSpeedPercent(movementIndex, GetTerrain(x, y));
        }

        /// <summary>True, pokud způsob pohybu smí vstoupit na dlaždici.</summary>
        public bool IsPassable(int movementIndex, int x, int y)
        {
            return Movement.IsPassable(movementIndex, GetTerrain(x, y));
        }

        /// <summary>
        /// Přímý přístup k terénu po řádcích pro rychlé algoritmy uvnitř
        /// simulace (oblasti dosažitelnosti, později hledání cesty).
        /// </summary>
        internal ReadOnlySpan<byte> TerrainSpan => terrain;

        /// <summary>
        /// Totéž pole terénu jako <see cref="TerrainSpan"/>, ale jako pole – pro
        /// struktury, které si ho potřebují uložit (span v běžné struktuře být nesmí).
        /// NIKDY do něj nezapisuj: mapa je neměnná a sdílí ji všechny systémy.
        /// </summary>
        internal byte[] TerrainArray => terrain;

        /// <summary>
        /// Otisk herní vrstvy hashem FNV-1a (viz <see cref="StateHasher"/>).
        /// </summary>
        /// <remarks>
        /// VÝKON: závisí na velikosti mapy – projde všechny dlaždice
        /// (1024 × 1024 ≈ 1 milion bajtů). Počítá se jen jednou při načtení.
        /// DETERMINISMUS: pevné pořadí – rozměry, terén po řádcích, starty
        /// podle čísla hráče, ložiska v pořadí ze souboru.
        /// </remarks>
        private ulong ComputeFingerprint()
        {
            var hasher = new StateHasher();
            hasher.Add(Width);
            hasher.Add(Height);
            foreach (byte value in terrain)
            {
                hasher.AddByte(value);
            }

            hasher.Add(StartPositions.Count);
            foreach (TileCoord start in StartPositions)
            {
                hasher.Add(start.X);
                hasher.Add(start.Y);
            }

            hasher.Add(Deposits.Count);
            foreach (MapDeposit deposit in Deposits)
            {
                hasher.Add(deposit.Type.Id);
                hasher.Add(deposit.Origin.X);
                hasher.Add(deposit.Origin.Y);
                hasher.Add(deposit.Amount);
            }

            return hasher.Value;
        }
    }
}
