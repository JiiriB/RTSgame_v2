using System;
using System.Collections.Generic;
using Rts.Sim.Core;

namespace Rts.Sim.Data
{
    /// <summary>
    /// Druhá fáze validace: kontrola ODKAZŮ mezi soubory (cena odkazuje
    /// na existující surovinu, kasárna vyrábějí existující jednotky vlastní
    /// rasy, typ brnění je v combat.json…).
    /// </summary>
    /// <remarks>
    /// Proč zvlášť od čtení souborů: když je chyba už v jednotlivém souboru
    /// (např. rozbitý combat.json), kontrola odkazů by vyrobila lavinu
    /// navazujících chyb („neznámý typ brnění“ u každé jednotky), ve které
    /// by se skutečná příčina ztratila. Proto běží až po bezchybné první fázi.
    /// </remarks>
    internal static class GameDataValidator
    {
        /// <summary>Ověří všechny odkazy; chyby zapíše do <paramref name="errors"/>.</summary>
        public static void Validate(
            IReadOnlyList<ResourceDef> resources,
            CombatRules combat,
            MovementRules movement,
            IReadOnlyList<DepositTypeDef> depositTypes,
            IReadOnlyList<RaceDef> races,
            IReadOnlyList<UnitDef> units,
            IReadOnlyList<BuildingDef> buildings,
            IReadOnlyList<AbilityDef> abilities,
            DataErrorList errors)
        {
            var resourceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ResourceDef resource in resources)
            {
                if (!resourceIds.Add(resource.Id))
                {
                    errors.Add(GameDataLoader.ResourcesFile, "surovina \"" + resource.Id + "\" je uvedena dvakrát.");
                }
            }

            // Typy ložisek: jedinečné id, existující suroviny a terény.
            var depositIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (DepositTypeDef type in depositTypes)
            {
                if (!depositIds.Add(type.Id))
                {
                    errors.Add(GameDataLoader.DepositsFile, "typ ložiska \"" + type.Id + "\" je uveden dvakrát.");
                }

                if (!resourceIds.Contains(type.ResourceId))
                {
                    errors.Add(GameDataLoader.DepositsFile, "ložisko \"" + type.Id + "\": resource: neznámá surovina \"" + type.ResourceId + "\".");
                }

                if (!resourceIds.Contains(type.Yields))
                {
                    errors.Add(GameDataLoader.DepositsFile, "ložisko \"" + type.Id + "\": yields: neznámá surovina \"" + type.Yields + "\".");
                }

                foreach (string terrainId in type.AllowedTerrain)
                {
                    if (movement.IndexOfTerrain(terrainId) < 0)
                    {
                        errors.Add(GameDataLoader.DepositsFile, "ložisko \"" + type.Id + "\": allowed_terrain: neznámý terén \"" + terrainId + "\" (viz " + GameDataLoader.MovementFile + ").");
                    }
                }
            }

            // Id jednotek, budov a schopností jsou v jednom společném prostoru:
            // „elves_barracks“ nesmí být zároveň jednotka i budova.
            var unitsById = new Dictionary<string, UnitDef>(StringComparer.Ordinal);
            var buildingsById = new Dictionary<string, BuildingDef>(StringComparer.Ordinal);
            var abilitiesById = new Dictionary<string, AbilityDef>(StringComparer.Ordinal);
            var allIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (UnitDef unit in units)
            {
                CheckUnique(allIds, unit.Id, unit.SourceFile, errors);
                unitsById[unit.Id] = unit;
            }

            foreach (BuildingDef building in buildings)
            {
                CheckUnique(allIds, building.Id, building.SourceFile, errors);
                buildingsById[building.Id] = building;
            }

            foreach (AbilityDef ability in abilities)
            {
                CheckUnique(allIds, ability.Id, ability.SourceFile, errors);
                abilitiesById[ability.Id] = ability;
            }

            foreach (UnitDef unit in units)
            {
                CheckCost(unit.Cost, resourceIds, unit.SourceFile, errors);
                CheckArmorType(combat, unit.ArmorType, unit.SourceFile, errors);
                CheckAttackType(combat, unit.DamageType, unit.SourceFile, "damage_type", errors);

                // Mlha války (CLAUDE.md): dohled musí být větší než kolizní poloměr –
                // jednotka pak vždy uvidí překážku dřív, než do ní narazí, a stihne
                // přeplánovat trasu podle nové znalosti.
                if (unit.SightRange <= unit.CollisionRadius)
                {
                    errors.Add(unit.SourceFile, "sight_range musí být větší než collision_radius.");
                }

                // Souboj (úkol 5.1): jednotka smí útočit jen na to, co její tým vidí.
                // Dostřel větší než dohled by znamenal cíle v dostřelu, které jednotka
                // sama nevidí – útok by pak prozrazoval, co je v mlze.
                if (unit.AttackRange > unit.SightRange)
                {
                    errors.Add(unit.SourceFile, "attack_range nesmí být větší než sight_range.");
                }

                if (movement.IndexOfMovement(unit.MovementType) < 0)
                {
                    errors.Add(unit.SourceFile, "movement_type: neznámý způsob pohybu \"" + unit.MovementType + "\" (viz " + GameDataLoader.MovementFile + ").");
                }

                foreach (string abilityId in unit.Abilities)
                {
                    if (!abilitiesById.TryGetValue(abilityId, out AbilityDef? ability))
                    {
                        errors.Add(unit.SourceFile, "abilities: neznámá schopnost \"" + abilityId + "\".");
                    }
                    else
                    {
                        ValidateUnitAbility(unit, ability, errors);
                    }
                }

                foreach (string resourceId in unit.CanGather)
                {
                    if (!resourceIds.Contains(resourceId))
                    {
                        errors.Add(unit.SourceFile, "can_gather: neznámá surovina \"" + resourceId + "\".");
                    }
                }

                foreach (string buildingId in unit.CanBuild)
                {
                    if (!buildingsById.TryGetValue(buildingId, out BuildingDef? building))
                    {
                        errors.Add(unit.SourceFile, "can_build: neznámá budova \"" + buildingId + "\".");
                    }
                    else if (building.Race != unit.Race)
                    {
                        errors.Add(unit.SourceFile, "can_build: budova \"" + buildingId + "\" patří jiné rase.");
                    }
                }
            }

            foreach (BuildingDef building in buildings)
            {
                CheckCost(building.Cost, resourceIds, building.SourceFile, errors);
                CheckArmorType(combat, building.ArmorType, building.SourceFile, errors);

                foreach (string terrainId in building.AllowedTerrain)
                {
                    if (movement.IndexOfTerrain(terrainId) < 0)
                    {
                        errors.Add(building.SourceFile, "allowed_terrain: neznámý terén \"" + terrainId + "\" (viz " + GameDataLoader.MovementFile + ").");
                    }
                }

                foreach (string unitId in building.Produces)
                {
                    if (!unitsById.TryGetValue(unitId, out UnitDef? unit))
                    {
                        errors.Add(building.SourceFile, "produces: neznámá jednotka \"" + unitId + "\".");
                    }
                    else if (unit.Race != building.Race)
                    {
                        errors.Add(building.SourceFile, "produces: jednotka \"" + unitId + "\" patří jiné rase.");
                    }
                }
            }

            foreach (AbilityDef ability in abilities)
            {
                CheckCost(ability.Cost, resourceIds, ability.SourceFile, errors);
                ValidateSupportedAbility(ability, errors);
                foreach (AbilityEffectDef effect in ability.Effects)
                {
                    if (effect.DamageType != null)
                    {
                        CheckAttackType(combat, effect.DamageType, ability.SourceFile, "effects: damage_type", errors);
                    }

                    if (effect.SummonUnit != null && !unitsById.ContainsKey(effect.SummonUnit))
                    {
                        errors.Add(ability.SourceFile, "effects: unit: neznámá jednotka \"" + effect.SummonUnit + "\".");
                    }
                }
            }

            foreach (RaceDef race in races)
            {
                ValidateRace(race, unitsById, buildingsById, errors);
                ValidateRaceResources(race, resourceIds, units, buildings, errors);
            }
        }

        /// <summary>
        /// Úkol 5.2: smí jednotka schopnost opravdu použít? Aktivní schopnost
        /// s <c>mana_cost</c> nad <c>max_mana</c> by nešla seslat nikdy a dosah
        /// nad <c>sight_range</c> by mířil na cíle, které jednotka sama nevidí
        /// (stejné pravidlo jako <c>attack_range</c>).
        /// </summary>
        private static void ValidateUnitAbility(UnitDef unit, AbilityDef ability, DataErrorList errors)
        {
            if (ability.Type != AbilityType.Active)
            {
                return;
            }

            if (ability.ManaCost > unit.MaxMana)
            {
                errors.Add(unit.SourceFile, "abilities: schopnost \"" + ability.Id + "\" stojí " + ability.ManaCost + " many, ale max_mana jednotky je " + unit.MaxMana + ".");
            }

            if (ability.Range > unit.SightRange)
            {
                errors.Add(unit.SourceFile, "abilities: dosah schopnosti \"" + ability.Id + "\" je větší než sight_range jednotky.");
            }
        }

        /// <summary>
        /// Úkol 5.2: simulace zatím umí jen tyto kombinace (data/abilities/README.md):
        /// <list type="bullet">
        /// <item><b>active</b> – jeden efekt <c>damage</c> na jeden cíl (bez <c>radius</c>), <c>range</c> &gt; 0;</item>
        /// <item><b>aura</b> – jeden efekt <c>heal</c> s <c>interval</c> ≥ 1 (bez <c>radius</c>), <c>range</c> &gt; 0;</item>
        /// <item><b>passive</b> – jeden efekt <c>evade</c>.</item>
        /// </list>
        /// Aura a pasivní schopnost působí trvale, takže nemají cooldown ani cenu.
        /// Proč chyba, a ne tiché ignorování: autor dat by si myslel, že schopnost
        /// funguje, a ve hře by se nestalo nic. Rozšíření (buff, vyvolání, plošný
        /// účinek) přinese až konkrétní schopnost, která je bude potřebovat.
        /// </summary>
        private static void ValidateSupportedAbility(AbilityDef ability, DataErrorList errors)
        {
            AbilityEffectType expected = ability.Type switch
            {
                AbilityType.Active => AbilityEffectType.Damage,
                AbilityType.Aura => AbilityEffectType.Heal,
                _ => AbilityEffectType.Evade,
            };

            string typeName = ability.Type switch
            {
                AbilityType.Active => "active",
                AbilityType.Aura => "aura",
                _ => "passive",
            };

            if (ability.Effects.Count > 1)
            {
                errors.Add(ability.SourceFile, "effects: schopnost typu \"" + typeName + "\" smí mít zatím jen jeden efekt.");
            }

            foreach (AbilityEffectDef effect in ability.Effects)
            {
                if (effect.Type != expected)
                {
                    errors.Add(ability.SourceFile, "effects: efekt \"" + effect.Type.ToString().ToLowerInvariant() + "\" u schopnosti typu \"" + typeName + "\" simulace zatím nepodporuje (podporováno: active + damage, aura + heal, passive + evade).");
                }
                else if (effect.Radius != Fix.Zero)
                {
                    errors.Add(ability.SourceFile, "effects: radius (plošný účinek) simulace zatím nepodporuje.");
                }
                else if (ability.Type == AbilityType.Aura && effect.Interval == 0)
                {
                    errors.Add(ability.SourceFile, "effects: léčení aury musí mít interval (po kolika krocích léčí).");
                }
                else if (ability.Type != AbilityType.Aura && effect.Interval != 0)
                {
                    errors.Add(ability.SourceFile, "effects: interval léčení má zatím smysl jen u aury.");
                }
            }

            if (ability.Type == AbilityType.Active)
            {
                if (ability.Range == Fix.Zero)
                {
                    errors.Add(ability.SourceFile, "range: aktivní schopnost na cíl musí mít dosah větší než 0.");
                }

                return;
            }

            if (ability.Type == AbilityType.Aura && ability.Range == Fix.Zero)
            {
                errors.Add(ability.SourceFile, "range: aura musí mít poloměr větší než 0.");
            }

            if (ability.Cooldown != 0 || ability.ManaCost != 0 || ability.Cost.Count != 0)
            {
                errors.Add(ability.SourceFile, "schopnost typu \"" + typeName + "\" působí trvale – cooldown, mana_cost a cost musí být 0 / prázdné.");
            }
        }

        /// <summary>
        /// Sada surovin rasy: suroviny existují v <c>resources.json</c>, ceny
        /// jednotek a budov rasy i sklady (<c>accepts</c>) používají jen suroviny z její sady (jinak by
        /// rasa měla jednotku, kterou nikdy nezaplatí – HUD má jen 6 slotů).
        /// </summary>
        private static void ValidateRaceResources(
            RaceDef race,
            HashSet<string> resourceIds,
            IReadOnlyList<UnitDef> units,
            IReadOnlyList<BuildingDef> buildings,
            DataErrorList errors)
        {
            var raceResources = new HashSet<string>(StringComparer.Ordinal);
            foreach (string resourceId in race.Resources)
            {
                raceResources.Add(resourceId);
                if (!resourceIds.Contains(resourceId))
                {
                    errors.Add(race.SourceFile, "resources: neznámá surovina \"" + resourceId + "\".");
                }
            }

            foreach (UnitDef unit in units)
            {
                if (unit.Race == race.Id)
                {
                    CheckCostInRaceSet(unit.Cost, raceResources, unit.SourceFile, errors);
                }
            }

            foreach (BuildingDef building in buildings)
            {
                if (building.Race == race.Id)
                {
                    CheckCostInRaceSet(building.Cost, raceResources, building.SourceFile, errors);

                    // Sklad smí přijímat jen suroviny rasy – jinou by hráč stejně
                    // nemohl mít v zásobě (úkol 4.2).
                    foreach (string accepted in building.Accepts)
                    {
                        if (!raceResources.Contains(accepted))
                        {
                            errors.Add(building.SourceFile, "accepts: surovina \"" + accepted + "\" není v sadě surovin rasy (race.json, resources).");
                        }
                    }
                }
            }
        }

        private static void CheckCostInRaceSet(IReadOnlyList<ResourceAmount> cost, HashSet<string> raceResources, string sourceFile, DataErrorList errors)
        {
            foreach (ResourceAmount item in cost)
            {
                if (!raceResources.Contains(item.ResourceId))
                {
                    errors.Add(sourceFile, "cost: surovina \"" + item.ResourceId + "\" není v sadě surovin rasy (race.json, resources).");
                }
            }
        }

        /// <summary>
        /// Rasa: hlavní budova je sklad surovin a vyrábí stavitele rasy
        /// (CLAUDE.md, tabulka „Rasy v prototypu“), stavitel má roli builder.
        /// </summary>
        private static void ValidateRace(
            RaceDef race,
            Dictionary<string, UnitDef> unitsById,
            Dictionary<string, BuildingDef> buildingsById,
            DataErrorList errors)
        {
            if (!unitsById.TryGetValue(race.Builder, out UnitDef? builder) || builder.Race != race.Id)
            {
                errors.Add(race.SourceFile, "builder: \"" + race.Builder + "\" není jednotka této rasy.");
            }
            else if (builder.Role != UnitRole.Builder)
            {
                errors.Add(race.SourceFile, "builder: \"" + race.Builder + "\" nemá roli \"builder\".");
            }

            if (!buildingsById.TryGetValue(race.MainBuilding, out BuildingDef? main) || main.Race != race.Id)
            {
                errors.Add(race.SourceFile, "main_building: \"" + race.MainBuilding + "\" není budova této rasy.");
                return;
            }

            if (!main.IsResourceDropOff)
            {
                errors.Add(race.SourceFile, "main_building: hlavní budova musí být sklad surovin (neprázdné accepts).");
            }

            bool producesBuilder = false;
            foreach (string unitId in main.Produces)
            {
                producesBuilder |= unitId == race.Builder;
            }

            if (!producesBuilder)
            {
                errors.Add(race.SourceFile, "main_building: hlavní budova musí vyrábět stavitele \"" + race.Builder + "\".");
            }
        }

        private static void CheckUnique(HashSet<string> allIds, string id, string sourceFile, DataErrorList errors)
        {
            if (!allIds.Add(id))
            {
                errors.Add(sourceFile, "id: \"" + id + "\" už používá jiná jednotka, budova nebo schopnost.");
            }
        }

        private static void CheckCost(IReadOnlyList<ResourceAmount> cost, HashSet<string> resourceIds, string sourceFile, DataErrorList errors)
        {
            foreach (ResourceAmount item in cost)
            {
                if (!resourceIds.Contains(item.ResourceId))
                {
                    errors.Add(sourceFile, "cost: neznámá surovina \"" + item.ResourceId + "\".");
                }
            }
        }

        private static void CheckArmorType(CombatRules combat, string armorType, string sourceFile, DataErrorList errors)
        {
            if (!combat.HasArmorType(armorType))
            {
                errors.Add(sourceFile, "armor_type: neznámý typ brnění \"" + armorType + "\".");
            }
        }

        private static void CheckAttackType(CombatRules combat, string attackType, string sourceFile, string field, DataErrorList errors)
        {
            if (!combat.HasAttackType(attackType))
            {
                errors.Add(sourceFile, field + ": neznámý typ útoku \"" + attackType + "\".");
            }
        }
    }
}
