# Ekonomika a ložiska – návrhový dokument

Stav: 12/2026. Zdroj: dokument „Ekonomika a ložiska“ (Claude Docs).
Závazná pravidla pro kód jsou v `CLAUDE.md` (sekce „Ekonomika“
a „Ložiska surovin“). Tento dokument vysvětluje **proč** a obsahuje
podklady pro vyvažování. Při rozporu platí `CLAUDE.md`.

---

## 1. Tok ekonomiky

Surovinu na mapě vytěží stavitel a donese ji do skladu. Teprve tam se
přičte k zásobě hráče, ze které se platí stavby a jednotky.

1. **Ložisko** na mapě (strom, důl, lom…) má konečnou zásobu jedné suroviny.
2. **Stavitel** dojde k ložisku, těží a naplní svou nosnost.
3. Stavitel odnese náklad do nejbližšího **vlastního skladu**, který surovinu
   přijímá. V prototypu je to hlavní budova, později i specializované budovy.
4. Náklad se přičte k **zásobě hráče**. Stavitel se vrací k ložisku. Když je
   vyčerpané, hledá nejbližší ložisko stejné suroviny jen v okruhu svého
   dohledu (`sight_range`) od své aktuální pozice, podle znalosti týmu.
   Když žádné nenajde, nejdřív odnese náklad do skladu, pak čeká u skladu
   na další příkaz a hráč dostane hlášku.
5. Ze zásoby se platí **stavby, jednotky** a později vylepšení.

Hlavní páky vyvažování: zásoba ložisek, rychlost těžby, nosnost a hlavně
**vzdálenost ložiska od skladu** – čím delší cesta, tím menší příjem.

---

## 2. Suroviny a jejich ložiska

| Surovina | Ložisko | Velikost | Zásoba | Po vyčerpání | Povolený terén | Kde na mapě |
|---|---|---|---|---|---|---|
| Bohatství | zlatý důl – velký | 3×3 | 5 000 | zůstane (prázdný důl) | souš | 1 u každé základny, další na expanzích |
| Bohatství | zlatý důl – malý | 1×1 | 300 | zmizí | souš | podle mapy |
| Bohatství | naleziště perel | 1×1 | 100 | zmizí | jen mělká voda | podle mapy |
| Dřevo | strom | 1×1 | 100 | zmizí, otevře cestu | jen souš | počet a rozmístění určuje mapa |
| Kámen | kamenolom – velký | 3×3 | 2 000 | zůstane | souš | 1 u každé základny, další na expanzích |
| Kámen | kamenolom – malý | 1×1 | 300 | zmizí | souš | podle mapy |
| Ocel | železný důl – velký | 3×3 | 3 000 | zůstane | souš | 1 u každé základny, další na expanzích |
| Ocel | železný důl – malý | 1×1 | 300 | zmizí | souš | podle mapy |
| Dračí sklo | krystal dračího skla | 1×1 | 100 | zmizí | souš | 4–6 u každé základny, další na klíčových místech |
| Jídlo | keř s plody | 1×1 | 200 | zmizí | jen souš | 4–6 u každé základny, další na expanzích |
| Jídlo | ryby | 1×1 | 200 | zmizí | mělká nebo hluboká voda | podle mapy |

- **Pravidlo:** všechna ložiska 1×1 po vytěžení zmizí, ložiska 3×3 zůstanou.
- **Všechna ložiska blokují pohyb** pozemních, vodních i hybridních jednotek
  (ne létajících).
- **Povolený terén** je vlastnost typu ložiska (`allowed_terrain`). Validace
  mapy odmítne ložisko na jiném terénu, generátor ho tam nepoloží.
- **Perly a ryby** těží stavitel ze sousední dlaždice (souš nebo mělká voda;
  do mělké vody pozemní jednotka smí, jen pomaleji). Ryby uprostřed hluboké
  vody v prototypu nikdo nevyloví – generátor je dává jen k okraji. Později
  je bude lovit rybářská loď (s přístavem) nebo hybridní stavitel.

### Role surovin
- **Bohatství a dřevo:** základ všeho, potřebuje je každá jednotka i budova.
  Bohatství slouží i jako měna při obchodu.
- **Kámen:** hlavně budovy a opevnění.
- **Ocel:** silnější bojové jednotky, vylepšení zbraní a brnění.
- **Dračí sklo:** nejsilnější jednotky, hrdinové a magie. U základny ho je
  málo (4–6 × 100), další krystaly leží na klíčových místech, o která se bojuje.
- **Jídlo:** jen cena jednotek, žádná průběžná údržba armády.

### Sada surovin podle rasy
Každá rasa má vždy 6 surovin (`race.json`) a HUD má vždy 6 slotů.
V prototypu mají elfové i nemrtví stejnou sadu. U nemrtvých jídlo nedává
smysl – později ho nahradí jiná surovina. Vlastní ekonomické prvky ras
(včetně vlastních mechanik získávání jídla) se přidají při návrhu ras.

### Zvěř a lov (pozdější úkol E.1)
- Zvěř je **neutrální pasivní jednotka** ve skupinách po 3–6, pohybuje se
  kolem místa vzniku a neobnovuje se.
- Zabít ji může jakákoli jednotka; vznikne **úlovek** – neutrální ložisko 1×1
  se 100 jídla. Jídlo z úlovku získá jen stavitel, a to **kteréhokoli hráče**.
- Úlovek se **rozkládá**: každých 20 s (200 kroků) ztratí 5 jídla, při 0
  zmizí (nevytěžený vydrží asi 6 min 40 s). Hodnoty jsou v datech.
- Pro mlhu války se zvěř počítá jako jednotka (není známá od začátku).

---

## 3. Těžba a její parametry

| Kde | Parametr | Význam | Hodnota |
|---|---|---|---|
| stavitel | `gather_rate` | kolik vytěží za sekundu | 2 |
| stavitel | `carry_capacity` | kolik unese najednou | 10 |
| typ ložiska | `gather_multiplier` | násobič rychlosti podle suroviny | dřevo 80 %, dračí sklo 50 %, ostatní 100 % |
| typ ložiska | `max_workers` | kolik stavitelů těží současně | 1×1 → 1, 2×2 → 3, 3×3 → 5 |
| typ ložiska | `size`, `amount`, `on_depleted`, `allowed_terrain`, `yields` | viz sekce 2 | |
| sklad | `accepts` | které suroviny přijímá | hlavní budova: všechny |

- Stavitel těží ze dlaždice sousedící s ložiskem. Další stavitelé nad
  `max_workers` čekají, nebo jdou k jinému ložisku stejné suroviny.
- **Proč `max_workers`:** bez limitu by 50 stavitelů vytěžilo důl za pár
  sekund. Limit vytváří nasycení, takže se vyplatí expanze.
- Těžící stavitel je stojící jednotka: procházejícímu spojenci uhne
  a pokračuje v práci.
- Surovinu jde odevzdat **jen do vlastního skladu** (každý hráč má vlastní
  ekonomiku).

### Zpracování surovin (pozdější úkol E.2)
1. Stavitel vytěží **rudu** (železný důl) nebo **surové dračí sklo** (krystal).
2. Odnese ji do **specializované budovy** pro zpracování (navrhne se s rasami).
3. Budova má **vlastní skladiště** nezpracované suroviny – ta nepatří
   do zásoby hráče.
4. **Každých 5 s** (50 kroků) budova zpracuje dané množství.
5. Zpracovaná surovina se **přičte k zásobě hráče**.
6. Množství za cyklus i poměr přeměny zvyšují **ekonomická vylepšení**.

Rozhodnutí:
- **Plné skladiště:** stavitel v okruhu dohledu hledá jinou budovu, která
  surovinu přijme; jinak čeká u skladiště a hráč dostane upozornění.
- **Poměr přeměny:** na začátku 1:1, vylepšení ho zlepšují.
- **Zničení budovy:** nezpracovaná surovina v ní se ztratí.

Pro prototyp z toho plyne: ložisko v datech říká, **co stavitel nese**
(`yields`), a sklad, **co přijímá** (`accepts`). Zavedení zpracování pak
bude jen změna dat.

### Obchod se surovinami (pozdější úkol E.3)
- Obchoduje se **jen ve specializované budově (trh)**; bez trhu (i po jeho
  zničení) obchodovat nejde.
- Vždy po **pevné dávce 100 suroviny** a vždy **proti bohatství** (měna).
  - **Prodej:** 100 zvolené suroviny za bohatství.
  - **Koupě:** 100 zvolené suroviny za bohatství.
- Každá surovina má v datech **základní cenu** v bohatství za 100 kusů.
  Při prodeji se snižuje o poplatek, při koupi zvyšuje. Bohatství samo
  se neobchoduje.
- Obchodovat jde se **všemi surovinami**, ale s **ocelí a dračím sklem**
  až po ekonomickém vylepšení obchodu na trhu (brání rychlému nákupu
  silných surovin na začátku hry).
- **Poplatek je vlastní každému hráči**, roste s každým obchodem a bez
  obchodování klesá zpět na minimum.
- Návrh čísel (PROVIZORNÍ): začátek 10 %, +5 bodů za obchod, max. 50 %,
  −1 bod za každých 10 s bez obchodu. Příklad (základní cena dřeva 100):
  první prodej 100 dřeva = 90 bohatství, druhý hned po něm = 85; první
  koupě 100 dřeva = 110 bohatství.
- Obchod je příkaz (`TradeCommand`), počítá se celočíselně.

---

## 4. Přizpůsobení mapě a zápasu

Ložiska se nastavují ve třech vrstvách:

| Vrstva | Kdo ji nastavuje | Co určuje |
|---|---|---|
| 1. Typ ložiska | data hry (`/data/deposits.json`) | výchozí velikost, zásoba, rychlost těžby, `max_workers`, chování po vyčerpání |
| 2. Mapa | autor mapy / generátor | kde ložiska jsou, varianta (malé / velké), případně vlastní zásoba |
| 3. Nastavení zápasu | hráč v lobby | bohatost surovin a startovní suroviny |

### Varianty velikosti
Zlatý důl, kamenolom a železný důl mají malé a velké provedení:

| Varianta | Velikost | Zásoba | Stavitelů současně |
|---|---|---|---|
| malý | 1×1 | 300 | 1 |
| velký | 3×3 | zlatý důl 5 000, kamenolom 2 000, železný důl 3 000 | 5 |

### Nastavení zápasu
- **Bohatost surovin:** nízká 50 %, normální 100 %, vysoká 200 % (násobí
  zásobu všech ložisek při startu). Volba „nekonečné suroviny“ nebude –
  nedostatek se řeší obchodem.
- **Startovní suroviny (normální):** bohatství 200, dřevo 100, kámen 100,
  jídlo 100, ocel 0, dračí sklo 0. Nízké = 50 %, vysoké = 200 %
  (ocel a dračí sklo vždy 0).

| | Bohatství | Dřevo | Kámen | Jídlo |
|---|---|---|---|---|
| Nízké | 100 | 50 | 50 | 50 |
| Normální | 200 | 100 | 100 | 100 |
| Vysoké | 400 | 200 | 200 | 200 |

### Férové rozmístění
- Každý start má stejnou **startovní sadu**: 1 velký zlatý důl, les, 1 velký
  kamenolom, 1 velký železný důl, 4–6 krystalů dračího skla, 4–6 keřů.
- Validace porovná suroviny v okruhu 30 dlaždic kolem každého startu
  (po druzích) a při rozdílu nad 10 % ohlásí varování. Obě hodnoty jsou
  v datech.
- Krystaly mimo základny leží na klíčových místech stejně daleko od startů.
- **Pravidlo C a ložiska:** při kontrole šířky průchodů se počítají jen
  trvalá ložiska (3×3); stromy ne – les smí tvořit záměrně úzký průchod.

---

## 5. Výpočet příjmu pro vyvažování

Přibližný vzorec (bez obcházení překážek a čekání):

```
příjem za minutu = 60 × nosnost / ( nosnost / (gather_rate × násobič)
                                    + 2 × vzdálenost / rychlost )
```

Přesnější model (úkol 4.2, `tools/Benchmark gather`) je v `CLAUDE.md`.
Naměřeno pro elfího stavitele u velkého zlatého dolu:

| Vzdálenost od skladu | Model (4.2) | Naměřeno |
|---|---|---|
| 3 dlaždice | 93,3 / min | 96,8 / min |
| 6 dlaždic | 71,1 / min | 73,2 / min |
| 12 dlaždic | 48,2 / min | 49,2 / min |
| 20 dlaždic | 33,8 / min | 34,5 / min |

Co z toho plyne:
- Sklad blízko ložisek zhruba zdvojnásobí příjem oproti ložisku 20 dlaždic
  daleko – proto se staví sklady u vzdálených ložisek.
- Plně obsazený velký důl (5 stavitelů, 6 dlaždic) dá ~350 bohatství
  za minutu a zásobu 5 000 vytěží asi za 14–15 minut – to určuje,
  kdy hráč potřebuje expanzi.
- Nemrtvý stavitel je pomalejší (2,5 dlaždice/s), ale levnější; vyhovuje
  mu těžba u blízkých ložisek.

---

## 6. Stavba a výroba (rozhodnutí z úkolů 4.3 a 4.4)

- **Postup stavby:** kontrola místa (podle znalosti týmu) → stavitel jde
  na místo → nová kontrola po příchodu (podle skutečnosti) → odečtení
  surovin a zahájení. Když kontrola po příchodu neprojde (nepřítel na ploše,
  nová překážka, chybí suroviny), stavba se nezahájí, nic se neodečte,
  hráč dostane hlášku „Stavba nebyla zahájena“ a stavitel čeká na příkaz.
- **Víc stavitelů na stavbě:** nejvýš 5, klesající přínos 100 / 50 / 33 /
  25 / 20 % (5 stavitelů ≈ 2,28× rychleji). Počítá se celočíselně
  v jednotkách 1/60 kroku (60 / 30 / 20 / 15 / 12). Další stavitelé čekají
  u stavby a nastoupí, když se místo uvolní (nejbližší, shodu rozhodne
  `EntityId`).
- **Zrušení rozestavěné budovy:** vrátí se fixně 50 % ceny (zaokrouhleno
  dolů) od chvíle odečtení surovin.
- **Zrušení výroby ve frontě:** vrátí se 100 % surovin.
