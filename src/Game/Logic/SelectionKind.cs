namespace Rts.Game.Logic
{
    /// <summary>Druh výběru (<see cref="Selection"/>).</summary>
    public enum SelectionKind
    {
        /// <summary>Nic není vybráno.</summary>
        None,

        /// <summary>Jedna nebo víc vlastních jednotek – lze jim dávat rozkazy.</summary>
        OwnUnits,

        /// <summary>Jedna vlastní budova – pravé tlačítko nastaví bod shromáždění.</summary>
        OwnBuilding,

        /// <summary>Cizí jednotka nebo budova – jen k prohlédnutí (HUD 6.4).</summary>
        Foreign,
    }
}
