namespace Rts.Sim.GameWorld
{
    /// <summary>Druh hlášky pro hráče (<see cref="PlayerNotification"/>).</summary>
    public enum NotificationKind
    {
        /// <summary>Příkaz byl odmítnut (kontrola při zadání, např. stavba – krok 1).</summary>
        CommandRejected,

        /// <summary>„Stavba nebyla zahájena“ – kontrola po příchodu stavitele neprošla (krok 3).</summary>
        BuildNotStarted,

        /// <summary>Stavba byla dokončena.</summary>
        BuildCompleted,

        /// <summary>
        /// Hotová jednotka čeká v budově (úkol 4.4): nemůže vyjít, nebo by překročila
        /// limit populace. Důvod v <see cref="PlayerNotification.ProductionProblem"/>.
        /// Přijde jen jednou za čekání, ne každý krok.
        /// </summary>
        ProductionBlocked,

        /// <summary>Budova vyrobila jednotku (úkol 4.4).</summary>
        UnitProduced,

        /// <summary>
        /// „Stavitel nemá co těžit“ (úkol 4.5): po vyčerpání ložiska nenašel
        /// v dohledu další ložisko stejné suroviny. Odnese náklad do skladu
        /// a čeká u něj. Přijde jednou za událost, ne každý krok.
        /// </summary>
        NothingToGather,

        /// <summary>
        /// „Stavitel nemá co těžit a nemá kam odnést náklad“ (úkol 4.5): jako
        /// <see cref="NothingToGather"/>, ale hráč nemá vhodný sklad – stavitel
        /// zůstane stát i s nákladem (PROVIZORNÍ).
        /// </summary>
        NothingToGatherNoStorage,

        /// <summary>Budova hráče byla zničena v souboji (úkol 5.1).</summary>
        BuildingDestroyed,

        /// <summary>
        /// Hráč přišel o všechny budovy a prohrál (úkol 5.1). Dostanou ji všichni
        /// hráči zápasu (<see cref="PlayerNotification.PlayerId"/> = příjemce, text
        /// říká, kdo prohrál).
        /// </summary>
        PlayerDefeated,

        /// <summary>Zápas skončil a tým příjemce vyhrál (úkol 5.1).</summary>
        MatchWon,

        /// <summary>Zápas skončil a tým příjemce prohrál – nebo remíza (úkol 5.1).</summary>
        MatchLost,

        /// <summary>
        /// Běžný útok minul díky schopnosti „Vyhnutí“ (úkol 5.2). Pro prezentaci
        /// (efekt „minul“ nad jednotkou <see cref="PlayerNotification.Subject"/>).
        /// Dostane ji vlastník napadené jednotky i vlastník útočníka.
        /// </summary>
        AttackEvaded,

        /// <summary>Jednotka seslala schopnost (úkol 5.2); <see cref="PlayerNotification.Subject"/> = sesílatel.</summary>
        AbilityCast,

        /// <summary>
        /// Seslání schopnosti se zrušilo cestou k cíli (úkol 5.2): cíl zemřel nebo
        /// zmizel v mlze, nebo už sesílateli chybí mana či suroviny.
        /// </summary>
        AbilityCancelled,
    }
}
