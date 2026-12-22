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
- Největší povolená mapa 1024×1024 dlaždic → souřadnice 0 až 1 048 576.
  Násobení dvou souřadnic i druhá mocnina vzdálenosti přes celou mapu
  (~2,2 × 10¹²) se vejde do `long` s velkou rezervou.
- Fixed-point má všude stejnou přesnost (1/1024 dlaždice) – na rozdíl
  od `float` se přesnost se vzdáleností od počátku nezhoršuje.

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

### Odchod hráče z multiplayeru (pravidla zápasu)
- Hráč, který zápas opustí (odchod, „Vzdát se“, zavření hry), **prohrává**.
- **1v1:** zbývající hráč vyhrává a zápas končí.
- **2v2 / 4v4:** jednotky, budovy a suroviny odcházejícího hráče přejdou
  na spoluhráče a tým hraje dál. Když odejdou všichni hráči jednoho týmu,
  vyhrává druhý tým a zápas končí.
  - PROVIZORNÍ: ve 4v4 vše přechází na jednoho spoluhráče (nejnižší
    `PlayerId` ze zbývajících), suroviny se dělí rovným dílem.
  - PROVIZORNÍ: převzaté jednotky mohou překročit limit populace 200;
    hráč pak nemůže vyrábět, dokud pod limit neklesne.
- **Výpadek spojení** (pád hry, internet): zápas se všem pozastaví
  s odpočtem **60 s** (PROVIZORNÍ) a hráč se může vrátit. Po vypršení
  se výpadek počítá jako odchod.
- DETERMINISMUS: odchod hráče je **Command** (`PlayerLeftCommand`
  s číslem kroku), na kterém se shodnou zbývající klienti. Všechny
  simulace tak převod jednotek provedou ve stejném kroku stejně.
- Výsledek zápasu hlásí zbývající klienti backendu; odcházející hráč,
  který nic nenahlásí, má automaticky prohru.

### Serializovatelný stav (kvůli ukládání hry)
Celý stav simulace musí jít uložit do souboru a přesně obnovit
(snapshot). Proto od začátku platí:
- Entity se na sebe odkazují **jen přes `EntityId`**, nikdy přímým
  odkazem na objekt (cíl útoku = `EntityId`, ne `Entity`).
- Ve stavu nejsou delegáty, lambdy, události (`event`), objekty Godotu
  ani nic, co nejde zapsat jako data.
- Do stavu patří **vše**: fronty výroby, cooldowny, cesty jednotek,
  stav `SimRandom`, skripty a cíle misí, časovače.
- Odvozená data (prostorová mřížka, cache cest) se do uložení nedávají
  – po načtení se přepočítají.
- Test: hash stavu před uložením == hash po načtení. Každý nový systém
  musí tímto testem projít.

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
    Logic/                logika prezentace BEZ Godotu (hodiny taktu, interpolace,
                          matematika kamery, data textur) – testovatelná
    View/                 uzly Godotu (terén, jednotky, kamera, ladicí panel)
/src/Game.Tests/          xUnit testy src/Game/Logic (připojené zdrojáky, bez Godotu)
/scenes/                  Godot scény
/shaders/                 shadery (terén – splatmap, voda)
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

Podrobné zdůvodnění a podklady: `docs/ekonomika-a-loziska.md`
a `docs/pravidla-pohybu.md`. Při rozporu platí CLAUDE.md.

### Mapa
- **Velikost mapy není v kódu natvrdo** – určuje ji soubor mapy.
  Povolený rozsah: 128 až 1024 dlaždic na stranu (nemusí být čtvercová).
  Výchozí mapa prototypu je 256 × 256, pro více hráčů se počítá s 512 × 512.
- Validace mapy odmítne velikost mimo povolený rozsah.

### Terén a způsoby pohybu
Každá dlaždice má **typ terénu**, každá jednotka **způsob pohybu**
(`movement_type` v datech jednotky).

Typy terénu: `land` (souš), `blocked` (neprůchozí – skály, útesy),
`shallow_water` (mělká voda), `deep_water` (hluboká voda).

Způsoby pohybu: `ground` (pozemní), `naval` (vodní), `hybrid` (hybridní),
`air` (létající).

Násobitel rychlosti v % (`–` = neprůchozí), uložený v `/data/movement.json`:

| Pohyb \ Terén | land | shallow_water | deep_water | blocked |
|---|---|---|---|---|
| ground | 100 | 50 | – | – |
| naval | – | 100 | 100 | – |
| hybrid | 100 | 100 | 100 | – |
| air | 100 | 100 | 100 | 100 |

Pravidla:
- Tabulka je v datech, nový terén nebo způsob pohybu = změna dat.
- Hledání cesty běží **zvlášť pro každý pozemní/vodní způsob pohybu**
  (ground, naval, hybrid) jako vážený graf: cena průchodu dlaždicí =
  1 / násobitel rychlosti (mělká voda je pro ground 2× dražší).
- Pro každý způsob pohybu se předpočítají **oblasti dosažitelnosti**
  (souvislé komponenty). Nedosažitelný cíl → jednotka jde na nejbližší
  dosažitelné místo, bez prohledávání celé mapy.
- Rychlost se v každém kroku násobí podle terénu, na kterém jednotka stojí.
- `air` nepoužívá hledání cesty (letí přímo) a má vlastní vrstvu kolizí –
  nesráží se s pozemními ani vodními jednotkami.
- Budovy blokují dlaždice pro ground/naval/hybrid, ne pro air.
### Grafická vrstva mapy (oddělená od herní)
- Mapa má **dvě nezávislé vrstvy**:
  1. **herní** – typ terénu (land / blocked / shallow_water / deep_water),
     používá ji jen simulace;
  2. **grafická** – povrch (tráva, poušť, hlína, sníh, kamení, bahno…),
     dekorace (stromy bez dřeva, kameny, keře), výška terénu.
- Simulace grafickou vrstvu **nenačítá vůbec** – není ve stavu, v hashi,
  ani v uložené hře. Změna vzhledu mapy nemůže způsobit desync.
- Seznam povrchů je v datech (`/data/surfaces.json`: id, název, textury).
  Nový povrch = nová data, ne kód.
- Prezentace kreslí terén prolínáním povrchů (splatmap shader),
  vodu vlastním shaderem (mělká světlá a průhledná, hluboká tmavá).
- **Výška terénu (rozhodnuto 12/2026): jen vizuální**, v grafické vrstvě
  (výška v rozích dlaždic, úkol 6.5a). Simulace ji nezná – není ve stavu,
  v hashi ani v uložené hře. Hloubku vody prezentace odvodí z herní vrstvy
  (dno mělké a hluboké vody pod souší, hladina vyplní rozdíl), neprůchozí
  dlaždice se zvednou jako skály. Herní výškové úrovně (útesy, rampy,
  vidění z výšky) jsou pozdější úkol T.4.
- Má-li vzhled mít herní efekt (např. „poušť zpomaluje“), je to
  nový **typ terénu** v herní vrstvě, ne grafika.

- Otevřená otázka (zatím neřešit): budovy na vodě a na pobřeží (přístav).
- **Terénní prvky a dominanty mapy** (např. kostra draka, úkol T.1): model
  je jen vzhled, herní vliv má jen **maska plochy** v datech (neprůchozí
  dlaždice = statická vrstva, známá všem od začátku). Otáčení jen po 90°.
- Testovací mapy jsou textové soubory (znak = dlaždice), aby je šlo snadno
  generovat a číst.

### Hráči a populace
- Limit populace **200 na hráče**. Každá jednotka má v datech `population`.
- Prototyp musí zvládnout 8 hráčů × 200 populace (až ~1 600 jednotek)
  s rozumným výkonem simulace – cíl: krok simulace pod 20 ms,
  i na mapě 512 × 512.

### Výkon vzhledem k velikosti mapy
Větší mapa neovlivní přesnost výpočtů, ale zdraží systémy, které procházejí
mapu dlaždici po dlaždici (512 × 512 = 4× víc dlaždic než 256 × 256):
- **Hledání cesty:** flow field se nepočítá přes celou mapu najednou.
  Počítej s rozdělením mapy na sektory (hierarchické hledání cesty, HPA*),
  aby šlo přidat bez přepisování – i když prototyp začne jednodušeji.
- **Mlha války:** viditelnost se přepočítává jen v okolí jednotek,
  které se pohnuly, ne celá mapa každý krok.
- **Hash stavu:** statický terén se do hashe nezapočítává, jen dynamický
  stav (jednotky, budovy, ložiska, suroviny hráčů, RNG).
- Systémy, jejichž cena roste s počtem dlaždic, označ komentářem
  `// VÝKON: závisí na velikosti mapy` s vysvětlením.

### Suroviny (6)
| id | název |
|---|---|
| `wealth` | Bohatství |
| `wood` | Dřevo |
| `stone` | Kámen |
| `steel` | Ocel |
| `dragonglass` | Dračí sklo |
| `food` | Jídlo |

Sadu 6 surovin určuje **rasa** (`race.json`). Každá rasa má vždy přesně
6 surovin a HUD má vždy 6 slotů. V prototypu mají elfové i nemrtví stejnou
sadu (tabulka výše). Později může rasa surovinu nahradit (např. nemrtví
místo jídla jinou surovinu) – kód nesmí předpokládat pevný seznam surovin.

### Ekonomika (rozhodnuto 12/2026, podrobně v `docs/ekonomika-a-loziska.md`)

**Tok:** stavitel vytěží surovinu z ložiska (nese nejvýš `carry_capacity`),
donese ji do nejbližšího skladu, který ji přijímá (`accepts`), a teprve
tam se přičte k zásobě hráče. V prototypu je jediným skladem **hlavní
budova** a přijímá všechny suroviny.
- Ocel i dračí sklo se v prototypu nosí rovnou do hlavní budovy.
  Zpracování ve specializovaných budovách přijde později (úkol E.2) –
  proto typ ložiska v datech říká, **co stavitel nese** (`yields`),
  a sklad, **co přijímá** (`accepts`). Pozdější změna = změna dat.
- **Jídlo je jen cena** jednotek, žádná průběžná údržba armády.
- Všechny rasy v prototypu těží stejně.

**Hledání dalšího ložiska:** když je ložisko vyčerpané (nebo zmizelo),
stavitel hledá nejbližší ložisko **stejné suroviny** jen v okruhu svého
`sight_range` od své aktuální pozice, podle **znalosti týmu** (ne
skutečnosti). Když žádné nenajde, **nejdřív odnese náklad do skladu**
(je-li nějaký), pak **čeká u skladu** na další příkaz a hráč dostane
hlášku (např. „Stavitel nemá co těžit“). Bez nákladu jde rovnou ke skladu.
(Rozhodnuto 12/2026, nahrazuje „zůstane stát i s nákladem“ z úkolu 4.2.)

**Počet stavitelů u ložiska (`max_workers`)** určuje velikost ložiska:
1×1 → 1, 2×2 → 3, 3×3 → 5. Stavitel těží ze sousední dlaždice ložiska;
další stavitelé nad limit čekají nebo jdou k jinému ložisku stejné suroviny.

**Parametry těžby (v datech, ladí se):**
| Kde | Pole | Výchozí |
|---|---|---|
| stavitel | `gather_rate` (za s), `carry_capacity` | 2 / s, 10 |
| typ ložiska | `gather_multiplier` | dřevo 80 %, dračí sklo 50 %, ostatní 100 % |
| typ ložiska | `size`, `amount`, `on_depleted`, `allowed_terrain`, `yields`, `max_workers` | viz tabulka ložisek |
| sklad | `accepts` | hlavní budova: všechny suroviny |

### Ložiska surovin (pevná pravidla)
- **Všechna ložiska blokují pohyb** pozemních, vodních i hybridních
  jednotek (ne létajících) – jsou to dynamické překážky.
- Typy ložisek jsou v `/data/deposits.json`. Řádek mapy `typ x y` =
  levý horní roh, zásoba podle typu (mapa ji může přepsat).
- Ložiska se nepřekrývají a nesmí zakrýt startovní dlaždici (validace mapy).
- **Velikost určuje chování po vyčerpání:** ložiska 1×1 po vytěžení
  **zmizí** (`remove`, uvolní dlaždici), ložiska 3×3 **zůstanou** (`remain`,
  dál blokují, nejde z nich nic získat). Pole `on_depleted` v datech zůstává.
- **Povolený terén (`allowed_terrain`):** validace mapy odmítne ložisko
  na jiném terénu, generátor ho tam nepoloží.
- Odstranění ložiska je změna dynamické vrstvy mapy – týmy se o ní
  dozvědí až ve chvíli, kdy místo uvidí (viz „Mlha války a znalost týmu“).

| Surovina | Ložisko | Velikost | Zásoba | Po vyčerpání | Povolený terén | Kde na mapě |
|---|---|---|---|---|---|---|
| bohatství | zlatý důl – velký | 3×3 | 5 000 | zůstane | souš | 1 u každé základny, další na expanzích |
| bohatství | zlatý důl – malý | 1×1 | 300 | zmizí | souš | podle mapy |
| bohatství | naleziště perel | 1×1 | 100 | zmizí | jen mělká voda | podle mapy |
| dřevo | strom | 1×1 | 100 | zmizí, otevře cestu | souš | počet a rozmístění určuje mapa |
| kámen | kamenolom – velký | 3×3 | 2 000 | zůstane | souš | 1 u každé základny, další na expanzích |
| kámen | kamenolom – malý | 1×1 | 300 | zmizí | souš | podle mapy |
| ocel | železný důl – velký | 3×3 | 3 000 | zůstane | souš | 1 u každé základny, další na expanzích |
| ocel | železný důl – malý | 1×1 | 300 | zmizí | souš | podle mapy |
| dračí sklo | krystal dračího skla | 1×1 | 100 | zmizí | souš | 4–6 u každé základny, další na klíčových místech |
| jídlo | keř s plody | 1×1 | 200 | zmizí | souš | 4–6 u každé základny, další na expanzích |
| jídlo | ryby | 1×1 | 200 | zmizí | mělká nebo hluboká voda | podle mapy |

- **Perly a ryby:** stavitel těží ze sousední dlaždice, ta může být souš
  nebo mělká voda (pozemní jednotka do hluboké vody nesmí). Ryby v hluboké
  vodě, které nesousedí se souší ani mělkou vodou, v prototypu nikdo
  nevyloví – generátor testovacích map je proto dává jen k okraji.
  Později je bude lovit rybářská loď (s přístavem) nebo hybridní stavitel.
- **Zvěř (až po úkolu 5.1, úkol E.1):** neutrální pasivní jednotka
  ve skupinách 3–6, pohybuje se kolem místa vzniku, neobnovuje se.
  Zabít ji může jakákoli jednotka; vznikne úlovek = neutrální ložisko 1×1
  se 100 jídla, které vytěží **stavitel kteréhokoli hráče**. Úlovek
  se rozkládá: každých 20 s (200 kroků) −5 jídla, při 0 zmizí (v datech).
  Pro mlhu války je zvěř jednotka (není známá od začátku).

**Mapa a férovost:**
- Každý start má stejnou **startovní sadu** ložisek ve stejné vzdálenosti:
  1 velký zlatý důl, les, 1 velký kamenolom, 1 velký železný důl,
  4–6 krystalů dračího skla, 4–6 keřů s plody.
- Validace mapy porovná součet surovin v okruhu kolem každého startu
  a při rozdílu nad nastavené procento ohlásí **varování**.
- Krystaly mimo základny leží na klíčových místech stejně daleko
  od všech startů.
- **Pravidlo C a ložiska:** při kontrole šířky průchodů se jako překážka
  počítají jen trvalá ložiska (3×3); ložiska 1×1 (stromy aj.) ne, protože
  zmizí – les smí tvořit záměrně úzký průchod.

**Nastavení zápasu** (součást nastavení zápasu → replay, uložená hra):
- **Bohatost surovin:** nízká 50 %, normální 100 %, vysoká 200 % –
  násobí zásobu všech ložisek při startu. Volba „nekonečné suroviny“ nebude.
- **Startovní suroviny:** normální = bohatství 200, dřevo 100, kámen 100,
  jídlo 100, ocel 0, dračí sklo 0; nízké = 50 %, vysoké = 200 % (násobek).
  Ocel a dračí sklo jsou vždy 0. Částky jsou v datech.
- **Startovní jednotky (rozhodnuto 12/2026):** každý hráč dostane na startu
  hlavní budovu a 5 stavitelů, žádnou armádu. Počet a typ startovních jednotek
  jsou v datech rasy (`race.json`, např. `starting_units`) – stejné pro všechny
  hráče, kód nesmí mít číslo natvrdo. Implementace v úkolu 6.6.
- Násobení se počítá celočíselně (deterministicky).

**Rozhodnutí úkolu 4.1 (potvrzeno 12/2026):**
- Startovní suroviny („normální“) jsou v `race.json` rasy (`starting_resources`),
  protože sadu surovin určuje rasa; volby nízké / normální / vysoké
  a bohatost surovin jsou procenta v `/data/match.json`.
- `gather_multiplier` je zlomek (`"4/5"`), ne procento – jako ostatní
  desetinné hodnoty v datech.
- Mapa smí přepsat zásobu ložiska 4. hodnotou řádku: `typ x y zásoba`.
- Bohatost se násobí celočíselně a zaokrouhluje dolů; zásoba ložiska
  po vynásobení neklesne pod 1 (jinak by bylo vyčerpané už na startu).
- Férovost startů (potvrzeno): okruh 30 dlaždic a tolerance 10 %
  (`start_fairness` v `deposits.json`) – obě hodnoty jsou v datech
  a dají se kdykoli upravit bez změny kódu. Porovnává se **po surovinách**
  (ne jeden součet), ložisko patří ke startu podle svého středu.
- Rasa hráče je součást stavu (hash, snapshot) – budou na ní záviset
  stavba a výroba.
- Krystaly „stejně daleko od všech startů“: na mapě pro 8 hráčů to přesně
  splňuje jen střed (ostrov); klíčová místa mezi příkopem a jezerem jsou
  stejně daleko od dvou sousedních startů a rozmístěná souměrně, takže
  každý start má ke krystalům stejné vzdálenosti.

**Rozhodnutí úkolu 4.2 (potvrzeno 12/2026):**
- Sklad je **hotová budova** (`World.CreateBuilding`): blokuje dlaždice, má
  dohled, je ve znalosti týmů (vlastník ji zná vždy, nepřítel až v dohledu),
  v hashi i snapshotu. Stavění, cenu, životy a pravidla terénu pro budovy
  doplní 4.3. Pole `resource_drop_off` nahradil seznam `accepts`.
- Plné ložisko (potvrzeno): stavitel jde k nejbližšímu volnému ložisku stejné
  suroviny v dohledu, jinak čeká u plného a nastoupí, až se uvolní místo.
- Místo u ložiska (rezervaci) drží stavitel, který k ložisku **jde nebo těží**;
  cestou do skladu ho uvolní. Pracovní dlaždice jsou v 8-okolí ložiska
  (i úhlopříčně), každý stavitel má vlastní.
- Těží se, jen když stavitel **stojí** na dlaždici u ložiska; odsunutý
  spojencem těžbu přeruší a po návratu pokračuje.
- Náklad se odevzdá, jakmile stavitel vstoupí na dlaždici sousedící se skladem
  (i za chůze). Sklad = jen **vlastní** budova, ne spojenecká (potvrzeno
  12/2026 – každý hráč má vlastní ekonomiku).
- ~~Stavitel po vyčerpání bez dalšího ložiska zůstane stát i s nákladem.~~
  ZMĚNĚNO (rozhodnuto 12/2026): nejdřív odnese náklad do skladu, pak čeká
  u skladu a hráč dostane hlášku – viz „Hledání dalšího ložiska“.
- Příkaz k těžbě jiné suroviny náklad **vysype**; pohyb a zastavení těžbu
  zruší, náklad zůstane.
- Příkaz k těžbě se ověřuje podle znalosti týmu (neznámé ložisko nejde zadat).
- Rozpracovaný zlomek suroviny (< 1) se při odchodu od ložiska zahodí.
- Kdo nedojde, kam šel, zkusí to znovu, po 3 neúspěších úkol vzdá.

**Model příjmu stavitele (úkol 4.2, `tools/Benchmark gather`):**
těžba G = ⌈`carry_capacity` / (`gather_rate` × `gather_multiplier`)⌉ kroků,
chůze W = 2 × (d − 1) / `move_speed` (d = mezera budova–ložisko v dlaždicích),
příjem za minutu = `carry_capacity` × 600 / (G + W). Naměřeno (elfí stavitel,
velký zlatý důl, G = 51 kroků): vzdálenost 3 / 6 / 12 / 20 → 96,8 / 73,2 /
49,2 / 34,5 za minutu; model 93,3 / 71,1 / 48,2 / 33,8 (rozdíl +2 až +4 %,
stavitel odevzdává už na hraně dlaždice u skladu). Pozor: `gather_rate` „1/5“
je ve fixed-pointu 0,1992, takže G vyjde 51 místo 50 kroků.

**Rozhodnutí úkolu 4.3 (potvrzeno 12/2026):**
- Kdo staví (potvrzeno): stavba postupuje, jen když u ní stojí stavitel.
  Opuštěnou stavbu dokončí kterýkoli vlastní stavitel příkazem
  `ContinueBuildCommand`.
- **Víc stavitelů na jedné stavbě (rozhodnuto 12/2026, nahrazuje lineární
  přínos bez stropu):**
  - na jedné budově staví **nejvýš 5 stavitelů** současně (hodnota v datech);
    další stavitelé **čekají u stavby**, a jakmile se místo uvolní
    (některý z pěti odejde), nejbližší čekající nastoupí (potvrzeno),
  - **klesající přínos:** 1. stavitel přidá 100 %, 2. 50 %, 3. 33 %,
    4. 25 %, 5. 20 % (harmonická řada 1/n). Pět stavitelů staví
    ~2,28× rychleji než jeden.
  - DETERMINISMUS: počítej celočíselně – práce v jednotkách 1/60 kroku
    (60 = nejmenší společný násobek 1–5): stavitelé přidají za krok
    60 / 30 / 20 / 15 / 12 jednotek (5 stavitelů = 137). Čas stavby
    v datech (kroky) se při porovnání násobí 60. Žádné zaokrouhlování.
- Budovy mají v datech `allowed_terrain` (zatím všechny jen `land`).
- Krok 1 (zadání) se řídí **znalostí týmu** (nepřátelská budova v mlze příkaz
  neodmítne – odmítnutí by prozradilo, co je v mlze); krok 3 (příchod)
  **skutečností**. Nepřítel na ploše se kontroluje jen v kroku 3.
- „Na ploše“ = kolizní kruh pozemní / vodní / hybridní jednotky zasahuje
  do plochy; letci stavbu neblokují.
- Po zahájení vzniknou **základy**: suroviny jsou odečtené, ale plocha ještě
  neblokuje, dokud z ní vlastní a spojenecké jednotky neodejdou na nejbližší
  volné místo (tam je i nové stanoviště). Vstoupí-li na základy nepřítel,
  stavba čeká, dokud neodejde (potvrzeno – bez časového limitu).
- Rozestavěná budova blokuje a vidí; sklad je jen **hotová** budova.
- Hlášky hráči (odmítnutý příkaz, „Stavba nebyla zahájena“, „Stavba
  dokončena“) jsou výstup kroku (`World.Notifications`), ne stav – nejsou
  v hashi ani v uložené hře.
- Pohyb / zastavení stavbu zruší (stavba zůstane rozestavěná); těžba
  a stavba se navzájem ruší.
- **Zrušení rozestavěné budovy (rozhodnuto 12/2026):** vlastník může
  stavbu zrušit (`CancelBuildCommand`). Vrátí se **fixně 50 %** ceny
  každé suroviny, zaokrouhleno dolů (celočíselně). Platí od chvíle, kdy
  byly suroviny odečtené (základy i rozestavěná budova), bez ohledu
  na průběh stavby. Budova zmizí, dlaždice se uvolní (změna dynamické
  vrstvy – nepřítel se o ní dozví až v dohledu), stavitelé u ní přestanou
  stavět a zůstanou stát. Před odečtením surovin (stavitel jde na místo)
  se zrušení rovná zrušení příkazu – nic se nevrací, protože nic nebylo
  odečteno.

**Rozhodnutí k výstupu úkolu 4.4 (12/2026):**
- **Nepřítel může zablokovat výrobu (potvrzeno):** do volnosti výstupu
  z budovy se počítají i nepřátelské jednotky. Když kolem budovy není volná
  dlaždice, jednotka nevznikne a výroba čeká; obklíčení budovy je legitimní
  taktika. Hráč může frontu zrušit (vrací 100 %).
- **Délka fronty (rozhodnuto):** každá budova má **vlastní frontu** o délce
  nejvýš **5 položek** (včetně rozpracované; hodnota v datech, nahrazuje
  technickou pojistku 50). Zařazení šesté položky se odmítne s hláškou.
- **Zničení rozestavěné budovy (rozhodnuto):** nevrací **žádné** suroviny
  (cena stavby propadá – riziko stavění pod útokem nese stavitel; chce-li
  hráč něco zachránit, musí stavbu včas zrušit za 50 %). Stavitelé, kteří
  na budově pracovali, zůstanou stát na místě a čekají na další příkaz.
  (Fronta výroby zničené hotové budovy dál vrací 100 % – viz úkol 4.4.)
- **Výběr dlaždice pro výstup jednotky (potvrzeno):** podle vzdálenosti
  **vzdušnou čarou** k bodu shromáždění (ne podle délky cesty). Je-li bod
  za překážkou, jednotka může vyjít na „špatnou“ stranu a budovu obejít –
  přijato.
- **Výstup bez bodu shromáždění (potvrzeno):** pevné pořadí dlaždic začíná
  **spodní řadou** („před budovou“, odpovídá výchozímu pohledu kamery
  od jihu). Simulace kameru nezná – jde jen o pevné deterministické pořadí.
- **Společný bod shromáždění více budov (rozhodnuto):** skupiny cílových míst
  se **neslučují** – každá budova má vlastní skupinu (`ArrivalGroupId`)
  a jednotky z různých budov se u bodu chovají jako dva různé rozkazy
  pohybu do stejného místa (platí pravidla 4.8 průchod vs. příchod atd.).
- ~~**Bod shromáždění na budově (zatím):** chová se jako bod na zemi; útok
  na objekt přes bod shromáždění řeší úkol 5.4.~~ ZMĚNĚNO (12/2026, úkol 5.4):
  bod na objektu viz „Rozhodnutí úkolu 5.4“.
- **Plné ložisko (potvrzeno):** když je stavitel poslán k plnému ložisku
  (bodem shromáždění i příkazem hráče), pokusí se v okruhu dohledu najít
  jiné volné ložisko stejné suroviny a jde k němu; jinak čeká u plného
  (stávající pravidla těžby z úkolu 4.2).
- **Vracení surovin podle zaplacené částky (rozhodnuto):** položka fronty
  výroby i rozestavěná budova si ukládají skutečně zaplacenou cenu;
  veškeré vracení (100 % fronta, 50 % zrušení stavby) se počítá z ní,
  ne z aktuálních dat.
- **Hláška `UnitProduced` (potvrzeno):** zůstává. Později ji může HUD využít
  jako informaci pro hráče o dokončené jednotce (zvuk / zpráva).

**Implementace úkolu 4.5 (12/2026, technické volby; body 1–4 potvrzeny 12/2026):**
- (potvrzeno) `max_builders_per_site` (5) a `production_queue_limit` (5) jsou v `/data/match.json`
  vedle `population_limit` (pravidla zápasu, ve stavu i v uložené hře).
  `max_builders_per_site` smí být nejvýš 6 – 60 je dělitelné jen čísly 1–6.
- (potvrzeno) Průběh stavby (`BuildProgress`) je v jednotkách 1/60 kroku, hotovo při
  `build_time` × 60.
- (potvrzeno) „Nejbližší čekající“ = nejblíž ke **středu** budovy. Přijde-li stavitel
  k plné stavbě, nebo když už někdo čeká, zařadí se mezi čekající (volné
  místo dostane nejbližší, ne ten, kdo zrovna přišel).
- (potvrzeno) Stavitel odsunutý od stavby své místo drží (jako rezervace u ložiska).
- (potvrzeno 12/2026) `CancelBuildCommand` určuje stavbu **typem a místem**, ne ID budovy – kvůli
  lockstepu funguje stejně, ať stavitel ještě jde (zrušení příkazu), nebo už
  stavbu zahájil (vrácení 50 %). Zahájením se ke stavbě navážou i ostatní
  stavitelé téhož příkazu, takže po zrušení/zničení nezaloží novou stavbu.
- (potvrzeno 12/2026) Stavitel bez dalšího ložiska: hlášky `NothingToGather` /
  `NothingToGatherNoStorage` (bez skladu).

**Pozdější ekonomické mechaniky** (do prototypu nepatří, viz TASKS.md E.1–E.4):
zvěř a lov, zpracování oceli a dračího skla ve specializovaných budovách,
trh a obchod se surovinami, rybářská loď a přístav.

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

### Statistiky jednotky (datový soubor jednotky)
Každá jednotka má v `/data/races/<rasa>/units/<id>.json` tyto údaje.
Desetinné hodnoty se v JSON zapisují jako zlomek nebo v tisícinách,
nikdy jako `1.5` (viz `Fix.FromFraction`).

| Skupina | Pole | Význam |
|---|---|---|
| Identita | `id`, `race`, `name`, `role` | např. `elves_archer`, role: `builder` / `melee` / `ranged` |
| Cena | `cost` (po surovinách), `build_time`, `population` | čas v krocích simulace |
| Životy | `max_hp`, `hp_regen` | regenerace za krok (může být 0) |
| Mana | `max_mana`, `mana_regen` | doplňování za krok (může být 0); jednotky bez magie mají 0 |
| Obrana | `armor`, `armor_type` | typ brnění odkazuje do `combat.json` |
| Útok | `attack_style`, `damage`, `damage_type`, `attack_range`, `attack_cooldown` | melee / ranged; dosah v dlaždicích, cooldown v krocích |
| Cíle (volitelné) | `can_target_air`, `can_target_ground` | výjimka z pravidla „Cíle útoku“; bez nich platí pravidlo |
| Pohyb | `movement_type`, `move_speed`, `collision_radius` | ground / naval / hybrid / air; dlaždice za krok, poloměr v dlaždicích |
| Vidění | `sight_range` | pro mlhu války |
| Schopnosti | `abilities` | seznam id schopností z `/data/abilities/` |
| Stavitel | `gather_rate`, `carry_capacity`, `can_build` | jen pro roli `builder` |
| Vizuál | `visual` | odkaz na scénu modelu / zástupný tvar a barvu |

Budovy mají obdobně: cena, čas stavby, životy, brnění, velikost
v dlaždicích, co vyrábí, zda slouží jako sklad surovin, příp. přidaná populace.

### Typy útoku a brnění
`/data/combat.json` obsahuje seznam typů útoku, typů brnění a tabulku
násobitelů (např. průrazný útok proti těžkému brnění = 50 %).
Výsledné poškození = (damage × násobitel) − snížení z `armor`,
minimálně 1. Přesný vzorec pro brnění je PROVIZORNÍ.

### Cíle útoku (kdo může útočit na koho)
Cíl je **letecký** (`movement_type: air`), nebo **pozemní** (vše ostatní,
včetně vodních a hybridních jednotek a všech budov).

| Útočník \ Cíl | pozemní cíl | letecký cíl |
|---|---|---|
| ne-air, `melee` | ano | ne |
| ne-air, `ranged` | ano | ano |
| air, `melee` | ne | ano |
| air, `ranged` | ano | ano |

- Pravidlo se odvozuje z `movement_type` a `attack_style` útočníka.
- Volitelná pole `can_target_air` / `can_target_ground` v datech jednotky
  ho pro výjimky přepíšou.
- Vždy navíc platí, že cíl musí být v dostřelu. Dostřel se měří
  vodorovně (2D), výška letu se nezapočítává.
- Pravidlo platí pro automatické hledání cíle i pro `AttackCommand`
  (neplatný cíl = příkaz se odmítne).

### Schopnosti
Schopnost je v datech složená z obecných **efektů**
(poškození, léčení, aura, buff/debuff, vyvolání jednotky).
Má: `id`, `name`, `description`, `type` (aktivní / pasivní / aura),
`cooldown`, `mana_cost`, `cost`, `range`, `effects`.
Konkrétní schopnosti ras jsou PROVIZORNÍ – navrhne je vývojář,
prototyp obsahuje jen jednu ukázkovou schopnost na rasu.

**Rozhodnutí úkolu 5.2 (12/2026):**
- Tři testovací schopnosti (Aura léčení, Vyhnutí, Magická střela) mají jen
  testovací jednotky v testovacích datech; skutečné jednotky ras zatím žádné
  schopnosti ani manu nemají (rozhodne vývojář).
- (potvrzeno 12/2026, PROVIZORNÍ) **Simulace zatím umí jen tři kombinace:** `active` + jeden
  efekt `damage` na jeden cíl, `aura` + jeden efekt `heal` s `interval`,
  `passive` + jeden efekt `evade`. Ostatní (buff, debuff, vyvolání, plošný
  `radius`, víc efektů) validace dat **odmítne** – schopnost, která by ve hře
  tiše nic nedělala, je horší než chyba při startu. Aura a pasivní schopnost
  nemají cooldown ani cenu.
- Nová pole dat: `mana_cost` (schopnost), `interval` (léčení, kroky),
  efekt `evade` s `chance_percent`. Validace: `mana_cost` ≤ `max_mana`
  a `range` ≤ `sight_range` jednotky (jako `attack_range`).
- Mana je `Fix` (jako životy, `mana_regen` může být zlomek), cena celá.
  (rozhodnuto 12/2026) **Jednotka vzniká s 50 % many:** `max_mana` × 50 / 100,
  vždy zaokrouhleno **dolů** na celé číslo (25 → 12). Procento je v datech
  (`starting_mana_percent` v `combat.json`).
- **Fáze souboje:** regenerace životů a many + odpočet cooldownu útoku
  i schopností → mřížka → **aury** → údery / seslání (podle `EntityId`)
  → pronásledování → mrtví. Aura léčí před údery.
- (potvrzeno 12/2026) **Počítadlo aury je na příjemci**, jedno na každý druh aury:
  každý krok v dosahu aspoň jednoho nositele +1, při dosažení `interval`
  +`amount` HP a od nuly; mimo dosah se vynuluje. Proto se dvě aury stejného
  druhu nesčítají a první HP přijde 10 kroků po vstupu do aury.
- (potvrzeno 12/2026) **Dosah aury** = střed příjemce v kruhu o poloměru `range`
  kolem středu nositele (jako dohled, ne od okraje k okraji).
- **Vyhnutí:** hod `SimRandom` 0–99 < šance při každém běžném útoku na
  jednotku se schopností (i na smrtící; za každý efekt `evade` jeden hod,
  aby počet hodů nezávisel na výsledku). Bez schopnosti se nehází vůbec.
  Cooldown útočníka po minutí běží; budovy se nevyhýbají. Hláška
  `AttackEvaded` (s jednotkou v `PlayerNotification.Subject`) jde vlastníkovi
  oběti i útočníka – podklad pro efekt „minul“.
- **Magická střela – seslání na cíl je režim útoku** `AttackMode.Ability`
  (`UseAbilityCommand` jedné jednotky): jednotka jde k cíli stejným
  pronásledováním jako útok a v dosahu (od okraje k okraji) sešle. Mana,
  suroviny (`cost`) a cooldown se odečtou **až při seslání**. Po seslání
  jednotka stojí a jako stojící může sama zaútočit.
- (potvrzeno 12/2026) **`UseAbilityCommand` sesílá jedna jednotka**; víc mágů
  = víc příkazů (každý má vlastní cíl, manu a cooldown).
- (potvrzeno 12/2026) **Schopnost může stát i suroviny** (pole `cost`, vedle
  `mana_cost`); suroviny hráče se odečtou **při seslání**, ne při zadání příkazu.
- (potvrzeno 12/2026, PROVIZORNÍ) **Cíl seslání zemře nebo zmizí v mlze** →
  seslání se zruší s hláškou `AbilityCancelled` a jednotka zastaví (na rozdíl
  od `AttackCommand` nejde na poslední známé místo); nic se neodečte.
- **Kontrola příkazu posuzuje stav v okamžiku seslání:** příkaz se vykoná
  před fází „regenerace a cooldowny“, seslání až po ní – kontrola proto
  počítá s cooldownem o krok menším a manou o `mana_regen` větší. Schopnost
  s cooldownem 50 jde seslat znovu přesně po 50 krocích (jako útok).
- Cíl schopnosti je jen nepřátelská jednotka, kterou tým vidí; platí řádek
  „ranged“ tabulky „Cíle útoku“ (i letci), výjimky `can_target_*` se
  nepoužijí (jsou vlastnost běžného útoku). Odmítnutí (cooldown, mana,
  suroviny, neplatný cíl) = hláška `CommandRejected` s důvodem.

### Souboj
- Útok: poškození, dosah, cooldown (v krocích), typ útoku.
- Obrana: životy, brnění, typ brnění.
- Tabulka násobitelů typ útoku × typ brnění v `/data/combat.json`.
- Střelci zatím střílí okamžitě (bez letu projektilu).

**Rozhodnutí úkolu 5.1 (12/2026):**
- (potvrzeno) **Automatický útok – pronásleduje a vrátí se:** stojící bojová
  jednotka (bez rozkazu) napadne nepřítele v dohledu (`sight_range`), za cílem
  jde nejvýš `chase.auto_distance_tiles` (PROVIZORNÍ 8, v `combat.json`)
  od hlídaného místa (stanoviště, jinak místo, kde stála) a pak se na něj
  vrátí. Cíl se vybírá jen v tomto okruhu (bez „ping-pongu“ na hranici).
  ~~Přednost mají jednotky (nejbližší, při shodě nižší `EntityId`), pak budovy.~~
  ZMĚNĚNO (rozhodnuto 12/2026, úkol 5.3): pořadí výběru cíle viz
  „Rozhodnutí úkolu 5.3“ (nejdřív nepřátelé, kteří útočí na náš tým).
- (potvrzeno) **Stavitelé útočí jen na příkaz** (`AttackCommand`), sami ne.
- **Pohyb bez útoku:** `MoveCommand`, `StopCommand`, těžba a stavba zruší
  cíl útoku i hlídané místo; `AttackCommand` zruší těžbu a stavbu.
- (potvrzeno) **Životy rozestavěné budovy rostou s průběhem stavby:** základy
  napadnout nejde; po zablokování plochy má budova
  `construction_start_hp_percent` (10 %) z `max_hp` a život roste úměrně práci
  až do 100 %. Ukládá se jen utržené poškození (`DamageTaken`), životy
  jsou odvozené: `aktuální maximum − poškození`.
- (potvrzeno) **Prohra hráče:** hráč, který měl aspoň jednu budovu a přijde
  o všechny (počítají se i rozestavěné a základy), prohrává; všechny jeho
  jednotky zmizí. Tým prohrává, když prohrají všichni jeho hráči; zápas končí,
  když zbývá jeden tým (`World.IsMatchOver`, `World.WinningTeam`; hlášky
  `PlayerDefeated`, `MatchWon`, `MatchLost`). Hráči, kteří budovu nikdy
  neměli (testy pohybu), neprohrávají.
- (potvrzeno 12/2026) **Dostřel se měří od okraje k okraji:** vzdálenost středů
  minus kolizní poloměry obou jednotek; u budovy k nejbližšímu bodu jejího
  obdélníku. `attack_range` nesmí být větší než `sight_range` (validace dat).
- (potvrzeno 12/2026) **Útoky v jednom kroku jsou současné:** mrtvé jednotky
  se odstraní až na konci souboje, jednotka zabitá v tomtéž kroku ještě
  udeří (dvě jednotky se mohou zabít navzájem). Pořadí podle `EntityId`
  by jinak zvýhodňovalo starší jednotky.
- (potvrzeno 12/2026, PROVIZORNÍ) **Cíl zmizí v mlze:** jednotka s rozkazem útoku
  dojde na místo, kde tým cíl naposledy viděl, a zastaví. Na jednotku
  se útočí, jen když ji tým vidí; na budovu podle znalosti týmu.
- **Letec** = jednotka, jejíž způsob pohybu nepoužívá hledání cesty
  (`uses_pathfinding: false` v `movement.json`, dnes `air`).
- **Pronásledování** je obyčejný rozkaz pohybu ke cíli; přeplánuje se nejdřív
  po `chase.repath_interval_ticks` (10) krocích a jen když se cíl posunul
  aspoň o dlaždici.
- Viditelnost se slaďuje i **na začátku kroku** (před příkazy): souboj
  se ptá „vidí tým cíl?“ a razítka dohledu jsou odvozená data (po načtení
  hry chybí). Bez toho se načtená hra rozešla s původní.
- Testy pohybu, kde nepřítel slouží jen jako překážka, používají **pasivní
  jednotky** (`TestUnits.CreatePassiveUnit` – bez typu jednotky, neútočí).
- Naměřeno (`tools/Benchmark combat`, 8 × 200 bojovníků a střelců, mapa
  512 × 512): souboj stojí v průměru pod 0,4 ms za krok; celý krok má
  medián ~9 ms, 99. percentil ~22 ms. Špičky (až ~90 ms) dělá **pohyb** v davu
  1 600 jednotek ve středu mapy, ne souboj – úkol na optimalizaci pohybu.

**Rozhodnutí úkolu 5.3 (12/2026):**
- `AttackMoveCommand` = obyčejný rozkaz pohybu + příznak útoku za pohybu
  s cílovým bodem (`Combatant.HasAttackMove`, `AttackMoveGoal`). Jednotka
  s příznakem hledá cíl i za chůze (nový režim `AttackMode.AttackMove`);
  po příchodu do cíle příznak zanikne a je z ní obyčejná stojící jednotka.
- (potvrzeno 12/2026, PROVIZORNÍ) **Limit pronásledování se měří od místa
  zpozorování** (bod na trase, kde jednotka cíl našla), ne od celé trasy:
  jednotka smí od něj odejít nejvýš `chase.attack_move_distance_tiles`
  (8, v `combat.json`). Za limitem cíl pustí a pokračuje k cíli rozkazu.
- (potvrzeno 12/2026) **Limit hlídá jednotku, ne cíl** (u automatického útoku
  z 5.1 se měří cíl od hlídaného místa): cíl se hledá v celém dohledu
  a hlídá se, jak daleko se jednotka odchýlí od trasy. S limitem na cíl
  by nepřítel 8–10 dlaždic od trasy zůstal bez povšimnutí a střelci by
  prakticky nepronásledovali.
- (potvrzeno 12/2026) **Puštěný cíl se do konce rozkazu přeskakuje**
  (`IgnoredTarget`, do příchodu do cíle nebo nového příkazu), **pokud sám
  neútočí na náš tým** – pak ho jednotka napadne znovu (brání se). Bez
  paměti by si jednotka cíl hned znovu vybrala s novým místem zpozorování
  a limit by se po kouscích obešel. Přijatá omezení: nepřítel, který útočí
  a utíká (kiting), může jednotku odtahovat od trasy po skocích po 8
  dlaždicích; jednotka si pamatuje jen poslední puštěný cíl.
- (potvrzeno 12/2026, PROVIZORNÍ) **Výběr cíle – stejný pro útok za pohybu
  i automatický útok z 5.1** (nahrazuje „nejbližší jednotka, pak budova“):
  1) nepřátelé, kteří útočí na jednotku nebo budovu našeho týmu,
  2) ostatní jednotky, v obou skupinách nejbližší, 3) budovy;
  shodu rozhoduje nižší `EntityId`. Vybírá se jen z toho, co tým vidí.
- (potvrzeno 12/2026) „Útočí“ = nepřítel má cíl útoku (i během přiblížení
  a seslání schopnosti) a ten cíl patří nám nebo spojenci.
- (potvrzeno 12/2026) Cíl padne nebo zmizí v mlze → jednotka **pokračuje k cíli
  rozkazu** (nejde na místo, kde ho tým viděl naposledy, jako u
  `AttackCommand`); dalšího nepřítele si za chůze najde sama. Jednotky
  jednoho hráče, které dobojovaly ve stejném kroku, dostanou společnou cestu
  (jeden flow field) – stejně jako skupiny pronásledování.
- Zablokovaná skupina (3.4/4.4) na blokující nepřátele zaútočí sama: jsou
  v dohledu, takže si je vybere jako každý jiný cíl. Žádné zvláštní pravidlo.
- (rozhodnuto 12/2026) **Stavitel má útok, takže pro něj při útoku za pohybu
  platí stejná pravidla jako pro ostatní jednotky** (útok za pohybu je příkaz
  hráče k útoku; „stavitelé útočí jen na příkaz“ z 5.1 se týká jen samovolného
  útoku stojící jednotky). Jednotky bez útoku (poškození 0) jen jdou.
- Klávesová zkratka a kurzor: A + levé tlačítko (úkol 6.2, viz „Ovládání“).

**Rozhodnutí úkolu 5.4 (12/2026):**
- `SetRallyPointCommand.OnObject` nastaví bod na objekt; vyhodnocuje se podle
  **znalosti týmu**: nepřátelská budova, kterou tým zná (i v mlze), nebo
  nepřátelská jednotka, kterou tým právě vidí → bod na objektu
  (`Building.RallyTargetId`); vlastní / spojenecká budova → bod na zemi v jejím
  středu (jednotka dojde co nejblíž a stojí); ložisko → jako dosud (4.4);
  objekt, který tým nezná, → příkaz se odmítne.
- ~~(potvrzeno 12/2026) **Bod na spojenecké jednotce = jako na vlastní:** bod
  na zemi v místě jednotky v okamžiku nastavení (PROVIZORNÍ, následování zatím
  není).~~ ZMĚNĚNO (12/2026, úkol 5.5): bod na vlastní nebo spojenecké jednotce
  = nové jednotky ji následují, viz „Rozhodnutí úkolu 5.5“.
- (potvrzeno 12/2026) **Bod sleduje nepřátelskou jednotku, dokud ji tým vidí**
  (posouvá se každý krok, `ProductionSystem`); v mlze zůstane na posledním
  známém místě. Bod na budově je její střed podle znalosti týmu.
- **Po zničení cíle** se bod změní na bod na zemi v místě cíle (budova:
  až když tým zničení uvidí – znalost; jednotka: hned).
- Nová bojová jednotka dostane **útok za pohybu s cílem bodu**
  (`Combatant.AttackMoveObjective`). (potvrzeno 12/2026) **Cíl bodu má vždy
  přednost:** kdykoli ho tým vidí (budovu zná), jednotka útočí na něj, i když
  zrovna bojuje s někým jiným; ostatní nepřátele napadá jen, dokud cíl bodu
  nevidí. Na cíl bodu se nevztahuje limit pronásledování ani přeskakování.
- Cíl bodu zmizí v mlze → jednotka jde na místo, kde ho tým viděl naposledy
  (uvidí-li ho cestou, zaútočí); po příchodu útok za pohybu skončí a stojí.
  Cíl zničen → jde na jeho místo a podle pravidel útoku za pohybu zůstane stát.
- (potvrzeno 12/2026) Bojová jednotka, která na cíl útočit **nesmí** (bojovník zblízka
  a letec), dostane útok za pohybu na místo cíle v okamžiku vzniku bez cíle
  bodu – „jen dojde k němu“ (nesleduje ho), cestou napadá jiné nepřátele.
- (PROVIZORNÍ, podle zadání) Stavitel a jednotky bez útoku s bodem
  na nepřátelském objektu jen dojdou. Liší se od `AttackMoveCommand`, kde
  stavitel útočí (5.3) – bod shromáždění není přímý příkaz hráče k útoku.
- (potvrzeno 12/2026) Nepřátelská jednotka zabitá v mlze změní bod na bod na zemi
  hned, i když to tým neviděl. Nové jednotky se chovají stejně (jdou
  na poslední známé místo), liší se jen zobrazení bodu v HUD (malý únik
  informace z mlhy).
- Zobrazení bodu na objektu: viz „HUD – panel výběru (úkol 6.4)“.

**Rozhodnutí úkolu 5.5 (12/2026):**
- `FollowCommand` (výběr jednotek + cíl): cílem je jen **živá vlastní nebo
  spojenecká jednotka**. Nepřítel, budova, ložisko, neznámý objekt i jednotka
  sama sobě → příkaz se odmítne s hláškou `CommandRejected` (subjekt = cíl).
  Je-li cíl sám ve výběru, přeskočí se, ostatní ho následují.
- Stav je komponenta `Entity.Follow` (`Follower`, null = nenásleduje): cíl a jeho
  poloměr, poslední známá pozice cíle, pozice cíle při posledním plánování, krok
  dalšího přeplánování, číslo rozkazu a skupina cílových míst – v hashi i snapshotu
  (verze 19).
- Data: `follow` v `/data/movement.json` – `distance_tiles` 2, `resume_tiles` 4,
  `repath_interval_ticks` 10 (PROVIZORNÍ). Validace: `resume_tiles` > `distance_tiles`.
- `FollowSystem` běží **po pohybu a před soubojem**: poslední známá pozice cíle je
  pak přesně místo, kde ho souboj zabije (souboj jednotkami nehýbe).
- Jdoucí jednotka u cíle (≤ `distance_tiles` od okraje k okraji) zastaví jako
  „dorazivší“ – číslo rozkazu si nechá, takže další jednotky téhož příkazu se o ni
  zastaví (záloha 3.9). Stojící vyrazí, až je cíl dál než `resume_tiles`.
- Přeplánování nejdřív po intervalu a jen po posunu cíle aspoň o dlaždici;
  číslo rozkazu (`MoveOrderId`) se nemění. Technická volba: stojící jednotka vyrazí
  jen tehdy, když se cíl od posledního plánování posunul – u nedosažitelného cíle
  (letec nad vodou) a ve vnějším kruhu velké skupiny by jinak plánovala dokola.
- Jeden příkaz = jedna skupina cílových míst kolem aktuální pozice cíle (počet míst
  = počet jednotek, rozteč 2 × největší poloměr + mezera).
- Stojící následovník odsunutý spojencem (i samotným cílem) se na stanoviště
  nevrací: po intervalu přeplánování stanoviště zapomene a není-li u cíle, znovu
  k němu dojde.
- Bez útoku: následující jednotka si cíl nevybírá nikdy (automatický útok 5.1
  ani útok za pohybu 5.3); zablokovaná nepřáteli tlačí dál jako `MoveCommand`.
- (potvrzeno 12/2026) **Smrt cíle** (pozná se v dalším kroku): kdo je od místa
  smrti nejvýš `distance_tiles` (od okraje k okraji, s uloženým poloměrem cíle),
  tam už „je“ – zůstane stát a hned je z něj stojící jednotka s automatickým
  útokem (jinak by se tlačil do vraha, který na místě stojí, a jako jdoucí
  jednotka by se nebránil). Na místo smrti jdou jen vzdálenější: ostatní dostanou obyčejný rozkaz pohybu na místo smrti (společný pro jednotky
  se stejným místem) a po příchodu stojí. Totéž, když cíl přestane být spřátelený.
- Následování ukončí `MoveCommand`, `StopCommand`, `AttackCommand`,
  `AttackMoveCommand`, `UseAbilityCommand`, těžba, stavba (i pokračování)
  a nové `FollowCommand`. Následování ruší těžbu a stavbu (náklad zůstává).
- **Bod shromáždění na vlastní / spojenecké jednotce:** `RallyTargetId` = jednotka;
  bod se s ní posouvá (ve `FollowSystem`, před soubojem), po její smrti zůstane jako
  bod na zemi v místě smrti. Nová jednotka (i stavitel) ji následuje s vlastním
  rozkazem a se skupinou cílových míst budovy; útok za pohybu nedostane.
- Přijaté omezení: jednotka, která po smrti cíle jde z dálky na místo smrti, je
  obyčejná jdoucí jednotka (4.5a) – stojí-li tam nepřítel, nebrání se, dokud nedojde.
- HUD (pravé tlačítko = následuj, zobrazení bodu na jednotce): úkoly 6.2 a 6.4.

### Mlha války a znalost týmu
- **Hráči v jednom týmu sdílejí výhled i znalost.** Vše níže platí
  pro tým, ne pro jednotlivého hráče.
- Každá dlaždice je pro tým: **neprozkoumaná**, **prozkoumaná**
  (byla vidět, teď není – platí „naposledy viděný stav“) nebo
  **viditelná** (v dohledu `sight_range` některé jednotky či budovy týmu).
- **Statickou vrstvu** (terén, voda, skály) znají všechny týmy od začátku.
- **Dynamickou vrstvu** (budovy, ložiska, později hradby) zná tým jen
  tak, jak ji naposledy viděl:
  - vlastní a spojenecké objekty zná vždy,
  - nepřátelskou budovu pozná až v dohledu; zničenou budovu v mlze si
    pamatuje, dokud místo znovu neuvidí,
  - vykácený strom / postavenou budovu v mlze nezná, dokud je neuvidí.
- **Hledání cesty používá znalost týmu, ne skutečnost** (pathfinder
  neví víc než hráč – žádný únik informací z tvaru trasy).
  Flow fieldy a jejich cache jsou proto po týmech.
- Když tým uvidí rozdíl mezi znalostí a skutečností, znalost se
  aktualizuje a **cestu znovu hledají jen jednotky týmu, jejichž trasa
  vede přes změněné dlaždice**.
- Skutečné kolize se řídí skutečností. Dohled jednotky je vždy větší
  než její kolizní poloměr, takže do neviděné překážky nenarazí.
- Oblasti dosažitelnosti zůstávají jen pro statický terén; odříznutí
  cesty budovami / ložisky řeší A* (nejbližší dosažitelné místo).
- Znalost týmů je součást stavu (hash, snapshot). AI hráči se řídí
  stejnou znalostí – nepodvádějí.
- **Prezentace (rozhodnuto 12/2026):** neprozkoumaná oblast je černá
  a nekreslí se v ní žádné objekty, i když je tým zná (stejně jako terén).
  Platí i pro minimapu (6.5). Ovládání (6.2) nesmí dovolit zadat příkaz
  na objekt, který hráč nevidí na obrazovce.
- VÝKON: viditelnost se přepočítává jen v okolí jednotek a budov,
  které se pohnuly nebo vznikly / zanikly.
- **Rozhodnutí úkolu 3.6 (potvrzeno):**
  - Dohled je kruh o poloměru `sight_range`: dlaždice je vidět, když
    její střed leží v kruhu. Bez přímé viditelnosti (line of sight).
  - Objekt přes víc dlaždic tým „vidí“, když vidí aspoň jednu jeho
    dlaždici – pak zná celý jeho tvar.
  - Počáteční ložiska mapy znají všechny týmy od začátku.
  - `sight_range` musí být větší než `collision_radius` (validace dat).
  - Testovací blokující objekt (než budou budovy) = ložisko vytvořené
    za běhu (`World.CreateDeposit`, `World.RemoveDeposit`).
  - PROVIZORNÍ: stanoviště pod nově vzniklým ložiskem se zapomene
    (jednotka zůstane, kde je); u budov se od úkolu 4.3 nahradí
    nejbližším volným místem.
- Naměřeno (úkol 3.6, `tools/Benchmark vision`, 8 × 200 jednotek,
  mapa 512 × 512, dohled 9): viditelnost stojí ~0,5 ms za krok při
  pochodu pěchoty a ~1,4 ms, když všechny jednotky každý krok mění
  dlaždici; razítkování všech kruhů po načtení hry ~2 ms.

### Pohyb
- Hledání cesty: flow field pro skupinu se stejným cílem, A* na mřížce pro
  jednotlivce. Obojí deterministické.
- Kolize jednotek: jednoduché odpuzování přes prostorovou mřížku.
- **Stojící spojenci uhýbají a vracejí se (úkol 3.4, potvrzeno):**
  stojící jednotka uhne procházejícímu spojenci šikmo stranou, zapamatuje
  si své stanoviště a po průchodu se na něj **vrátí přesně**. Uhýbání se
  šíří řetězem. Návrat má časový limit 10 s.
- **Stojící nepřátelé blokují tvrdě (úkol 3.4, potvrzeno):** pohyb se
  o nepřítele ořízne jako o terén (jen sklouznutí), stojící nepřítel se
  nehne. Zablokované jednotky **tlačí dál** – rozkaz zůstává aktivní,
  nevzdávají ho; projdou, jakmile nepřátelé odejdou.
- **Kdo uhýbá – souhrn:**

  | dvojice | stojící | jdoucí |
  |---|---|---|
  | spojenci / vlastní | uhne a vrátí se | projde |
  | nepřátelé | nehne se (blokuje) | ořízne se o nepřítele |
  | obě stojí / obě jdou | symetrické odpuzování | – |

- **Průchod vs. příchod (4.8, potvrzeno):** odsunutá jednotka se vrací
  na stanoviště, jen když ji odsunul spojenec, který **prochází** (jeho cíl
  / cílové místo je dál než R od stanoviště). Odsunul-li ji spojenec,
  který **přichází** (cíl v okruhu R), nevrací se a nové stanoviště =
  aktuální pozice. R je v datech.
- **R = 1 dlaždice (4.8b):** `arriving_radius_tiles` v `/data/movement.json`.
  Naměřeno: při větším R se střed shluku vyprázdnil, při R = 0 se dav
  nikdy neustálil.
- **Limit vzdálenosti (4.8a, potvrzeno):** jednotka odsunutá o víc než
  **30 dlaždic** od stanoviště se nevrací, nové stanoviště = aktuální
  pozice. Hodnota je v datech.
- **Pojistka návratu (4.9):** platí pro **návrat na stanoviště**. Pokud se
  jednotka do 10 s nevrátí, stanovištěm se stane její aktuální pozice
  a návrat končí.
  - Upřesnění (potvrzeno 12/2026): 10 s se počítá jen v krocích, kdy je
    cesta domů **zablokovaná** (jednotka se nepřiblíží); volná chůze domů
    limit neubírá. Čekání na procházející spojence návratem není – po něm
    začíná návrat s plným limitem (čekání hlídá 4.9a).
- **Tvrdý strop 2 minuty (4.9a):** je samostatná pojistka, nezávislá na 4.9.
  Vztahuje se na **čekání kvůli spojencům**:
  - uhnutá jednotka se stanovištěm (čekání na procházející + návrat
    dohromady): po 2 min stanovištěm se stane aktuální pozice;
  - jdoucí jednotka, která 2 min v kuse **dává přednost** podle pravidla B
    a k cíli se nepřiblížila: vzdá rozkaz a zastaví; jako stojící pak
    podle 3.4 uhne skupině s předností.
  - Nevztahuje se na zablokování **nepřítelem** ani na frontu za vlastní
    skupinou či dřívějším rozkazem, který do nepřítele tlačí – podle 3.4
    celá zablokovaná skupina tlačí dál a rozkaz nevzdává (není to věčné
    čekání, o konci rozhoduje hráč).
  - Ani jedna z pojistek nedovolí nekonečné čekání (test `WaitCapTests`).
- **Pohyb bez útoku (4.5a, potvrzeno):** `MoveCommand` nikdy neútočí,
  ani když jednotky blokuje nepřítel. Útok za pohybu řeší
  `AttackMoveCommand` (úkol 5.3).

### Cílová místa a příchod skupiny (3.2 + 3.3, optimalizováno)
Každé pravidlo má vlastní roli a vlastní fázi:
- **3.2 Cílová místa určují, KDE jednotka skončí** (šestiúhelníková
  mřížka kolem cíle, každá jednotka vlastní místo; základ pro formace).
- **3.3 Pravidlo příchodu určuje, KDY se jednotka zastaví**, pokud své
  místo nemůže dosáhnout (dotyk s dorazivším spojencem uvnitř poloměru
  shluku, který roste s √(počet dorazivších)).
- **3.6 Dvě fáze pohybu:** během cesty jdou jednotky jen po trase ke
  společnému cíli (flow field / A*), **bez cílových míst**. Skupina tak
  v úzké chodbě nezabírá oba pruhy kvůli místům u cíle.
- **3.7 Přidělení místa až u cíle:** místo dostane jednotka, až když
  vstoupí do okruhu příchodu (poloměr shluku + několik dlaždic, v datech).
- **3.8 Plnit od středu:** kdo do okruhu vstoupí dřív, dostane nejbližší
  volné místo ke středu, a to **na straně, odkud přichází** (výběr
  „elipsou“: nejmenší součet |místo − střed| + |místo − jednotka|);
  pozdější plní vnější kruhy, takže nikdo neprochází stojícím davem.
  Shodu rozhoduje `EntityId`.
- **3.9 Pravidlo 3.3 jako záloha:** když jednotka své místo nemůže
  dosáhnout (obsazené, zablokované nepřítelem, nově nedosažitelné)
  a dotkne se dorazivšího spojence uvnitř poloměru shluku, zastaví se;
  místo se uvolní a novým místem je její pozice. Tolerance shluku pro
  zálohu je **200 % ideálního poloměru** (`ClusterTolerancePercent`).
- **3.10 Jen dosažitelná místa:** místa se tvoří jen na dlaždicích
  dosažitelných podle znalosti týmu; u zdi či vody se rozloží na
  přístupnou stranu. Rozestup podle kolizního poloměru.
- **3.11 Zástup v úzkém průchodu:** v chodbě široké nejvýš 2 dlaždice
  se jednotky **téhož rozkazu** nepředbíhají bokem – jednotka zablokovaná
  spoluhráčem před sebou čeká za ním.
- **3.12 Rozbití vzájemného čekání (úkol 3.6):** když na sebe dvě jednotky
  ve frontě (3.11) čekají déle než 10 s (`MutualQueueBreakTicks` =
  100 kroků), čeká dál jen ta **bez přednosti podle 5.0 A** (větší cena
  cesty k cíli, při shodě vyšší `EntityId`; do úkolu 5.0 rozhodovalo jen
  `EntityId`). Rozbije to jen čekání ve frontě; **fyzické zablokování**
  dvou jednotek téhož rozkazu řeší 5.0 A.
- Vazby: obsazené místo = stanoviště jednotky; skupina obsazující místa
  je „příchod“ (4.8 – odsunutí spojenci se nevracejí); formace (P.1)
  později jen nahradí šestiúhelník jiným tvarem.

- **Stanoviště a další systémy:** každý systém, který jednotku posílá
  „stát na místě“, musí počítat s tím, že stanoviště může být dočasně
  opuštěné kvůli uhnutí:
  - pracující stavitel (těžba, stavba) po uhnutí pokračuje v práci,
  - stanoviště, které se stane neplatným (např. na jeho místě vznikne
    budova), se nahradí nejbližším volným místem,
  - formace (pozdější úkol) použijí stanoviště jako místo ve formaci,
  - režim „drž pozici“ (pozdější) může uhýbání zakázat.
- **Žádné trvalé překrývání jednotek.** Překryv by šel zneužít
  k nepřirozeně hustým shlukům (např. 200 střelců na malém prostoru).
  Povolený je jen **krátký a malý přechodný překryv** (např. při návratu
  na stanoviště v namačkaném davu), který odpuzování vyřeší během
  několika kroků. Test hustoty hlídá, že se z toho nedá udělat shluk.
- **Čelní střet (pravidlo B):** když se dvě pohybující se skupiny
  (nebo jednotky) **téhož týmu** zablokují proti sobě (nepřátelé se
  navzájem blokují tvrdě, viz výše), **přednost má dřívější rozkaz**
  (nižší `MoveOrderId`). Jednotky s pozdějším rozkazem uhnou na volnou
  sousední dlaždici, nebo couvnou, dokud jim neuvolní cestu (couvání
  i přes celou chodbu je přijatelné). Pak pokračují ve své cestě.
  Rozkazy ze stejného kroku mají pořadí podle `MoveOrderId`, které se
  přiděluje deterministicky v pořadí zpracování Commandů.
  - **4.7a** Ustupuje **celá skupina najednou**, ne jen jednotky
    v kontaktu.
  - **4.7b** Když není místo na celý krok, couvá se po **½, ¼ …** kroku.
- **Přednost ve skupině (5.0 A, úkol 5.0):** když se dvě jdoucí jednotky
  **téhož rozkazu** (ve fázi cesty, bez cílového místa, ne letci) vzájemně
  blokují a obě se `group_yield.detect_ticks` kroků (5, v datech; 0 = vypnuto)
  nepřiblížily k cíli, uhne ta **dál od cíle**. Funkce priority je jedna
  a sdílená (i pro 3.12): **cena cesty k cíli** (u flow fieldu hodnota pole
  na dlaždici, u cesty A* součet cen zbývajících hran), při shodě nižší
  `EntityId` má přednost – úplné a antisymetrické uspořádání. Uhýbá se jako
  u pravidla B (stranou, nebo couvnutím po ½, ¼ … kroku), řetěz se šíří jen
  směrem od cíle. Žadatel na uhnutí nečeká, zkusí se protáhnout (uhýbající
  může být zaklíněný). Uhýbání (komu, od kdy) je ve stavu – hash i snapshot;
  končí, když vůdce odejde, přestane mít přednost, nebo už uhýbající není
  před ním. Uhýbající je jdoucí jednotka: stanoviště nezakládá a spadá pod
  strop 4.9a (počítaný od začátku uhýbání).
- **Míření v ohybu (5.0 B, úkol 5.0, k potvrzení):** jednotka na flow fieldu
  míří místo na střed sousední dlaždice na bod `steering.lookahead_tiles`
  (1,5 dlaždice, v datech; 0 = vypnuto) před sebou ve směru pole
  interpolovaném z okolních dlaždic – sousední jednotky v ohybu pak nemíří
  do jednoho bodu. Bod se použije jen bez řezání rohů (podle znalosti týmu)
  a jen na dlaždici aspoň tak blízko cíli, jinak se vzdálenost půlí (pod ½
  dlaždice střed sousední dlaždice). **Omezení oproti zadání:** platí jen
  pro jednotku, která se v minulém kroku nepřiblížila k cíli, v ohybu pole
  aspoň 90° a u změny terénu v okolí 3 × 3 (neprůchozí dlaždice, okraj mapy,
  jiná rychlost – brod). Míření všude rušilo vystřeďování do pruhů v chodbě
  (spojenci se nevraceli na stanoviště) a na volné ploše měnilo trasy
  (pole tam střídá směry V a J 90° od sebe).
- **Trpělivost žadatele o uhnutí (úkol 5.0, k potvrzení):** jednotka, které
  stojí v cestě jen spojenci žádaní o uhnutí, na ně čeká nejvýš 10 s
  zablokování (`YieldWaitPatienceTicks`); pak žádá dál, ale zkouší se
  protáhnout. Bez toho vznikal v hustém davu s mnoha rozkazy gridlock (jdoucí
  čekali na stojící spojence, kteří neměli kam uhnout) – po 5.0 A ve 2 ze
  40 seedů scény hustoty; s pojistkou 0 ze 100.
- **Šířka průchodů na mapách (pravidlo C):** pozemní průchody na mapách
  mají šířku nejméně **2 dlaždice** (konstanta `MinPassageWidth`
  v datech). Validace mapy užší průchod ohlásí jako **varování**
  (mapa se načte, ale autor ví o problému). Testovací mapy z generátoru
  musí pravidlo splňovat.
- **Hustota jednotek je hlídaná testem** se dvěma kontrolami:
  - **kapacita dlaždice – přísná** (ochrana proti zneužití): ani úmyslným
    mikromanagementem nesmí na jedné dlaždici skončit víc jednotek, než
    odpovídá jejich kolizním poloměrům;
  - **hloubka a délka překryvu – DLUH:** dočasně povoleno zanoření
    max. ⅝ dlaždice po max. 90 kroků (naměřeno v úkolu 3.5: 0,57 dlaždice,
    46 kroků; zanoření způsobuje měkký návrat na stanoviště). Překryv do
    1/16 dlaždice se nepočítá (nepostřehnutelný). Úkol 3.7 vrátí limit
    na ⅛ dlaždice po několik kroků.
  - Scéna se musí po posledním rozkazu ustálit do **2 500 kroků**
    (rozhodnuto 12/2026 v úkolu 5.0, dřív 2 000; naměřeno 2 435).
    Ustálená = nikdo nejde, nikdo se nevrací a nic se nepřekrývá.
    Doba ustálení je chaotická, srovnává se přes 100 seedů
    (`tools/Benchmark density-seeds 1 100`): po 5.0 průměr 1 984
    (dřív 2 050), nejhůř 2 617 (dřív 3 047), neustálilo se 0.
- **Přijatá omezení (úkol 3.5):**
  - chodba široká 2, skupiny po 5: pozdější skupina couvne asi
    o 4 dlaždice – vyřeší jízdní pruhy (P.4);
  - plně zaplněná chodba: spojenci tlačení před armádou skončí za limitem
    30 dlaždic (4.8a) a nevracejí se (60 z 93 v testu) – geometrický
    důsledek, přijato.
- **Formace budou součástí hry** (pozdější úkol) – pohyb skupiny
  navrhuj tak, aby šly formace později přidat (cílová pozice v rámci
  skupiny, ne jen společný cílový bod).
- **Velké jednotky** (obři apod.) budou mít kolizi s terénem podle své
  velikosti a hledání cesty podle šířky (clearance) – pozdější úkoly.
  Do té doby se jednotky vůči terénu berou jako bod.

### Prezentace (úkol 6.1, 12/2026)
- **Hranice simulace ↔ prezentace:** `GameSession` (`src/Game/Logic`) drží simulaci,
  provádí kroky podle reálného času a do simulace posílá jen Commandy. Vše ostatní
  jen čte. Test `Presentation_OnlyReadsState_HashMatchesPureSimulation` (1 100 kroků)
  hlídá, že čtení (mlha, znalost, ladicí pohled) nemění hash.
- **Logika bez Godotu:** `src/Game/Logic` nesmí používat `Godot.*` – testovací projekt
  `src/Game.Tests` její zdrojáky připojuje a bez Godotu by se nepřeložil. Float je
  v prezentaci povolený (do simulace se nevrací).
- **Souřadnice:** 1 dlaždice = 1 jednotka Godotu; simulační X = Godot X, simulační Y
  = Godot Z. Kamera se dívá na sever (−Z), spodní řada mapy je hráči nejblíž.
- **Takt:** pevný krok + akumulátor (`TickClock`), nejvýš 5 kroků za snímek (zbytek
  času se zahodí). Interpolace mezi dvěma posledními kroky – obraz je o krok
  (100 ms) pozadu; skok > 4 dlaždice se neinterpoluje (teleport).
- **Terén:** síť po kusech (viz „Výška terénu a voda“), **indexová splatmapa** (číslo povrchu
  na dlaždici + pole textur `Texture2DArray`, bilineární prolínání 4 sousedů
  v shaderu) – libovolný počet povrchů z dat bez změny shaderu. Chybí-li textura
  z `surfaces.json`, vyrobí se zástupná (šum v barvě povrchu). Voda, skály
  (šrafování) a mlha se kreslí podle **herní** vrstvy. PROVIZORNÍ: vazba typ
  terénu → vzhled (`TerrainLooks`) je v kódu podle id terénu.
- **Mlha v prezentaci:** kreslí se z pohledu týmu (`ViewerPerspective`):
  nepřátelské jednotky jen na viditelných dlaždicích, budovy a ložiska podle
  **znalosti týmu** (`StaticObjectCollector`) – průběh stavby jen u vlastních,
  spojeneckých a viděných budov. Neprozkoumaná místa jsou černá a objekty na nich
  se nekreslí; prozkoumaná ztmavená.
- **Jednotky / budovy / ložiska:** MultiMesh po tvarech (`ShapeBatch`); tělo v barvě
  typu z `visual`, kroužek / podstava v barvě hráče. Ložiska mají nově nepovinné
  `visual` v `deposits.json`. Barvy hráčů (`PlayerPalette`) PROVIZORNÍ do 6.6.
- **Kamera:** výchozí hodnoty v `CameraSettings` (min. výška 10, max. 70, start 28,
  PROVIZORNÍ – načte je menu nastavení 6.7). Omezuje se bod pohledu (střed
  obrazovky), ne kamera: okraj mapy jde dostat doprostřed obrazovky.
- **Ladicí pohled simulace:** `World.NavigationDebug` vrací flow field jen z cache
  a cílová místa počítá znovu mimo cache – ladicí panel nic nepočítá do simulace.
- **Ukázkový zápas (`DemoScenario`) – PROVIZORNÍ do 6.6:** hráči střídavě elfové /
  nemrtví, každý sám; hlavní budova se středem na startu, 5 stavitelů těží
  3 nejbližší velká ložiska, 5 bojovníků + 5 střelců v kroku 50 vyrazí útokem
  za pohybu na start dalšího hráče – kromě armády místního hráče (ovládá ji
  hráč, 6.2). Startovní suroviny „vysoké“, aby šla kasárna postavit hned.
- Naměřeno (ladicí panel, okno 1600 × 900, GTX 1660 Ti): mapa 256 × 256, 30 jednotek:
  krok ~0,4 ms, ~57 FPS se všemi ladicími čarami; mapa 512 × 512, 120 jednotek:
  krok ~1,5 ms.

### Výška terénu a voda (úkol 6.5a, 12/2026)
- **Jen vzhled:** simulace výšku nezná; test `HeightDoesNotChangeHash` porovnává hash
  v každém z 1 000 kroků na mapě s výškou a bez ní.
- **Formát mapy verze 2:** nepovinný klíč `version` (chybí = 1) a nepovinná sekce
  `[visual.height]` – výšky rohů v **celých cm** (Sim nesmí používat float), `hodnota*počet`
  = opakování. Hodnoty v `/data/terrain_looks.json` (PROVIZORNÍ): hladina −0,15 m, dno
  −0,5 / −2 m, skály 2 m + plynulý šum 0–1 m, svah skály 4 dlaždice, let 3 m, limit svahu 40 %.
- **`TerrainHeights`** (`src/Game/Logic`) je jediný zdroj výšky pro síť, objekty, myš i kameru.
  Mřížka má krok ½ dlaždice: bod, kterého se dotýká souš, zůstává na úrovni souše, břeh
  a pata skály jsou proto celé ve vodní / skalní dlaždici a i jednodlaždicový brod má dno.
- **Síť:** kusy 32 × 32 dlaždic sdílejí jednu plochou mřížku, výšku jim dá vertex shader
  z textury (R32F). Úhlopříčka trojúhelníků musí být stejná v `TerrainView` i `HeightAt`.
  Vrcholy se převádějí ze světové polohy (`skip_vertex_transform`), jinak mezi kusy
  problikávají tečky.
- **Skály (rozhodnuto 12/2026):** oblé, s pozvolným svahem a hladkým povrchem, žádné hroty. Výška
  roste podle vzdálenosti od kraje skály („pole vzdáleností“, `rock_slope_tiles`), šum je plynulý („value noise“)
  a šrafování jen jemné. Celý svah leží ve skalních dlaždicích, průchozí zem je rovná.
- **Objekty:** chodec stojí na dně (brodí se), **hybrid se brodí v mělké i hluboké vodě**
  stejně hluboko (ponořený 0,5 m, měřeno od úrovně souše; rozhodnuto 12/2026 – jen vzhled, rychlost má ve vodě i na souši
  stejnou), loď je na hladině, letec 3 m nad povrchem. Budova na průměru své plochy,
  podstava sahá k nejnižšímu bodu. Kroužky se na svahu zkosí. Co by zmizelo pod
  hladinou (ryby v hluboké vodě), plave.
- **Myš:** `RtsCamera.TryGroundUnderMouse` protíná terén i hladinu (postup po paprsku + půlení);
  tažení kamery používá rovinu ve výšce uchopeného bodu (jinak se kamera na útesu trhá).
- **Kamera:** zvedá se s kopcem v bodě pohledu a drží aspoň 4 m nad terénem pod sebou.
- **Varování svahu:** `MapSlopeCheck` (generátor i hra, `GameSession.MapWarnings`); u vody se
  hlídá výška rohu nad 0, protože hladina je všude stejná.
- Nová věc kreslená na mapě musí brát výšku z `GameSession.Heights`, nikdy y = 0.
- Naměřeno: mapa 512 × 512, 120 jednotek, všechny ladicí čáry: 120 FPS.

### Ovládání (úkol 6.2, 12/2026)
- **Jen Commandy:** ovládání stav jen čte a posílá Commandy přes
  `GameSession.Issue` → `CommandScheduler`. Rozhodování je v testované logice
  (`OrderResolver`, `Selection`, `ObjectPicker`), uzel `PlayerInput` jen převádí
  události Godotu.
- **Zpoždění:** příkaz má krok „aktuální + N“ už při zadání (`CommandSettings`,
  PROVIZORNÍ SP 1, MP 2). Značka rozkazu (`InputFeedback`) vzniká hned při kliknutí.
- **Bod kliknutí → Fix** (`FixConvert`): float se převádí jen na počítači hráče,
  který kliká; do simulace jde hotové celé číslo v Commandu (DETERMINISMUS).
- **Vybírat jde jen nakreslené:** jednotky podle `ViewerPerspective`, budovy
  a ložiska z `EntityView.ShownStatic` (ne na neprozkoumaných místech).
  Jednotky se vybírají v prostoru obrazovky (promítnutý kruh), budovy a ložiska
  podle dlaždice pod kurzorem.
- **Pravé tlačítko:** ložisko / vlastní nedokončená budova → stavitelé těží /
  staví, ostatní vybrané jednotky jen dojdou (`MoveCommand`); hotová vlastní
  nebo spojenecká budova → pohyb; klik vybrané budovy na sebe nic nedělá; bod
  shromáždění nastavuje jen budova, která něco vyrábí.
- **Druhy výběru se nemíchají:** vlastní jednotky, NEBO jedna budova, NEBO
  jeden cizí objekt (jen prohlížení).
- **Klávesy (InputMap, fyzické klávesy):** šipky = kamera (WASD ne – rozhodnuto
  12/2026), A = útok za pohybu, B = zkratka stavby kasáren (první budova
  z `can_build`, která není hlavní; ostatní v nabídce panelu, 6.4), Q / W / E / R = schopnosti, Esc / pravé tlačítko = zrušit
  režim, Ctrl + 1–9 / 1–9 = skupiny (dvojí stisk do 0,4 s = kamera).
- Výběr a skupiny jsou lokální – nejsou ve stavu, hashi ani uložené hře.

### HUD – lišta surovin a hlášky (úkol 6.3, 12/2026)
- **Lišta nahoře uprostřed:** sloty podle sady surovin **rasy** hráče
  (`PlayerResources.ResourceIds`, ne pevný seznam) – ikona + množství, tooltip
  s názvem; za nimi populace „aktuální / limit“ (`World.GetPopulation`,
  `World.PopulationLimit`). Přepisuje se jen po kroku simulace.
- **Barva populace (rozhodnuto 12/2026):** menší než limit = bílá, rovná = žlutá,
  větší = červená (`ResourceBar.Classify` / `ColorOf`).
- **Ikony:** obrázky v `2Ddata/` (128 px, v HUD zmenšené na 32 px). Ikona
  suroviny = nepovinné pole `icon` v `resources.json` (`res://…`, validace
  cesty; jen pro prezentaci, simulace ho nepoužívá). Chybí-li obrázek, HUD
  ukáže šedý zástupný čtverec a ohlásí varování. Ikona populace je pevná cesta
  v `Hud` (není to surovina z dat).
- **Hlášky v levé části (rozhodnuto 12/2026):** jen hlášky místního hráče, nejnovější
  dole, zmizí po 8 s od posledního výskytu, nejvýš 6 najednou (`MessageFeed`,
  PROVIZORNÍ hodnoty). Stejná hláška (druh + text) se sloučí do jednoho řádku
  s počtem „(×3)“. `AttackEvaded` a `AbilityCast` se jako text nezobrazují
  (podklad pro efekty nad jednotkou).
- **Stavitel bez práce:** hlášky `NothingToGather` / `NothingToGatherNoStorage`
  nesou stavitele (`PlayerNotification.Subject`); klik na hlášku vybere živé
  stavitele z (sloučené) hlášky (`PlayerInput.SelectUnits`), kamera se nehýbe.
- **Sběr hlášek:** `World.Notifications` platí jen jeden krok a ve snímku jich
  proběhne až 5 – `GameSession` je proto sbírá po každém kroku
  (`TakeLocalNotifications`, pojistka nejvýš 64 čekajících).
- **Překlady (styl gettext):** hláška ze simulace nese českou šablonu
  (`Template`, např. „Stavba dokončena: {0}.“) a argumenty (`Arguments` –
  názvy z dat, popisy důvodů, čísla). HUD přeloží šablonu i každý argument
  zvlášť přes `Tr()` a pak je složí. Klíčem překladu je český text; dokud
  úkol 6.7 nepřidá soubory překladů, zobrazí se čeština. `Message` = složený
  český text (beze změny proti dřívějšku).

### HUD – panel výběru (úkol 6.4, 12/2026)
- **Spodní panel uprostřed** (`SelectionPanelView`), obsah sestaví testovaná logika
  `SelectionPanelBuilder` – panel stav jen čte, výroba a rušení jdou jako Commandy
  (`ProduceUnitCommand`, `CancelProductionCommand` přes `GameSession.Issue`).
- **Jedna jednotka** (vlastní i viditelná cizí): portrét, název, pruh životů
  (a many, má-li ji), brnění a typ, poškození a typ, dosah, rychlost (dlaždice/s),
  ikony schopností – tmavý překryv shora úměrný zbývajícímu cooldownu + sekundy,
  tooltip s druhem, manou, cooldownem a popisem.
- **Víc jednotek:** mřížka ikon (16 sloupců, nejvýš 48 ikon, zbytek „+N“) s pruhy
  životů; klik vybere jen tuto jednotku.
- **Budova:** životy (u rozestavěné vůči plným `max_hp`, aby bylo vidět „sílení“),
  brnění, stav stavby; u **vlastní hotové** budovy tlačítka výroby (portrét, název,
  cena s ikonami; tooltip s časem a populací; bez surovin poloprůhledné, ale
  funkční – rozhodne simulace) a fronta do limitu (klik na položku = zrušit,
  vrací 100 %), průběh první položky a důvod čekání (`ProductionHold`).
- **Mlha války:** cizí jednotka mimo dohled se nepopíše; nepřátelská budova v mlze
  jen názvem („naposledy viděno“), bez životů a průběhu
  (`ViewerPerspective.KnowsBuildingLive`, sdílené s kreslením budov); fronta
  a tlačítka jen u **vlastní** budovy (ani viditelná nepřátelská frontu neukáže).
- **Zástupné portréty:** čtverec v barvě `visual.color`, rámeček v barvě hráče,
  zkratka z nepovinného `visual.label` (1–3 znaky, validace dat), jinak iniciály
  názvu. Z názvu zkratku odvodit nejde („Elfí střelec“ i „Elfí stavitel“ = „ES“).
- **Obnova:** obsah se počítá každý snímek; prvky Godotu se přestaví jen při změně
  `LayoutKey` (jiný výběr, jiná fronta), jinak se jen přepíšou čísla a pruhy.
- **Shift + klik v mřížce** odebere jednotku z výběru; obyčejný klik vybere jen ji.
- **Nabídka staveb:** vlastní stavitel ve výběru = tlačítka všech budov z `can_build`
  s cenou (`BuildTool.Options`); klik zapne umisťování, klávesa B je jen zkratka pro
  kasárna. S nabídkou má mřížka 12 sloupců a nejvýš 35 ikon, schopnosti 2 sloupce.
- **Seslání schopnosti:** ikona nebo Q / W / E / R (`AbilityTool`, jen aktivní schopnosti
  v pořadí z dat) → cílení (levé = nepřátelská jednotka, pravé / Esc = zrušit)
  → `UseAbilityCommand`. Jen při jedné vybrané jednotce. Nepřipravená schopnost cílení
  nezapne a nápověda ukáže důvod (`UseAbilityCommand.CheckCaster`); špatný cíl režim
  nezruší. Jednotky ras zatím schopnosti nemají – zkouší se s `--data=`.
- **Bod shromáždění** vybrané vlastní budovy (`RallyPointInfo`, `RallyView`): tečkovaná
  čára, vlajka, prstenec kolem cíle a text v panelu. Barvy (PROVIZORNÍ): zem bílá, ložisko
  žlutá, nepřátelský objekt červená, spřátelená jednotka tyrkysová. Cíl v mlze zůstává
  na posledním známém místě.
- **Ladicí příkazy (F3):** suroviny +1000, další hláška, limit populace, vytvoření jednotky
  uprostřed obrazovky. Jsou to Commandy (`DebugCommand`) a platí jen v zápasu
  s `MatchSettings.AllowDebugCommands` (výchozí ne; zapíná ho ukázkový zápas). Povolení
  je ve stavu, hashi i snapshotu (verze 20), aby ho v multiplayeru nešlo zapnout
  jen u jednoho klienta.
- **Tah výběru nad panelem:** během držení tlačítka čte `PlayerInput` pohyb
  a puštění v `_Input` (před GUI) – jinak by tah skončený nad panelem „visel“.

---

### HUD – rozložení a minimapa (úkol 6.5, 12/2026)
- **Části HUD se nepřekrývají:** místo všech částí (lišta, hlášky, panel výběru, minimapa,
  nápověda, ladicí panel) počítá na jednom místě `HudLayout` (`src/Game/Logic`) z velikosti
  okna. Nová část HUD = nový obdélník tam, nikdy vlastní kotvy v uzlu. Test
  `HudLayoutTests` prochází velikosti 1152 × 648 až 3840 × 2160.
- **Panel výběru má jedinou velikost 880 × 168 px** pro jednotku, víc jednotek i budovu
  (do 6.5 se lišil: 640 × 112, 676 × 54, 675 × 134). Obsah je ořezaný do panelu, mřížka má
  19 sloupců, „+N“ je v poslední buňce, důvod čekání výroby vedle nadpisu „Výroba“.
- **Kontrola v okně `--hud-check`:** 5 velikostí okna × nejnáročnější obsahy pro všechny typy
  z dat (`HudSamples`) – stejná velikost, obsah se vejde, nic se nepřekrývá, kliknutí
  na minimapu funguje. **Spusť ji po každé změně HUD i po přidání jednotky / budovy.**
- Nejmenší okno je 1152 × 648 (menší hra nedovolí). Na užší obrazovce se panel výběru
  odsune od středu doprava, aby se vešla minimapa.
- Nápověda režimu (útok za pohybu, stavba) je nad panelem výběru (dřív přes něj);
  ladicí panel F3 je vpravo nahoře pod lištou. Dlouhá hláška se zalomí; když se hlášky
  nevejdou do sloupce, vynechají se nejstarší.
- **Minimapa** – levý dolní roh (rozhodnuto 12/2026), hlášky jsou nad ní (na nízkém okně
  začínají výš než ve 35 % výšky); čtverec 25 % výšky okna (200–340 px, jen co
  nechá panel výběru), nečtvercová mapa se zobrazí se zachovaným poměrem stran. Obraz (`MinimapImage`)
  má pixel na dlaždici a přepočítá se 5× za sekundu; obrys pohledu kamery je zvlášť
  a sleduje kameru každý snímek.
- **Mlha:** minimapa nemá vlastní pravidla – bere stejnou mlhu, `EntityView.ShownStatic`
  a `ViewerPerspective.IsUnitVisible` jako mapa. Jednotky a budovy barvou hráče (budovy
  i v mlze plnou barvou), ložiska barvou z dat; značky mají aspoň 3 / 2 px na obrazovce.
- **Ovládání:** levé tlačítko (i tažení) = kamera; pravé = příkaz do místa na zemi (jednotky
  pohyb, vybraná budova bod shromáždění), v režimu útoku za pohybu / stavby režim zruší.
  **A + levé** = útok za pohybu do místa (rozhodnuto 12/2026), kamera se nepohne.
  Objekty se z minimapy nevybírají.
- Naměřeno: překreslení minimapy 1,1 ms (256 × 256) a 4,9 ms (512 × 512).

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
dotnet build                     # build simulace, prezentace a testů
dotnet test                      # všechny testy (simulace + logika prezentace)
dotnet test src/Sim.Tests        # jen testy simulace
dotnet test src/Game.Tests       # jen testy logiky prezentace (src/Game/Logic)
```

**Godot engine** (4.8 stable, .NET/mono, Windows):
- editor: `C:\MojeProgramy\GODOT\Godot_v4.8-stable_mono_win64.exe`
- konzolová verze (výstup do terminálu, vhodná pro skripty a headless běh):
  `C:\MojeProgramy\GODOT\Godot_v4.8-stable_mono_win64_console.exe`
- verze musí sedět: `config/features` v `project.godot` („4.8“)
  a `Godot.NET.Sdk/4.8.0` v kořenovém `RTS.csproj` (herní C# projekt;
  skripty jsou v `src/Game/`, ale .csproj musí ležet vedle `project.godot`).

Ověření bez okna (headless), z kořene repozitáře (Git Bash):
```
GODOT="/c/MojeProgramy/GODOT/Godot_v4.8-stable_mono_win64_console.exe"
dotnet build RTS.csproj                          # přeložit herní C# (Godot ho sám nepřeloží)
"$GODOT" --headless --path . --import            # naimportovat zdroje (.godot/), pak skončí
"$GODOT" --headless --path . --quit-after 5      # spustit hlavní scénu, 5 snímků, konec
```
- Úspěch = žádné řádky `ERROR:` / `SCRIPT ERROR:` z projektu; hlavní scéna
  vypíše „RTS prototyp: simulace 'Rts.Sim' je připojena.“
- `--import` spouští editor bez okna. Hláška `ERROR: Unable to start the timer
  … HotReloadAssemblyWatcher` pochází z editoru Godotu (bez okna), ne z projektu.
  Je to **známá a neškodná** chyba headless běhu editoru – **nehlásit ji jako
  problém**.
- Pozor: `--import` znovu otevře soubory, které byly otevřené v editoru, a při
  ukončení je může uložit s tabulátory místo mezer. Po importu zkontroluj
  `git status` a nechtěné změny vrať (`git checkout -- <soubor>`).
  Týká se to i souborů, které jsi právě napsal (např. `src/Game/Main.cs`) –
  tabulátory převeď zpět na mezery.

Ověření VZHLEDU (s oknem, okno se samo zavře) – snímek obrazovky do PNG:
```
"$GODOT" --path . --resolution 1600x900 -- --ticks=75 --debug --zoom=30 --screenshot=/cesta/shot.png
```
Parametry za `--` (čte je `src/Game/Main.cs`): `--map=soubor.map`, `--ticks=N`
(přetočit N kroků), `--zoom=výška kamery`, `--focus=x,z` (bod pohledu), `--fog=tým` (−1 = bez mlhy),
`--debug` (ladicí panel a všechny ladicí čáry), `--screenshot=cesta.png`,
`--frames=N` (po kolika snímcích uložit, výchozí 90), `--select=unit|units|building`
(po startu vybere vlastní bojovou jednotku / všechny vlastní jednotky / budovu –
snímky HUD),
`--data=složka` (jiná herní data, např. kopie s testovací schopností),
`--hud-check` (změří části HUD při různých velikostech okna, vyzkouší ovládání panelu
a ladicí tlačítka skutečnými kliky a skončí; kód 1 = problém; se `--screenshot=` uloží
snímky jednotlivých stavů).

## 7. Definice hotového úkolu

1. Kód se zkompiluje bez varování.
2. `dotnet test` je zelený, včetně **testu determinismu**:
   dvě simulace se stejným seedem a stejnými Commandy mají po 1 000+ krocích
   stejný hash.
3. Nová mechanika má vlastní test.
4. Nic z pravidel v sekci 1 není porušeno.
5. Commit s krátkou zprávou, co se změnilo.
6. **Po dokončení každého zadání commitni i změny v `CLAUDE.md`
   a `TASKS.md`**, pokud nějaké jsou (i ty, které udělal vývojář) –
   samostatným commitem se zprávou „Aktualizace CLAUDE.md / TASKS.md“.
   Nenechávej je necommitnuté.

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
