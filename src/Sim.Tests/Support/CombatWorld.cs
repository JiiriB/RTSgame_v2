using System;
using System.Collections.Generic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Sim.Tests.Support
{
    /// <summary>
    /// Pomůcka pro testy souboje (úkol 5.1): skutečná herní data doplněná
    /// o DOČASNÉ TESTOVACÍ JEDNOTKY (jen v kopii dat, ne v <c>/data</c>) a zápas
    /// na prázdné mapě 128 × 128.
    /// </summary>
    /// <remarks>
    /// Testovací jednotky (všechny rasy elfů, aby prošla validace dat):
    /// <list type="bullet">
    /// <item><see cref="AirMelee"/>, <see cref="AirRanged"/> – letci zblízka a na dálku
    /// (zadání 5.1: „letecká zblízka, letecká na dálku“) pro řádky tabulky „Cíle útoku“;</item>
    /// <item><see cref="AntiAirMelee"/>, <see cref="NoGroundRanged"/> – výjimky
    /// <c>can_target_air</c> / <c>can_target_ground</c>;</item>
    /// <item><see cref="Dummy"/> – terč: bez útoku (poškození 0), bez regenerace,
    /// těžké brnění 4 – přesné počty poškození bez šumu;</item>
    /// <item><see cref="Glass"/> – „skleněné dělo“: zabije jednou ranou a jednou
    /// ranou zemře – test současnosti útoků.</item>
    /// </list>
    /// </remarks>
    public static class CombatWorld
    {
        /// <summary>Strana testovací mapy.</summary>
        public const int Size = 128;

        /// <summary>Testovací letec zblízka.</summary>
        public const string AirMelee = "elves_test_air_melee";

        /// <summary>Testovací letec na dálku.</summary>
        public const string AirRanged = "elves_test_air_ranged";

        /// <summary>Pozemní jednotka zblízka s výjimkou <c>can_target_air: true</c>.</summary>
        public const string AntiAirMelee = "elves_test_antiair_melee";

        /// <summary>Pozemní střelec s výjimkou <c>can_target_ground: false</c>.</summary>
        public const string NoGroundRanged = "elves_test_no_ground_ranged";

        /// <summary>Terč bez útoku a regenerace (500 životů, těžké brnění 4).</summary>
        public const string Dummy = "elves_test_dummy";

        /// <summary>Skleněné dělo: 10 životů, rána za 50, dostřel 5.</summary>
        public const string Glass = "elves_test_glass";

        private static readonly Lazy<GameData> LazyData = new Lazy<GameData>(LoadData);

        /// <summary>Herní data s testovacími jednotkami (načtená jednou pro všechny testy).</summary>
        public static GameData Data => LazyData.Value;

        /// <summary>Typ jednotky podle id (skutečné i testovací).</summary>
        public static UnitDef Unit(string id) => Data.GetUnit(id);

        /// <summary>
        /// Zápas na prázdné mapě 128 × 128 s hráči podle <paramref name="teams"/>
        /// (index = PlayerId, hodnota = tým). Sudí hráči jsou elfové, lichí nemrtví.
        /// Žádné budovy ani jednotky – test si je postaví sám.
        /// </summary>
        public static Simulation Create(ulong seed = 1, params int[] teams) => CreateWith("normal", seed, teams);

        /// <summary>Jako <see cref="Create"/>, ale s volbou startovních surovin (<c>low</c> / <c>normal</c> / <c>high</c>).</summary>
        public static Simulation CreateWith(string startingResources, ulong seed, params int[] teams)
        {
            if (teams.Length == 0)
            {
                teams = new[] { 0, 1 };
            }

            var map = new MapTextBuilder(Size, Size);
            map.Starts.Clear();
            for (int player = 0; player < teams.Length; player++)
            {
                map.Starts.Add(player + " " + (2 + (player * 10)) + " 2");
            }

            Map parsed = MapLoader.Parse(map.Build(), "combat.map", Data);
            var players = new List<PlayerSetup>();
            for (int player = 0; player < teams.Length; player++)
            {
                players.Add(new PlayerSetup(teams[player], player % 2 == 0 ? "elves" : "undead"));
            }

            return new Simulation(seed, parsed, Data, new MatchSettings(players, "normal", startingResources));
        }

        /// <summary>Vytvoří jednotku typu <paramref name="unitId"/> hráče <paramref name="owner"/> na středu dlaždice [x, y].</summary>
        public static Entity Spawn(this World world, int owner, string unitId, int x, int y)
        {
            return world.CreateUnit(owner, Unit(unitId), new TileCoord(x, y).Center);
        }

        /// <summary>Postaví hotovou budovu typu <paramref name="buildingId"/> hráče <paramref name="owner"/>.</summary>
        public static Building Place(this World world, int owner, string buildingId, int x, int y)
        {
            return world.CreateBuilding(owner, Data.GetBuilding(buildingId), new TileCoord(x, y));
        }

        /// <summary>Životy jednotky jako Fix (pro čitelnost testů).</summary>
        public static Fix Hp(this Entity unit) => unit.Combatant!.Hp;

        /// <summary>True, pokud jednotka ještě existuje (nezemřela).</summary>
        public static bool IsAlive(this World world, Entity unit) => world.TryGetEntity(unit.Id, out _);

        /// <summary>Příkaz k útoku jednotek na cíl v aktuálním kroku.</summary>
        public static void Attack(this Simulation simulation, int player, Entity target, params Entity[] units)
        {
            simulation.Attack(player, target.Id, units);
        }

        /// <summary>Příkaz k útoku jednotek na cíl (ID jednotky nebo budovy) v aktuálním kroku.</summary>
        public static void Attack(this Simulation simulation, int player, EntityId target, params Entity[] units)
        {
            var ids = new EntityId[units.Length];
            for (int i = 0; i < units.Length; i++)
            {
                ids[i] = units[i].Id;
            }

            simulation.Order(tick => new AttackCommand(player, tick, ids, target));
        }

        private static GameData LoadData()
        {
            using var fixture = new DataFixture();
            fixture.Write("races/elves/units/" + AirMelee + ".json", UnitJson(AirMelee, "melee", "melee", "air", damage: 20, damageType: "normal", range: "1", cooldown: 10, speed: "3/10", maxHp: 300));
            fixture.Write("races/elves/units/" + AirRanged + ".json", UnitJson(AirRanged, "ranged", "ranged", "air", damage: 15, damageType: "pierce", range: "5", cooldown: 12, speed: "1/2", maxHp: 300));
            fixture.Write("races/elves/units/" + AntiAirMelee + ".json", UnitJson(AntiAirMelee, "melee", "melee", "ground", damage: 20, damageType: "normal", range: "1", cooldown: 10, speed: "3/10", maxHp: 300, extra: "\"can_target_air\": true,"));
            fixture.Write("races/elves/units/" + NoGroundRanged + ".json", UnitJson(NoGroundRanged, "ranged", "ranged", "ground", damage: 15, damageType: "pierce", range: "5", cooldown: 12, speed: "3/10", maxHp: 300, extra: "\"can_target_ground\": false,"));
            fixture.Write("races/elves/units/" + Dummy + ".json", UnitJson(Dummy, "melee", "melee", "ground", damage: 0, damageType: "normal", range: "1", cooldown: 10, speed: "1/4", maxHp: 500, armor: 4, armorType: "heavy"));
            fixture.Write("races/elves/units/" + Glass + ".json", UnitJson(Glass, "ranged", "ranged", "ground", damage: 50, damageType: "normal", range: "5", cooldown: 10, speed: "1/4", maxHp: 10));
            return fixture.Load();
        }

        private static string UnitJson(string id, string role, string style, string movement, int damage, string damageType, string range, int cooldown, string speed, int maxHp, int armor = 0, string armorType = "light", string extra = "")
        {
            return "{\n"
                + "  \"id\": \"" + id + "\",\n"
                + "  \"race\": \"elves\",\n"
                + "  \"name\": \"Testovací " + id + "\",\n"
                + "  \"role\": \"" + role + "\",\n"
                + "  \"cost\": { \"wealth\": 100 },\n"
                + "  \"build_time\": 100,\n"
                + "  \"population\": 1,\n"
                + "  \"max_hp\": " + maxHp + ",\n"
                + "  \"hp_regen\": 0,\n"
                + "  \"armor\": " + armor + ",\n"
                + "  \"armor_type\": \"" + armorType + "\",\n"
                + "  \"attack_style\": \"" + style + "\",\n"
                + "  " + extra + "\n"
                + "  \"damage\": " + damage + ",\n"
                + "  \"damage_type\": \"" + damageType + "\",\n"
                + "  \"attack_range\": " + range + ",\n"
                + "  \"attack_cooldown\": " + cooldown + ",\n"
                + "  \"movement_type\": \"" + movement + "\",\n"
                + "  \"move_speed\": \"" + speed + "\",\n"
                + "  \"collision_radius\": \"2/5\",\n"
                + "  \"sight_range\": 9,\n"
                + "  \"abilities\": [],\n"
                + "  \"visual\": { \"shape\": \"sphere\", \"color\": \"#FFFFFF\" }\n"
                + "}\n";
        }
    }
}
