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

---

## Fáze 4 – Ekonomika a výroba

**4.1 Těžba**
Zadání: *Implementuj těžbu: stavitel jde k ložisku, těží, nese omezené
množství, odnese ho do hlavní budovy a vrátí se. Ložiska se vyčerpávají
podle `on_depleted` v CLAUDE.md: `remove` (strom zmizí a uvolní cestu),
`remain` (naleziště 3×3 zůstane a dál blokuje, těžit z něj nejde).
Testy: vykácením řady stromů se otevře nová cesta (tým těžícího ji zná
hned, nepřítel až když místo uvidí); vyčerpané naleziště dál blokuje
a stavitel z něj nic nezíská a najde si jiné ložisko stejné suroviny.
Těžící stavitel se chová jako stojící jednotka z úkolu 3.4: procházejícímu
spojenci uhne a pak pokračuje v těžbě (test: armáda projde řadou těžících
stavitelů a těžba pokračuje).*

**4.2 Stavba budov**
Zadání: *Implementuj stavbu kasáren stavitelem: kontrola místa, odečtení
surovin, průběh stavby v čase. Budova je dynamická překážka podle
„Mlha války a znalost týmu“: vlastní tým ji zná hned, nepřítel až
když ji uvidí (test: nepřátelská jednotka změní trasu až v dohledu
budovy; zničená budova v mlze zůstává ve znalosti nepřítele).
Stavba na místě, kde stojí vlastní nebo spojenecké jednotky: jednotky
z plochy budovy uhnou a jejich stanoviště se nahradí nejbližším volným
místem (nevracejí se do budovy). Nepřátelská jednotka na ploše stavbu
blokuje (stavba nejde zahájit).*

**4.3 Výroba jednotek**
Zadání: *Implementuj frontu výroby: hlavní budova vyrábí stavitele,
kasárna bojovníky a střelce. Kontrola surovin a limitu populace 200.*

---

## Fáze 5 – Souboj

**5.1 Útok a smrt**
Zadání: *Implementuj `AttackCommand`, automatické vyhledání cíle v dosahu,
boj zblízka i na dálku, cooldown, tabulku typů útoku a brnění, smrt jednotky
a zničení budovy. Konec hry, když hráč přijde o všechny budovy.
Dodrž pravidlo „Cíle útoku“ z CLAUDE.md: doplň všem jednotkám pole
`attack_style`, implementuj odvození, kdo může útočit na koho,
včetně výjimek `can_target_air` / `can_target_ground`. Pro testy přidej
dočasné testovací jednotky (letecká zblízka, letecká na dálku) jen
do testovacích dat. Testy pro všechny čtyři řádky tabulky.*

**5.2 Schopnosti**
Zadání: *Implementuj systém schopností podle CLAUDE.md: aktivní, pasivní
a aury složené z obecných efektů, cooldown a cena, `UseAbilityCommand`.
Přidej jednu ukázkovou schopnost pro každou rasu (PROVIZORNÍ) a testy.
Než začneš, zeptej se mě, jaké ukázkové schopnosti chci.*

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

---

## Fáze 6 – Zobrazení v Godotu

**6.1 Prezentace**
Zadání: *V Godotu zobraz stav simulace: terén z grafické vrstvy mapy
(prolínání povrchů přes splatmap shader se zástupnými texturami,
voda vlastním shaderem – mělká světlá, hluboká tmavá), jednotky jako
barevné válce/kostky podle rasy a typu (MultiMesh), budovy jako kvádry,
interpolace pozic mezi kroky. RTS kamera (posun, zoom).*

**6.2 Ovládání**
Zadání: *Výběr jednotek (klik, obdélník, Shift pro přidání), pravé tlačítko
= pohyb/útok/těžba podle cíle, příkaz stavby kasáren. Vše přes Commandy.*

**6.3 HUD – horní lišta surovin**
Zadání: *Lišta se všemi 6 surovinami hráče (ikona + množství) a populací
(aktuální / limit). Zástupné ikony stačí. Hodnoty se jen čtou ze stavu
simulace.*

**6.4 HUD – panel vybrané jednotky**
Zadání: *Spodní panel: u jedné vybrané jednotky portrét (zástupný),
název, pruh životů, brnění a jeho typ, poškození a jeho typ, dosah,
rychlost a ikony schopností s cooldownem; tooltip s popisem schopnosti.
U více vybraných jednotek mřížka ikon s pruhy životů, klik vybere jednu.
U budovy fronta výroby s tlačítky a průběhem.*

**6.5 HUD – minimapa**
Zadání: *Minimapa v rohu: terén, ložiska, jednotky a budovy barvou hráče,
mlha války z pohledu hráče, obdélník aktuálního pohledu kamery.
Klik levým = přesun kamery, pravým = příkaz pohybu. Obraz se aktualizuje
několikrát za sekundu z textury, ne každý snímek. Musí fungovat
i na mapě 512×512.*

**6.6 Hlavní menu a nastavení hry proti AI**
Zadání: *Hlavní menu jako samostatná scéna: Nová hra, Multiplayer
(zatím neaktivní, s popiskem „připravujeme“), Nastavení, Konec.
Obrazovka nové hry: výběr mapy, počtu hráčů, rasy a barvy každého
hráče, týmů a obtížnosti AI. Výsledkem je nastavení zápasu (seed, mapa,
hráči), ze kterého se spustí simulace – stejné nastavení později použije
multiplayer lobby i replay. Přechody mezi scénami s načítací obrazovkou.*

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

**7.1 Zátěžový test**
Zadání: *Headless benchmark: 8 hráčů × 200 populace v boji, na mapě
256×256 i 512×512. Změř průměrnou a maximální délku kroku simulace,
zvlášť i čas hledání cesty, a najdi úzká místa. Cíl: krok pod 20 ms.*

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
