namespace Rts.Game.Logic
{
    /// <summary>Na čem leží bod shromáždění – určuje jeho barvu a text v panelu.</summary>
    public enum RallyKind
    {
        /// <summary>Bod na zemi: nové jednotky dojdou a stojí.</summary>
        Ground,

        /// <summary>Ložisko: noví stavitelé těží.</summary>
        Deposit,

        /// <summary>Nepřátelský objekt: nové bojové jednotky útočí (5.4).</summary>
        Enemy,

        /// <summary>Spřátelená jednotka: nové jednotky ji následují (5.5).</summary>
        Friendly,
    }
}
