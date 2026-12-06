namespace Rts.Sim.GameWorld
{
    /// <summary>Texty důvodů pro hráče k <see cref="BuildProblem"/> (česky, pro HUD).</summary>
    public static class BuildProblemText
    {
        /// <summary>Krátký popis důvodu, proč stavbu nejde zadat nebo zahájit.</summary>
        public static string Describe(BuildProblem problem)
        {
            return problem switch
            {
                BuildProblem.None => "V pořádku.",
                BuildProblem.NoBuilder => "Žádný vybraný stavitel tuto budovu neumí postavit.",
                BuildProblem.OutsideMap => "Budova se na toto místo nevejde.",
                BuildProblem.ForbiddenTerrain => "Na tomto terénu budova stát nemůže.",
                BuildProblem.Occupied => "Místo je obsazené (ložisko nebo budova).",
                BuildProblem.EnemyOnSite => "Na místě stavby stojí nepřítel.",
                BuildProblem.NotEnoughResources => "Nedostatek surovin.",
                BuildProblem.NoSite => "Stavba neexistuje nebo je hotová.",
                _ => "Neznámý důvod.",
            };
        }
    }
}
