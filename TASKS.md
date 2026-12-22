# Prototyp jádra – úkoly pro Claude Code

Zadávej je postupně, vždy až po dokončení předchozího (zelené testy + commit).
Každý řádek „Zadání“ můžeš vložit do Claude Code přímo.

---

## Fáze 0 – Kostra projektu

**0.1 Založení projektu**
Zadání: *Podle CLAUDE.md založ strukturu repozitáře: Godot 4 .NET projekt,
knihovnu `src/Sim` (net8.0, bez Godotu), xUnit projekt `src/Sim.Tests`
a solution, která je spojuje. Přidej .gitignore pro Godot a .NET
a `.gitattributes` s Git LFS pro *.glb, *.png, *.wav. Ověř, že `dotnet test`
proběhne.*

Hotovo, když: prázdný testovací projekt projde, Godot projekt jde otevřít.

---

## Fáze 1 – Deterministické základy

**1.1 Fixed-point matematika**
Zadání: *Implementuj `Fix`, `FixVec2` a `FixMath` podle CLAUDE.md
(škála 1024, celočíselná odmocnina, sin/cos přes tabulku, délka vektoru,
normalizace, vzdálenost). Napiš testy včetně okrajových hodnot
a přetečení v rozsahu mapy 256×256.*

**1.2 Náhoda a ID**
Zadání: *Implementuj `SimRandom` (deterministický PRNG, např. xorshift64*
nebo PCG) a `EntityId`. Test: stejný seed = stejná posloupnost.*

**1.3 Svět, takt a hash**
Zadání: *Implementuj `World`, `Entity`, `Simulation.Step(commands)`,
`World.ComputeHash()` a základní `Command`. Napiš test determinismu:
dvě simulace se stejným seedem a náhodně generovanými Commandy
mají po 2 000 krocích stejný hash.*

Hotovo, když: test determinismu existuje a od teď běží při každém úkolu.

---

## Fáze 2 – Data a mapa

**2.1 Herní data**
Zadání: *Vytvoř datový formát podle CLAUDE.md: `resources.json`
(6 surovin), `combat.json` (typy útoku, typy brnění, tabulka násobitelů),
a pro elfy a nemrtvé jednotky stavitel, bojovník, střelec + budovy hlavní
budova a kasárna. Každá jednotka má úplné statistiky podle tabulky
„Statistiky jednotky“ v CLAUDE.md, se zástupnými hodnotami (elfové
populace 2, kvalitnější a dražší; nemrtví populace 1, levnější a slabší).
Připrav i formát schopností (`/data/abilities/`). Napiš načítání
a validaci dat s testy a vypiš mi tabulku statistik všech jednotek,
abych je mohl zkontrolovat.*

**2.2 Mapa**
Zadání: *Implementuj mapu s proměnnou velikostí (128–1024 dlaždic na stranu,
podle CLAUDE.md) se čtyřmi typy terénu (souš, neprůchozí, mělká a hluboká
voda), tabulkou pohybu `/data/movement.json` a polem `movement_type`
u jednotek (stávající jednotky jsou `ground`). Mapa obsahuje ložiska všech
6 surovin. Předpočítej oblasti dosažitelnosti pro ground, naval a hybrid,
s testy (ostrov, řeka s brodem). Formát mapy má i grafickou vrstvu
(povrch pro každou dlaždici, seznam povrchů v `/data/surfaces.json`),
kterou simulace nenačítá – přidej test, že změna grafické vrstvy
nezmění hash stavu. Načítání z textového souboru s validací velikosti. Vytvoř testovací
mapu 256×256 pro 2 hráče a 512×512 pro 8 hráčů. Přidej test přetečení `Fix`
výpočtů (vzdálenost, druhá mocnina vzdálenosti) v rozích mapy 1024×1024.*

---

## Fáze 3 – Pohyb

**3.1 Hledání cesty**
Zadání: *Implementuj deterministický A* na mřížce a flow field pro skupinu
se stejným cílem jako vážený graf podle tabulky pohybu (zvlášť pro ground,
naval, hybrid; air letí přímo). Testy: cesta kolem překážky, nedosažitelný
cíl (jednotka jde na nejbližší dosažitelné místo), pozemní jednotka zvolí
brod jen když je rychlejší než objížďka, loď nevyjede na souš,
stejný výsledek při opakování.*

**3.2 Pohyb a kolize**
Zadání: *Implementuj `MoveCommand`, pohyb jednotek po cestě a jednoduché
odpuzování jednotek přes prostorovou mřížku. Test: 200 jednotek
se přesune přes mapu, nikdo neuvízne v překážce, hash je deterministický.*

**3.3 Výkon flow fieldu – předčasné ukončení Dijkstry**
Kontext: v úkolu 3.1 trval flow field přes oblast 246 000 dlaždic
na mapě 512×512 ~150 ms, rozpočet celého kroku je 20 ms.
Zadání: *Implementuj předčasné ukončení Dijkstry ve flow fieldu:
výpočet skončí, jakmile zpracuje (vybere z fronty) dlaždice všech jednotek
skupiny. Jednotky, které se později ocitnou mimo spočítanou oblast
(např. vytlačením), použijí záložní A*. Testy:*
- *pro dlaždice ve spočítané oblasti dává zkrácený flow field přesně
  stejné směry a ceny jako úplný,*
- *jednotka mimo oblast dojde k cíli přes záložní A*,*
- *test determinismu.*

*Změř výkon v Release na `test_8p_512.map` před změnou a po ní:
skupina blízko cíle (~20 dlaždic), skupina ve středu mapy (~150 dlaždic),
skupina rozptýlená přes celou mapu (nejhorší případ) a 8 hráčů s rozkazem
ve stejném kroku. Výsledky vypiš v tabulce (ms za výpočet, počet
zpracovaných dlaždic) a zhodnoť, zda nejhorší případ splní rozpočet
20 ms za krok.*

*Součástí úkolu jsou i dva body z úkolu 3.2:*
- *Hash stavu: kontrola desyncu jen každých 10 kroků (interval jako
  pojmenovaná konstanta nebo nastavení), hash cesty se spočítá jednou
  při jejím vzniku a uloží se (cesta se pak nemění). Změř čas hashe
  před a po pro 200 a 1 600 jednotek a vypiš v tabulce.*
- *Test determinismu: po zrychlení flow fieldu vrať četnost skupinových
  přesunů v generátoru náhodných příkazů na normální hodnotu, aby test
  skupinový pohyb skutečně ověřoval. Ověř, že celá sada testů doběhne
  v rozumném čase.*

**3.4 Průchod spojeneckých jednotek**
Zadání: *Podle CLAUDE.md (sekce Pohyb): stojící jednotky propouštějí
spojence, nepřátele ne. Spojenecká jednotka v pohybu stojící spojence
odsune stranou (stojící jednotka uhne a pak se může vrátit), nepřátelé
průchod blokují. Testy: skupina projde chodbou plnou stojících spojenců;
skupina neprojde chodbou zablokovanou stojícími nepřáteli; determinismus.*

**3.5 Čelní střet a šířka průchodů (pravidla B + C)**
Zadání: *Podle CLAUDE.md (sekce Pohyb) implementuj:*
- *Pravidlo B – čelní střet: když se dvě pohybující se skupiny téhož
  týmu zablokují proti sobě, přednost má dřívější rozkaz (nižší
  `MoveOrderId`). Jednotky s pozdějším rozkazem uhnou na volnou
  sousední dlaždici, nebo couvnou, dokud cestu neuvolní, a pak pokračují.
  Navaž na kód z úkolu 3.4 (uhýbání, stanoviště, tvrdé blokování
  nepřáteli) – nepřátelské skupiny se dál blokují tvrdě.*
- *Překrývání: odstraň omezení z 3.4, kdy se jdoucí jednotka na krok
  či dva překryje se spojencem, který nestihl uhnout (jdoucí jednotka
  zpomalí). Povolený zůstává jen krátký malý překryv při návratu
  na stanoviště podle CLAUDE.md.*
- *Pravidlo C – šířka průchodů: validace mapy ohlásí varování pro
  pozemní průchod užší než `MinPassageWidth` (2 dlaždice, v datech),
  s pozicí místa. Uprav generátor testovacích map, aby pravidlo splňoval.*

*Testy:*
- *Pravidlo B: dvě skupiny proti sobě v chodbě široké 1 dlaždici –
  obě nakonec dojdou do cíle, skupina s dřívějším rozkazem projde
  první, nikdo se nepřekrývá. Totéž v chodbě široké 2 dlaždice
  (uhnutí bez couvání). Rozkazy ze stejného kroku. Determinismus.*
- *Pravidlo C: mapa s průchodem šířky 1 → varování se správnou pozicí;
  šířky 2 a víc → bez varování; diagonální průchod mezi skalami;
  obě testovací mapy z generátoru projdou bez varování.*
- *Test hustoty (ochrana proti zneužití): 200 střelců dostává
  200 náhodných rozkazů do malého prostoru (včetně rozkazů proti sobě).
  Dvě kontroly: a) kapacita dlaždice – přísná, nikdy nepřekročena;
  b) hloubka a délka překryvu – dočasně max. ⅝ dlaždice (původně 0,5;
  naměřeno 0,57) a max. 90 kroků s komentářem DLUH a odkazem na úkol 3.7.
  Scéna se musí ustálit do 2 000 kroků.*
- *Kombinace s 3.4: skupina s pozdějším rozkazem musí ustoupit i přes
  stojící spojence (ti uhnou a vrátí se); dvě nepřátelské skupiny proti
  sobě se zablokují a tlačí dál.*

*Návrat na stanoviště: implementuj pravidla 4.8 (průchod vs. příchod,
R navrhni a zdůvodni), 4.8a (limit 30 dlaždic) a 4.9 (pojistka po 10 s)
podle CLAUDE.md. Test plné chodby z 3.4 musí projít beze změny.*

*Optimalizace cílových míst: implementuj „Cílová místa a příchod skupiny“
z CLAUDE.md (pravidla 3.6–3.10: dvě fáze, místo až u cíle, plnění od
středu, 3.3 jako záloha, jen dosažitelná místa). Porovnej stávající
a nové chování na testu davu 200 jednotek, v chodbě široké 2 dlaždice
(skupiny 20 proti 20) a v testu hustoty. Vypiš tabulku: doba do ustálení,
medián a maximum vzdálenosti od cíle, počet kroků, kdy jednotky stály
zablokované. Toleranci shluku u cíle nastav na naměřenou hodnotu
+ rezervu.*

**3.6 Mlha války a znalost týmu**
Zadání: *Podle CLAUDE.md („Mlha války a znalost týmu“, „Ložiska surovin“)
implementuj:*
- *viditelnost po týmech (neprozkoumaná / prozkoumaná / viditelná)
  podle `sight_range`, se sdíleným výhledem týmu a inkrementálním
  přepočtem jen kolem jednotek, které se pohnuly,*
- *znalost dynamické vrstvy po týmech (naposledy viděný stav ložisek
  a objektů), statická vrstva známá od začátku,*
- *hledání cesty nad znalostí týmu (flow fieldy a cache po týmech),*
- *aktualizaci znalosti při spatření změny a nové hledání cesty
  jen pro jednotky, jejichž trasa vede přes změněné dlaždice,*
- *velikost ložisek v dlaždicích a jejich blokování pohybu
  (budovy zatím neexistují – pro testy použij testovací blokující objekt).*

*Testy: jednotka plánuje přes místo, kde je v mlze překážka, a změní
trasu až ve chvíli, kdy ji uvidí; dva týmy mají o stejném místě různou
znalost; spojenec vidí, co vidí jeho spoluhráč; nepřítel nevidí;
překážka odstraněná v mlze – tým ji obchází, dokud místo neuvidí;
přepočítávají se jen dotčené jednotky; hash a snapshot zahrnují
znalost; determinismus. Změř výkon viditelnosti pro 8 hráčů
× 200 populace na mapě 512×512.*

**3.7 Návrat na stanoviště v hustém davu**
Kontext: v úkolu 3.5 se při návratu na stanoviště v hustém davu jednotky
zanořují až o 0,57 dlaždice; překryv trvá až 46 kroků. Jednotka jde domů rychleji,
než ji odpuzování vytlačí; prosté omezení kroku domů zasekávalo dav
v chodbách a mezerách.
Zadání: *Nový mechanismus návratu tak, aby překryv byl max. ⅛ dlaždice
po několik kroků a zároveň zůstaly průchozí chodby a mezery ze 3.4.
Navrhovaný směr – rezervace stanoviště: odsunutá jednotka si místo drží
a vrací se, až když je volné; je-li obsazené příchozí jednotkou (4.8),
vezme si nejbližší volné místo. Na závěr vrať dočasné tolerance testu
hustoty (⅝ dlaždice / 90 kroků) na ⅛ dlaždice a odstraň komentář DLUH.
Pozor i na návrat do STOJÍCÍHO NEPŘÍTELE: měkký návrat se do něj zanoří
a symetrické odpuzování ho odsune (naměřeno 0,7 dlaždice) – stojící
nepřítel se má podle 3.4 nehnout.
Testy: test hustoty s přísnými limity, plná chodba a mezera ze 3.4,
návrat vedle stojícího nepřítele (nepřítel se nehne), determinismus. Porovnej s úkolem 3.5 v tabulce (ustálení, max. zanoření,
délka překryvu, zablokované jednotka-kroky).*


**3.8 Uváznutí davu v lomeném průchodu šířky 2** → přesunuto do úkolu **5.0**
(rozhodnutí 12/2026: řeší se před soubojem, po úkolu 4.4).

---

## Fáze 4 – Ekonomika a výroba

Podklad: sekce „Ekonomika“ a „Ložiska surovin“ v CLAUDE.md (rozhodnutí
z dokumentu „Ekonomika a ložiska“). Všechna čísla jsou v datech, testy je
čtou z dat, ne natvrdo.

**4.1 Ložiska, mapa a nastavení zápasu**
Zadání: *Připrav data a mapu pro ekonomiku podle CLAUDE.md:*
- *`/data/deposits.json` podle tabulky ložisek (včetně malých a velkých
  variant dolů a lomů, perel a ryb) s poli `resource`, `size`, `amount`,
  `on_depleted`, `allowed_terrain`, `yields`, `max_workers`,
  `gather_multiplier`; sadu 6 surovin rasy v `race.json`;*
- *zásobu surovin hráče (6 hodnot podle rasy) jako součást stavu;*
- *nastavení zápasu: bohatost surovin (50 / 100 / 200 %) a startovní
  suroviny (nízké / normální / vysoké) – celočíselně, v datech;*
- *validaci mapy: ložisko na nepovoleném terénu = chyba; férovost startů
  (součet surovin v okruhu kolem startu) = varování; pravidlo C počítá
  jako překážku jen ložiska 3×3;*
- *generátor testovacích map: stejná startovní sada u každého startu,
  perly jen v mělké vodě, ryby v hluboké vodě jen u okraje (soused souš
  nebo mělká voda), krystaly mimo základny na klíčových místech.*

*Testy:*
- *data: každý typ ložiska má všechna pole, `max_workers` odpovídá
  velikosti (1×1 → 1, 3×3 → 5), 1×1 má `remove`, 3×3 `remain`;
  rasa má přesně 6 surovin; chybějící pole = chyba validace,*
- *mapa: strom na vodě, perly na souši a ryby na souši → chyba validace;
  mapa s nerovnou startovní sadou → varování; řada stromů užší než
  2 dlaždice → bez varování, ložisko 3×3 zužující průchod → varování,*
- *generátor: obě testovací mapy projdou validací bez chyb a varování
  o férovosti; žádné ryby, které by stavitel nedosáhl,*
- *nastavení zápasu: bohatost 50 / 100 / 200 % vynásobí zásobu všech
  ložisek (i lichých hodnot – celočíselně, deterministicky); startovní
  suroviny nízké / normální / vysoké odpovídají datům, ocel a dračí sklo
  vždy 0,*
- *hash a snapshot obsahují zásoby hráčů a ložisek; determinismus.*

**4.2 Těžba**
Zadání: *Implementuj těžbu podle CLAUDE.md („Ekonomika“): stavitel jde
k ložisku, těží rychlostí `gather_rate` × `gather_multiplier` ze sousední
dlaždice, nese nejvýš `carry_capacity`, odnese náklad do nejbližšího
skladu, který surovinu přijímá (`accepts`; v prototypu hlavní budova),
a vrátí se. Respektuj `max_workers`. Po vyčerpání: ložisko 1×1 zmizí,
3×3 zůstane a blokuje. Stavitel pak hledá nejbližší ložisko stejné
suroviny jen v okruhu svého `sight_range` podle znalosti týmu; když žádné
nenajde, zůstane stát a čeká na příkaz. Těžící stavitel se chová jako
stojící jednotka z úkolu 3.4 (uhne spojenci a pokračuje v práci).*

*Testy:*
- *základ: stavitel donese přesně `carry_capacity`, zásoba ložiska
  i hráče sedí; rychlost těžby dřeva (80 %) a dračího skla (50 %)
  odpovídá násobiči,*
- *`max_workers`: u stromu těží 1 stavitel, u dolu 3×3 nejvýš 5 – šestý
  čeká nebo jde k jinému ložisku stejné suroviny,*
- *vyčerpání: strom zmizí a otevře cestu (tým těžícího ji zná hned,
  nepřítel až když místo uvidí); velký důl zůstane, blokuje a nic z něj
  nejde získat,*
- *hledání dalšího ložiska: najde nejbližší ložisko stejné suroviny
  v dohledu; ložisko těsně za hranicí dohledu nenajde a zůstane stát;
  ložisko jiné suroviny ignoruje; ložisko, které tým nikdy neviděl,
  nenajde; ložisko vytěžené nepřítelem v mlze považuje za existující,
  dokud ho neuvidí,*
- *perly a ryby: stavitel těží perly z mělké vody i z břehu (pomaleji
  kvůli brodění); ryby u okraje hluboké vody vyloví ze sousední dlaždice,*
- *pohyb: armáda projde řadou těžících stavitelů a těžba pokračuje,*
- *sklad: surovina se přičte až po donesení, ne při vytěžení,*
- *determinismus, uložení uprostřed cesty se sklizní.*

*Měření: příjem jednoho elfího stavitele u zlatého dolu ve vzdálenosti
3, 6, 12 a 20 dlaždic od hlavní budovy – porovnej s výpočtem v dokumentu
„Ekonomika a ložiska“ (sekce 5) a vypiš tabulku rozdílů.*

**4.3 Stavba budov**
Zadání: *Implementuj stavbu kasáren stavitelem v tomto postupu:*
1. *Kontrola místa při zadání příkazu: budova se vejde, je na povoleném
   terénu, nepřekrývá ložisko ani budovu a hráč má dost surovin.
   Nevyhovuje-li, příkaz se odmítne (hráč dostane důvod).*
2. *Stavitel se vydá na místo stavby. Suroviny se zatím neodečítají.*
3. *Když stavitel dorazí na dlaždici sousedící s plochou budovy,
   proběhne znovu kontrola místa i surovin.*
4. *Je-li místo volné a suroviny stačí, odečtou se suroviny a stavba
   začne (průběh v čase).*
   - *Stojí-li na ploše vlastní nebo spojenecké jednotky, uhnou z ní
     a jejich stanoviště se nahradí nejbližším volným místem (nevracejí
     se do budovy).*
   - *Nepřátelská jednotka na ploše stavbu blokuje – stavba nejde zahájit.*
   - *Rozhodnuto: když kontrola v kroku 3 neprojde – na ploše je nepřítel,
     mezitím vzniklá překážka, nebo chybí suroviny (hráč je mezitím utratil
     jinde) – stavba se nezahájí a nic se neodečte. Hráč dostane hlášku
     „Stavba nebyla zahájena“ (s důvodem) a stavitel zůstane stát na místě
     a čeká na další příkaz.*

*Budova je dynamická překážka podle „Mlha války a znalost týmu“: vlastní
tým ji zná hned, nepřítel až když ji uvidí (test: nepřátelská jednotka
změní trasu až v dohledu budovy; zničená budova v mlze zůstává ve znalosti
nepřítele).*

*Testy:*
- *postup: suroviny se neodečtou při zadání příkazu ani během cesty,
  ale až při zahájení stavby, a to přesně cena budovy,*
- *kontrola v kroku 1: místo mimo povolený terén, přes ložisko, přes
  budovu, nedostatek surovin → příkaz se odmítne, nic se neodečte,*
- *kontrola v kroku 3: během cesty na plochu vstoupí nepřítel → stavba
  se nezahájí; během cesty hráč utratí suroviny jinde → stavba se
  nezahájí; v obou případech se nic neodečte a stavitel zůstane u místa,*
- *vlastní a spojenecké jednotky na ploše uhnou a nevracejí se do budovy,*
- *se startovními surovinami (normální) kasárna nejdou postavit hned,
  ale po vytěžení chybějící suroviny ano (hodnoty z dat),*
- *budova jako dynamická překážka v mlze války (viz výše),*
- *determinismus a uložení během cesty na místo i během stavby.*

**4.4 Výroba jednotek**
Zadání: *Implementuj frontu výroby: hlavní budova vyrábí stavitele,
kasárna bojovníky a střelce. Kontrola surovin (všech 6, včetně jídla)
a limitu populace 200. Suroviny se odečtou při zařazení do fronty.
Zrušení položky ve frontě vrací 100 % surovin (rozhodnuto).*

*Dále (rozhodnuto 12/2026):*
1. *Zničení budovy s frontou: když je budova zničena, všechny jednotky
   ve frontě (i ta rozpracovaná) vrátí hráči 100 % svých surovin a fronta
   zanikne spolu s budovou. Souboj přijde až v 5.1 – připrav proto obecné
   zničení budovy (např. `World.DestroyBuilding`), které 5.1 použije;
   v testech ho volej přímo.*
2. *Výstup jednotky z budovy: když je jednotka hotová, zkontroluje se, zda
   může vyjít – musí existovat volná dlaždice sousedící s budovou
   (průchozí pro její způsob pohybu, bez budovy, ložiska a bez jednotky,
   do které by se zanořila). Pokud žádná volná není, jednotka **nevznikne**,
   výroba zůstane na 100 % a čeká, dokud se některá sousední dlaždice
   neuvolní; další položky fronty mezitím také čekají. Hráč dostane hlášku
   (např. „Jednotka nemůže opustit budovu“) – jen jednou, ne každý krok.
   Volná dlaždice se vybírá deterministicky: nejbližší k bodu shromáždění,
   není-li nastaven, pevné pořadí kolem budovy; shodu rozhoduje pořadí
   dlaždic. Populace se započítá až ve chvíli, kdy jednotka skutečně vznikne.*
3. *Bod shromáždění: hráč může budově nastavit bod shromáždění
   (`SetRallyPointCommand`, i do mlhy války; zrušení = nastavit „žádný“).
   - Bez bodu shromáždění nová jednotka zůstane stát na dlaždici, kde
     vznikla (to je její stanoviště).
   - S bodem shromáždění dostane nová jednotka po vzniku rozkaz pohybu
     na zadané místo a platí pro ni všechna standardní pravidla pohybu
     (hledání cesty podle znalosti týmu, cílová místa, uhýbání, pravidlo B…).
     Každá hotová jednotka dostane vlastní rozkaz (vlastní `MoveOrderId`).
   - Bod shromáždění je součást stavu budovy (hash, snapshot) a zanikne
     se zničením budovy.
   - Bod shromáždění na ložisku (rozhodnuto): jednotka se snaží dostat
     co nejblíže k bodu shromáždění (standardní pravidla pohybu). Pokud
     jednotka umí danou surovinu těžit (stavitel), automaticky zahájí
     těžbu tohoto ložiska podle pravidel těžby (úkol 4.2 – `max_workers`,
     čekání na místo, hledání dalšího ložiska po vyčerpání, odnesení
     nákladu…). Jednotka, která těžit neumí (bojovník, střelec), jen dojde
     k ložisku a zůstane stát. Bod se váže na ložisko: když ložisko mezitím
     zmizí (vytěženo, podle znalosti týmu), bod zůstane na jeho místě jako
     obyčejný bod na zemi.*

*Testy:*
- *fronta: zařazení odečte přesnou cenu všech surovin; bez dostatku suroviny
  se zařazení odmítne; limit populace 200 (jednotka, která by ho překročila,
  se nezařadí / nedokončí – rozhodni a zdůvodni); zrušení vrátí 100 %;
  se startovními surovinami (normální) jde vyrobit tolik stavitelů, kolik
  dovolí bohatství a jídlo z dat,*
- *zničení budovy: suroviny všech položek fronty (i rozpracované) se vrátí
  přesně; fronta i bod shromáždění zmizí; zničení budovy bez fronty nic
  nevrací,*
- *výstup: budova obklopená ze všech stran (jednotkami, ložisky, terénem)
  – jednotka nevznikne, výroba čeká na 100 %, populace se nezapočítá,
  hláška přijde jednou; po uvolnění jedné dlaždice jednotka vznikne právě
  tam; následující položka fronty mezitím nezačne vznikat,*
- *bod shromáždění: bez bodu jednotka stojí, kde vznikla; s bodem dojde
  na místo (i přes mlhu, podle znalosti týmu); víc jednotek se u bodu
  rozmístí podle cílových míst; vznikne na dlaždici nejbližší k bodu;
  přenastavení bodu ovlivní jen nově vyrobené jednotky,*
- *bod shromáždění na ložisku: nový stavitel začne těžit (dodrží
  `max_workers` – šestý stavitel u dolu čeká, jak určuje 4.2); bojovník
  dojde k ložisku a stojí; bod na ložisku, které mezitím zmizí, se chová
  jako bod na zemi; stavitel s bodem na ložisku jiné suroviny, než umí
  těžit (pokud by takový existoval), jen dojde a stojí,*
- *determinismus a uložení s rozpracovanou frontou, s čekající hotovou
  jednotkou a s nastaveným bodem shromáždění.*

**4.5 Úpravy těžby, stavby a výroby (rozhodnutí 12/2026)**
Kontext: rozhodnutí jsou zapsaná v CLAUDE.md („Hledání dalšího ložiska“,
„Rozhodnutí úkolu 4.3“), ale v úkolech 4.2 a 4.3 se ještě nepromítla.
Zadání: *Uprav kód a testy úkolů 4.2 a 4.3 podle CLAUDE.md:*

1. *Stavitel bez dalšího ložiska: když po vyčerpání ložiska nenajde v okruhu
   `sight_range` (podle znalosti týmu) další ložisko stejné suroviny,
   **nejdřív odnese náklad** do nejbližšího vlastního skladu, který surovinu
   přijímá, pak **čeká u skladu** na další příkaz a hráč dostane hlášku
   (např. „Stavitel nemá co těžit“ – jen jednou). Bez nákladu jde rovnou
   ke skladu. Když žádný vhodný sklad neexistuje, zůstane stát na místě
   s nákladem (PROVIZORNÍ) a hláška to uvede.*
2. *Víc stavitelů na jedné stavbě:*
   - *nejvýš **5 stavitelů** na budově současně (hodnota v datech),*
   - *klesající přínos 1/n: stavitelé přidají za krok **60 / 30 / 20 / 15 /
     12 jednotek** práce, kde 1 krok práce = 60 jednotek (čas stavby
     z dat × 60) – celočíselně, bez zaokrouhlování,*
   - *pořadí (kdo je 1., 2. …) na výsledek nemá vliv – přínos závisí jen
     na počtu stavitelů u stavby,*
   - *další stavitelé **čekají u stavby**; když se místo uvolní, nastoupí
     **nejbližší** čekající (shodu rozhoduje `EntityId`),*
   - *čekající stavitel je stojící jednotka (uhne spojencům podle 3.4).*
3. *Zrušení rozestavěné budovy (`CancelBuildCommand`, jen vlastník):*
   - *vrátí **fixně 50 %** ceny každé suroviny, zaokrouhleno dolů,
     od chvíle, kdy byly suroviny odečtené (základy i rozestavěná budova),
     bez ohledu na průběh stavby,*
   - *budova zmizí, dlaždice se uvolní (změna dynamické vrstvy – vlastní
     tým ji zná hned, nepřítel až v dohledu), stavitelé u ní přestanou
     stavět a zůstanou stát,*
   - *před odečtením surovin (stavitel jde na místo) je zrušení jen zrušení
     příkazu – nic se nevrací,*
   - *hotovou budovu tímto příkazem zrušit nejde (příkaz se odmítne).*
4. *Délka fronty výroby: každá budova má vlastní frontu o nejvýš
   **5 položkách** včetně rozpracované (hodnota v datech, nahrazuje
   pojistku 50 z úkolu 4.4). Šestá položka se odmítne s hláškou a nic
   se neodečte.*
5. *Nepřítel může zablokovat výrobu (potvrzeno): chování z úkolu 4.4 se
   nemění, jen doplň test (viz níže).*
6. *Zničení rozestavěné budovy: nevrací žádné suroviny; stavitelé, kteří
   na ní pracovali (i čekající u stavby), zůstanou stát na místě a čekají
   na další příkaz. Použij `World.DestroyBuilding` z úkolu 4.4.*
7. *Zaplacená cena v položce fronty: každá položka fronty výroby si při
   zařazení uloží **skutečně zaplacenou částku** všech 6 surovin. Vracení
   (zrušení položky 100 %, zničení budovy s frontou 100 %) vychází z této
   uložené částky, ne z aktuální ceny v datech. Stejně si rozestavěná
   budova uloží zaplacenou cenu stavby a zrušení stavby vrací 50 % z ní.
   Uložená částka je součást stavu (hash, snapshot – zvyš verzi formátu).
   Důvod: až přijdou slevy, vylepšení nebo změny dat, vrácení musí odpovídat
   tomu, co hráč skutečně zaplatil.*

*Testy:*
- *náklad: stavitel s plným i částečným nákladem bez dalšího ložiska
  v dohledu náklad odevzdá (zásoba hráče sedí přesně), pak stojí u skladu;
  hláška přijde jednou; stavitel bez nákladu jde rovnou ke skladu;
  když další ložisko v dohledu je, chová se jako dřív (jde k němu);
  žádný vhodný sklad → stojí s nákladem a hláška to uvede,*
- *stavba: 1 až 5 stavitelů – doba stavby odpovídá součtu 60 / 30 / 20 /
  15 / 12 (5 stavitelů ≈ 2,28× rychleji, přesně podle výpočtu v celých
  číslech); šestý stavitel nestaví a čeká; po odchodu jednoho z pěti
  nastoupí nejbližší čekající; dva stejně blízcí → nižší `EntityId`;
  stejný výsledek bez ohledu na pořadí příchodu stavitelů,*
- *zrušení: vrátí se přesně 50 % (zaokrouhlení dolů u lichých cen, např.
  75 → 37) u základů i u téměř hotové budovy; dlaždice se uvolní a vlastní
  jednotka jimi projde hned, nepřátelská až když místo uvidí; zrušení
  během cesty stavitele nic nevrací a nic neodečte; zrušení hotové budovy
  a cizí stavby se odmítne,*
- *fronta: 5 položek se zařadí, šestá se odmítne a nic se neodečte; dvě
  budovy mají nezávislé fronty (každá 5); po dokončení nebo zrušení
  položky jde zařadit další,*
- *blokovaná výroba: nepřátelské jednotky kolem budovy zablokují výstup,
  jednotka nevznikne; po odchodu nepřátel vznikne; zrušení fronty během
  blokace vrátí 100 %,*
- *zničení rozestavěné budovy: zásoba hráče se nezmění (základy i téměř
  hotová budova); všichni stavitelé u stavby (i čekající) stojí na místě
  a nemají úkol; zničení hotové budovy s frontou dál vrací 100 % fronty,*
- *zaplacená cena: položka zařazená za cenu X vrátí při zrušení přesně X
  i poté, co se cena jednotky v datech změní (test si data za běhu upraví
  nebo použije testovací jednotku se změněnou cenou); zničení budovy vrátí
  součet uložených částek celé fronty; zrušení stavby vrátí 50 % uložené
  ceny stavby; uložení a načtení hry uloženou částku zachová,*
- *existující testy 4.2, 4.3 a 4.4 projdou, upravené jen tam, kde se mění
  pravidlo (lineární přínos stavitelů, stání s nákladem) – každou úpravu
  testu zdůvodni,*
- *determinismus a uložení během čekání u stavby a během odnášení nákladu.*

---

## Fáze 5 – Souboj

**5.0 Uváznutí ve skupině – přednost podle postupu na trase + míření podle flow fieldu**
(Provést hned po úkolu 4.4, před 5.1 – souboj, útok za pohybu i AI stojí
na pohybu a zaseknutá armáda by se v nich hledala mnohem hůř.)

Kontext (nalezeno v úkolu 4.1, původně úkol 3.8): na mapě „Brody“ tvořila
jižní mělčina jezera přechod přes koryto řeky široký 2 dlaždice, lomený
do „esíčka“ (dlaždice [139, 151] je hluboká voda, flow field vede ze
[138, 151] na sever a teprve pak na východ). Dav 200 bojovníků (poloměr ½)
se v ohbí zasekl napořád: vedoucí jednotka stojí ve vnitřním rohu a musí
krokem na sever trochu doleva, spoluhráč vlevo vedle ní míří na střed téže
dlaždice [138, 150]. Obě se tvrdě blokují (vzdálenost ≈ 1,0 = součet
poloměrů). `MutualQueueBreakTicks` zruší jen čekání ve frontě, fyzický
střet zůstane; 49 jednotek stálo přes 6 000 kroků. Mapa byla v 4.1
provizorně upravena (mělčina jezera poloměr 28 → přechod ≥ 3).

Příčiny:
1. jednotky míří na **střed sousední dlaždice** – v ohybu se trasy
   sousedních jednotek sbíhají do jednoho bodu,
2. pro fyzický střet dvou jednotek **téhož rozkazu** neexistuje pravidlo,
   kdo uhne (pravidlo B řeší různé rozkazy, 3.11 / 3.12 jen frontu) –
   vztah „kdo komu uhne“ není antisymetrický, a tak vzniká deadlock.

Zadání: *Oprav pohyb kombinací dvou mechanismů:*

*A) Přednost v rámci skupiny podle postupu na trase (hlavní řešení)*
- *Platí pro dvě jednotky **téhož rozkazu** (`MoveOrderId`), které se
  vzájemně blokují (krok obou je ořezaný o tu druhou) a žádná se
  `GroupYieldDetectTicks` kroků nepřiblížila k cíli (hodnota v datech,
  návrh 5 kroků).*
- *Přednost má jednotka **blíž k cíli podle ceny cesty** – u flow fieldu
  hodnota pole na její dlaždici, u jednotky s vlastní cestou A* zbývající
  délka cesty. Při shodě rozhoduje nižší `EntityId`. Funkce priority musí
  být jedna a sdílená, aby vztah byl vždy antisymetrický.*
- *Jednotka bez přednosti **uhne**: nejdřív stranou (kolmo na směr
  jednotky s předností, na volnější stranu), když to nejde, o krok zpět
  (po ½, ¼ … kroku jako u pravidla 4.7b). Po uvolnění pokračuje v cestě.
  Uhnutí může vyvolat řetěz (jednotka za ní uhne také) – řetěz se šíří
  jen směrem od cíle, takže nemůže vzniknout cyklus.*
- *Stav uhýbání (kdo komu, od kdy) je součást stavu: hash i snapshot.*
- *Sjednoť s pravidlem 3.12 (`MutualQueueBreakTicks`): rozbití vzájemného
  čekání ve frontě používá stejnou funkci priority (cena cesty, pak
  `EntityId`) místo samotného `EntityId`.*

*B) Míření podle směru flow fieldu (doplněk – méně střetů v ohybech)*
- *Jednotka na flow fieldu nemíří na střed sousední dlaždice, ale na bod
  ve vzdálenosti `SteerLookaheadTiles` (v datech, návrh 1,5 dlaždice)
  ve směru pole od své **skutečné pozice** (směr pole se interpoluje
  z okolních dlaždic, celočíselně ve fixed-pointu).*
- *Bod se použije, jen když k němu vede volná přímka bez řezání rohů
  (stejná kontrola jako vyhlazení cesty 2.10); jinak se zkracuje až
  na střed sousední dlaždice (dnešní chování).*
- *Jednotky s vlastní cestou A* používají stávající vyhlazení cesty 2.10.*

*Vazby na stávající pravidla (nesmí se změnit):*
- *pravidlo B (různé rozkazy): beze změny – A se týká jen téhož rozkazu,*
- *nepřátelé: tvrdé blokování 4.4 / 4.5 beze změny – A ani B na ně
  nepůsobí, zablokovaná skupina dál tlačí,*
- *stojící spojenci: uhýbání a návrat 4.1–4.3 a 4.8 beze změny – jednotka,
  která uhne podle A, je jdoucí jednotka a stanoviště si nezakládá,*
- *zástup v úzkém průchodu 3.11: zůstává – A řeší fyzický střet, 3.11
  pořadí ve frontě; obě používají stejnou funkci priority,*
- *cílová místa 3.6–3.10: A platí jen ve fázi cesty; ve fázi příchodu
  (jednotka už má cílové místo) dál platí 3.9,*
- *pojistky 4.9 / 4.9a: uhýbání podle A je „čekání kvůli spojencům“
  a spadá pod strop 4.9a,*
- *létající jednotky: A ani B se jich netýká (vlastní vrstva kolizí),*
- *zákaz trvalého překryvu a test hustoty: beze změny.*

*Testy:*
- *původní chyba: syntetická mapa s „esíčkem“ šířky 2 (stejná geometrie
  jako výše) – dav 200 projde a ustálí se; žádná jednotka nečeká věčně,*
- *ohyb vytvořený ze stromů a ohyb vytvořený budovou (situace, které
  pravidlo C nezachytí) – dav projde,*
- *skupiny po 2, 5 a 20 jednotkách v ohybu šířky 2 i 3,*
- *priorita: jednotka blíž k cíli nikdy neustupuje jednotce za sebou;
  při shodné ceně rozhodne `EntityId`; vztah je antisymetrický (test
  na všech dvojicích z náhodného davu),*
- *A bez B a B bez A (přepínač v testu): A samo zabrání uváznutí,
  B samo sníží počet střetů – vypiš počet aktivací A v obou případech,*
- *B: jednotka nemíří přes roh skály (žádné řezání rohů), na rovné
  ploše se trasa nezmění,*
- *vazby: pravidlo B mezi dvěma rozkazy funguje jako dřív; nepřátelský
  zátaras se neprolomí; chodba plná stojících spojenců (3.4) projde a ti
  se vrátí; test hustoty, chodby a mezery beze změny; zástup 3.11 dál
  funguje; jednotka uhýbající podle A nezaloží stanoviště,*
- *mapa „Brody“ vrácená do původní podoby (mělčina jezera jako před
  úkolem 4.1) – test davu projde,*
- *determinismus a uložení / načtení uprostřed uhýbání (stejný hash
  v každém kroku).*

*Měření: doba ustálení, medián a maximum vzdálenosti od cíle a počet
zablokovaných jednotka-kroků na testu davu 200 (mapa Brody původní
i upravená), v esíčku a v chodbě široké 2 (20 proti 20) – před a po.
Vypiš tabulku a porovnej se 3.5.*


**5.1 Útok a smrt**
Zadání: *Implementuj `AttackCommand`, automatické vyhledání cíle v dosahu,
boj zblízka i na dálku, cooldown, tabulku typů útoku a brnění, smrt jednotky
a zničení budovy. Konec hry, když hráč přijde o všechny budovy.
Dodrž pravidlo „Cíle útoku“ z CLAUDE.md: doplň všem jednotkám pole
`attack_style`, implementuj odvození, kdo může útočit na koho,
včetně výjimek `can_target_air` / `can_target_ground`. Pro testy přidej
dočasné testovací jednotky (letecká zblízka, letecká na dálku) jen
do testovacích dat. Testy pro všechny čtyři řádky tabulky.*

Výsledek (12/2026): hotovo podle CLAUDE.md („Rozhodnutí úkolu 5.1“),
commity f9fdf1e (kód) a 1abc242 (dokumentace), 629 testů zelených.
- Pořadí v kroku: Pohyb → Souboj → Těžba → Stavba → Výroba → Pravidla
  zápasu → Viditelnost. Viditelnost se navíc slaďuje i na začátku kroku
  (oprava desyncu po načtení – razítka dohledu jsou odvozená data).
- Souboj má tři fáze: regenerace a cooldowny → údery / přiblížení
  (v pořadí EntityId) → odstranění mrtvých. Útoky v jednom kroku jsou
  současné (test `MutualKill_InTheSameTick_BothDie`).
- Kdo smí útočit na koho: jediná funkce `TargetRules` pro automatický
  útok i `AttackCommand`; `can_target_air` / `can_target_ground` jsou
  `bool?` (null = pravidlo, hodnota = výjimka).
- Hledání cíle přes prostorovou mřížku, nejbližší cíl, shoda → nižší
  EntityId. Automatický útok vybírá nepřítele jen do 8 dlaždic
  od hlídaného místa (`chase.auto_distance_tiles` v combat.json).
- Životy budov jsou odvozené: ukládá se jen utržené poškození.
- Prohra se týká jen hráčů, kteří někdy měli budovu.
- Ve 4 starších testech nahrazeni nepřátelští bojovníci pasivními
  jednotkami (`TestUnits.CreatePassiveUnit`).
- Testy `CombatTests`, `CombatMatchTests`, `CombatDataTests` (tabulka cílů,
  determinismus bitvy 1 200 kroků, uložení hry uprostřed boje). Testovací
  jednotky jsou jen v `CombatWorld` (testy).
- Výkon (`tools/Benchmark combat`, 8 × 200 na 512×512): souboj pod 0,4 ms,
  celý krok medián ~9 ms, 99. percentil ~22 ms, jednotlivé špičky až
  ~90 ms – způsobuje je pohyb v davu 1 600 jednotek, ne souboj.
  Řeší se v úkolu **7.1**.
- K potvrzení (CLAUDE.md): dostřel od okraje k okraji + validace
  `attack_range` ≤ `sight_range`; současné útoky v kroku; cíl zmizí
  v mlze → jednotka dojde na poslední známé místo a zastaví (PROVIZORNÍ).

**5.2 Schopnosti**
Zadání: *Implementuj systém schopností podle CLAUDE.md: aktivní, pasivní
a aury složené z obecných efektů, cooldown a cena, `UseAbilityCommand`.
Schopnosti jsou v datech (`/data/abilities/`), jednotka je má v poli
`abilities`. Pro ověření systému vytvoř tyto 3 schopnosti a otestuj je:*

*Schopnost 1 – Aura léčení (aura)*
- *Jednotka s aurou doplňuje **1 HP za sekundu** každé spřátelené jednotce
  (vlastní i spojenecké) v okruhu aury. Okruh v datech (PROVIZORNÍ 5 dlaždic).*
- *Celočíselně: +1 HP každých 10 kroků, nikdy nad `max_hp`; počítadlo
  aury je součást stavu.*
- *PROVIZORNÍ: léčí i samotného nositele; budovy neléčí; dvě aury stejného
  typu se nesčítají (jednotka v dosahu dvou aur dostane jen 1 HP/s);
  mrtvé jednotky neléčí; aura působí i v mlze (je to vlastnost nositele).*

*Schopnost 2 – Vyhnutí (pasivní)*
- *Pokaždé, když je na jednotku s touto schopností zaútočeno, je **20%
  šance, že útok mine** a jednotka neztratí žádné životy.*
- *Náhoda jen přes `SimRandom` (determinismus), procenta celočíselně
  (hod 0–99 < 20); pořadí hodů je pevné (podle pořadí útoků v kroku).*
- *PROVIZORNÍ: platí pro běžné útoky (zblízka i na dálku), ne pro
  schopnosti (magická střela se vyhnout nedá); minutí se zobrazí jako
  hláška / efekt „minul“ pro prezentaci.*

*Schopnost 3 – Magická střela (aktivní)*
- *Jednotka může jednou za čas zaměřit **jednu nepřátelskou jednotku**
  a vystřelit po ní – způsobí definované poškození (v datech, typ útoku
  `magic` z combat.json).*
- *Použít ji lze jen tehdy, když má jednotka **dostatek many** a schopnost
  je **připravená** (uplynul cooldown); mana se odečte při seslání.*
- *Cíl musí být nepřítel, kterého tým vidí, a musí na něj jít útočit podle
  pravidla „Cíle útoku“ (střela je útok na dálku – smí i na letce).*
- *PROVIZORNÍ: když je cíl mimo dosah, jednotka se k němu přiblíží
  a sešle, jakmile je v dosahu; střela zasáhne okamžitě (bez letu
  projektilu, jako ostatní střelci); příkaz bez many / v cooldownu
  / na neplatný cíl se odmítne s hláškou.*

*Mana (nové):*
- *Do statistik jednotky přidej `max_mana` a `mana_regen` (za krok,
  může být 0); jednotky bez magie mají 0. Doplň je do tabulky „Statistiky
  jednotky“ v CLAUDE.md. Mana je součást stavu (hash, snapshot).*
- *Schopnost má v datech `mana_cost`, `cooldown` (v krocích) a `range`.*

*Přiřazení k jednotkám: schopnosti 1–3 dej v testech **testovacím
jednotkám** (jen v testovacích datech). Které jednotky elfů a nemrtvých
je dostanou ve hře, rozhodne vývojář později.*

*Navázání na souboj z 5.1: hod na vyhnutí patří do fáze úderů
v `CombatSystem` (útoky v kroku jsou současné, mrtví se odstraní až na
konci kroku); magická střela ověřuje cíl přes `TargetRules` a dosah měří
od okraje k okraji jako běžný útok; poškození aury, schopností i úderů
jde přes stejnou cestu (budovy: přičtení k utrženému poškození).
Cooldown schopnosti se odpočítává ve fázi „regenerace a cooldowny“.*

*Testy:*
- *aura: zraněná spřátelená jednotka v dosahu dostane přesně +1 HP
  za 10 kroků; nad `max_hp` nejde; jednotka mimo dosah a nepřítel
  nedostanou nic; dvě aury se nesčítají; aura přestane působit,
  když nositel zemře nebo odejde,*
- *vyhnutí: na 1 000 útoků s pevným seedem mine 15–25 % (statistická
  kontrola); stejný seed → přesně stejné minutí v obou simulacích;
  magická střela se nevyhne; bez schopnosti se nemine nic,*
- *magická střela: zásah sníží HP o poškození podle tabulky typů útoku
  a brnění (`magic`); mana se odečte; v cooldownu, bez many, na spojence,
  na neviděný cíl se příkaz odmítne a nic se neodečte; po uplynutí
  cooldownu jde seslat znovu; mana se doplňuje podle `mana_regen`;
  cíl mimo dosah – jednotka se přiblíží a sešle,*
- *kombinace: aura léčí jednotku, na kterou se útočí; vyhnutí a aura
  na stejné jednotce fungují zároveň,*
- *determinismus a uložení během cooldownu a s rozpracovaným léčením.*

Výsledek (12/2026): hotovo podle CLAUDE.md („Rozhodnutí úkolu 5.2“),
commit ece79d9 (kód), 654 testů zelených.
- Stav schopností je v komponentě `Combatant`: mana (`Fix`), cooldown každé
  schopnosti, rozpracované léčení každou aurou (počítadlo na příjemci)
  a čekající seslání. Hash i snapshot (verze 16).
- Fáze souboje: regenerace životů a many + cooldowny → mřížka → aury →
  údery / seslání → pronásledování → mrtví. Poškození úderů i schopností
  jde přes `CombatSystem.DealDamage`, léčení přes `AbilityEffects.Heal`.
- Magická střela = nový režim útoku `AttackMode.Ability`, využívá stávající
  pronásledování; platí se až při seslání. Cíl zmizí → seslání se zruší.
- Nalezená chyba o jeden krok: příkaz se kontroluje před fází cooldownů,
  seslání až po ní – kontrola proto posuzuje stav v okamžiku seslání
  (test `MagicMissile_InCooldown_IsRejected_ThenReadyAfterCooldown`).
- Validace dat odmítne kombinace, které simulace neumí (buff, debuff,
  vyvolání, `radius`, víc efektů), a schopnost, kterou jednotka nikdy
  nesešle (`mana_cost` > `max_mana`, `range` > `sight_range`).
- Všem jednotkám doplněno `max_mana: 0`, `mana_regen: 0`.
- Testy `AbilityTests` (20) a `AbilityDataTests` (12); testovací schopnosti
  a jednotky jen v `CombatWorld`. Statistika vyhnutí: 1 000 útoků, 15–25 %.
- Všechna rozhodnutí úkolu 5.2 potvrzena 12/2026 (podporované kombinace a zrušení seslání jako PROVIZORNÍ).
- Rozhodnuto 12/2026 (commit 77124ed): jednotka vzniká s 50 % many zaokrouhlenými
  dolů (`starting_mana_percent` v `combat.json`), 655 testů zelených.

**5.3 Útok za pohybu (`AttackMoveCommand`)**
Kontext: `MoveCommand` nikdy neútočí, ani když jednotky blokuje nepřítel
(pravidlo 4.5a v „Pravidlech pohybu“). Útok za pohybu řeší samostatný příkaz.
Zadání: *Implementuj `AttackMoveCommand`: skupina jde k cílovému bodu,
a jakmile se v dosahu vyhledávání (PROVIZORNÍ: `sight_range`) objeví
nepřítel, na kterého může útočit podle pravidla „Cíle útoku“ (CLAUDE.md),
zaútočí na něj. Po zničení cíle nebo jeho ztrátě z dohledu pokračuje
k původnímu cíli. Pravidla:*
- *jednotka zablokovaná nepřáteli (pravidlo 4.4) na ně zaútočí,*
- *pronásledování má limit vzdálenosti od trasy (PROVIZORNÍ), aby skupina
  nenechala hlavní cíl a nehnala se za každým nepřítelem přes mapu,*
- *výběr cíle (PROVIZORNÍ): nejdřív nepřátelé, kteří útočí na jednotku
  nebo spojence, pak nejbližší jednotky, budovy až nakonec; shodu
  rozhoduje `EntityId`,*
- *cíle se vybírají jen ze znalosti týmu (co tým vidí), ne ze skutečnosti,*
- *v HUD klávesová zkratka a kurzor pro útok za pohybu (navázat na 6.2).*

*Testy: skupina narazí na nepřátele, porazí je a dojde do cíle; bojovník
zblízka při útoku za pohybu ignoruje létající jednotky; limit
pronásledování; zablokovaná skupina zaútočí na blokující nepřátele;
`MoveCommand` ve stejné situaci neútočí; determinismus a uložení
uprostřed boje.*

Výsledek (12/2026): hotovo podle CLAUDE.md („Rozhodnutí úkolu 5.3“),
commit d82a8d7 (kód), 665 testů zelených.
- `AttackMoveCommand` vydá rozkaz pohybu a nastaví příznak útoku za pohybu;
  hledání cíle za chůze, limit a návrat k cíli rozkazu dělá `CombatSystem`
  (nový režim `AttackMode.AttackMove`, fáze 4b „návrat k cíli“).
- `TargetSearch` má sdílenou prioritu (útočníci na náš tým → jednotky →
  budovy) i pro automatický útok z 5.1; stávající testy zůstaly zelené.
- Stav (příznak, cílový bod, puštěný cíl) v hashi i snapshotu (verze 17).
- Testy `AttackMoveTests` (10): skupina porazí oddíl a dojde do cíle,
  zablokovaná skupina v chodbě zničí blokující terče, `MoveCommand` ve stejné
  chodbě neútočí, bojovník zblízka ignoruje letce (střelec ne), limit
  pronásledování, priorita útočníků (oba druhy útoku), stavitel útočí
  a jednotka bez útoku jen jde (po úpravě 11 testů),
  determinismus 1 200 kroků, uložení uprostřed boje.
- HUD (klávesa, kurzor) přesunuto do úkolu 6.2.
- Všechna rozhodnutí úkolu 5.3 potvrzena 12/2026.
- Rozhodnuto 12/2026: stavitel při útoku za pohybu útočí jako ostatní jednotky,
  jednotky bez útoku jen jdou.

**5.4 Bod shromáždění na budově nebo jednotce**
Kontext: od úkolu 4.4 se bod shromáždění umístěný na budovu (vlastní
i nepřátelskou) chová jako bod na zemi. Po zavedení souboje (5.1) a útoku
za pohybu (5.3) se má chovat podle toho, na co ukazuje.
Zadání: *Rozšiř bod shromáždění (`SetRallyPointCommand`) tak, aby mohl
ukazovat na objekt, ne jen na místo:*
- *nepřátelská budova nebo jednotka (podle znalosti týmu – jen to, co tým
  vidí nebo naposledy viděl): nová bojová jednotka dostane po vzniku
  **útok za pohybu** (`AttackMoveCommand`, úkol 5.3) k cíli a cíl napadne,
  pokud na něj smí útočit podle pravidla „Cíle útoku“ (bojovník zblízka
  na létající jednotku ne – jen dojde k ní); po zničení cíle se bod
  změní na bod na zemi v místě cíle,*
- *vlastní nebo spojenecká budova: jednotka dojde co nejblíž k budově
  a zůstane stát (jako dnes),*
- *ložisko: beze změny podle úkolu 4.4 (stavitel těží, ostatní dojdou),*
- *PROVIZORNÍ: stavitel s bodem na nepřátelském objektu jen dojde k němu
  (neútočí); bod na vlastní jednotce (následování) zatím není – chová se
  jako bod na zemi v místě jednotky v okamžiku nastavení,*
- *cíl zmizí z dohledu: jednotka dojde na poslední známé místo a podle
  pravidel útoku za pohybu pokračuje nebo zůstane stát,*
- *bod ukazující na objekt je součást stavu budovy (hash, snapshot);
  v HUD se zobrazí jinak než bod na zemi (navázat na 6.4).*

*Testy: bod na nepřátelské budově – nový bojovník k ní dojde a napadne ji,
střelec ji napadne z dostřelu; po zničení cíle se z bodu stane bod na zemi;
bod na nepřátelské létající jednotce – střelec útočí, bojovník zblízka
jen dojde; bod na vlastní budově – jednotka stojí u ní; stavitel s bodem
na nepřátelské budově neútočí; bod na nepřátelském objektu v mlze
(naposledy viděný) – jednotka dojde na poslední známé místo; nastavení
bodu na objekt, který tým nikdy neviděl, se odmítne; determinismus
a uložení s bodem na objektu.*

Výsledek (12/2026): hotovo podle CLAUDE.md („Rozhodnutí úkolu 5.4“),
commit aefd115 (kód), 678 testů zelených.
- Budova si pamatuje cíl bodu (`RallyTargetId`), `ProductionSystem` každý krok
  posune bod za viditelným cílem a po zničení cíle z něj udělá bod na zemi.
- Nová bojová jednotka dostane útok za pohybu s cílem bodu
  (`Combatant.AttackMoveObjective`); přednost cíle, výjimku z limitu a ztrátu
  cíle (mlha → poslední známé místo) řeší `CombatSystem`.
- Stav v hashi i snapshotu (verze 18).
- Testy `RallyObjectTests` (12): bojovník dojde k nepřátelské budově a napadne
  ji, střelec z dostřelu, bod na zemi po zničení, přednost cíle bodu před bližším
  nepřítelem, letec (střelec útočí, bojovník jen dojde), vlastní budova, stavitel
  neútočí, cíl v mlze → poslední známé místo, ověření podle znalosti týmu,
  determinismus 1 100 kroků, uložení. Testovací kasárna a levné jednotky
  v `CombatWorld` (skutečný bojovník stojí ocel, na startu je 0).
- HUD (jiné zobrazení bodu na objektu) přesunuto do úkolu 6.4.
- K potvrzení (CLAUDE.md): bojovník zblízka a letec – útok za pohybu na místo
  cíle bez sledování; jednotka zabitá v mlze změní bod hned.

**5.5 Následování spřátelené jednotky (`FollowCommand`)**
Kontext: od úkolu 5.4 se bod shromáždění na vlastní nebo spojenecké
jednotce chová jako bod na zemi v místě jednotky v okamžiku nastavení
(PROVIZORNÍ, „následování zatím není“). Tento úkol následování zavádí
a pravidlo v CLAUDE.md („Rozhodnutí úkolu 5.4“) nahrazuje.
Zadání: *Implementuj příkaz `FollowCommand` (následuj):*

*Příkaz*
- *Jednotka (nebo vybraná skupina) následuje **spřátelenou jednotku** –
  vlastní nebo spojeneckou. Cílem nemůže být nepřítel, budova, ložisko
  ani jednotka sama sobě – takový příkaz se odmítne s hláškou.*
- *Následující jednotka se snaží dostat k cíli a držet se u něj; platí
  pro ni **všechna standardní pravidla pohybu** (hledání cesty podle
  znalosti týmu, uhýbání spojencům 3.4, pravidlo B, 5.0, tvrdé blokování
  nepřáteli, pojistky 4.9a…).*
- *U cíle se zastaví ve vzdálenosti `follow.distance_tiles` (od okraje
  k okraji, PROVIZORNÍ 2 dlaždice, v datech) a stojí. Znovu vyrazí, až
  se cíl vzdálí na víc než `follow.resume_tiles` (PROVIZORNÍ 4, v datech)
  – mezera mezi oběma hodnotami brání kmitání „stůj–jdi“.*
- *Za pohybujícím se cílem se cesta přeplánuje nejdřív po
  `follow.repath_interval_ticks` krocích (PROVIZORNÍ 10, jako u
  pronásledování z 5.1) a jen když se cíl posunul aspoň o dlaždici.
  Přeplánování nemění `MoveOrderId` (jde o stále stejný rozkaz).*
- *Víc jednotek, které následují stejný cíl, se kolem něj rozmístí jako
  skupina (cílová místa 3.2 kolem aktuální pozice cíle, jedna
  `ArrivalGroupId` na skupinu jednoho příkazu). PROVIZORNÍ.*
- *Pozemní jednotka následující letce (nebo loď) jde co nejblíž podle
  pravidla nedosažitelného cíle (3.1).*
- *Stojící následující jednotka (u cíle) je stojící jednotka: uhne
  procházejícím spojencům (i samotnému cíli) a nevrací se na stanoviště –
  jejím „stanovištěm“ je cíl (po uhnutí znovu dojde k cíli).*

*Bez útoku*
- *Jednotka s příkazem následování **neútočí na okolní nepřátele**
  a upřednostňuje pohyb k cíli – automatický útok (5.1) ani výběr cíle
  za pohybu (5.3) se na ni nevztahuje, ani když u cíle stojí. PROVIZORNÍ:
  zablokovaná nepřáteli tlačí dál jako `MoveCommand` (4.5a), neútočí.*

*Konec následování*
- *Cíl zemře → jednotka dojde na **poslední známou pozici cíle** (místo
  smrti; spřátelená jednotka je pro tým vždy viditelná) a tam se z ní
  stane obyčejná stojící jednotka (stanoviště = místo, kde zastaví; od té
  chvíle platí automatický útok z 5.1).*
- *Následování ukončí i nový příkaz hráče (`MoveCommand`, `StopCommand`,
  `AttackCommand`, `AttackMoveCommand`, těžba, stavba, nové `FollowCommand`).
  Následování zruší těžbu i stavbu (stavitel smí následovat).*
- *Řetěz a kruh: A následuje B, B následuje C je povolené; kruh (A → B → A)
  nesmí uváznout ani kmitat – obě se zastaví u sebe.*

*Bod shromáždění na spřátelené jednotce*
- *`SetRallyPointCommand` na vlastní nebo spojeneckou jednotku nastaví bod
  na objekt (`Building.RallyTargetId`, jako u nepřítele v 5.4). Každá nově
  vyrobená jednotka (i stavitel) dostane po vzniku `FollowCommand` k této
  jednotce – vlastní rozkaz a vlastní `MoveOrderId` (jako v 4.4).*
- *Cílová jednotka zemře → bod shromáždění se změní na bod na zemi v místě
  její smrti (jednotky, které ji už následovaly, jdou tam podle pravidla
  výše; nové jednotky jdou na bod na zemi).*
- *Bod na vlastní / spojenecké **budově** zůstává bodem na zemi (5.4).*

*Stav: cíl následování, poslední známá pozice cíle, čas posledního
přeplánování – vše v hashi i snapshotu (zvyš verzi formátu).
HUD: pravé tlačítko na spřátelenou jednotku = následuj (navázat na 6.2),
zobrazení bodu na jednotce (6.4).*

*Testy:*
- *základ: jednotka dojde k cíli a zastaví ve vzdálenosti
  `follow.distance_tiles`; cíl odejde – po překročení `follow.resume_tiles`
  vyrazí za ním a dojde ho; pod touto hranicí stojí (žádné kmitání),*
- *pohyb: následování přes překážky a chodbu (hledání cesty), skupina
  10 jednotek se rozmístí kolem cíle bez překryvu; cíl projde mezi svými
  stojícími následovníky (uhnou),*
- *spojenec: jednotka následuje spojeneckou jednotku stejně jako vlastní;
  příkaz na nepřítele, budovu, ložisko a sama na sebe se odmítne,*
- *bez útoku: následující bojovník a střelec projdou kolem nepřátel
  v dohledu a nezaútočí (ani když stojí u cíle); zablokovaný nepřítelem
  tlačí a neútočí; po skončení následování (smrt cíle) se z jednotky stane
  stojící jednotka s automatickým útokem,*
- *smrt cíle: následovníci dojdou na místo smrti a zastaví; cíl zemře,
  když jsou následovníci daleko – dojdou na místo smrti, ne k jinému
  objektu,*
- *konec příkazem: `MoveCommand` / `StopCommand` / `AttackCommand`
  následování ukončí; stavitel při následování přestane těžit,*
- *řetěz a kruh: A → B → C se pohybuje za C; kruh A → B → A se ustálí,*
- *rozdílné způsoby pohybu: pozemní jednotka následuje letce přes vodu –
  dojde co nejblíž a pokračuje, jakmile je cíl znovu dosažitelný,*
- *bod shromáždění: bod na vlastní i spojenecké jednotce – nově vyrobené
  jednotky (i stavitel) ji následují, i když se pohybuje; cíl zemře → bod
  se změní na bod na zemi v místě smrti; bod na vlastní budově beze změny,*
- *determinismus 1 000+ kroků a uložení / načtení uprostřed následování
  pohybujícího se cíle i těsně po smrti cíle (stejný hash v každém kroku).*

---

## Fáze 6 – Zobrazení v Godotu

**6.1 Prezentace**
Zadání: *V Godotu zobraz stav simulace: terén z grafické vrstvy mapy
(prolínání povrchů přes splatmap shader se zástupnými texturami,
voda vlastním shaderem – mělká světlá, hluboká tmavá), jednotky jako
barevné válce/kostky podle rasy a typu (MultiMesh), budovy jako kvádry,
interpolace pozic mezi kroky. RTS kamera (posun, zoom).*

*Kamera (rozhodnuto 12/2026):*
- *šikmý pohled **55°**, **bez otáčení**; přiblížení / oddálení kolečkem
  myši v mezích (min. a max. výška kamery v nastavení, PROVIZORNÍ),*
- ~~*posun klávesami WASD i šipkami,*~~ ZMĚNĚNO (12/2026, úkol 6.2): *posun
  **šipkami** (WASD jsou volné pro příkazy, A = útok za pohybu), myší u okraje
  obrazovky (vypínatelné v nastavení 6.7) a tažením prostředním tlačítkem;
  kamera nesmí opustit mapu,*
- *na začátku zápasu je kamera nad startem hráče,*
- ***každý hráč má vlastní kameru** – kamera je čistě lokální prezentace,
  není ve stavu simulace, v hashi, v uložené hře ani v replayi; v multiplayeru
  ji ostatní hráči neovlivňují a nevidí.*

*Ladicí panel (F3, rozhodnuto 12/2026): číslo kroku, hash stavu, délka
kroku simulace v ms (průměr / maximum), FPS, počet jednotek; přepínače
zobrazení cest, flow fieldu, cílových míst, prostorové mřížky a mlhy
z pohledu libovolného týmu. Jen čte stav, v hotové hře půjde vypnout.*

Výsledek (12/2026): hotovo podle CLAUDE.md („Prezentace (úkol 6.1)“), 736 testů zelených
(708 simulace + 28 nového projektu `src/Game.Tests`).
- Logika prezentace bez Godotu v `src/Game/Logic` (hodiny taktu, interpolace, kamera,
  data textur, mlha, ukázkový zápas, `GameSession`), uzly Godotu v `src/Game/View`,
  shadery `shaders/terrain_splat.gdshader` (indexová splatmapa) a `shaders/water.gdshader`.
- Kamera 55° bez otáčení: kolečko (zoom v mezích), WASD / šipky, okraj obrazovky,
  tažení prostředním tlačítkem, bod pohledu omezený na mapu, start nad startem hráče.
- Ladicí panel F3: krok, hash (každý 10. krok), délka kroku (průměr / max za 10 s),
  FPS, počet jednotek; čáry cest, flow fieldu, cílových míst a mřížky; mlha týmu 0–7
  nebo bez mlhy.
- Simulace: `World.NavigationDebug` (jen čtení), `visual` u typů ložisek.
- Ukázkový zápas (PROVIZORNÍ do 6.6) – na čem ověřit zobrazení, než přijde ovládání.
- Ověřeno snímky obrazovky (`--screenshot`) na mapě 256 × 256 i 512 × 512.
- K potvrzení: co hráč dostane na startu zápasu (zatím jen ukázkový zápas – rozhodne 6.6),
  objekty na neprozkoumaných místech se nekreslí (i počáteční ložiska, která tým zná).

**6.2 Ovládání**
Zadání: *Výběr jednotek (klik, obdélník, Shift pro přidání), pravé tlačítko
= pohyb/útok/těžba podle cíle, příkaz stavby kasáren. Vše přes Commandy.*

*Ovládání (rozhodnuto 12/2026):*
- ***levé tlačítko vybírá:** klik = jedna jednotka / budova, **držení
  a tažení** = výběr všech vlastních jednotek v obdélníku, Shift = přidat
  k výběru / odebrat, dvojklik = všechny vlastní jednotky stejného typu
  na obrazovce,*
- ***pravé tlačítko zadává příkaz podle cíle:** zem = pohyb, nepřítel =
  útok, ložisko = těžba (stavitel), rozestavěná vlastní budova = pokračovat
  ve stavbě, **spřátelená jednotka = následuj** (5.5), u vybrané budovy
  = bod shromáždění (4.4 / 5.4 / 5.5),*
- *útok za pohybu (5.3): klávesa A + levé tlačítko, vlastní kurzor,*
- *skupiny: Ctrl + 1–9 uloží výběr, číslo ho vybere, dvojí stisk čísla
  přesune kameru na skupinu (lokální, ne ve stavu simulace),*
- *zkratky jdou přemapovat (6.7).*

*Zpoždění příkazů (rozhodnuto 12/2026): i v singleplayeru se příkaz
z ovládání vykoná až v kroku „aktuální + N“ (stejná cesta jako později
v multiplayeru, ať se nemusí předělávat). N je v nastavení (PROVIZORNÍ:
singleplayer 1 krok = 100 ms, multiplayer 2 kroky). Prezentace dá hráči
okamžitou odezvu (značka cíle, zvuk), i když se jednotka pohne o krok
později.*

*Fronta rozkazů přes Shift (víc příkazů za sebou) zatím není – úkol P.6.*

*Kamera a klávesa A (rozhodnuto 12/2026): A = útok za pohybu, kamera se
WASD neposouvá (jen šipky, okraj obrazovky, prostřední tlačítko).*

Výsledek (12/2026): hotovo podle CLAUDE.md („Ovládání (úkol 6.2)“), 761 testů zelených
(708 simulace + 53 prezentace).
- Logika bez Godotu (testovaná): `Selection`, `ObjectPicker`, `OrderResolver`
  (kliknutí → Commandy), `ControlGroups`, `CommandScheduler` + `CommandSettings`
  (zpoždění), `BuildTool`, `FixConvert`; uzly `PlayerInput` (události, režimy
  A / B) a `InputFeedback` (značky, obdélník, duch budovy, nápověda).
- Stavba kasáren: klávesa **B** (PROVIZORNÍ do nabídky staveb v HUD 6.4), duch budovy
  zelený / červený podle `BuildCommand.Check`, důvod odmítnutí v nápovědě.
- Vlastní kurzor útoku za pohybu: zatím systémový křížek (grafika kurzoru s HUD).
- Ukázkový zápas: armáda místního hráče sama neútočí, vysoké startovní suroviny
  (kasárna jdou postavit hned).
- Ověřeno v okně podstrčenými událostmi myši (výběr obdélníkem, pohyb, stavba).

**6.3 HUD – horní lišta surovin**
Zadání: *Lišta se všemi 6 surovinami hráče (ikona + množství) a populací
(aktuální / limit). Zástupné ikony stačí. Hodnoty se jen čtou ze stavu
simulace.*

*Hlášky pro hráče: zobraz hlášky ze simulace (`World.Notifications` –
výstup kroku, ne stav) jako krátké zprávy na obrazovce, jen pro hráče,
kterému patří. Minimálně: „Stavitel nemá co těžit“ (úkol 4.5), „Stavba
nebyla zahájena“ s důvodem, „Jednotka nemůže opustit budovu“, odmítnuté
příkazy s důvodem, „Stavba dokončena“, dokončená jednotka (`UnitProduced`).
U hlášky o staviteli bez práce umožni kliknutím vybrat daného stavitele.
Texty přes systém překladů (6.7).*

*Upřesnění (12/2026): hlášky se zobrazují v levé části obrazovky. Text
populace je bílý, když je aktuální populace menší než limit, žlutý, když
se mu rovná, a červený, když je větší. Ikony surovin a populace jsou
ve složce `2Ddata/` (ikona suroviny = pole `icon` v `resources.json`).*

Výsledek (12/2026): hotovo podle CLAUDE.md („HUD – lišta surovin a hlášky
(úkol 6.3)“), 780 testů zelených (713 simulace + 67 prezentace).
- Logika bez Godotu (testovaná): `ResourceBar` (sloty podle rasy, stav a barva
  populace), `MessageFeed` + `FeedMessage` (překlad, slučování, mizení, výběr
  stavitelů); `GameSession.TakeLocalNotifications` sbírá hlášky po každém kroku.
- Uzel `Hud` (lišta nahoře uprostřed, hlášky vlevo od 35 % výšky obrazovky).
- Simulace: hláška nese šablonu a argumenty (`Template`, `Arguments`) kvůli
  překladům; hláška `NothingToGather` nese stavitele (`Subject`). Hlášky nejsou
  stav – hash ani snapshot se nemění.

**6.4 HUD – panel vybrané jednotky**
Zadání: *Spodní panel: u jedné vybrané jednotky portrét (zástupný),
název, pruh životů, brnění a jeho typ, poškození a jeho typ, dosah,
rychlost a ikony schopností s cooldownem; tooltip s popisem schopnosti.
U více vybraných jednotek mřížka ikon s pruhy životů, klik vybere jednu.
U budovy fronta výroby s tlačítky a průběhem.*

Výsledek (12/2026): hotovo podle CLAUDE.md („HUD – panel výběru (úkol 6.4)“),
802 testů zelených (715 simulace + 87 prezentace).
- Logika bez Godotu (testovaná): `SelectionPanelBuilder` (jednotka / mřížka /
  budova, pravidla mlhy), `PanelFormat` (čísla, barvy pruhů, texty), `Portrait`
  (zástupný portrét) a popisné typy (`UnitPanelInfo`, `BuildingPanelInfo`, …).
- Uzly `SelectionPanelView` (spodní panel) a `HudStyle` (společný vzhled HUD).
- Data: nepovinné `visual.label` (zkratka portrétu, 1–3 znaky) u všech jednotek
  a budov.
- Ovládání: tah výběru, který skončí nad panelem, se dokončí (`PlayerInput._Input`).
- Ladění: `--select=unit|units|building` vybere objekt po startu (snímky HUD).
- Ikony schopností s cooldownem jsou hotové a otestované v logice, ale ve hře je
  zatím nic neukáže – skutečné jednotky ras schopnosti nemají (5.2).

Doplňky 6.4 (12/2026): hotovo podle CLAUDE.md („HUD – panel výběru (úkol 6.4)“),
835 testů zelených, `--hud-check` v pořádku se skutečnými daty i s testovacími schopnostmi.
- Shift + klik v mřížce, nabídka staveb, seslání schopnosti (ikona / Q–R), zobrazení
  bodu shromáždění, ladicí příkazy v panelu F3 (Commandy, jen v povoleném zápasu).
- Testy `DebugCommandTests` (simulace) a `PanelActionTests` (prezentace).
- K potvrzení: barvy bodu shromáždění; schopnosti jen při jedné vybrané jednotce.

**6.5 HUD – minimapa**
Zadání: *Minimapa v rohu: terén, ložiska, jednotky a budovy barvou hráče,
mlha války z pohledu hráče, obdélník aktuálního pohledu kamery.
Klik levým = přesun kamery, pravým = příkaz pohybu. Obraz se aktualizuje
několikrát za sekundu z textury, ne každý snímek. Musí fungovat
i na mapě 512×512.*

*Upřesnění (12/2026): panel výběru má stejnou velikost pro jednu jednotku, víc jednotek
i budovu; jednotlivé části HUD se nesmí překrývat.*

Výsledek (12/2026): hotovo podle CLAUDE.md („HUD – rozložení a minimapa (úkol 6.5)“),
813 testů zelených (715 simulace + 98 prezentace).
- Logika bez Godotu (testovaná): `MinimapMath` (převody pixel ↔ mapa), `MinimapImage`
  (obraz s mlhou), `HudLayout` + `HudRect` (rozložení HUD), `HudSamples` (nejnáročnější
  obsahy panelu); uzly `MinimapView` a `HudCheck` (`--hud-check`).
- Opraveno z 6.4: panel výběru měnil velikost podle výběru; z 6.2: nápověda režimu
  se kreslila přes panel výběru; tažení kamery puštěné nad HUD zůstalo „viset“.
- Rozhodnuto (12/2026): minimapa je vlevo dole, hlášky nad ní; A + levé tlačítko
  na minimapě = útok za pohybu.

**6.5a Výška terénu a voda (jen vzhled)**
Kontext: mapa je zatím plochá. Rozhodnuto 12/2026: výška je **jen vizuální**
(varianta A) – simulace ji nezná, není ve stavu, v hashi ani v uložené hře.
Výška ve hře (vyvýšená místa, útesy, rampy) je pozdější úkol T.4.
Zadání: *Přidej do prezentace výšku terénu:*
- *Výšková mřížka v grafické vrstvě mapy: jedna hodnota pro každý **roh**
  dlaždice ((šířka + 1) × (výška + 1)), v metrech (1 dlaždice = 1 m).
  Ve formátu mapy je nepovinná – chybí-li, je všude 0. Zvyš verzi formátu
  mapy a starší mapy načti beze změny.*
- *Automatická hloubka vody podle herní vrstvy: dno mělké vody a hluboké
  vody leží pod souší (PROVIZORNÍ −0,5 m a −2 m, v datech, např.
  `/data/terrain_looks.json`), na hranicích se výška plynule zaoblí (břeh).
  Hladina je jedna rovina těsně pod úrovní souše (v datech), takže voda
  rozdíl úrovní vyplní sama – autor mapy hloubku nekreslí.*
- *Neprůchozí dlaždice (`blocked`) se automaticky zvednou jako skály / útesy
  (výška v datech), s nepravidelností ze šumu se stálým seedem podle pozice
  (stejný vzhled při každém spuštění).*
- *Kopce z výškové mřížky jen mírné – simulace svahy nezná (jednotka jde
  do kopce stejně rychle). Validace mapy ohlásí **varování** u svahu
  strmějšího než limit v datech na průchozí dlaždici.*
- *Terén jako síť (mesh) rozdělená na kusy (chunky, např. 32 × 32 dlaždic)
  – kvůli výkonu a ořezu mimo obrazovku na mapě 512 × 512. Splatmap shader,
  šrafování skal a mlha z 6.1 fungují na zvlněném terénu.*
- *Jednotky, budovy a ložiska stojí na terénu (výška pod nimi se dopočítá
  v prezentaci): pozemní jednotka v mělké vodě se **brodí** (stojí na dně,
  je napůl ponořená), loď plave na hladině, letec letí v pevné výšce nad
  terénem. Budova stojí na průměrné výšce své plochy.*
- *Výběr myší a kliknutí na zem (6.2) i minimapa (6.5) počítají s výškou:
  paprsek z kamery se protne s terénem, ne s rovinou.*
- *Kamera drží odstup od terénu (nezajede do kopce).*
- *Generátor testovacích map: přidej mírné kopce a ověř, že obě testovací
  mapy projdou bez varování.*
- *Simulace se nemění vůbec – test: hash zápasu na mapě s výškou a bez ní
  je v každém kroku stejný.*

*Testy (logika bez Godotu): výška rohu a výška v libovolném bodě dlaždice
(interpolace); hloubka vody u břehu; průsečík paprsku s terénem; validace
strmého svahu; starší mapa bez výšky se načte; hash beze změny.
Ověření snímkem obrazovky: jezero s mělčinou a břehem, skály, kopec,
jednotka brodící se mělčinou.*

Výsledek (12/2026): hotovo podle CLAUDE.md („Výška terénu a voda (úkol 6.5a)“),
870 testů zelených (750 simulace + 120 prezentace), `--hud-check` v pořádku.
- Data a formát: `terrain_looks.json` (`TerrainLookData`), `MapHeightLayer`, `MapHeightLoader`,
  `MapSlopeCheck`; obě testovací mapy mají mírné kopce (2,5–4 m) a žádné varování,
  jejich herní vrstva se nezměnila.
- Logika: `TerrainHeights` (výška, sklon, plocha budovy, paprsek), `UnitGroundMode`.
- Upraveno po kontrole (12/2026): skály mají pozvolný svah a hladký povrch; hybridní jednotky
  se brodí v mělké i hluboké vodě.
- Ověřeno snímky: jezero s mělčinou a břehem, skály, kopce, brodící se jednotky, mlha.

**6.6 Hlavní menu a nastavení hry proti AI**
Zadání: *Hlavní menu jako samostatná scéna: Nová hra, Multiplayer
(zatím neaktivní, s popiskem „připravujeme“), Nastavení, Konec.
Obrazovka nové hry: výběr mapy, počtu hráčů, rasy a barvy každého
hráče, týmů a obtížnosti AI. Výsledkem je nastavení zápasu (seed, mapa,
hráči), ze kterého se spustí simulace – stejné nastavení později použije
multiplayer lobby i replay. Přechody mezi scénami s načítací obrazovkou.*
*Nová hra spustí zápas se startem podle dat rasy (hlavní budova + 5 stavitelů);
ukázkový zápas z 6.1 (armády, automatický útok) zůstane jen jako ladicí scéna.*

**6.7 Menu nastavení**
Zadání: *Menu nastavení se záložkami:*
- *Grafika: předvolba kvality (nízká / střední / vysoká / ultra / vlastní),
  rozlišení, režim okna (okno / celá obrazovka / bez okraje), V-Sync,
  limit FPS, měřítko vykreslování, stíny, vyhlazování hran,
  úroveň detailů modelů (LOD), kvalita efektů a částic.*
- *Zvuk: hlavní hlasitost, hudba, efekty, rozhraní, hlasy jednotek
  (každé jako samostatná audio sběrnice v Godotu), ztlumení při
  neaktivním okně.*
- *Ovládání: rychlost kamery, posun kamery u okraje obrazovky
  (zap./vyp.), přemapování kláves.*
- *Hra: jazyk (čeština / angličtina přes systém překladů Godotu),
  zobrazení pruhů životů, velikost HUD.*

*Změny jdou vyzkoušet hned (Použít / Zrušit, u rozlišení návrat
po 15 s bez potvrzení). Nastavení se ukládá do `user://settings.cfg`
(ConfigFile) a načte se při startu. Nastavení je čistě lokální
a nesmí ovlivnit simulaci.*

**6.8 Herní menu (pauza)**
Zadání: *Klávesa Esc otevře herní menu: Pokračovat, Nastavení,
Vzdát se, Odejít do hlavního menu, Ukončit hru. V singleplayeru
zastaví simulaci, v multiplayeru jen otevře menu (hra běží dál).*

---

## Fáze 7 – Výkon a replay

**7.0 Sektory pro hledání cesty (HPA*)**
Kontext: po úkolu 3.3 se běžné případy vejdou do rozpočtu, ale nejhorší
případ ne – jedna skupina rozptýlená přes mapu 512×512 ~60 ms a 8 hráčů
útočících přes celou mapu ve stejném kroku ~440 ms (rozpočet celého kroku
je 20 ms). Předčasné ukončení Dijkstry tu nepomůže, protože jednotky jsou
opravdu daleko.
Zadání: *Implementuj hierarchické hledání cesty se sektory:*
- *mapa se rozdělí na sektory (velikost v datech, návrh 16×16 dlaždic),
  na hranicích sektorů se najdou průchody (portály) a předpočítají ceny
  mezi portály uvnitř sektoru – vznikne malý abstraktní graf,*
- *graf je zvlášť pro každý způsob pohybu (ground, naval, hybrid)
  a vychází ze **znalosti týmu** (úkol 3.6), ne ze skutečnosti,*
- *dlouhá cesta: A* na abstraktním grafu najde trasu přes sektory,
  flow field se počítá **jen v sektorech na trase** (k dalšímu portálu);
  pole sektorů se ukládají do cache a sdílejí mezi skupinami téhož týmu,*
- *krátké cesty dál řeší stávající A* / flow field s předčasným ukončením,*
- *změna dynamické vrstvy (stavba, zničení budovy, vykácení stromu,
  zmizení ložiska) přepočítá jen dotčené sektory a jejich portály,
  deterministicky,*
- *abstraktní graf i cache jsou odvozená data – nejsou v hashi ani
  v uložené hře, po načtení se spočítají znovu se stejným výsledkem,*
- *označ místa `// VÝKON: závisí na velikosti mapy`.*

*Testy: cesta přes sektory je nejvýš o X % delší než optimální (X navrhni
a zdůvodni, porovnej s úplným A*); nedosažitelný cíl; budova postavená
přes portál uzavře průchod a trasa se změní (tým stavitele hned, nepřítel
až v dohledu); vykácený les otevře nový portál; přepočítají se jen dotčené
sektory; determinismus; uložení a načtení uprostřed dlouhého přesunu
(stejný hash v každém kroku).*

*Měření v Release na `test_8p_512.map` – stejné scénáře jako v úkolu 3.3
(blízko cíle, střední vzdálenost, rozptýlená skupina, 8 hráčů k sousednímu
a k protějšímu startu), před a po. Vypiš tabulku (ms, počet zpracovaných
dlaždic) a čas přepočtu sektorů po stavbě budovy. Cíl: nejhorší případ
8 hráčů přes celou mapu pod 20 ms za krok. Pokud nestačí, navrhni
rozložení výpočtu do více kroků (počítané v dlaždicích, ne v čase).*

*Doladění prahu pro flow field (z úkolů 3.1/3.2, zatím PROVIZORNÍ 8 jednotek):
po zavedení sektorů změř pro skupiny o 1, 2, 4, 6, 8, 12, 16 a 24 jednotkách
a pro krátkou, střední a dlouhou vzdálenost čas „A* pro každou jednotku“
proti „jeden flow field“. Vypiš tabulku a navrhni nový práh (případně
různý pro krátké a dlouhé cesty). Hodnota zůstává v datech.*

**7.1 Zátěžový test**
Kontext: měření z úkolu 5.1 (`tools/Benchmark combat`, 8 × 200 na 512×512)
– medián kroku ~9 ms, 99. percentil ~22 ms, ale jednotlivé kroky až ~90 ms.
Špičky dělá **pohyb v davu 1 600 jednotek** uprostřed mapy (souboj stojí
pod 0,4 ms). Cíl „krok pod 20 ms“ tedy zatím není splněný v maximu.
Zadání: *Headless benchmark: 8 hráčů × 200 populace v boji, na mapě
256×256 i 512×512 – rozšiř stávající `tools/Benchmark combat`, nepiš nový.
Změř průměrnou, mediánovou, 99. percentil a maximální délku kroku
simulace a rozpad času po systémech (hledání cesty, separace / prostorová
mřížka, kolize s terénem a substepy, souboj, viditelnost). Najdi příčinu
špiček v davu a navrhni řešení (s dopadem na determinismus a na pravidla
pohybu – změnu pravidel napřed se mnou probrat). Cíl: **maximum** kroku
pod 20 ms, ne jen průměr. Pokud se bez změny pravidel nevejde, navrhni
rozložení výpočtu do více kroků (počítané v jednotkách / dlaždicích,
ne v čase). Vypiš tabulku před a po.*

**7.2 Replay**
Zadání: *Ukládání a přehrání replaye (seed + nastavení + Commandy).
Test: přehraný replay dá stejný konečný hash jako původní hra.*

---

**7.3 Ukládání a načítání hry**
Zadání: *Implementuj uložení celého stavu simulace (snapshot) do binárního
souboru s hlavičkou: verze formátu, verze dat (hash), nastavení zápasu,
čas uložení, náhled (miniatura minimapy). Načtení obnoví stav přesně –
test: hash před uložením == hash po načtení, a obě simulace pak se stejnými
Commandy pokračují se stejným hashem. Nekompatibilní verzi hra odmítne
se srozumitelnou hláškou. Ukládání do `user://saves/`.*

**7.4 Ukládání v UI**
Zadání: *Okno Uložit / Načíst (seznam pozic s náhledem, datem a názvem
mapy, přepsání a smazání pozice), rychlé uložení F5 / načtení F9,
automatické uložení každých X minut (nastavitelné, rotace posledních
3 automatických pozic). Uložení jen v singleplayeru. Položky Uložit
a Načíst přidej do herního menu (6.8) a Načíst i do hlavního menu.*

---

## Fáze 8 – AI protivník

Podklad: CLAUDE.md („Mlha války a znalost týmu“ – AI se řídí stejnou
znalostí jako hráč, nepodvádí). Úkoly jdou postupně, každý končí hrou AI
proti AI bez okna (headless) a zelenými testy. Herní chování AI je
PROVIZORNÍ – ladí se hraním.

**8.1 Kostra AI hráče**
Zadání: *Navrhni a implementuj architekturu AI hráče. Před začátkem mi
předlož návrh s alternativami. Požadavky:*
- *AI ovládá hru **jen přes Commandy**, stejně jako člověk – žádný přímý
  zápis do stavu,*
- *AI vidí **jen znalost svého týmu** (mlha války platí i pro ni),*
- *determinismus: AI musí fungovat v multiplayeru (AI spoluhráč / soupeř
  lidí) a v replayi – návrh: AI běží deterministicky na každém klientovi
  jako součást simulace (náhoda jen `SimRandom`, žádný čas ani float),
  takže se po síti nic neposílá; stav AI je v hashi i uložené hře,*
- *výkon: AI „přemýšlí“ jen každých N kroků a hráče AI se střídají
  (rozložení zátěže), rozpočet času AI v kroku změř a vypiš,*
- *rozdělení na moduly (ekonomika, stavba, armáda, průzkum), které
  si předávají úkoly – aby šly 8.2–8.6 psát odděleně,*
- *ladicí výpis rozhodnutí AI (co a proč udělala) do ladicího panelu F3.*
- *Nástroj `tools/Benchmark ai`: zápas AI proti AI bez okna, výsledek,
  délka, statistiky (suroviny, jednotky, ztráty).*

*Testy: AI s prázdnou logikou nic neudělá; AI nevidí nepřítele v mlze
(nedostane od něj žádnou informaci); determinismus a uložení zápasu AI
proti AI.*

**8.2 AI – ekonomika**
Zadání: *Stavitelé těží (rozdělení na suroviny podle potřeby), výroba
stavitelů, návrat nečinných stavitelů k práci (hláška „nemá co těžit“),
pořadí stavby (build order) **v datech** po rasách, hlídání limitu
populace a fronty výroby. Rozšiřování na další ložiska (expanze),
když dojdou suroviny u základny. Testy: AI za X minut nasbírá aspoň
Y surovin; žádné nečinné stavitele déle než Z s; nevyčerpané suroviny
nehromadí bez využití.*

**8.3 AI – stavba budov a rozmístění**
Zadání: *Výběr místa pro budovu: blízko základny, neblokuje cestu
k ložiskům ani průchody (pravidlo C), nechá mezeru pro výstup jednotek.
Reakce na „Stavba nebyla zahájena“ (zkusí jiné místo). Testy: AI nikdy
nezazdí vlastní základnu ani ložisko; budovy jdou dostavět.*

**8.4 AI – armáda a útok**
Zadání: *Složení armády (poměr bojovníků a střelců podle soupeře,
v datech), shromáždění armády, rozhodnutí kdy zaútočit (síla vlastní
vs. odhadovaná síla soupeře podle znalosti), útok za pohybu (5.3),
ústup při prohrávaném boji, obrana základny při napadení. Testy: AI
porazí pasivního soupeře do X minut; při útoku na základnu ji brání;
neposílá jednotky po jedné.*

**8.5 AI – průzkum a taktika**
Zadání: *Průzkum mapy (najít soupeře a ložiska), střelci za bojovníky,
soustředění palby na slabé cíle, použití schopností (5.2 – např. magická
střela na zraněné), následování (5.5) jako doprovod. Testy pro každé
chování zvlášť ve vytvořené situaci.*

**8.6 Obtížnosti AI**
Zadání: *Úrovně snadná / normální / těžká v datech – bez podvádění, jen
kvalitou rozhodování: rychlost reakce, počet příkazů za minutu (APM limit),
efektivita build orderu, jak dobře řídí boj. Napojit na výběr v 6.6.
Měření: turnaj AI proti AI bez okna (každá dvojice obtížností, N zápasů,
různé seedy) – vyšší obtížnost má vyhrávat výrazně častěji; výsledky
v tabulce. Turnaj slouží i k balancování jednotek.*

**8.7 AI v týmu**
Zadání: *AI jako spoluhráč i soupeř ve 2v2 a 4v4: společný útok se
spojenci, pomoc spojenci napadenému na základně, sdílená znalost týmu.
Rozhodnout se mnou, zda AI může převzít hráče, který opustil zápas
(navazuje na M.1). Testy: 2v2 AI proti AI dohraje deterministicky.*

---

## Pozdější fáze – Pohyb (po prototypu)

**P.1 Formace**
Zadání: *Formace jako součást hry: řada, klín, čtverec (rozšiřitelné
v datech). Každá jednotka skupiny dostane cílovou pozici ve formaci,
střelci se řadí za bojovníky. Formace se natočí ve směru pohybu,
skupina se při pohybu drží pohromadě (jde rychlostí nejpomalejší
jednotky). Volba formace v HUD a klávesovou zkratkou. Deterministické,
s testy.*

**P.2 Kolize velkých jednotek s terénem**
Zadání: *Jednotky s velkým `collision_radius` (obři apod.) se vůči
terénu neberou jako bod, ale jako kruh se svým poloměrem – nesmí
zasahovat do neprůchozích dlaždic ani do budov. Malé jednotky mohou
zůstat jako bod (práh poloměru v datech). Testy: velká jednotka
u zdi a v úzkém průchodu.*

**P.3 Hledání cesty podle velikosti jednotky (clearance)**
Zadání: *Velké jednotky hledají optimální cestu podle své velikosti:
předpočítej mapu volného prostoru (clearance – kolik dlaždic volného
místa je kolem každé dlaždice) pro každý způsob pohybu a A* / flow field
pro velkou jednotku použije jen dlaždice s dostatečnou šířkou.
Do oblastí dosažitelnosti zahrň i velikostní třídy (velká jednotka
neprojde 1 dlaždici širokým průsmykem, i když malá ano). Přepočet při
stavbě a zničení budov. Testy: obr obejde úzký průchod, malá jednotka
jím projde; nedosažitelný cíl pro velkou jednotku; determinismus.*

**P.4 Jízdní pruhy**
Zadání: *V chodbách širokých 2 a více dlaždic se protijdoucí skupiny
rozdělí do pruhů (každá drží svou stranu) místo couvání podle pravidla B.
Kritérium úspěchu: v chodbě široké 2 dlaždice se skupiny po 5 i 20 jednotkách
minou bez couvání (v úkolu 3.5 pozdější skupina po 5 couvala asi
o 4 dlaždice). Determinismus, srovnávací tabulka s 3.5.*

**P.5 Test pravidla 4.9 (pojistka návratu na stanoviště)**
Kontext: pravidlo 4.9 (10 s zablokované cesty domů → stanoviště = aktuální
pozice) je naprogramované od úkolu 3.5, ale nemá vlastní test – v úkolu 3.5
se nepodařilo sestavit čistý scénář (se spojenci zasáhne 4.8, s nepřáteli
chyba z úkolu 3.7). Do té doby nekonečné čekání jistí strop 4.9a (2 min).
Odloženo rozhodnutím 12/2026; pokud se 3.7 bude dělat dřív, přidej test
rovnou tam.
Zadání: *Napiš test pravidla 4.9. Navrhovaný scénář: jednotka uhne skupině
procházející chodbou; za ní chodbu uzavřou stojící nepřátelé (nestojí
na stanovišti, jen v cestě k němu); po 10 s zablokované cesty se stanovištěm
stane aktuální pozice a jednotka se přestane vracet. Kontrolní test:
volná chůze domů limit neubírá (jednotka, která jde domů dlouho, ale bez
zablokování, stanoviště nezapomene). Ověř, že test selže, když se pojistka
4.9 vypne. Determinismus.*

---

**P.6 Fronta rozkazů (Shift)**
Zadání: *Pravé tlačítko se Shiftem přidá příkaz na konec fronty jednotky
místo nahrazení (pohyb přes body, útok, útok za pohybu, těžba, stavba víc
budov za sebou, následování). Fronta je součást stavu (hash, snapshot),
každý příkaz z fronty dostane při spuštění vlastní `MoveOrderId`. Příkaz
bez Shiftu frontu smaže. Zobrazení fronty v prezentaci (čáry mezi body).
Navázat na pravidla pohybu (cílová místa jen u posledního bodu?) –
podrobnosti probrat před začátkem. Testy, determinismus, uložení.*

---

## Pozdější fáze – Mapy a terén (po prototypu)

**T.1 Terénní prvky a dominanty mapy**
Kontext: vývojář chce vytvářet mapy s vlastními prvky, např. obří kostru
draka uprostřed mapy. Velký 3D model (Tripo, `.glb`) je **vzhled**, ale
jeho kosti mají v herní vrstvě blokovat pohyb – a mezi žebry může vést
průchod (taktické úzké místo).
Zadání: *Implementuj terénní prvky (doodady):*
- *Definice v datech `/data/doodads/<id>.json`: model (scéna / `.glb`),
  velikost v dlaždicích a **maska plochy** (textová mřížka znaků:
  neprůchozí / průchozí / jen vzhled), volitelně výška prvku pro kameru
  a stín. Nový prvek = nová data a model, ne kód.*
- *Umístění v mapě: řádek `doodad <id> x y rotace`, rotace jen 0 / 90 /
  180 / 270° (maska zůstane na mřížce, deterministicky).*
- *Simulace čte **jen masku**: neprůchozí dlaždice prvku se stanou součástí
  **statické** vrstvy (znají ji všechny týmy od začátku, počítají se
  do oblastí dosažitelnosti, do pravidla C a do férovosti startů).
  Model, rotace modelu a vzhled simulace nenačítá.*
- *Validace mapy: prvek mimo mapu, překryv s ložiskem, startem nebo jiným
  prvkem = chyba; průchod v masce užší než `MinPassageWidth` = varování.*
- *Prezentace: model se postaví na terén (6.5a), mlha ho kreslí jako terén
  (neprozkoumané = černé); zástupný model, pokud `.glb` chybí.*
- *Testovací mapa „Dračí kostra“ (zástupný model): kostra uprostřed,
  průchod pod žebry šířky 2–3 dlaždice, kolem krystaly dračího skla
  (tematicky). Testy: jednotky obcházejí kosti a projdou pod žebry;
  rotace masky; determinismus.*
- *Pravidla pro modely z Tripo (měřítko 1 dlaždice = 1 m, pivot, směr −Z,
  počet polygonů, LOD u velkých modelů) zapiš do CLAUDE.md.*

**T.2 Mapa z obrázků (převodník)**
Kontext: dokud není editor map (T.3), je nejrychlejší cesta k vlastní mapě
nakreslit ji v libovolném grafickém programu.
Zadání: *Nástroj `tools/MapFromImages`: z PNG vrstev vytvoří soubor mapy –
herní vrstva (barva = typ terénu), povrchy (barva = povrch ze
`surfaces.json`), výška (odstíny šedi = metry), ložiska, starty a terénní
prvky (barevné značky nebo doplňkový textový soubor). Převodní tabulka
barev v datech. Výstup projde validací mapy a vypíše zprávu (chyby,
varování, férovost startů, pravidlo C). Testy na malých obrázcích.*

**T.3 Editor map**
Zadání: *Editor map jako samostatná scéna hry (položka v hlavním menu):
malování typu terénu, povrchů a výšky štětcem, umisťování ložisek, startů
a terénních prvků (T.1) s otáčením, zrcadlení / otočení mapy pro férové
starty (2, 4, 8 hráčů), průběžná validace (chyby, varování, férovost,
pravidlo C) se zvýrazněním míst na mapě, zkušební spuštění mapy, uložení
a načtení. Zpět / znovu (undo / redo). Později sdílení map (Steam
Workshop) – zatím jen připravit formát (název, autor, počet hráčů,
náhled). Před začátkem předlož návrh rozsahu a pořadí.*

**T.4 Výškové úrovně ve hře (vyvýšená místa)**
Kontext: rozhodnuto 12/2026 – výška je zatím jen vzhled (6.5a). Herní
výška je pozdější rozhodnutí o designu.
Zadání: *Nejdřív se mnou proberte návrh (bez kódu): diskrétní úrovně
terénu odvozené z výšky, útesy (hrana mezi úrovněmi blokuje pohyb) a rampy,
vidění (jednotka dole nevidí na vyšší úroveň bez vlastní jednotky nahoře –
dopad na mlhu války), souboj (např. postih střelby do kopce), dopad na
hledání cesty, oblasti dosažitelnosti, flow fieldy, HPA* (7.0), hash,
uloženou hru a výkon. Teprve po schválení implementace s testy.*

**T.5 Ladění vzhledu výšky terénu**
Kontext: úkol 6.5a zavedl výšku terénu jen pro vzhled. Obrys skal je zblízka
schodovitý (kopíruje dlaždice), úzké skalní zdi jsou nižší než velké skály
(nemají místo na plný svah) a hodnoty v `terrain_looks.json` jsou PROVIZORNÍ.
Zadání: *Vylad vzhled terénu bez vlivu na simulaci:*
- *hladký obrys skal (jemnější maska než dlaždice – rozmazání / interpolace
  hranice, šum na okraji), přičemž svah musí dál ležet jen v neprůchozích
  dlaždicích,*
- *minimální výška úzkých skalních zdí (aby i zeď široká 1–2 dlaždice působila
  jako překážka),*
- *textury strmých svahů bez roztažení (triplanární mapování nebo textura podle
  sklonu), skála jiným povrchem než rovina,*
- *plynulejší břehy a přechod souš – mělčina – hluboká voda (barva vody podle
  skutečné hloubky dna),*
- *předvolby vzhledu terénu v datech (např. „hory“, „pahorkatina“, „rovina“),
  vybíratelné v mapě,*
- *úroveň detailu terénu (LOD) pro oddálenou kameru na mapě 512 × 512 a výš,*
- *ověření snímky obrazovky (před a po) a měření FPS na mapě 512 × 512.*

*Test: hash zápasu se po úpravách nezmění (simulace výšku nezná).*

---

## Pozdější fáze – Ekonomika (po prototypu)

Podklad: dokument „Ekonomika a ložiska“ a sekce „Ekonomika“ v CLAUDE.md.

**E.1 Zvěř a lov** (po úkolu 5.1)
Zadání: *Neutrální vlastník jednotek (zvěř nepatří žádnému hráči).
Zvěř ve skupinách 3–6 se pasivně pohybuje kolem místa vzniku a neobnovuje
se. Zabít ji může jakákoli jednotka; vznikne úlovek – neutrální ložisko 1×1
se 100 jídla, které vytěží stavitel kteréhokoli hráče. Úlovek se rozkládá
(každých 20 s −5 jídla, v datech) a při 0 zmizí. Pro mlhu války je zvěř
jednotka. Testy: zvěř se drží u místa vzniku; bojovník zabije zvíře,
jídlo získá jen stavitel; soupeřův stavitel vytěží můj úlovek; rozklad
a zmizení úlovku; zvěř v mlze není vidět; determinismus.*

**E.2 Zpracování oceli a dračího skla**
Zadání: *Specializované budovy (navrhnou se s rasami): stavitel nese rudu
/ surové dračí sklo (`yields`) do budovy, která je přijímá (`accepts`).
Budova má vlastní skladiště nezpracované suroviny (není v zásobě hráče),
každých 5 s (50 kroků) zpracuje dané množství v poměru 1:1 a výsledek
přičte hráči; vylepšení zvyšují množství a poměr. Plné skladiště:
stavitel hledá v okruhu dohledu jinou budovu, jinak čeká u skladiště
a hráč dostane upozornění. Zničením budovy se nezpracovaná surovina
ztratí. Testy pro všechna pravidla, determinismus, uložení.*

**E.3 Trh a obchod**
Zadání: *Obchod jen v budově trh. `TradeCommand`: prodej 100 zvolené
suroviny za bohatství, nebo koupě 100 suroviny za bohatství; bohatství
se samo neobchoduje. Každá surovina má v datech základní cenu za 100 kusů;
při prodeji se snižuje, při koupi zvyšuje o poplatek hráče. Poplatek je
vlastní každému hráči, roste s každým obchodem a bez obchodu klesá
na minimum (PROVIZORNÍ: 10 %, +5 bodů za obchod, max. 50 %, −1 bod
za 10 s). Ocel a dračí sklo jde obchodovat až po ekonomickém vylepšení
obchodu na trhu. Výpočty celočíselně. Testy: prodej a koupě podle
základní ceny a poplatku; růst a pokles poplatku; poplatky hráčů jsou
nezávislé; bez trhu (i po jeho zničení) obchod nejde; ocel a dračí sklo
bez vylepšení nejde; nedostatek surovin; determinismus, uložení.*

**E.4 Rybářská loď a přístav**
Zadání: *Přístav (budova na pobřeží – navázat na otevřenou otázku budov
na vodě) a rybářská loď (vodní těžař), která loví ryby i v hluboké vodě
a nosí je do přístavu. Po zavedení může generátor map dávat ryby
kamkoli do vody. Testy, determinismus.*

---

## Pozdější fáze – Multiplayer (po prototypu)

**M.1 Odchod a výpadek hráče**
Zadání: *Implementuj pravidla odchodu hráče podle CLAUDE.md
(„Odchod hráče z multiplayeru“): `PlayerLeftCommand`, prohra odcházejícího,
v 1v1 výhra zbývajícího a konec zápasu, v týmové hře převod jednotek,
budov a surovin na spoluhráče a konec zápasu po odchodu celého týmu.
Výpadek spojení: pozastavení s odpočtem 60 s a možnost návratu.
Testy pro 1v1, 2v2 i 4v4 včetně determinismu převodu jednotek.
Obrazovka konce zápasu s důvodem („Soupeř opustil hru“).*

**M.2 Převod front výroby a rozestavěných budov při odchodu hráče** (po M.1)
Kontext: úkol 4.4 zavedl fronty výroby s rezervovanou populací a zaplacenou
cenou, bod shromáždění a rozestavěné budovy. M.1 převádí jednotky, budovy
a suroviny odcházejícího hráče na spoluhráče; tento úkol určuje, co se stane
s rozpracovanou výrobou a stavbami.
Zadání: *Při `PlayerLeftCommand` v týmové hře:*
- *budovy se převedou na spoluhráče **i se svými frontami výroby** – položky
  pokračují ve výrobě, hotové jednotky patří novému vlastníkovi; vrácení
  surovin (zrušení, zničení budovy) jde novému vlastníkovi podle uložené
  zaplacené částky,*
- *rezervovaná populace front přejde na nového vlastníka spolu s populací
  převzatých jednotek; může překročit limit 200 – platí pravidlo z CLAUDE.md
  (hráč nemůže zařazovat novou výrobu, dokud pod limit neklesne); položky
  už zařazené ve převzatých frontách se dokončí,*
- *bod shromáždění převzatých budov zůstane zachovaný,*
- *rozestavěné budovy (i se zaplacenou cenou stavby) a stavitelé, kteří
  na nich pracují, přejdou na nového vlastníka; stavba pokračuje,*
- *odchod hráče v 1v1 (konec zápasu) fronty neřeší – zápas končí,*
- *vše deterministicky ve stejném kroku jako převod v M.1.*

*Testy: odcházející hráč má plné fronty ve dvou budovách – po převodu
pokračují a hotové jednotky patří spoluhráči; zrušení převzaté položky
vrátí zaplacenou částku spoluhráči; rezervovaná populace se přičte
a při překročení 200 nelze zařadit novou výrobu, ale převzaté položky
se dokončí; převzatá rozestavěná budova se dostaví; bod shromáždění
zůstane; ve 4v4 vše přejde na jednoho spoluhráče podle M.1;
determinismus a uložení těsně po převodu.*

---

## Pozdější fáze – Kampaň (po prototypu)

**K.1 Skripty misí**
Zadání: *Systém skriptů mise uvnitř simulace: cíle (hlavní, vedlejší),
spouštěče (oblast, čas, zničení jednotky, splnění cíle), akce (dialog,
posily, změna cíle, výhra/prohra). Stav skriptů je součást uloženého
stavu. Skripty jsou v datech mise, ne v kódu.*

**K.2 Postup kampaně**
Zadání: *Samostatný soubor postupu kampaně: dokončené mise, odemčené mise,
trvalí hrdinové a jejich úrovně/vybavení. Automatické uložení na začátku
mise a po splnění cíle. Synchronizace uložených her přes Steam Cloud.*

---

**Konec prototypu jádra:** dva hráči (nebo hráč proti hráči na jednom PC)
mohou těžit, stavět, vyrábět a bojovat, simulace je deterministická
a zvládne plný počet jednotek.
Další krok podle návrhu: lokální multiplayer (lockstep přes LAN).
