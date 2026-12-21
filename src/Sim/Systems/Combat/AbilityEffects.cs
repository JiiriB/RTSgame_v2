using System;
using System.Collections.Generic;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;
using Rts.Sim.Systems.Movement;

namespace Rts.Sim.Systems.Combat
{
    /// <summary>
    /// Účinky schopností (úkol 5.2): léčení aurou, hod na vyhnutí a seslání aktivní
    /// schopnosti na cíl. Volá je <see cref="CombatSystem"/> ve svých fázích
    /// a <see cref="Commands.UseAbilityCommand"/> při kontrole příkazu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Schopnost = data + obecné efekty.</b> Kód nezná „Auru léčení“ ani „Magickou
    /// střelu“ – zná jen druhy schopností (aktivní / pasivní / aura) a druhy efektů
    /// (poškození, léčení, vyhnutí). Konkrétní schopnost je jejich složení v datech
    /// (vzor <i>data-driven design</i>): nová schopnost ze stejných efektů = jen nový
    /// JSON. Které kombinace kód umí, hlídá validace dat.
    /// </para>
    /// <para>
    /// <b>Jedna cesta poškození a léčení.</b> Údery, schopnosti i aury mění životy jen
    /// přes <see cref="CombatSystem.DealDamage(Entity, int)"/> a <see cref="Heal"/> –
    /// pravidla (strop <c>max_hp</c>, mrtví se neléčí) jsou tak na jednom místě.
    /// </para>
    /// </remarks>
    internal static class AbilityEffects
    {
        /// <summary>Hod na procenta: 0–99, šance N % = hod &lt; N.</summary>
        private const int PercentRoll = 100;

        /// <summary>
        /// Fáze aur (po regeneraci, před údery). Pro každý druh aury zvlášť:
        /// 1) označí jednotky v dosahu aspoň jednoho živého nositele (spřátelené,
        ///    včetně nositele samotného);
        /// 2) označeným přičte krok k rozpracovanému léčení a po <c>interval</c>
        ///    krocích je vyléčí o <c>amount</c>; neoznačeným počítadlo vynuluje.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <b>Proč počítadlo na PŘÍJEMCI, a ne na nositeli:</b> zadání chce, aby se dvě
        /// aury stejného druhu nesčítaly. Kdyby měl rytmus každý nositel, dva nositelé
        /// s posunutou fází by jednu jednotku léčili dvakrát za sekundu. Příjemce má
        /// jedno počítadlo na druh aury – kolik nositelů na něj dosáhne, nehraje roli.
        /// Vynulování mimo dosah zabrání „sbírání“ léčení přeskakováním hranice aury.
        /// </para>
        /// <para>
        /// Aura působí i v mlze (je to vlastnost nositele, ne útok) a léčí jen jednotky
        /// (budovy nemají <see cref="Combatant"/>). Mrtví se neléčí – v této fázi už
        /// žádní nejsou (odstraňují se na konci minulého kroku), kontrola životů je pojistka.
        /// </para>
        /// <para>
        /// DETERMINISMUS: jednotky v pořadí <see cref="World.Entities"/> (= podle ID),
        /// aury v pořadí <see cref="Map.AuraAbilities"/> (podle id), jen celá čísla.
        /// Pole „označeno“ se jen čte podle indexu, nikdy se neiteruje přes množinu.
        /// </para>
        /// <para>
        /// VÝKON: nositelé hledají příjemce přes prostorovou mřížku souboje (jen buňky
        /// v dosahu aury). Bez aur na mapě fáze nic nedělá.
        /// </para>
        /// </remarks>
        public static void ApplyAuras(World world)
        {
            IReadOnlyList<AbilityDef> auras = world.Map.AuraAbilities;
            if (auras.Count == 0)
            {
                return;
            }

            IReadOnlyList<Entity> entities = world.Entities;
            var covered = new bool[entities.Count];
            for (int auraIndex = 0; auraIndex < auras.Count; auraIndex++)
            {
                AbilityDef aura = auras[auraIndex];
                Array.Clear(covered);
                for (int i = 0; i < entities.Count; i++)
                {
                    Entity carrier = entities[i];
                    if (carrier.Combatant != null && carrier.Combatant.Hp > Fix.Zero && HasAbility(carrier.UnitType!, aura))
                    {
                        MarkCovered(world, carrier, aura.Range, covered);
                    }
                }

                AbilityEffectDef heal = aura.Effects[0];
                for (int i = 0; i < entities.Count; i++)
                {
                    Combatant? combatant = entities[i].Combatant;
                    if (combatant == null)
                    {
                        continue;
                    }

                    if (!covered[i])
                    {
                        combatant.SetAuraProgress(auraIndex, 0);
                        continue;
                    }

                    int progress = combatant.AuraProgress[auraIndex] + 1;
                    if (progress >= heal.Interval)
                    {
                        progress = 0;
                        Heal(entities[i], heal.Amount);
                    }

                    combatant.SetAuraProgress(auraIndex, progress);
                }
            }
        }

        /// <summary>
        /// Hod na vyhnutí (schopnost „Vyhnutí“): mine běžný útok na jednotku
        /// <paramref name="target"/>? Každý efekt <c>evade</c> jejích pasivních schopností
        /// hodí jednou (0–99 &lt; šance); útok mine, když uspěje kterýkoli.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: jediný zdroj náhody je <see cref="World.Random"/>. Hází se jen
        /// při útoku na jednotku s vyhnutím, takže bez schopnosti se posloupnost náhody
        /// nemění. Pořadí hodů = pořadí úderů v kroku (útočníci podle ID) – na všech
        /// počítačích stejné. Hod se dělá i na útok, který by cíl zabil – výsledek tak
        /// nezávisí na tom, kolik má cíl zrovna životů.
        /// </remarks>
        public static bool RollEvade(World world, Entity target)
        {
            bool evaded = false;
            foreach (AbilityDef ability in target.UnitType!.AbilityDefs)
            {
                if (ability.Type != AbilityType.Passive)
                {
                    continue;
                }

                foreach (AbilityEffectDef effect in ability.Effects)
                {
                    // Hodí se za každý efekt (i když už jeden uspěl) – počet hodů
                    // je tak pevný a nezávisí na výsledku předchozího hodu.
                    if (effect.Type == AbilityEffectType.Evade && world.Random.NextInt(PercentRoll) < effect.ChancePercent)
                    {
                        evaded = true;
                    }
                }
            }

            return evaded;
        }

        /// <summary>
        /// Je schopnost <paramref name="index"/> jednotky <paramref name="caster"/>
        /// připravená k seslání: doběhl cooldown, jednotka má dost many a hráč dost
        /// surovin? Kontroluje příkaz při zadání i souboj v okamžiku seslání.
        /// </summary>
        /// <param name="world">Svět.</param>
        /// <param name="caster">Sesílatel.</param>
        /// <param name="index">Index schopnosti v <c>abilities</c> typu.</param>
        /// <param name="beforeCombatPhase">
        /// True při kontrole PŘÍKAZU. Příkazy se vykonávají na začátku kroku, ještě
        /// před fází souboje „regenerace a cooldowny“, a seslání proběhne až po ní.
        /// Kontrola proto posoudí stav, jaký bude v okamžiku seslání: cooldown o krok
        /// menší, mana o <c>mana_regen</c> větší. Bez toho by schopnost s cooldownem
        /// 50 šla příkazem seslat znovu až po 51 krocích, kdežto běžný útok udeří
        /// přesně po <c>attack_cooldown</c> krocích (typická chyba o jedna – „off-by-one“).
        /// </param>
        public static AbilityProblem CheckReady(World world, Entity caster, int index, bool beforeCombatPhase)
        {
            Combatant combatant = caster.Combatant!;
            UnitDef type = caster.UnitType!;
            AbilityDef ability = type.AbilityDefs[index];
            int cooldown = combatant.AbilityCooldowns[index];
            Fix mana = combatant.Mana;
            if (beforeCombatPhase)
            {
                cooldown = cooldown > 0 ? cooldown - 1 : 0;
                mana = Fix.Min(Fix.FromInt(type.MaxMana), mana + type.ManaRegen);
            }

            if (cooldown > 0)
            {
                return AbilityProblem.NotReady;
            }

            if (mana < Fix.FromInt(ability.ManaCost))
            {
                return AbilityProblem.NotEnoughMana;
            }

            return world.GetResources(caster.OwnerId).CanAfford(ability.Cost)
                ? AbilityProblem.None
                : AbilityProblem.NotEnoughResources;
        }

        /// <summary>
        /// Sešle čekající schopnost (<see cref="Combatant.PendingAbility"/>) na cíl
        /// <paramref name="target"/>, který je v dosahu: odečte manu a suroviny, spustí
        /// cooldown a provede efekty. Seslání tím končí (jednotka přestane „útočit“
        /// a jako stojící si pak sama najde cíl běžného útoku). Není-li schopnost
        /// připravená (mezitím došla mana nebo suroviny), seslání se zruší s hláškou.
        /// </summary>
        public static void Cast(World world, Entity caster, Entity target)
        {
            Combatant combatant = caster.Combatant!;
            int index = combatant.PendingAbility;
            AbilityDef ability = caster.UnitType!.AbilityDefs[index];
            combatant.ClearTarget();

            AbilityProblem problem = CheckReady(world, caster, index, beforeCombatPhase: false);
            if (problem != AbilityProblem.None)
            {
                world.Notify(caster.OwnerId, NotificationKind.AbilityCancelled, caster.Id, "{0} nebyla seslána: {1}", ability.Name, AbilityProblemText.Describe(problem));
                return;
            }

            combatant.Mana -= Fix.FromInt(ability.ManaCost);
            combatant.SetAbilityCooldown(index, ability.Cooldown);
            world.GetResources(caster.OwnerId).Spend(ability.Cost);

            UnitDef defender = target.UnitType!;
            foreach (AbilityEffectDef effect in ability.Effects)
            {
                // Validace dat dovolí u aktivní schopnosti jen poškození jednoho cíle.
                // Vyhnutí se nehází – platí jen pro běžné útoky (PROVIZORNÍ, zadání 5.2).
                int damage = world.Map.Combat.ComputeDamage(effect.Amount, effect.DamageType!, defender.Armor, defender.ArmorType);
                CombatSystem.DealDamage(target, damage);
            }

            world.Notify(caster.OwnerId, NotificationKind.AbilityCast, caster.Id, "{0} seslána.", ability.Name);
        }

        /// <summary>
        /// Vyléčí jednotku o <paramref name="amount"/> životů, nejvýš na <c>max_hp</c>.
        /// Mrtvou jednotku (životy ≤ 0) neléčí – smrt je konečná, i když se jednotka
        /// odstraní až na konci kroku.
        /// </summary>
        public static void Heal(Entity target, int amount)
        {
            Combatant combatant = target.Combatant!;
            if (combatant.Hp <= Fix.Zero)
            {
                return;
            }

            combatant.Hp = Fix.Min(Fix.FromInt(target.UnitType!.MaxHp), combatant.Hp + Fix.FromInt(amount));
        }

        /// <summary>Má typ jednotky schopnost <paramref name="ability"/>? (Porovnání odkazem – definice jsou sdílené.)</summary>
        private static bool HasAbility(UnitDef type, AbilityDef ability)
        {
            foreach (AbilityDef own in type.AbilityDefs)
            {
                if (ReferenceEquals(own, ability))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Označí v <paramref name="covered"/> spřátelené živé jednotky, jejichž střed je
        /// nejvýš <paramref name="range"/> od středu nositele (dosah aury jako kruh dohledu).
        /// </summary>
        private static void MarkCovered(World world, Entity carrier, Fix range, bool[] covered)
        {
            NavigationRuntime navigation = world.Navigation;
            IReadOnlyList<Entity> entities = world.Entities;
            navigation.CombatGrid.GetCellRange(carrier.Position, range, out int minX, out int minY, out int maxX, out int maxY);
            for (int cy = minY; cy <= maxY; cy++)
            {
                for (int cx = minX; cx <= maxX; cx++)
                {
                    foreach (int index in navigation.CombatGrid.GetCell(cx, cy))
                    {
                        Entity other = entities[index];
                        if (other.Combatant != null && other.Combatant.Hp > Fix.Zero
                            && world.AreAllies(carrier.OwnerId, other.OwnerId)
                            && CombatGeometry.IsWithin(carrier.Position, other.Position, range))
                        {
                            covered[index] = true;
                        }
                    }
                }
            }
        }
    }
}
