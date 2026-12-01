using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Generuje náhodné, ale reprodukovatelné Commandy pro <see cref="TestScenario"/> –
    /// náhražka „hráčů, kteří klikají“.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Používá vlastní <see cref="SimRandom"/> s vlastním seedem, NEZÁVISLÝ
    /// na simulaci: příkazy tak nezávisí na stavu světa a obě testované
    /// simulace dostanou bit po bitu stejné příkazy.
    /// </para>
    /// <para>
    /// Mix příkazů: většinou přesun vlastní jednotky, občas zastavení, občas
    /// přesun všech jednotek hráče (flow field),
    /// občas příkaz cizí jednotce nebo na cíl mimo svět (neplatné – simulace
    /// je musí zahodit, a to na všech počítačích stejně).
    /// </para>
    /// </remarks>
    public sealed class RandomCommandGenerator
    {
        /// <summary>Nejvyšší počet Commandů v jednom kroku (bez +1).</summary>
        private const int MaxCommandsPerTick = 6;

        /// <summary>Šance v procentech, že příkaz míří na cizí (náhodnou) jednotku.</summary>
        private const int ForeignUnitPercent = 10;

        /// <summary>Šance v procentech, že cíl přesunu leží mimo svět.</summary>
        private const int OutsideTargetPercent = 3;

        /// <summary>Šance v procentech, že jde o StopCommand místo MoveCommand.</summary>
        private const int StopPercent = 15;

        /// <summary>
        /// Šance v promile (‰), že se přesouvají VŠECHNY jednotky hráče najednou –
        /// skupina dost velká na flow field, takže determinismus testuje i ten.
        /// </summary>
        /// <remarks>
        /// 20 ‰ ≈ 100 skupinových přesunů za 2 000 kroků; skupina s flow fieldem
        /// pak existuje ve většině kroků. Do úkolu 3.3 to bylo jen 2 ‰ (~10×),
        /// protože každé pole počítalo celou mapu. Se zkráceným polem
        /// (předčasné ukončení Dijkstry) je to únosné: testy determinismu
        /// běží ~35 s v Debug (měřeno 12/2026; při 50 ‰ ~80 s). Jednotky hráče
        /// jsou po náhodných přesunech rozházené po mapě, takže jejich pole
        /// bývá velké – to je pro test nejhorší, ale i nejpoctivější případ.
        /// </remarks>
        private const int GroupMovePerMille = 20;

        /// <summary>Sto procent.</summary>
        private const int Percent = 100;

        /// <summary>Tisíc promile.</summary>
        private const int PerMille = 1000;

        private readonly SimRandom random;

        /// <summary>Vytvoří generátor se seedem příkazů <paramref name="seed"/>.</summary>
        public RandomCommandGenerator(ulong seed)
        {
            random = SimRandom.FromSeed(seed);
        }

        /// <summary>Vygeneruje Commandy pro krok <paramref name="tick"/> (0 až 5 kusů).</summary>
        public List<Command> Generate(int tick)
        {
            int count = random.NextInt(MaxCommandsPerTick);
            var commands = new List<Command>(count);

            for (int i = 0; i < count; i++)
            {
                commands.Add(GenerateOne(tick));
            }

            return commands;
        }

        private Command GenerateOne(int tick)
        {
            int player = random.NextInt(TestScenario.PlayerCount);

            EntityId unit = Chance(ForeignUnitPercent)
                ? new EntityId(random.NextInt(1, TestScenario.TotalUnits + 1))
                : new EntityId(TestScenario.FirstUnitIdOf(player) + random.NextInt(TestScenario.UnitsPerPlayer));

            if (Chance(StopPercent))
            {
                return new StopCommand(player, tick, unit);
            }

            FixVec2 target = Chance(OutsideTargetPercent)
                ? FixVec2.FromInt(-1, TestMaps.OpenLandSize + 1)
                : new FixVec2(RandomCoordinate(), RandomCoordinate());

            if (random.NextInt(PerMille) < GroupMovePerMille)
            {
                var all = new EntityId[TestScenario.UnitsPerPlayer];
                for (int i = 0; i < all.Length; i++)
                {
                    all[i] = new EntityId(TestScenario.FirstUnitIdOf(player) + i);
                }

                return new MoveCommand(player, tick, all, target);
            }

            return new MoveCommand(player, tick, unit, target);
        }

        /// <summary>
        /// Náhodná souřadnice v oblasti scénáře s plnou přesností 1/1024 dlaždice –
        /// ať se testuje i zaokrouhlování, ne jen celé dlaždice. Rozsah 0 až těsně pod
        /// AreaSizeTiles: pravý okraj (X = šířka mapy) už k mapě nepatří.
        /// </summary>
        private Fix RandomCoordinate()
        {
            return Fix.FromRaw(random.NextInt(TestScenario.AreaSizeTiles * (int)Fix.Scale));
        }

        private bool Chance(int percent) => random.NextInt(Percent) < percent;
    }
}
