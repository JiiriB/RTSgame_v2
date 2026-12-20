using System;
using Rts.Sim;

namespace Rts.Game.Logic
{
    /// <summary>
    /// Hodiny herního taktu: z reálného času snímků (FPS) určí, kolik kroků
    /// simulace se má provést, a kolik času uplynulo od posledního kroku
    /// (<see cref="Alpha"/> pro interpolaci pozic).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Technika „pevný krok + akumulátor“ (fixed timestep, článek „Fix Your
    /// Timestep!“ od Glenna Fiedlera): reálný čas snímků se sčítá do akumulátoru
    /// a kdykoli v něm je aspoň délka jednoho kroku (100 ms), krok se provede
    /// a jeho délka se odečte. Simulace tak běží 10 kroků za sekundu, ať má hra
    /// 30, 60 nebo 144 FPS, a v každém kroku počítá s přesně stejným časem –
    /// podmínka determinismu (krok simulace čas vůbec nedostává).
    /// </para>
    /// <para>
    /// Zbytek akumulátoru (0 až 1 krok) říká, jak daleko mezi dvěma kroky
    /// jsme – <see cref="Alpha"/>. Prezentace podle něj kreslí jednotky mezi
    /// předposlední a poslední pozicí, takže pohyb je plynulý i při 144 FPS.
    /// </para>
    /// <para>
    /// Hodiny používají <c>double</c> – to je v pořádku, jsou v PREZENTACI.
    /// Do simulace se dostane jen celé číslo „proveď N kroků“; i kdyby dva
    /// počítače zaokrouhlily čas jinak, provedou stejné kroky se stejnými
    /// příkazy, jen v trochu jiném okamžiku reálného času.
    /// </para>
    /// </remarks>
    public sealed class TickClock
    {
        /// <summary>
        /// Nejvýš tolik kroků za jeden snímek. Když se hra na chvíli zasekne
        /// (načítání, přetažení okna), akumulátor by narostl a hra by pak
        /// provedla desítky kroků najednou – a tím se zasekla znovu („spirála
        /// smrti“). Zbytek času se proto zahodí a hra se jen krátce zpomalí.
        /// </summary>
        /// <remarks>
        /// V multiplayeru bude rozhodovat síť (krok se provede, až dorazí příkazy
        /// všech hráčů); tahle pojistka platí pro lokální hru.
        /// </remarks>
        public const int MaxTicksPerFrame = 5;

        /// <summary>Délka jednoho kroku v sekundách (1 / <see cref="Simulation.TicksPerSecond"/>).</summary>
        public const double TickSeconds = 1.0 / Simulation.TicksPerSecond;

        /// <summary>Nasčítaný čas, který ještě nespotřeboval žádný krok (sekundy).</summary>
        private double accumulator;

        /// <summary>Pozastavení (herní menu 6.8): čas se nesčítá a žádný krok neproběhne.</summary>
        public bool Paused { get; set; }

        /// <summary>
        /// Jak daleko mezi posledními dvěma kroky právě jsme: 0 = přesně v posledním
        /// kroku, 1 = těsně před dalším. Pro interpolaci pozic.
        /// </summary>
        public float Alpha => (float)Math.Clamp(accumulator / TickSeconds, 0.0, 1.0);

        /// <summary>
        /// Přičte uplynulý reálný čas snímku a vrátí, kolik kroků simulace se má teď provést.
        /// </summary>
        /// <param name="deltaSeconds">Čas od minulého snímku v sekundách (Godot <c>_Process(delta)</c>).</param>
        /// <returns>0 až <see cref="MaxTicksPerFrame"/>.</returns>
        public int Advance(double deltaSeconds)
        {
            if (Paused || deltaSeconds <= 0 || double.IsNaN(deltaSeconds))
            {
                return 0;
            }

            accumulator += deltaSeconds;
            int ticks = (int)(accumulator / TickSeconds);
            if (ticks > MaxTicksPerFrame)
            {
                // Pojistka proti spirále smrti: provést jen MaxTicksPerFrame kroků,
                // zbytek zpoždění zahodit (ponechat jen zlomek kroku).
                ticks = MaxTicksPerFrame;
                accumulator = Math.IEEERemainder(accumulator, TickSeconds);
                if (accumulator < 0)
                {
                    accumulator += TickSeconds;
                }

                return ticks;
            }

            accumulator -= ticks * TickSeconds;
            return ticks;
        }
    }
}
