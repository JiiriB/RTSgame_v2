namespace Rts.Sim.Core
{
    /// <summary>
    /// Deterministická goniometrie pro simulaci: sinus a kosinus přes
    /// vyhledávací tabulku (lookup table), bez <c>Math.Sin</c> a bez <c>double</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Úhly jsou celá čísla v „binárních úhlových jednotkách“ (BAM, binary angle
    /// measurement): celá otočka = <see cref="FullTurn"/> = 1024 jednotek,
    /// tj. jedna jednotka ≈ 0,35°. Úhel 0 míří ve směru +X, úhel
    /// <see cref="QuarterTurn"/> (256) ve směru +Y.
    /// </para>
    /// <para>
    /// Proč BAM a ne radiány: otočka je mocnina dvou, takže „modulo 360°“ je jen
    /// bitový AND (<c>angle &amp; 1023</c>) – funguje i pro záporné úhly a přetočení
    /// přes 360° je zdarma. Radiány by vyžadovaly iracionální π.
    /// </para>
    /// </remarks>
    public static class FixMath
    {
        /// <summary>Celá otočka (360°) v úhlových jednotkách.</summary>
        public const int FullTurn = 1024;

        /// <summary>Polovina otočky (180°).</summary>
        public const int HalfTurn = FullTurn / 2;

        /// <summary>Čtvrt otočky (90°) – zároveň počet kroků tabulky na čtvrtvlnu.</summary>
        public const int QuarterTurn = FullTurn / 4;

        /// <summary>Maska pro převod libovolného úhlu do rozsahu 0 … FullTurn − 1.</summary>
        private const int AngleMask = FullTurn - 1;

        /// <summary>
        /// Surové hodnoty sin(i · 90° / 256) · 1024 pro i = 0 … 256 (257 hodnot,
        /// včetně obou krajů 0° a 90°).
        /// </summary>
        /// <remarks>
        /// Tabulka pokrývá jen první čtvrtinu periody; zbytek se odvodí ze symetrie
        /// sinusoidy (viz <see cref="Sin"/>). Je 4× menší a symetrie je přesná –
        /// např. sin(−x) == −sin(x) platí bit po bitu.
        ///
        /// DETERMINISMUS: hodnoty jsou PEVNÝ LITERÁL vygenerovaný skriptem
        /// tools/GenerateSinTable.ps1, ne výpočet přes Math.Sin při startu.
        /// Math.Sin (double) se mezi platformami může lišit v posledním bitu,
        /// což by po zaokrouhlení mohlo dát na dvou počítačích jinou tabulku.
        /// </remarks>
        private static readonly short[] SinQuarterTable =
        {
               0,   6,  13,  19,  25,  31,  38,  44,  50,  57,  63,  69,  75,  82,  88,  94,
             100, 107, 113, 119, 125, 132, 138, 144, 150, 156, 163, 169, 175, 181, 187, 194,
             200, 206, 212, 218, 224, 230, 237, 243, 249, 255, 261, 267, 273, 279, 285, 291,
             297, 303, 309, 315, 321, 327, 333, 339, 345, 351, 357, 363, 369, 374, 380, 386,
             392, 398, 403, 409, 415, 421, 426, 432, 438, 443, 449, 455, 460, 466, 472, 477,
             483, 488, 494, 499, 505, 510, 516, 521, 526, 532, 537, 543, 548, 553, 558, 564,
             569, 574, 579, 584, 590, 595, 600, 605, 610, 615, 620, 625, 630, 635, 640, 645,
             650, 654, 659, 664, 669, 674, 678, 683, 688, 692, 697, 702, 706, 711, 715, 720,
             724, 729, 733, 737, 742, 746, 750, 755, 759, 763, 767, 771, 775, 779, 784, 788,
             792, 796, 799, 803, 807, 811, 815, 819, 822, 826, 830, 834, 837, 841, 844, 848,
             851, 855, 858, 862, 865, 868, 872, 875, 878, 882, 885, 888, 891, 894, 897, 900,
             903, 906, 909, 912, 915, 917, 920, 923, 926, 928, 931, 934, 936, 939, 941, 944,
             946, 948, 951, 953, 955, 958, 960, 962, 964, 966, 968, 970, 972, 974, 976, 978,
             980, 982, 983, 985, 987, 989, 990, 992, 993, 995, 996, 998, 999,1000,1002,1003,
            1004,1006,1007,1008,1009,1010,1011,1012,1013,1014,1015,1016,1016,1017,1018,1018,
            1019,1020,1020,1021,1021,1022,1022,1022,1023,1023,1023,1024,1024,1024,1024,1024,
            1024,
        };

        /// <summary>
        /// Převede libovolný úhel (i záporný nebo větší než otočka) do rozsahu
        /// 0 … <see cref="FullTurn"/> − 1. Např. −1 → 1023, 1030 → 6.
        /// </summary>
        public static int NormalizeAngle(int angle)
        {
            // DETERMINISMUS: AND s maskou je v dvojkovém doplňku matematické
            // modulo i pro záporná čísla (na rozdíl od operátoru %, který
            // pro −1 % 1024 vrátí −1).
            return angle & AngleMask;
        }

        /// <summary>
        /// Sinus úhlu v úhlových jednotkách (celá otočka = 1024).
        /// Vrací hodnotu v rozsahu −1 … 1 s přesností na 1/1024.
        /// </summary>
        /// <remarks>
        /// Princip: kruh rozdělíme na 4 kvadranty po 256 jednotkách a využijeme
        /// symetrie sinusoidy:
        /// <list type="bullet">
        /// <item>0. kvadrant (0°–90°): sin(x) = T[x]</item>
        /// <item>1. kvadrant (90°–180°): sin(x) = T[180° − x] (zrcadlo kolem 90°)</item>
        /// <item>2. kvadrant (180°–270°): sin(x) = −T[x − 180°]</item>
        /// <item>3. kvadrant (270°–360°): sin(x) = −T[360° − x]</item>
        /// </list>
        /// </remarks>
        public static Fix Sin(int angle)
        {
            int a = NormalizeAngle(angle);
            int quadrant = a / QuarterTurn;          // 0 … 3
            int offset = a % QuarterTurn;            // 0 … 255 (a je nezáporné, takže % je bezpečné)

            int raw;
            switch (quadrant)
            {
                case 0:
                    raw = SinQuarterTable[offset];
                    break;
                case 1:
                    raw = SinQuarterTable[QuarterTurn - offset];
                    break;
                case 2:
                    raw = -SinQuarterTable[offset];
                    break;
                default:
                    raw = -SinQuarterTable[QuarterTurn - offset];
                    break;
            }

            return Fix.FromRaw(raw);
        }

        /// <summary>
        /// Kosinus úhlu v úhlových jednotkách (celá otočka = 1024).
        /// Vrací hodnotu v rozsahu −1 … 1 s přesností na 1/1024.
        /// </summary>
        /// <remarks>
        /// cos(x) = sin(x + 90°) – kosinus je jen posunutý sinus, takže
        /// sdílí tabulku i všechny její vlastnosti.
        /// </remarks>
        public static Fix Cos(int angle)
        {
            // Sčítání int může přetéct jen pro úhly blízko int.MaxValue; po přetečení
            // by se ale stejně jen „přetočil kruh“ (2^32 je násobek 1024),
            // takže výsledek je správně i v tom případě.
            return Sin(unchecked(angle + QuarterTurn));
        }
    }
}
