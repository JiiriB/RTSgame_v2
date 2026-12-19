namespace Rts.Sim.GameWorld
{
    /// <summary>Texty důvodů pro hráče k <see cref="AbilityProblem"/> (česky, pro HUD; úkol 5.2).</summary>
    public static class AbilityProblemText
    {
        /// <summary>Krátký popis důvodu.</summary>
        public static string Describe(AbilityProblem problem)
        {
            return problem switch
            {
                AbilityProblem.None => "V pořádku.",
                AbilityProblem.InvalidUnit => "Jednotka neexistuje nebo nepatří hráči.",
                AbilityProblem.UnknownAbility => "Jednotka tuto schopnost nemá.",
                AbilityProblem.NotActive => "Schopnost působí sama, nedá se použít příkazem.",
                AbilityProblem.NotReady => "Schopnost ještě není připravená.",
                AbilityProblem.NotEnoughMana => "Nedostatek many.",
                AbilityProblem.NotEnoughResources => "Nedostatek surovin.",
                AbilityProblem.InvalidTarget => "Neplatný cíl.",
                _ => "Neznámý důvod.",
            };
        }
    }
}
