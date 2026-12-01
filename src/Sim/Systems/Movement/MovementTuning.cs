using Rts.Sim.Core;

namespace Rts.Sim.Systems.Movement
{
    /// <summary>
    /// Ladicí konstanty pohybu a kolizí na jednom místě. Nejde o statistiky
    /// ras (ty jsou v <c>/data</c>), ale o chování „motoru“ pohybu.
    /// Všechny hodnoty jsou PROVIZORNÍ – doladí se, až bude vidět hra v Godotu.
    /// </summary>
    internal static class MovementTuning
    {
        /// <summary>
        /// Od kolika jednotek se stejným způsobem pohybu dostane rozkaz společný
        /// flow field místo A* pro každou jednotku. Flow field stojí zhruba
        /// jako prohledání celého kruhu kolem cíle o poloměru vzdálenosti
        /// nejvzdálenější jednotky (předčasné ukončení Dijkstry, úkol 3.3);
        /// A* na otevřeném terénu jen úzký pás podél cesty – pro pár jednotek
        /// je proto levnější A*.
        /// </summary>
        public const int FlowFieldMinGroupSize = 8;

        /// <summary>
        /// Kolik bodů cesty dopředu se hledá dlaždice, na které jednotka stojí.
        /// Odstrčená jednotka tak může cestu „zkrátit“ a nevrací se na bod,
        /// který už minula.
        /// </summary>
        public const int PathLookahead = 4;

        /// <summary>Sto procent – převod procent (tabulka pohybu, ladicí konstanty) na zlomek.</summary>
        public const int HundredPercent = 100;

        /// <summary>
        /// Jakou část překryvu dvojice jednotek odsune každá z nich za krok:
        /// 1/4 překryvu → dvojice se za krok rozestoupí o polovinu překryvu.
        /// Plné vyřešení (1/2) v hustém davu přestřeluje a jednotky „cukají“.
        /// </summary>
        public const int SeparationDivisor = 4;

        /// <summary>
        /// Velikost „poloměru shluku“ u pravidla příchodu v % z d · √(k + 1)
        /// (viz <c>MovementSystem.ArrivalRadius</c>). Změřeno (11/2026) na davu
        /// 200 bojovníků, vzdálenost od cíle po příchodu všech (medián / maximum):
        /// <code>
        ///  %    mapa 2p      úzká mezera   volný terén   cíl v rohu
        /// 100   9,4 / 15,9   9,4 / 15,1    6,4 / 11,7    –
        ///  75   7,4 / 13,1   7,2 / 12,2    6,5 / 11,0    7,3 / 12,5
        ///  60   6,2 / 11,4   5,8 / 10,2    5,7 /  9,4    6,2 / 10,7
        ///  50   5,4 / 10,3   4,9 /  8,9    4,9 /  8,5    5,5 /  9,8
        /// </code>
        /// Při 100 % shluk rostl „dozadu“ proti přicházejícímu zástupu (řídký kužel
        /// za cílem). 60 % ≈ poloměr nejhustšího kruhu + malá rezerva; nižší
        /// hodnoty jsou hustší, ale dav se víc stlačuje (víc překryvů na konci).
        /// </summary>
        public const int ArrivalSpreadPercent = 60;

        /// <summary>
        /// Rezerva pro „dotyk“ při pravidle příchodu: jednotka zastaví, když je
        /// od dorazivšího spoluhráče blíž než součet poloměrů + tato rezerva.
        /// </summary>
        public static readonly Fix ArrivalContactSlack = Fix.FromFraction(1, 8);

        /// <summary>
        /// Nejdelší odstrčení za krok (¼ dlaždice). Kdyby se na jednom místě
        /// objevilo mnoho jednotek, rozejdou se plynule během pár kroků,
        /// místo aby se rozletěly.
        /// </summary>
        public static readonly Fix MaxSeparationPerTick = Fix.FromFraction(1, 4);

        /// <summary>
        /// Jednostranné odstrčení (úkol 3.4): když uhýbá jen jedna jednotka
        /// z dvojice (stojící spojenec před jdoucím, jdoucí jednotka od stojícího
        /// nepřítele), odsune se za krok o 1/N překryvu – tedy o tolik, kolik
        /// by se dvojice rozestoupila při symetrickém odpuzování.
        /// </summary>
        public const int OneSidedSeparationDivisor = 2;

        /// <summary>
        /// Nejdelší jednostranné odstrčení za krok (½ dlaždice). Větší než
        /// <see cref="MaxSeparationPerTick"/>: stojící spojenec musí stihnout
        /// uhnout jednotce, která jde až 0,3 dlaždice za krok.
        /// </summary>
        public static readonly Fix MaxOneSidedSeparationPerTick = Fix.FromFraction(1, 2);

        /// <summary>
        /// Odstup, který musí mít jdoucí jednotky od uhnuté jednotky, než se
        /// vrátí na stanoviště (1 dlaždice navíc k součtu poloměrů). Menší odstup
        /// = jednotka se vrací ještě mezi procházejícími a znovu uhýbá.
        /// </summary>
        public static readonly Fix ReturnClearance = Fix.One;

        /// <summary>
        /// Časový limit návratu na stanoviště (10 s): kolik kroků se smí uhnutá
        /// jednotka vracet od chvíle, kdy kolem už nikdo neprochází. Pak to vzdá
        /// a zůstane stát, kde je – jinak by se jednotky o jedno místo mohly
        /// přetlačovat donekonečna (např. když stanoviště mezitím obsadil
        /// přicházející dav). Čekání na procházející jednotky limit obnovuje.
        /// </summary>
        public const int ReturnTimeoutTicks = 100;

        /// <summary>Jak blízko stanoviště už jednotka „je doma“ (1/32 dlaždice).</summary>
        public static readonly Fix HomeTolerance = Fix.FromFraction(1, 32);
    }
}
