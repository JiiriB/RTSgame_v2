# Herní data

Všechna čísla hry jsou tady – nikdy natvrdo v kódu. Data se načítají
a validují při startu (`GameDataLoader`); chyba zastaví start a vypíše
**všechny** problémy najednou.

Tabulku statistik všech jednotek a budov vypíše:

```
dotnet run --project tools/DataReport
```

## Pravidla zápisu

- Klíče jsou `snake_case`, id jen malá písmena `a–z`, číslice a `_`.
- **Žádná desetinná čísla** (`1.5`) – kvůli determinismu. Zlomek se píše
  jako text: `"3/10"`, `"-1/2"`. Celé číslo normálně: `7`.
- Časy jsou v **krocích simulace** (10 kroků = 1 sekunda).
- Vzdálenosti v **dlaždicích**, rychlosti v **dlaždicích za krok**.
- Neznámé pole je chyba (chrání před překlepy jako `max_hpp`).
- Přísný JSON: žádné komentáře, žádná čárka za posledním prvkem.

## Struktura

```
resources.json                 suroviny
combat.json                    typy útoku, typy brnění, násobitele
movement.json                  typy terénu, způsoby pohybu, násobitele rychlosti
deposits.json                  typy ložisek surovin, férovost startů
match.json                     volby nastavení zápasu (bohatost, startovní suroviny, limit populace)
surfaces.json                  povrchy terénu (JEN grafika, simulace je nečte)
terrain_looks.json             výška terénu (JEN grafika, simulace ji nečte)
maps/*.map                     mapy (formát viz maps/README.md)
abilities/<id>.json            schopnosti (formát viz abilities/README.md)
races/<rasa>/race.json         rasa
races/<rasa>/units/<id>.json   jednotky
races/<rasa>/buildings/<id>.json  budovy
```

Název souboru = `id`. Id jednotek a budov začíná rasou: `elves_archer`.

## resources.json

```json
{ "resources": [ { "id": "wood", "name": "Dřevo" } ] }
```
Pořadí v seznamu = pořadí zobrazení v HUD.

## combat.json

| Pole | Význam |
|---|---|
| `minimum_damage` | nejmenší poškození jednoho útoku |
| `construction_start_hp_percent` | úkol 5.1: životy budovy v okamžiku, kdy stavba zablokuje plochu (% z `max_hp`); dál rostou s průběhem stavby |
| `starting_mana_percent` | úkol 5.2: mana nové jednotky v % z `max_mana` (0–100), zaokrouhleno dolů na celé číslo; výchozí 50 |
| `chase.auto_distance_tiles` | úkol 5.1 (PROVIZORNÍ): jak daleko od hlídaného místa smí jednotka pronásledovat automaticky nalezený cíl |
| `chase.attack_move_distance_tiles` | úkol 5.3 (PROVIZORNÍ, nepovinné, výchozí 8): jak daleko smí jednotka při útoku za pohybu odejít od místa, kde nepřítele zpozorovala; pak cíl pustí a pokračuje k cíli rozkazu |
| `chase.repath_interval_ticks` | úkol 5.1: nejkratší odstup (v krocích) mezi přeplánováním cesty za pohyblivým cílem |
| `attack_types`, `armor_types` | seznamy `{ "id", "name" }` |
| `multipliers_percent` | `{ útok: { brnění: procenta } }`, musí být **úplná** |

Poškození (PROVIZORNÍ): `max(minimum_damage, damage × násobitel / 100 − armor)`.

## movement.json

| Pole | Význam |
|---|---|
| `terrain_types` | `{ "id", "name", "symbol" }` – `symbol` = znak v mapě (jeden viditelný ASCII, ne `[` `]`) |
| `movement_types` | `{ "id", "name", "uses_pathfinding" }` – `false` = letí přímo (air) |
| `speed_percent` | `{ pohyb: { terén: procenta } }`, musí být **úplná**; `0` = neprůchozí |
| `min_passage_width` | `{ "movement", "tiles" }` – pravidlo C: nejužší povolený průchod (užší = varování mapy) |
| `arrival.ring_extra_tiles` | rezerva okruhu příchodu (pravidlo 3.7) |
| `home_return` | `arriving_radius_tiles` = R z pravidla 4.8 (4.8b), `max_return_distance_tiles` = limit 4.8a |
| `group_yield.detect_ticks` | úkol 5.0 A: po kolika krocích vzájemného zablokování uhne jednotka téhož rozkazu s větší cenou cesty; `0` = vypnuto (jen měření) |
| `steering.lookahead_tiles` | úkol 5.0 B: jak daleko před sebou ve směru flow fieldu jednotka míří (zlomek, např. `"3/2"`); `0` = střed sousední dlaždice |
| `follow` | úkol 5.5 (PROVIZORNÍ): `distance_tiles` = u cíle následování zastaví (od okraje k okraji), `resume_tiles` = znovu vyrazí, až se cíl vzdálí víc (musí být větší než `distance_tiles`), `repath_interval_ticks` = nejkratší odstup přeplánování za pohybujícím se cílem |

Pořadí typů terénu = hodnota v mapě (max. 256 typů).

## surfaces.json

Jen pro prezentaci (splatmap shader, minimapa) – **není** součástí herních
dat, hráči ho nemusí mít stejný.

| Pole | Význam |
|---|---|
| `id`, `name` | povrch |
| `symbol` | znak v sekci `[visual.surface]` mapy |
| `color` | zástupná barva `#RRGGBB` |
| `textures` | `albedo` (povinná), `normal` (nepovinná), cesty `res://…` |

## terrain_looks.json

Jen pro prezentaci (úkol 6.5a), v metrech (1 dlaždice = 1 m), zlomky jako text.

| Pole | Význam |
|---|---|
| `water_level` | výška hladiny (záporná = pod souší) |
| `shallow_depth`, `deep_depth` | hloubka dna pod souší (kladná) |
| `rock_height`, `rock_noise` | výška neprůchozích dlaždic a plynulý náhodný přídavek 0 až tolik |
| `rock_slope_tiles` | na kolika dlaždicích od kraje skála vystoupá do plné výšky (větší = pozvolnější) |
| `fly_height` | výška letu letců |
| `max_slope_percent` | nejstrmější svah bez varování (100 = 45°) |

## deposits.json

`deposit_types` – seznam typů ložisek (CLAUDE.md, „Ložiska surovin“):

| Pole | Typ | Význam |
|---|---|---|
| `id`, `name` | text | id používá soubor mapy |
| `resource` | id | surovina, kterou ložisko obsahuje (hledání dalšího ložiska, férovost) |
| `yields` | id | surovina, kterou stavitel nese (v prototypu = `resource`; zpracování E.2) |
| `size` | `{ "width", "height" }` | velikost v dlaždicích |
| `amount` | celé ≥ 1 | výchozí zásoba (mapa ji smí přepsat) |
| `on_depleted` | `remove` / `remain` | po vyčerpání zmizí (1×1) / zůstane a blokuje (3×3) |
| `allowed_terrain` | `[id]` | terény z `movement.json`, na kterých smí ležet každá dlaždice ložiska |
| `max_workers` | celé | kolik stavitelů těží zároveň (1×1 → 1, 2×2 → 3, 3×3 → 5) |
| `gather_multiplier` | zlomek | násobič `gather_rate` stavitele (dřevo `"4/5"`, dračí sklo `"1/2"`) |
| `visual` | objekt | nepovinný vzhled jen pro prezentaci (úkol 6.1): `shape` (`box`/`capsule`/`cylinder`/`sphere`), `color` `#RRGGBB` – jako u jednotky |

`start_fairness` – kontrola férovosti startů při načtení mapy (varování):
`radius_tiles` (okruh kolem startu), `tolerance_percent` (povolený rozdíl).

## match.json

| Pole | Význam |
|---|---|
| `resource_richness` | volby `{ "id", "name", "percent" }` – násobí zásobu všech ložisek při startu |
| `starting_resources` | volby `{ "id", "name", "percent" }` – násobí `starting_resources` rasy |
| `default_resource_richness`, `default_starting_resources` | id výchozí volby |
| `population_limit` | limit populace jednoho hráče (součet `population` jeho jednotek), 200 |
| `max_builders_per_site` | kolik stavitelů staví na jedné budově současně (úkol 4.5), 5; další čekají u stavby. Nejvýš 6 – přínos k-tého stavitele je 60 / k jednotek práce |
| `production_queue_limit` | nejdelší fronta výroby jedné budovy včetně rozpracované položky (úkol 4.5), 5 |

Násobí se celočíselně a zaokrouhluje dolů (5 × 50 % = 2); zásoba ložiska
neklesne pod 1. Nekonečné suroviny záměrně nejsou.

## race.json

| Pole | Význam |
|---|---|
| `id`, `name`, `description` | id = název složky |
| `main_building` | hlavní budova – musí být sklad a vyrábět stavitele |
| `builder` | stavitel rasy (role `builder`) |
| `resources` | sada **přesně 6** surovin rasy v pořadí slotů HUD; ceny jednotek a budov rasy smí používat jen tyto suroviny |
| `starting_resources` | `{ surovina: počet }` při „normálních“ startovních surovinách – pro každou surovinu sady (i 0) |

## Jednotka (`units/<id>.json`)

| Pole | Typ | Význam |
|---|---|---|
| `id`, `race`, `name` | text | identita |
| `role` | `builder` / `melee` / `ranged` | |
| `cost` | `{ surovina: počet }` | cena výroby |
| `build_time` | kroky | doba výroby |
| `population` | celé ≥ 1 | zabraná populace |
| `max_hp` | celé ≥ 1 | životy |
| `hp_regen` | zlomek | regenerace za krok (může být 0) |
| `max_mana` | celé ≥ 0 | úkol 5.2: mana (jednotky bez magie 0); jednotka vzniká s `starting_mana_percent` (50 %) z `combat.json` |
| `mana_regen` | zlomek | úkol 5.2: doplňování many za krok (může být 0) |
| `armor`, `armor_type` | celé, id | brnění |
| `damage`, `damage_type` | celé, id | útok |
| `attack_style` | `melee` / `ranged` | úkol 5.1: styl útoku – spolu se způsobem pohybu určuje, na koho jednotka smí útočit (CLAUDE.md „Cíle útoku“) |
| `can_target_air`, `can_target_ground` | `true` / `false` | **nepovinné**: výjimka z pravidla „Cíle útoku“ |
| `attack_range` | zlomek | dosah v dlaždicích, měří se od okraje k okraji (vzdálenost středů minus kolizní poloměry; u budovy k nejbližšímu bodu jejího obdélníku); nejvýš `sight_range` |
| `attack_cooldown` | kroky | prodleva mezi útoky |
| `movement_type` | id | způsob pohybu z `movement.json` (`ground` / `naval` / `hybrid` / `air`) |
| `move_speed` | zlomek | dlaždice za krok |
| `collision_radius` | zlomek | poloměr v dlaždicích |
| `sight_range` | zlomek | dohled v dlaždicích |
| `abilities` | `[id]` | schopnosti z `abilities/` |
| `gather_rate` | zlomek | **jen builder**: surovin za krok |
| `carry_capacity` | celé | **jen builder**: nosnost |
| `can_build` | `[id]` | **jen builder**: budovy vlastní rasy |
| `can_gather` | `[id]` | **jen builder, nepovinné**: suroviny, které umí těžit; chybí / prázdné = všechny |
| `visual` | objekt | `shape` (`box`/`capsule`/`cylinder`/`sphere`), `color` `#RRGGBB`, nepovinně `scene` `res://…` |

## Budova (`buildings/<id>.json`)

| Pole | Typ | Význam |
|---|---|---|
| `id`, `race`, `name` | text | identita |
| `cost`, `build_time` | | cena a doba stavby |
| `max_hp`, `armor`, `armor_type` | | životy a brnění |
| `size` | `{ "width", "height" }` | velikost v dlaždicích |
| `produces` | `[id]` | vyráběné jednotky vlastní rasy (pořadí = tlačítka) |
| `allowed_terrain` | `[id]` | terény z `movement.json`, na kterých smí stát každá dlaždice budovy |
| `accepts` | `[id]` | suroviny, které budova přijímá jako sklad (prázdné = není sklad); hlavní budova musí být sklad |
| `population_provided` | celé, nepovinné | přidaná populace (výchozí 0) |
| `sight_range` | zlomek | dohled |
| `visual` | objekt | jako u jednotky |
