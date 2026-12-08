namespace Rts.Sim.GameWorld
{
    /// <summary>Texty důvodů pro hráče k <see cref="ProductionProblem"/> (česky, pro HUD).</summary>
    public static class ProductionProblemText
    {
        /// <summary>Krátký popis důvodu.</summary>
        public static string Describe(ProductionProblem problem)
        {
            return problem switch
            {
                ProductionProblem.None => "V pořádku.",
                ProductionProblem.NoBuilding => "Budova neexistuje nebo není dostavěná.",
                ProductionProblem.NotProduced => "Tato budova jednotku nevyrábí.",
                ProductionProblem.NotEnoughResources => "Nedostatek surovin.",
                ProductionProblem.PopulationLimit => "Dosažen limit populace.",
                ProductionProblem.QueueFull => "Fronta výroby je plná.",
                ProductionProblem.NoItem => "Položka fronty už neexistuje.",
                ProductionProblem.NoExit => "Jednotka nemůže opustit budovu.",
                ProductionProblem.InvalidRallyPoint => "Bod shromáždění tam nejde umístit.",
                _ => "Neznámý důvod.",
            };
        }
    }
}
