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
name = Brody
width = 256          # 128 až 1024, nemusí se rovnat height
height = 256
players = 2          # 1 až 8 = počet řádků v [starts]

[starts]
# hráč x y           (hráči od 0, souřadnice v dlaždicích)
0 40 48
1 215 207

[deposits]
# typ x y            (typ z data/deposits.json, x y = levý horní roh)
tree 58 56
gold_mine 70 40

[terrain]
................##~~WW~~...    ← height řádků po width znacích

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
- **Ložiska:** typ (`data/deposits.json`) určuje surovinu, velikost
  v dlaždicích (strom 1×1, důl 2×2, žilka dračího skla 3×3), počáteční
  zásobu a chování po vyčerpání. Ložisko blokuje všechny své dlaždice
  pro pozemní, vodní i hybridní jednotky. Počáteční ložiska mapy znají
  všechny týmy od začátku (úkol 3.6).
- V mřížkách **nejsou komentáře** (`#` je tam skála); prázdné řádky se ignorují.
- Konce řádků LF i CRLF, kódování UTF-8.

## Validace

Chyba zastaví načtení a hláška má tvar `soubor:řádek: popis`:
velikost mimo 128–1024, špatná délka či počet řádků mřížky, neznámý znak
terénu, neznámý typ ložiska, ložisko nebo start mimo mapu, ložisko
přesahující mapu, překrývající se ložiska, ložisko na startovní dlaždici, chybějící / duplicitní / neznámá sekce, překlep v klíči hlavičky.
