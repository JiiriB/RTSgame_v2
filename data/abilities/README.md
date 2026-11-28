# Schopnosti – formát

PROVIZORNÍ: konkrétní schopnosti ras se navrhnou v úkolu 5.2.
Zatím tu žádná schopnost není; jednotky mají `"abilities": []`.

Každá schopnost je jeden soubor `<id>.json` (název souboru = `id`)
a skládá se z obecných **efektů**.

## Schopnost

| Pole | Typ | Význam |
|---|---|---|
| `id`, `name`, `description` | text | `description` = text tooltipu |
| `type` | `active` / `passive` / `aura` | aktivní = hráč ji použije příkazem; pasivní = trvale na nositeli; aura = trvale na jednotkách v `range` |
| `cooldown` | kroky | prodleva mezi použitími (0 = žádná) |
| `cost` | `{ surovina: počet }` | cena použití (`{}` = zdarma) |
| `range` | zlomek | dosah v dlaždicích (u aury poloměr; 0 = na sebe) |
| `effects` | seznam | aspoň jeden efekt |

## Efekty

Na koho efekt působí, plyne z jeho druhu: `damage` a `debuff` na nepřátele,
`heal` a `buff` na spojence, `summon` u sesílatele.

| `type` | Povinná pole | Nepovinná |
|---|---|---|
| `damage` | `amount`, `damage_type` (z `combat.json`) | `radius` |
| `heal` | `amount` | `radius` |
| `buff`, `debuff` | `stat`, `percent`, `duration` (kroky) | `radius` |
| `summon` | `unit` (id jednotky), `count`, `duration` (kroky, 0 = trvale) | |

`stat`: `move_speed`, `damage`, `armor`, `attack_cooldown`, `hp_regen`.
`radius` = plošný účinek v dlaždicích, 0 (výchozí) = jeden cíl.

## Ukázka (jen příklad formátu, není ve hře)

```json
{
  "id": "example_war_cry",
  "name": "Válečný pokřik",
  "description": "Spojenci v okolí na 10 s zrychlí útoky o 20 %.",
  "type": "active",
  "cooldown": 300,
  "cost": { "food": 10 },
  "range": 0,
  "effects": [
    { "type": "buff", "stat": "attack_cooldown", "percent": 20, "duration": 100, "radius": 6 }
  ]
}
```
