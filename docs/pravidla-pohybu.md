# Pravidla pohybu jednotek – návrhový dokument

Stav: 12/2026 (po úkolech 3.1–3.6 a 4.1–4.3). Zdroj: dokument „Pravidla
pohybu jednotek“ (Claude Docs). Závazná pravidla pro kód jsou v `CLAUDE.md`
(sekce „Terén a způsoby pohybu“, „Mlha války a znalost týmu“, „Pohyb“
a „Cílová místa a příchod skupiny“). Tento dokument je souhrn s čísly
pravidel, na která se odkazují úkoly. Při rozporu platí `CLAUDE.md`.

---

## 1. Základ a terén

- **1.1 Takt:** 10 kroků/s nezávisle na FPS; rychlost v dlaždicích za krok.
  Prezentace mezi kroky jen interpoluje.
- **1.2 Čísla:** jen fixed-point (1 dlaždice = 1024), žádný `float`.
  Jednotky se zpracovávají v pořadí podle `EntityId`.
- **1.3 Rychlost podle terénu** (`movement.json`), násobí se každý krok podle
  dlaždice, na které jednotka stojí:

| Pohyb \ Terén | Souš | Mělká voda | Hluboká voda | Neprůchozí |
|---|---|---|---|---|
| Pozemní | 100 % | 50 % | – | – |
| Vodní | – | 100 % | 100 % | – |
| Hybridní | 100 % | 100 % | 100 % | – |
| Létající | 100 % | 100 % | 100 % | 100 % |

- **1.4 Co blokuje (kromě létajících):** neprůchozí terén, budovy, všechna
  ložiska surovin.
- **1.5 Ložiska:** 1×1 po vytěžení zmizí a uvolní cestu, 3×3 zůstanou
  a dál blokují.
- **1.6 Létající jednotky:** letí přímo, vlastní vrstva kolizí.
- **1.7 Kolize s terénem:** jednotka je vůči terénu bod; pohyb se dělí
  na dílčí kroky po ½ dlaždice, u zdi jednotka klouže a nikdy neuvízne
  ve skále. (Velké jednotky později jako kruh – úkoly P.2, P.3.)

## 2. Hledání cesty

- **2.1 Volba algoritmu:** skupina pod 8 jednotek → A* pro každou jednotku;
  od 8 jednotek → jeden flow field; létající letí přímo. (Práh 8 je
  PROVIZORNÍ, doladí se měřením.)
- **2.2 Vážený graf:** cena dlaždice = 1 / násobitel rychlosti; brod se zvolí,
  jen když je rychlejší než objížďka.
- **2.3 Zákaz řezání rohů:** šikmý krok jen při volných obou rohových dlaždicích.
- **2.4 Determinismus:** vlastní halda s úplným pořadím (f, h, index).
- **2.5 Nedosažitelný cíl:** jednotka jde na nejbližší dosažitelnou dlaždici.
  Oblasti dosažitelnosti jen ze statického terénu; odříznutí budovami
  a ložisky řeší A*.
- **2.6 Flow field s předčasným ukončením:** výpočet skončí po dosažení všech
  jednotek skupiny (s dokončením dlaždic stejné ceny); jednotka mimo
  spočítanou oblast přejde na záložní A*.
- **2.7 Znalost týmu:** tým sdílí výhled i znalost; statický terén zná
  od začátku, budovy a ložiska v mlze jen v naposledy viděném stavu.
  Flow fieldy jsou po týmech.
- **2.8 Změna znalosti:** cestu znovu hledají jen jednotky, jejichž trasa
  vede přes změněné dlaždice.
- **2.9 Uložená hra:** cesta A* je součást stavu; flow field, prostorová
  mřížka a cache se po načtení přepočítají a dají stejný výsledek.
- **2.10 Vyhlazení cesty:** jednotka přeskočí bod cesty, když může jít rovnou
  na další (string pulling).
- **Otevřené:** nejhorší případ (8 hráčů útočí přes celou mapu, ~440 ms)
  rozpočet 20 ms nesplňuje → sektory (HPA*), úkol před zátěžovým testem 7.1.

## 3. Rozkaz, krok pohybu a cílová místa

- **3.1 Rozkaz:** `MoveCommand` nese seznam jednotek; seřadí se podle ID
  a rozdělí podle způsobu pohybu. Všechny sdílejí `MoveOrderId`
  (přiděluje se deterministicky v pořadí zpracování příkazů).
- **3.2 Cílová místa určují, KDE jednotka skončí:** šestiúhelníková mřížka
  kolem cíle, každá jednotka vlastní místo; základ pro formace.
- **3.3 Pravidlo příchodu určuje, KDY se jednotka zastaví,** pokud své místo
  nemůže dosáhnout: dotyk s dorazivším spojencem uvnitř poloměru shluku
  (roste s √(počet dorazivších), koeficient 60 %).
- **3.4 Fáze kroku pohybu:** (1) prostorová mřížka, (2) řízení na sousední
  dlaždici cesty, (3) odpuzování – nejdřív se spočítají všechny posuny,
  pak se provedou (Jacobi, „energie“ = součet druhých mocnin hloubek
  překryvu), (4) úklid nepoužívaných skupin.
- **3.5 Ořezání kroku:** krok se ořízne o terén (s klouzáním) a o ostatní
  jednotky; odpuzování smí překryv jen zmenšovat.
- **3.6 Dvě fáze pohybu:** během cesty bez cílových míst, jen po trase.
- **3.7 Místo až u cíle:** přidělí se při vstupu do okruhu příchodu.
- **3.8 Plnit od středu:** kdo vstoupí dřív, dostane nejbližší volné místo
  ke středu, a to na straně, odkud přichází (výběr „elipsou“). Shodu
  rozhoduje `EntityId`.
- **3.9 Pravidlo 3.3 jako záloha:** místo obsazené / zablokované / nově
  nedosažitelné → zastavení u dorazivšího spojence, nové místo = pozice.
  Tolerance: 200 % ideálního poloměru shluku.
- **3.10 Jen dosažitelná místa** (podle znalosti týmu), rozestup podle
  kolizního poloměru.
- **3.11 Zástup v úzkém průchodu:** v chodbě široké nejvýš 2 dlaždice
  se jednotky téhož rozkazu nepředbíhají bokem.
- **3.12 Rozbití vzájemného čekání (úkol 3.6):** když na sebe dvě jednotky
  ve frontě čekají déle než 10 s (`MutualQueueBreakTicks` = 100 kroků),
  čeká dál jen ta s vyšším `EntityId`. (Fyzické zablokování v lomeném
  průchodu šířky 2 tím vyřešené není – úkol 5.0, dříve 3.8.)

## 4. Interakce jednotek

| Dvojice | Stojící jednotka | Jdoucí jednotka |
|---|---|---|
| Spojenci a vlastní | uhne šikmo stranou, pak se vrátí | projde |
| Nepřátelé | nehne se, blokuje | ořízne se o nepřítele, tlačí dál |
| Obě stojí / obě jdou | symetrické odpuzování | čelní střet (4.6) |

**Uhýbání spojenců**
- **4.1** Stojící jednotka uhne procházejícímu spojenci šikmo stranou.
- **4.2** Zapamatuje si stanoviště; uhýbání se šíří řetězem.
- **4.3** Po průchodu se vrátí přesně na stanoviště (malý přechodný překryv
  povolen).

**Blokování nepřáteli**
- **4.4** Pohyb se o nepřítele ořízne jako o terén; stojící nepřítel se
  nehne. Platí i pro dvě jdoucí nepřátelské skupiny.
- **4.5** Zablokované jednotky tlačí dál, rozkaz zůstává aktivní.
- **4.5a** `MoveCommand` nikdy neútočí. Útok za pohybu řeší
  `AttackMoveCommand` (úkol 5.3).

**Čelní střet – pravidlo B**
- **4.6** Dvě jdoucí skupiny téhož týmu proti sobě: přednost má dřívější
  rozkaz (nižší `MoveOrderId`).
- **4.7** Kdo dává přednost, uhne, couvne (i celá skupina řetězem) nebo
  proklouzne; couvání přes celou chodbu je přijatelné.
- **4.7a** Ustupuje celá skupina najednou, ne jen jednotky v kontaktu.
- **4.7b** Když není místo na celý krok, couvá se po ½, ¼ … kroku.

**Návrat na stanoviště**
- **4.8 Průchod vs. příchod:** vrací se, jen když ji odsunul spojenec, který
  prochází (cíl dál než R). Odsunul-li ji spojenec, který přichází, nevrací
  se; nové stanoviště = aktuální pozice.
- **4.8a** Odsunutá o víc než 30 dlaždic se nevrací (v datech).
- **4.8b** R = 1 dlaždice (`arriving_radius_tiles`): při větším R se střed
  shluku vyprázdnil, při R = 0 se dav nikdy neustálil.
- **4.9 Pojistka návratu:** 10 s zablokované cesty domů → stanoviště =
  aktuální pozice (volná chůze limit neubírá).
- **4.9a Tvrdý strop 2 minuty** na čekání kvůli spojencům: uhnutá jednotka
  → stanoviště = pozice; jednotka, která 2 min dává přednost a nepřiblížila
  se → vzdá rozkaz. Netýká se zablokování nepřítelem.

**Překryv**
- **4.10** Trvalý překryv je zakázaný (ochrana proti hustým shlukům).
- **4.11** Povolen jen krátký malý přechodný překryv. Dočasně (DLUH, úkol
  3.7) max. ⅝ dlaždice po max. 90 kroků; cíl ⅛ dlaždice.

## 5. Mapy a ochrana proti zneužití

- **5.1 Pravidlo C:** průchody nejméně 2 dlaždice (`min_passage_width`);
  užší = varování. Počítají se jen trvalá ložiska (3×3), stromy ne.
- **5.2 Generátor map:** při varování skončí chybou.
- **5.3 Test hustoty:** kapacita dlaždice přísná; hloubka a délka překryvu
  dočasně podle 4.11; ustálení do 2 000 kroků.
- **5.4 Herní protiváha shluků:** plošné poškození (budoucí schopnosti).

**Přijatá omezení:** v chodbě šířky 2 pozdější skupina po 5 couvne asi
o 4 dlaždice (vyřeší jízdní pruhy P.4); v plně zaplněné chodbě se spojenci
tlačení za limit 30 dlaždic nevracejí.

## 6. Navazující systémy a plánované úkoly

- **Těžba:** těžící stavitel uhne spojenci a pokračuje v práci.
- **Stavba:** jednotky z plochy nové budovy uhnou a dostanou nejbližší volné
  místo; nepřítel na ploše stavbu zablokuje.
- **Neplatné stanoviště:** nahradí se nejbližším volným místem.

| Úkol | Co přinese |
|---|---|
| 3.7 Návrat v hustém davu | překryv zpět na ⅛ dlaždice (rezervace stanoviště) |
| 5.0 (dříve 3.8) Uváznutí v lomeném průchodu šířky 2 | oprava zaseknutí davu v „esíčku“ |
| Sektory (HPA*) | nejhorší případ hledání cesty pod rozpočet |
| P.1 Formace | řada, klín, čtverec; místa ve formaci = stanoviště |
| P.2 Kolize velkých jednotek | velká jednotka je vůči terénu kruh |
| P.3 Hledání cesty podle velikosti | obr obejde úzký průsmyk |
| P.4 Jízdní pruhy | protijdoucí skupiny se minou bez couvání |
| Drž pozici (nápad) | režim, ve kterém jednotka neuhýbá |
