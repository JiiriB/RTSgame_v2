# Schopnosti – formát

Systém schopností přinesl úkol 5.2. Konkrétní schopnosti ras navrhne
vývojář; zatím tu žádná schopnost není a jednotky mají `"abilities": []`.
Tři testovací schopnosti (Aura léčení, Vyhnutí, Magická střela) jsou jen
v testovacích datech (`src/Sim.Tests/Support/CombatWorld.cs`).

Každá schopnost je jeden soubor `<id>.json` (název souboru = `id`)
a skládá se z obecných **efektů**.

## Schopnost

| Pole | Typ | Význam |
|---|---|---|
| `id`, `name`, `description` | text | `description` = text tooltipu |
| `type` | `active` / `passive` / `aura` | aktivní = hráč ji použije příkazem (`UseAbilityCommand`); pasivní = trvale na nositeli; aura = trvale na spřátelených jednotkách v `range` |
| `cooldown` | kroky | prodleva mezi použitími (0 = žádná) |
| `mana_cost` | celé ≥ 0 | cena v maně sesílatele; musí být ≤ `max_mana` jednotky, která schopnost má |
| `cost` | `{ surovina: počet }` | cena v surovinách hráče (`{}` = zdarma) |
| `range` | zlomek | dosah v dlaždicích (aktivní: od okraje k okraji, nejvýš `sight_range` jednotky; aura: poloměr kolem středu nositele) |
| `effects` | seznam | aspoň jeden efekt |

Mana, suroviny a cooldown se odečtou **až při seslání** (jednotka mimo dosah
k cíli nejdřív dojde).

## Efekty

Na koho efekt působí, plyne z jeho druhu: `damage` a `debuff` na nepřátele,
`heal` a `buff` na spojence, `summon` u sesílatele, `evade` na nositele.

| `type` | Povinná pole | Nepovinná |
|---|---|---|
| `damage` | `amount`, `damage_type` (z `combat.json`) | `radius` |
| `heal` | `amount` | `radius`, `interval` (kroky – léčení se opakuje po dávkách) |
| `buff`, `debuff` | `stat`, `percent`, `duration` (kroky) | `radius` |
| `summon` | `unit` (id jednotky), `count`, `duration` (kroky, 0 = trvale) | |
| `evade` | `chance_percent` (1–100) – šance, že běžný útok mine | |

`stat`: `move_speed`, `damage`, `armor`, `attack_cooldown`, `hp_regen`.
`radius` = plošný účinek v dlaždicích, 0 (výchozí) = jeden cíl.

## Co simulace zatím umí

Formát je obecný, ale simulace (úkol 5.2) umí jen tyto kombinace.
Ostatní validace dat **odmítne** – schopnost, která by ve hře tiše nic
nedělala, je horší než chyba při startu.

| `type` | Efekty | Další podmínky |
|---|---|---|
| `active` | právě jeden `damage` bez `radius` | `range` > 0; cíl = nepřátelská jednotka, kterou tým vidí (i letec) |
| `aura` | právě jeden `heal` s `interval` ≥ 1, bez `radius` | `range` > 0; `cooldown`, `mana_cost` = 0, `cost` = `{}` |
| `passive` | právě jeden `evade` | `cooldown`, `mana_cost` = 0, `cost` = `{}` |

Dvě aury stejného druhu se nesčítají. Vyhnutí platí jen pro běžné útoky,
ne pro schopnosti.

## Ukázky (testovací schopnosti úkolu 5.2, nejsou ve hře)

```json
{
  "id": "test_healing_aura",
  "name": "Aura léčení",
  "description": "Spřátelené jednotky do 5 dlaždic dostávají 1 HP za sekundu.",
  "type": "aura",
  "cooldown": 0,
  "mana_cost": 0,
  "cost": {},
  "range": 5,
  "effects": [ { "type": "heal", "amount": 1, "interval": 10 } ]
}
```

```json
{
  "id": "test_evasion",
  "name": "Vyhnutí",
  "description": "20% šance, že běžný útok mine.",
  "type": "passive",
  "cooldown": 0,
  "mana_cost": 0,
  "cost": {},
  "range": 0,
  "effects": [ { "type": "evade", "chance_percent": 20 } ]
}
```

```json
{
  "id": "test_magic_missile",
  "name": "Magická střela",
  "description": "Zasáhne nepřátelskou jednotku za 40 magického poškození.",
  "type": "active",
  "cooldown": 50,
  "mana_cost": 30,
  "cost": {},
  "range": 6,
  "effects": [ { "type": "damage", "amount": 40, "damage_type": "magic" } ]
}
```
