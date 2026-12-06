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
    }
}
