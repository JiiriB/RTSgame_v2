namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Proč výrobu nejde zadat, nebo proč hotová jednotka čeká (úkol 4.4).
    /// Text pro hráče dává <see cref="ProductionProblemText"/>.
    /// </summary>
    public enum ProductionProblem
    {
        /// <summary>Bez problému.</summary>
        None = 0,

        /// <summary>Budova neexistuje, není hráče, nebo není dostavěná.</summary>
        NoBuilding,

        /// <summary>Budova tuto jednotku nevyrábí (není v <c>produces</c>).</summary>
        NotProduced,

        /// <summary>Hráč nemá na cenu jednotky (kterákoli ze 6 surovin).</summary>
        NotEnoughResources,

        /// <summary>Jednotka by i s frontami překročila limit populace.</summary>
        PopulationLimit,

        /// <summary>Fronta budovy je plná (<see cref="World.ProductionQueueLimit"/> položek, úkol 4.5).</summary>
        QueueFull,

        /// <summary>Položka fronty neexistuje (už se dokončila nebo byla zrušena).</summary>
        NoItem,

        /// <summary>Hotová jednotka nemůže vyjít – žádná sousední dlaždice budovy není volná.</summary>
        NoExit,

        /// <summary>Bod shromáždění je mimo mapu nebo na ložisku, které tým nezná.</summary>
        InvalidRallyPoint,
    }
}
