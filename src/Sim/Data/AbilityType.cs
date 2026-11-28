namespace Rts.Sim.Data
{
    /// <summary>Druh schopnosti (pole <c>type</c> v <c>data/abilities/*.json</c>).</summary>
    public enum AbilityType
    {
        /// <summary><c>active</c> – hráč ji použije příkazem (UseAbilityCommand), má cooldown a cenu.</summary>
        Active,

        /// <summary><c>passive</c> – působí trvale na nositele.</summary>
        Passive,

        /// <summary><c>aura</c> – trvale působí na jednotky v dosahu (<c>range</c>) kolem nositele.</summary>
        Aura,
    }
}
