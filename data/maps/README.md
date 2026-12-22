# Mapy

Textové soubory `*.map` – co znak, to dlaždice, takže je jde číst, porovnávat
v gitu a generovat skripty.

| Soubor | Rozměr | Hráči | Popis |
|---|---|---|---|
| `test_2p_256.map` | 256 × 256 | 2 | „Brody“ – řeka se dvěma brody, jezero s ostrovem, bodová symetrie |
| `test_8p_512.map` | 512 × 512 | 8 | „Kruh“ – starty na kružnici, hřbety s průchody, mělký příkop, jezero s ostrovem |

Obě mapy generuje nástroj `tools/MapGenerator` (neupravuj je ručně, uprav
generátor a spusť ho znovu):

```
dotnet run --project tools/MapGenerator
```

Generátor mapy po zápisu hned načte zpět stejným kódem jako hra, takže
rozbitá mapa skončí chybou.

## Formát

```
# komentář (jen mimo mřížky)
[map]
version = 2          # nepovinné; chybí = 1 (starší mapa bez výšky)
name = Brody
width = 256          # 128 až 1024, nemusí se rovnat height
height = 256
players = 2          # 1 až 8 = počet řádků v [starts]

[starts]
# hráč x y           (hráči od 0, souřadnice v dlaždicích)
0 40 48
1 215 207

[deposits]
# typ x y [zásoba]   (typ z data/deposits.json, x y = levý horní roh)
tree 58 56
gold_mine_large 70 40
gold_mine_small 90 44 450   ← nepovinná 4. hodnota přepíše zásobu typu

[terrain]
................##~~WW~~...    ← height řádků po width znacích

[visual.height]                ← nepovinné; výšky ROHŮ dlaždic v cm
0*60 2 5 9 14 9 5 2 0*190      ← height + 1 řádků po width + 1 hodnotách

[visual.surface]
gggggggggggggggrrsssmmss...    ← stejné rozměry
```

- **Souřadnice:** první řádek mřížky je `y = 0`, první znak řádku `x = 0`.
- **Herní vrstva** (`[map]`, `[starts]`, `[deposits]`, `[terrain]`) – čte ji simulace.
  Znaky terénu jsou v `data/movement.json`:
  `.` souš, `#` neprůchozí, `~` mělká voda, `W` hluboká voda.
- **Grafická vrstva** = každá sekce začínající `visual.`. Simulace ji **přeskočí
  bez čtení** – není ve stavu, v hashi ani v uložené hře, změna vzhledu
  nemůže způsobit desync. Čte ji jen prezentace (`MapSurfaceLoader`).
  Znaky povrchů jsou v `data/surfaces.json`:
  `g` tráva, `s` poušť, `d` hlína, `n` sníh, `r` kamení, `m` bahno.
  Další grafické sekce (např. `[visual.decorations]`) jde přidat bez změny simulace.
- **Výška** (`[visual.height]`, jen vzhled): celá čísla v cm oddělená mezerou,
  `hodnota*počet` = opakování. Voda a skály se sem NEKRESLÍ – dno a útesy dopočítá
  prezentace podle `[terrain]` a `data/terrain_looks.json`. Svah průchozí dlaždice nad
  `max_slope_percent` (u vody výška rohu nad 0) ohlásí varování.
- **Ložiska:** typ (`data/deposits.json`) určuje surovinu, velikost
  v dlaždicích (strom, keř, krystal, malé doly 1×1; velké doly a lomy 3×3),
  výchozí zásobu (mapa ji smí přepsat 4. hodnotou), povolený terén
  a chování po vyčerpání. Zásoba z mapy se při startu ještě vynásobí
  bohatostí surovin z nastavení zápasu (`data/match.json`). Ložisko blokuje všechny své dlaždice
  pro pozemní, vodní i hybridní jednotky. Počáteční ložiska mapy znají
  všechny týmy od začátku (úkol 3.6).
- V mřížkách **nejsou komentáře** (`#` je tam skála); prázdné řádky se ignorují.
- Konce řádků LF i CRLF, kódování UTF-8.

## Validace

Chyba zastaví načtení a hláška má tvar `soubor:řádek: popis`:
velikost mimo 128–1024, špatná délka či počet řádků mřížky, neznámý znak
terénu, neznámý typ ložiska, ložisko nebo start mimo mapu, ložisko
přesahující mapu, překrývající se ložiska, ložisko na startovní dlaždici,
ložisko na nepovoleném terénu (`allowed_terrain` – strom ve vodě, perly
na souši…), zásoba mimo 1–1 000 000, chybějící / duplicitní / neznámá sekce,
překlep v klíči hlavičky.

**Varování** (mapa se načte, ale autor by je měl opravit; `Map.Warnings`):

- **Úzký průchod (pravidlo C):** pozemní průchod užší než `min_passage_width`
  z `movement.json`. Překážkou je neprůchozí terén a jen **trvalá** ložiska
  (`on_depleted: remain`, tj. 3×3) – stromy a další ložiska 1×1 zmizí,
  les tedy smí tvořit úzký průchod záměrně.
- **Nerovné starty (férovost):** pro každou surovinu se sečte zásoba ložisek,
  jejichž střed leží do `start_fairness.radius_tiles` od startu
  (`deposits.json`). Liší-li se nejbohatší a nejchudší start o víc než
  `tolerance_percent` % zásoby nejbohatšího, mapa dostane varování.
  Porovnává se po surovinách – chybějící zlatý důl nevyváží pět stromů navíc.
