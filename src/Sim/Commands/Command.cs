using Rts.Sim.GameWorld;

namespace Rts.Sim.Commands
{
    /// <summary>
    /// Základ všech příkazů. Command je JEDINÁ cesta, jak změnit stav hry
    /// (CLAUDE.md, sekce 2) – pro hráče, AI i síť stejně.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Návrhový vzor <b>Command</b>: požadavek („jednotka 7 jdi na [10; 20]“)
    /// je samostatný objekt s daty. Díky tomu ho jde poslat po síti, uložit
    /// do replaye (replay = seed + nastavení + seznam Commandů) a vykonat
    /// na všech počítačích ve stejném kroku – to je jádro
    /// <b>deterministického lockstepu</b>: po síti se neposílá stav, jen příkazy.
    /// </para>
    /// <para>
    /// Každý Command se před vykonáním validuje (<see cref="IsValid"/>).
    /// Neplatný příkaz (cizí jednotka, neexistující cíl) se tiše zahodí –
    /// na všech počítačích stejně, takže to desync nezpůsobí. Validace musí
    /// záviset JEN na stavu světa a datech příkazu.
    /// </para>
    /// <para>
    /// Command je neměnný (immutable) – po vytvoření se jeho data nemění.
    /// Stejný objekt tak může bezpečně dostat víc simulací (např. v testu).
    /// </para>
    /// </remarks>
    public abstract class Command
    {
        /// <summary>Vytvoří příkaz hráče <paramref name="playerId"/> pro krok <paramref name="tick"/>.</summary>
        protected Command(int playerId, int tick)
        {
            PlayerId = playerId;
            Tick = tick;
        }

        /// <summary>Hráč, který příkaz vydal. Validace podle něj kontroluje vlastnictví.</summary>
        public int PlayerId { get; }

        /// <summary>
        /// Krok simulace, ve kterém se příkaz vykoná. V multiplayeru se příkaz
        /// plánuje o pár kroků dopředu, aby stihl dorazit ke všem hráčům.
        /// </summary>
        public int Tick { get; }

        /// <summary>
        /// Zkontroluje, zda příkaz smí být vykonán v aktuálním stavu světa.
        /// Nesmí nic měnit.
        /// </summary>
        /// <returns>True, pokud je příkaz platný.</returns>
        public abstract bool IsValid(World world);

        /// <summary>
        /// Provede příkaz. Volá se jen pro příkaz, u kterého <see cref="IsValid"/>
        /// právě vrátilo true.
        /// </summary>
        internal abstract void Execute(World world);

        /// <summary>
        /// Volá se, když simulace příkaz v kroku vykonání odmítla
        /// (<see cref="IsValid"/> vrátilo false). Výchozí chování nic nedělá;
        /// příkaz ke stavbě tu hráči pošle hlášku s důvodem (úkol 4.3).
        /// </summary>
        internal virtual void OnRejected(World world)
        {
        }
    }
}
