namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Proč nejde schopnost použít (úkol 5.2) – výsledek kontroly
    /// <see cref="Commands.UseAbilityCommand"/> i kontroly v okamžiku seslání.
    /// Text pro hráče dává <see cref="AbilityProblemText"/>.
    /// </summary>
    public enum AbilityProblem
    {
        /// <summary>Vše v pořádku – schopnost jde použít.</summary>
        None,

        /// <summary>Jednotka neexistuje, nepatří hráči, nebo neumí bojovat.</summary>
        InvalidUnit,

        /// <summary>Jednotka tuto schopnost nemá.</summary>
        UnknownAbility,

        /// <summary>Schopnost není aktivní (pasivní a aury působí samy, příkazem se nepoužívají).</summary>
        NotActive,

        /// <summary>Schopnost ještě není připravená (běží cooldown).</summary>
        NotReady,

        /// <summary>Jednotka nemá dost many.</summary>
        NotEnoughMana,

        /// <summary>Hráč nemá dost surovin na cenu schopnosti (<c>cost</c>).</summary>
        NotEnoughResources,

        /// <summary>
        /// Neplatný cíl: není to nepřátelská jednotka, kterou tým vidí a na kterou
        /// smí schopnost mířit (pravidlo „Cíle útoku“ pro útok na dálku).
        /// </summary>
        InvalidTarget,
    }
}
