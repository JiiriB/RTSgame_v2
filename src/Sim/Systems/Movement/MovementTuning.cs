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
        /// Mezera mezi cílovými místy skupiny (1/16 dlaždice) navíc k součtu
        /// poloměrů (<see cref="ArrivalSlots"/>). Bez ní by se sousední jednotky
        /// na místech přesně dotýkaly a každé zaokrouhlení by byl překryv.
        /// Úkol 3.5 nahradil dřívější „poloměr shluku“ (ArrivalSpreadPercent,
        /// měření v historii gitu, úkol 3.2).
        /// </summary>
        public static readonly Fix SlotGap = Fix.FromFraction(1, 16);

        /// <summary>
        /// Trpělivost příchodu (3 s) – záloha 3.9: jednotka, která se ke svému
        /// místu nepřiblížila tolik kroků po sobě, je uvnitř poloměru shluku
        /// a dotýká se dorazivšího spoluhráče, dorazí tam, kde je (místo může být
        /// trvale obsazené, např. stojícím nepřítelem). Viz <c>MovementSystem.Steer</c>.
        /// </summary>
        public const int ArrivalPatienceTicks = 30;

        /// <summary>
        /// Tolerance shluku u cíle pro zálohu 3.9 (v % ideálního poloměru
        /// šestiúhelníkového shluku, <c>ArrivalSlots.ClusterRadius</c>).
        /// Skutečný shluk je řidší než dokonalé uspořádání (jednotky obcházejí,
        /// uhýbají, místa u zdí chybí). Naměřeno (12/2026, tools/Benchmark
        /// arrival): nejvzdálenější jednotka davu 200 ≈ 1,8× ideálního poloměru
        /// (13,9 / 7,9 dlaždice), skupina 20 v chodbě ≈ 1,1×. Hodnota 200 % =
        /// naměřené maximum + rezerva. S ideálním poloměrem (100 %) uvízly
        /// jednotky na okraji davu napořád (místo na odvrácené straně, záloha
        /// se nespustila, protože byly „mimo shluk“).
        /// </summary>
        public const int ClusterTolerancePercent = 200;

        /// <summary>
        /// Vzdání rozkazu (10 s): kolik kroků po sobě se jednotka nesmí přiblížit
        /// ke svému cílovému místu (a nesmí ji blokovat nepřítel), aby zastavila,
        /// kde je. PROVIZORNÍ. Viz <c>MovementSystem.GiveUpIfStuck</c>.
        /// </summary>
        public const int GiveUpTicks = 100;

        /// <summary>
        /// Vzdát rozkaz smí jen jednotka blíž než 4 dlaždice od svého místa –
        /// daleko od cíle (fronta u úzké mezery, couvání chodbou, okraj velkého
        /// shluku, kam se teprve dostává) se čeká. (S 10 dlaždicemi vzdávaly
        /// jednotky na okraji shluku 200 jednotek a shluk byl roztřepený.)
        /// </summary>
        public static readonly Fix GiveUpRadius = Fix.FromInt(4);

        /// <summary>
        /// Zástup v úzkém průchodu: po kolika krocích, kdy dvě jednotky stejného
        /// rozkazu stojí a každá má tu druhou „před sebou“, se vzájemné čekání
        /// rozsekne podle EntityId (10 s – stejně jako pojistka návratu 4.9).
        /// </summary>
        public const int MutualQueueBreakTicks = 100;

        /// <summary>
        /// Trpělivost žadatele o uhnutí (úkol 5.0): po kolika krocích zablokování
        /// (<see cref="GameWorld.Entity.BlockedTicks"/>) jednotka přestane stát
        /// a čekat, až jí spojenci uhnou, a zkusí se kolem nich protáhnout
        /// (žádá dál). 10 s – stejně jako pojistka návratu 4.9.
        /// </summary>
        /// <remarks>
        /// Proč: v hustém davu s mnoha rozkazy vznikl „gridlock“ – jdoucí
        /// jednotky čekaly na stojící spojence, kteří neměli kam uhnout, protože
        /// je obklopovaly jiné čekající jednotky s předností. Nikdo se nehnul
        /// (test hustoty, 2 ze 40 seedů po úkolu 5.0 A). Krátké čekání zůstává –
        /// chrání pořádek v chodbě (pravidlo B), kde uhýbající uhnout může.
        /// </remarks>
        public const int YieldWaitPatienceTicks = 100;

        /// <summary>
        /// Jednotka je u cíle „zablokovaná“, když se k němu za krok přiblížila
        /// o méně než 1/4 své rychlosti (pravidlo příchodu u okraje shluku).
        /// </summary>
        public const int BlockedProgressDivisor = 4;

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
        /// Pojistka návratu 4.9 (10 s): kolik kroků smí být uhnutá jednotka na cestě
        /// domů ZABLOKOVANÁ (nepřiblíží se aspoň o ¼ rychlosti). Volná chůze domů
        /// limit neubírá – i návrat z 30 dlaždic (4.8a) se tak stihne. Když limit
        /// dojde, stanovištěm se stane aktuální pozice a návrat končí – jednotky
        /// se o jedno místo nepřetlačují donekonečna (např. když stanoviště
        /// mezitím obsadil přicházející dav). Čekání na procházející spojence
        /// návratem NENÍ (jednotka ještě nevyšla) – po něm začíná návrat znovu
        /// s plným limitem. Čekání hlídá samostatný strop <see cref="HardWaitCapTicks"/>.
        /// </summary>
        public const int ReturnTimeoutTicks = 100;

        /// <summary>
        /// Tvrdý strop 4.9a (2 min): nejdelší čekání KVŮLI SPOJENCŮM. Nezávislý
        /// na <see cref="ReturnTimeoutTicks"/>; platí pro dvě čekání:
        /// <list type="bullet">
        /// <item>uhnutá jednotka se stanovištěm (čekání na procházející + návrat
        /// dohromady): po vypršení stanoviště = aktuální pozice;</item>
        /// <item>jdoucí jednotka, která tolik kroků po sobě DÁVÁ PŘEDNOST
        /// dřívějšímu rozkazu (pravidlo B) a k cíli se nepřiblížila: vzdá rozkaz
        /// a zastaví, kde je. Jako stojící pak podle 3.4 uhne jednotkám
        /// s rozkazem, takže je nezablokuje.</item>
        /// </list>
        /// Na zablokování NEPŘÍTELEM – ani na frontu za vlastní skupinou, která
        /// do nepřítele tlačí – se strop nevztahuje: podle pravidla 3.4 celá
        /// skupina tlačí dál a rozkaz nevzdává. Hodnota bezpečně pokryje
        /// průchod skupiny chodbou plnou spojenců (test úkolu 3.4 potřebuje přes
        /// 60 s). PROVIZORNÍ.
        /// </summary>
        public const int HardWaitCapTicks = 1200;

        /// <summary>
        /// Couvání v řetězu uhýbání: když nejde celý krok, zkusí se ½, ¼ … až
        /// 1/N kroku (viz <c>YieldPass.TryMove</c>).
        /// </summary>
        public const int PartialMoveMaxDivisor = 8;

        /// <summary>
        /// Pravidlo B: jednotka, která dává přednost dřívějšímu rozkazu, čeká,
        /// dokud je některá jeho jednotka blíž než součet poloměrů + tento odstup
        /// (1 dlaždice). Pak pokračuje k cíli.
        /// </summary>
        public static readonly Fix GiveWayClearance = Fix.One;

        /// <summary>
        /// Rezerva při uhýbání stranou (⅛ dlaždice): uhýbající se postaví o tolik
        /// dál od dráhy jednotky s předností, než je součet poloměrů.
        /// </summary>
        public static readonly Fix YieldClearance = Fix.FromFraction(1, 8);

        /// <summary>
        /// Nejdelší řetěz uhýbání v jednom kroku (jednotka uhýbá, protože jí
        /// cestu uvolnila jiná, té zase jiná…). Pojistka proti hluboké rekurzi
        /// v obřím davu; delší řetěz se dořeší v dalších krocích.
        /// </summary>
        public const int MaxYieldChainDepth = 64;

        /// <summary>Jak blízko stanoviště už jednotka „je doma“ (1/32 dlaždice).</summary>
        public static readonly Fix HomeTolerance = Fix.FromFraction(1, 32);
    }
}
