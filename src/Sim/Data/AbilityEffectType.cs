namespace Rts.Sim.Data
{
    /// <summary>
    /// Druh obecného efektu, ze kterých se skládají schopnosti (CLAUDE.md, sekce 4).
    /// Na koho efekt působí, plyne z druhu: poškození a debuff na nepřátele,
    /// léčení a buff na spojence, vyvolání u sesílatele, vyhnutí na nositele.
    /// </summary>
    public enum AbilityEffectType
    {
        /// <summary><c>damage</c> – způsobí poškození.</summary>
        Damage,

        /// <summary><c>heal</c> – vyléčí životy.</summary>
        Heal,

        /// <summary><c>buff</c> – dočasně zlepší vlastnost spojenců.</summary>
        Buff,

        /// <summary><c>debuff</c> – dočasně zhorší vlastnost nepřátel.</summary>
        Debuff,

        /// <summary><c>summon</c> – vyvolá jednotky.</summary>
        Summon,

        /// <summary>
        /// <c>evade</c> – šance, že běžný útok na nositele mine (úkol 5.2, schopnost
        /// „Vyhnutí“). Působí jen na nositele, proto jen u pasivní schopnosti.
        /// </summary>
        Evade,
    }
}
