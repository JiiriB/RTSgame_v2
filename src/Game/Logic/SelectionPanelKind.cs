namespace Rts.Game.Logic
{
    /// <summary>Co spodní panel ukazuje (úkol 6.4).</summary>
    public enum SelectionPanelKind
    {
        /// <summary>Nic není vybráno – panel je skrytý.</summary>
        None,

        /// <summary>Jedna jednotka (vlastní nebo cizí) – podrobnosti.</summary>
        SingleUnit,

        /// <summary>Víc vlastních jednotek – mřížka ikon s pruhy životů.</summary>
        UnitGrid,

        /// <summary>Budova (vlastní nebo cizí).</summary>
        Building,
    }
}
