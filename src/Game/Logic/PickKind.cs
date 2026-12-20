namespace Rts.Game.Logic
{
    /// <summary>Druh objektu pod myší (<see cref="PickTarget"/>).</summary>
    public enum PickKind
    {
        /// <summary>Nic – zem.</summary>
        None,

        /// <summary>Jednotka.</summary>
        Unit,

        /// <summary>Budova (i základy a rozestavěná).</summary>
        Building,

        /// <summary>Ložisko suroviny.</summary>
        Deposit,
    }
}
