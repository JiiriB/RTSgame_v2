# RTS – prototyp jádra

RTS hra v Godotu 4 (.NET / C#). Šest ras, multiplayer 1v1/2v2/4v4 přes Steam
(deterministický lockstep), singleplayer proti AI. Tento repozitář je zatím
**prototyp jádra**: simulace, dvě rasy (elfové, nemrtví), zástupná grafika.

Vývojář má omezenou kapacitu – většinu kódu, dat a testů píše Claude Code.
Každý úkol končí zelenými testy.

---

## 1. Pravidla determinismu (NEPORUŠITELNÁ)

Simulace musí dát na každém počítači bit po bitu stejný výsledek. Porušení
= desync v multiplayeru, který se později hledá velmi těžko.

V kódu simulace (`src/Sim/`) platí:

- **Žádný `float` ani `double`.** Ani v mezivýpočtech, ani v datech.
  Používej typ `Fix` (fixed-point, viz níže) nebo `int`/`long`.
- **Žádné `System.Random`, `Guid`, `DateTime`, `Stopwatch`, `Environment.TickCount`.**
  Jediný zdroj náhody je `SimRandom` se seedem ze zápasu.
- **Žádné závislosti na Godotu** (`Godot.*`). Simulace je čistá C# knihovna.
- **Pevné pořadí iterace.** Entity se zpracovávají podle `EntityId` vzestupně.
  Nikdy neiteruj `Dictionary`/`HashSet` tam, kde na pořadí záleží –
  použij seřazený seznam nebo `SortedDictionary`.
- **Žádná vlákna ani `async`** v simulaci (zatím).
- **Žádná LINQ funkce s nedefinovaným pořadím** (`OrderBy` je stabilní a OK,
  `GroupBy` přes slovník ne).
- Celočíselné dělení zaokrouhluje k nule – pokud je potřeba jiné zaokrouhlení,
  napiš ho explicitně.
- Odmocnina jen přes `Fix.Sqrt` (celočíselná). Goniometrie jen přes
  vyhledávací tabulky v `FixMath`.

### Fixed-point
- `Fix` = `long` se škálou **1024** (posun o 10 bitů).
- 1 dlaždice mapy = `Fix.One` = 1024 jednotek.
- Mapa 256×256 dlaždic → souřadnice 0 až 262 144, bez rizika přetečení
  ani při násobení dvou souřadnic v `long`.

### Herní takt
- Simulace běží **10 kroků za sekundu** (`TicksPerSecond = 10`),
  nezávisle na FPS.
- Rychlosti, cooldowny a časy výroby jsou v datech v **krocích** nebo
  v jednotkách za krok.
- Prezentace (Godot) mezi kroky interpoluje pozice – jen vizuálně.

### Hash stavu
- `World.ComputeHash()` vrací 64bitový hash celého stavu (FNV-1a přes všechny
  entity v pořadí `EntityId`). Používá se pro test determinismu a detekci desyncu.

---

## 2. Architektura

```
Vstup hráče / AI  →  Command  →  Simulace (Sim)  →  stav  →  Prezentace (Godot)
```

- Jediná cesta, jak změnit stav hry, je **`Command`** (přesun, útok, těžba,
  stavba, výroba, zastavení…). Platí pro hráče, AI i síť.
- Command má `PlayerId`, `Tick` (kdy se vykoná) a parametry.
- `Simulation.Step(commandsForThisTick)` provede jeden krok.
- Prezentace stav **jen čte**, nikdy ho nemění.
- Replay = seed + nastavení zápasu + seznam všech Commandů.

---

## 3. Struktura repozitáře

```
/project.godot            Godot projekt (prezentace)
/src/Sim/                 čistá C# knihovna – simulace (net8.0, bez Godotu)
    Core/                 Fix, FixVec2, FixMath, SimRandom, EntityId
    World/                World, Entity, komponenty, Map
    Systems/              Movement, Pathfinding, Combat, Gathering, Production, Construction
    Commands/             definice Commandů a jejich validace
    Data/                 načítání a validace herních dat
/src/Sim.Tests/           xUnit testy simulace (běží bez Godotu: `dotnet test`)
/src/Game/                Godot C# skripty – prezentace, vstup, UI, kamera
/scenes/                  Godot scény
/data/
    resources.json        definice surovin
    races/elves/          units/*.json, buildings/*.json, race.json
    races/undead/         dtto
    maps/                 testovací mapy (textový formát)
/tools/                   pomocné skripty (Blender, generátory, analýzy)
```

Simulace jde spustit headless přes `src/Sim.Tests` nebo přes konzolový
nástroj – Godot k tomu není potřeba.

---

## 4. Specifikace prototypu

### Mapa
- 256 × 256 dlaždic, dlaždice je průchozí / neprůchozí.
- Výšky terénu zatím ne.
- Testovací mapy jsou textové soubory (znak = dlaždice), aby je šlo snadno
  generovat a číst.

### Hráči a populace
- Limit populace **200 na hráče**. Každá jednotka má v datech `population`.
- Prototyp musí zvládnout 8 hráčů × 200 populace (až ~1 600 jednotek)
  s rozumným výkonem simulace – cíl: krok simulace pod 20 ms.

### Suroviny (6)
| id | název |
|---|---|
| `wealth` | Bohatství |
| `wood` | Dřevo |
| `stone` | Kámen |
| `steel` | Ocel |
| `dragonglass` | Dračí sklo |
| `food` | Jídlo |

Prototyp (PROVIZORNÍ, upřesní se):
- Každá surovina má na mapě ložiska (zdroj s konečnou zásobou).
- Stavitel těží, nese omezené množství a odnáší ho do hlavní budovy.
- Jídlo je zatím obyčejná surovina (cena jednotek), ne údržba.

### Rasy v prototypu: elfové a nemrtví
Obě rasy mají stejnou strukturu, liší se daty:

| Typ | Elfové | Nemrtví |
|---|---|---|
| Stavitel | staví, těží | staví, těží |
| Bojovník | boj zblízka | boj zblízka |
| Střelec | boj na dálku | boj na dálku |
| Hlavní budova | sklad surovin, výroba stavitelů | dtto |
| Kasárna | výroba bojovníků a střelců | dtto |

Charakter ras (pro zástupné hodnoty):
- **Elfové:** univerzální, kvalitnější a dražší jednotky (populace 2).
- **Nemrtví:** hordy slabších a levnějších jednotek (populace 1).

Konkrétní čísla jsou jen v `/data` – nikdy natvrdo v kódu.

### Souboj
- Útok: poškození, dosah, cooldown (v krocích), typ útoku.
- Obrana: životy, brnění, typ brnění.
- Tabulka násobitelů typ útoku × typ brnění v `/data/combat.json`.
- Střelci zatím střílí okamžitě (bez letu projektilu).

### Pohyb
- Hledání cesty: flow field pro skupinu se stejným cílem, A* na mřížce pro
  jednotlivce. Obojí deterministické.
- Kolize jednotek: jednoduché odpuzování přes prostorovou mřížku.

---

## 5. Konvence

- Identifikátory (třídy, metody, proměnné) **anglicky**, komentáře
  a dokumentace **česky** (viz sekce 8).
- Jedna třída = jeden soubor. `PascalCase` pro typy a metody.
- Herní data: JSON, `snake_case` klíče, `id` jednotek ve tvaru `rasa_jednotka`
  (např. `undead_warrior`).
- Při načtení se data validují (chybějící odkazy, záporné hodnoty, neznámé
  suroviny) – chyba zastaví start.

## 6. Příkazy

```
dotnet build                     # build simulace a testů
dotnet test src/Sim.Tests        # všechny testy simulace
```

## 7. Definice hotového úkolu

1. Kód se zkompiluje bez varování.
2. `dotnet test` je zelený, včetně **testu determinismu**:
   dvě simulace se stejným seedem a stejnými Commandy mají po 1 000+ krocích
   stejný hash.
3. Nová mechanika má vlastní test.
4. Nic z pravidel v sekci 1 není porušeno.
5. Commit s krátkou zprávou, co se změnilo.

Když si nejsi jistý herním designem, **zeptej se**, nevymýšlej – mechaniky
označené jako PROVIZORNÍ se teprve upřesní.

---

## 8. Výukový režim (PLATÍ VŽDY)

Vývojář se chce při tvorbě hry naučit použité postupy a metody.
Rychlost je až na druhém místě – porozumění má přednost.

### Před každým krokem
- Krátce vysvětli, **co** se bude dělat a **proč** právě takhle.
- U důležitých rozhodnutí uveď alternativy a proč byly zamítnuty
  (např. proč flow field a ne jen A*, proč fixed-point a ne float).

### Po každém kroku
- Vysvětli, jak napsaný kód funguje, krok za krokem.
- Pojmenuj použité techniky a vzory (např. „deterministický lockstep“,
  „prostorová mřížka“, „entity-component“), aby se daly dohledat.
- Upozorni na místa, kde se typicky dělají chyby.
- Navrhni, co si vývojář může sám vyzkoušet nebo změnit, aby si to ověřil.

### Komentáře v kódu
- Každá třída a veřejná metoda má XML komentář (`/// <summary>`) česky:
  k čemu slouží, co dělá, co vrací.
- Netriviální algoritmy mají komentář s vysvětlením **principu**,
  ne jen popisem řádků (např. jak funguje A*, proč se iteruje podle ID).
- Každé místo, kde záleží na determinismu, je označeno komentářem
  `// DETERMINISMUS:` s vysvětlením proč.
- Magická čísla nepoužívej; konstanty pojmenuj a okomentuj.
- Komentáře se při změně kódu **aktualizují**, nikdy se nemažou bez náhrady.
- Testy mají v komentáři napsáno, co ověřují a proč je to důležité.
