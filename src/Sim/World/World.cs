using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.Systems.Movement;
using Rts.Sim.Systems.Pathfinding;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Celý stav simulace v jednom objektu: číslo kroku, generátor náhody,
    /// všechny entity a ložiska surovin. Co tu není, není ve hře – a co tu je,
    /// musí být v hashi i ve snapshotu. Výjimkou je <see cref="Map"/>: statický
    /// vstup zápasu, který se do hashe ani snapshotu nedává (CLAUDE.md, sekce 4).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Úložiště entit = dvě struktury se stejným obsahem:
    /// <list type="bullet">
    /// <item><c>entities</c> – seznam seřazený podle <see cref="EntityId"/>.
    /// Slouží k ITERACI. ID se přidělují vzestupně, takže nová entita
    /// patří vždy na konec a seznam zůstává seřazený bez řazení.</item>
    /// <item><c>byId</c> – slovník ID → entita. Slouží POUZE k vyhledávání
    /// (O(1)), nikdy se přes něj neiteruje.</item>
    /// </list>
    /// </para>
    /// <para>
    /// DETERMINISMUS: pořadí iterace <c>Dictionary</c> není zaručené (závisí
    /// na historii vkládání a mazání), proto se přes slovník nikdy neiteruje.
    /// Alternativa <c>SortedDictionary</c> by byla také správná, ale je to
    /// strom – iterace i vyhledávání jsou pomalejší (O(log n), špatná práce
    /// s cache procesoru), což by se u ~1 600 jednotek každý krok projevilo.
    /// </para>
    /// <para>
    /// Ložiska surovin mají vlastní seznam se stejným principem (seřazený
    /// seznam + slovník jen pro hledání), ale ID berou ze SPOLEČNÉ řady
    /// s jednotkami – jedno ID tak nikdy neoznačuje dvě věci.
    /// </para>
    /// <para>
    /// Skupiny pohybu (<see cref="MoveGroup"/>, úkol 3.2) mají také seřazený
    /// seznam + slovník; čísla berou z vlastní řady čísel rozkazů
    /// (<c>nextMoveOrderId</c>), aby rozkazy neměnily ID budoucích jednotek.
    /// </para>
    /// </remarks>
    public sealed class World
    {
        /// <summary>Značka na začátku snapshotu („RTSW“) – rozpozná cizí soubor.</summary>
        private const int SnapshotMagic = 0x57535452;

        /// <summary>
        /// Verze formátu snapshotu. Při každé změně uložených dat se zvýší,
        /// aby šlo staré uložené hry rozpoznat (a případně převést).
        /// Verze 2: přibyl otisk mapy a ložiska surovin.
        /// Verze 3: stav pohybu jednotek (způsob pohybu, poloměr, cesta, rozkaz)
        /// a skupiny pohybu s flow fieldem.
        /// Verze 4: skupina pohybu má limit ceny zkráceného flow fieldu (úkol 3.3).
        /// Verze 5: týmy hráčů a stanoviště jednotek (úkol 3.4).
        /// Verze 6: dávání přednosti (pravidlo B) a trpělivost příchodu (úkol 3.5).
        /// Verze 7: cílová místa přidělovaná až u cíle (3.6–3.10) a stáří stanoviště (4.9).
        /// Verze 8: typy a velikost ložisek, dohled jednotek, tým skupiny pohybu,
        /// mlha války – prozkoumané dlaždice a znalost týmů (úkol 3.6).
        /// Verze 9: rasy a zásoby surovin hráčů (úkol 4.1).
        /// Verze 10: budovy, budovy ve znalosti týmů, těžba stavitelů (úkol 4.2).
        /// Verze 11: stav a průběh stavby budov, stavba stavitelů (úkol 4.3).
        /// Verze 12: limit populace, typ jednotky a skupina cílových míst entit,
        /// fronta výroby a bod shromáždění budov (úkol 4.4).
        /// Verze 13: nejvíc stavitelů na stavbě a délka fronty výroby, zaplacená
        /// cena položek fronty a stavby, průběh stavby v jednotkách 1/60 kroku (úkol 4.5).
        /// Verze 14: uhýbání jednotce téhož rozkazu – komu a od kdy (úkol 5.0 A).
        /// Verze 15: souboj – životy a útok jednotek, poškození budov, prohra hráčů
        /// a výsledek zápasu (úkol 5.1).
        /// Verze 16: schopnosti – mana, cooldowny schopností, rozpracované léčení
        /// aurou a čekající seslání (úkol 5.2).
        /// Verze 17: rozkaz útoku za pohybu – příznak, cílový bod a puštěný cíl (úkol 5.3).
        /// Verze 18: bod shromáždění na nepřátelském objektu (budova) a cíl bodu
        /// shromáždění u útoku za pohybu (jednotka) – úkol 5.4.
        /// Verze 19: následování spřátelené jednotky – cíl, poslední známá pozice,
        /// přeplánování, rozkaz a cílová místa (úkol 5.5).
        /// Verze 20: povolení ladicích příkazů (doplněk úkolu 6.4).
        /// </summary>
        private const int SnapshotVersion = 20;

        /// <summary>Hodnota <see cref="WinningTeam"/>, dokud zápas běží nebo když nevyhrál nikdo (remíza).</summary>
        public const int NoTeam = -1;

        /// <summary>
        /// Limit populace světa vytvořeného BEZ herních dat (testy pohybu). Ve hře
        /// se limit bere z <c>match.json</c> (<see cref="MatchOptions.PopulationLimit"/>);
        /// hodnota je stejná jako v CLAUDE.md (200), aby se testy chovaly jako hra.
        /// </summary>
        private const int DefaultPopulationLimit = 200;

        /// <summary>Nejvíc stavitelů na stavbě ve světě BEZ herních dat – stejně jako v <c>match.json</c> (5).</summary>
        private const int DefaultMaxBuildersPerSite = 5;

        /// <summary>Nejdelší fronta výroby ve světě BEZ herních dat – stejně jako v <c>match.json</c> (5).</summary>
        private const int DefaultProductionQueueLimit = 5;

        /// <summary>Bohatost surovin „beze změny“ (100 %) – svět vytvořený bez nastavení zápasu.</summary>
        private const int NeutralPercent = 100;

        /// <summary>
        /// Nejmenší zásoba ložiska po vynásobení bohatostí. Ložisko se zásobou 0
        /// by bylo vyčerpané už na startu – podle typu by hned zmizelo nebo
        /// blokovalo bez užitku. Nastává jen pro zásobu 1 při bohatosti pod 100 %.
        /// </summary>
        private const int MinScaledDepositAmount = 1;

        private readonly List<Entity> entities = new List<Entity>();
        private readonly Dictionary<EntityId, Entity> byId = new Dictionary<EntityId, Entity>();
        private readonly List<ResourceDeposit> deposits = new List<ResourceDeposit>();
        private readonly Dictionary<EntityId, ResourceDeposit> depositsById = new Dictionary<EntityId, ResourceDeposit>();
        private readonly List<Building> buildings = new List<Building>();
        private readonly Dictionary<EntityId, Building> buildingsById = new Dictionary<EntityId, Building>();

        /// <summary>
        /// Hlášky pro hráče z posledního kroku (úkol 4.3). VÝSTUP, ne stav: nejsou
        /// v hashi ani ve snapshotu a simulace je nečte (viz <see cref="PlayerNotification"/>).
        /// </summary>
        private readonly List<PlayerNotification> notifications = new List<PlayerNotification>();

        /// <summary>
        /// Jak daleko (v dlaždicích od okraje plochy) se hledá volné místo pro
        /// jednotky, které musí z plochy stavby odejít, a pro náhradní stanoviště.
        /// </summary>
        private const int MaxFreeTileSearchRadius = 16;
        private readonly List<MoveGroup> moveGroups = new List<MoveGroup>();
        private readonly Dictionary<int, MoveGroup> moveGroupsById = new Dictionary<int, MoveGroup>();

        /// <summary>Hodnota ID, která se přidělí příští nové entitě nebo ložisku.</summary>
        private int nextEntityId = 1;

        /// <summary>Číslo, které dostane příští rozkaz k pohybu nebo skupina pohybu.</summary>
        private int nextMoveOrderId = 1;

        /// <summary>Skutečné překážky na dlaždicích (odvozené z ložisek).</summary>
        private readonly ObstacleLayer obstacles;

        /// <summary>Mlha války a znalost týmů.</summary>
        private readonly FogOfWar fog;

        /// <summary>Odvozená data pohybu – vytvoří se až při prvním použití (viz <see cref="Navigation"/>).</summary>
        private NavigationRuntime? navigation;

        /// <summary>
        /// Tým každého hráče (index = PlayerId, 0 až <see cref="GameWorld.Map.MaxPlayers"/> − 1).
        /// Nastavení zápasu – po vytvoření světa se nemění.
        /// </summary>
        private readonly int[] teams = DefaultTeams();

        /// <summary>
        /// Zásoba surovin každého hráče (index = PlayerId). Hráči bez nastavení
        /// zápasu mají prázdnou sadu.
        /// </summary>
        private readonly PlayerResources[] playerResources = EmptyResources();

        /// <summary>
        /// Rasa každého hráče (index = PlayerId; prázdný text = hráč bez rasy).
        /// Ve stavu je, protože na ní budou záviset další systémy (co hráč
        /// smí stavět a vyrábět) a uložená hra ji musí obnovit.
        /// </summary>
        private readonly string[] playerRaces = EmptyRaces();

        /// <summary>
        /// Vlastnil hráč někdy budovu (i základy)? Prohra „přišel o všechny budovy“
        /// (úkol 5.1) se týká jen hráčů, kteří nějakou měli – hráč bez budov od
        /// začátku (testy pohybu a těžby) neprohrává. Ve hře má každý hráč od startu
        /// hlavní budovu. Index = PlayerId. Stav hry (hash, snapshot).
        /// </summary>
        private readonly bool[] playerHadBuilding = new bool[GameWorld.Map.MaxPlayers];

        /// <summary>Je hráč poražený (úkol 5.1)? Index = PlayerId. Stav hry (hash, snapshot).</summary>
        private readonly bool[] playerDefeated = new bool[GameWorld.Map.MaxPlayers];

        /// <summary>
        /// True, když zápas skončil – zbyl nejvýš jeden tým s neporaženým hráčem
        /// (<see cref="Systems.MatchRules"/>). Simulace pak dál běží (prezentace
        /// může dohrát animace), ale výsledek se už nemění.
        /// </summary>
        public bool IsMatchOver { get; internal set; }

        /// <summary>Vítězný tým po konci zápasu; <see cref="NoTeam"/> = zápas běží, nebo remíza.</summary>
        public int WinningTeam { get; internal set; } = NoTeam;

        /// <summary>True, pokud hráč někdy vlastnil budovu (týká se ho prohra ztrátou budov).</summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public bool HadBuilding(int playerId) => playerHadBuilding[CheckedPlayer(playerId)];

        /// <summary>True, pokud je hráč poražený (přišel o všechny budovy, úkol 5.1).</summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public bool IsDefeated(int playerId) => playerDefeated[CheckedPlayer(playerId)];

        /// <summary>Označí hráče jako poraženého (volá <see cref="Systems.MatchRules"/>).</summary>
        internal void MarkDefeated(int playerId)
        {
            playerDefeated[CheckedPlayer(playerId)] = true;
        }

        /// <summary>Vrátí <paramref name="playerId"/>, nebo vyhodí výjimku pro neplatné číslo hráče.</summary>
        private static int CheckedPlayer(int playerId)
        {
            return IsValidPlayer(playerId)
                ? playerId
                : throw new ArgumentOutOfRangeException(nameof(playerId), "Neplatné číslo hráče " + playerId + ".");
        }

        /// <summary>
        /// Limit populace hráče (úkol 4.4). Nastavení zápasu z dat – ve stavu je,
        /// protože snapshot se načítá bez herních dat a výroba podle něj rozhoduje.
        /// </summary>
        public int PopulationLimit { get; internal set; } = DefaultPopulationLimit;

        /// <summary>
        /// Kolik stavitelů smí stavět na jedné budově současně (úkol 4.5,
        /// <see cref="MatchOptions.MaxBuildersPerSite"/>). Další čekají u stavby.
        /// Pravidlo zápasu – ve stavu je ze stejného důvodu jako <see cref="PopulationLimit"/>.
        /// </summary>
        public int MaxBuildersPerSite { get; private set; } = DefaultMaxBuildersPerSite;

        /// <summary>
        /// Nejdelší fronta výroby jedné budovy včetně rozpracované položky
        /// (úkol 4.5, <see cref="MatchOptions.ProductionQueueLimit"/>).
        /// </summary>
        public int ProductionQueueLimit { get; private set; } = DefaultProductionQueueLimit;

        /// <summary>
        /// Smí se v zápasu použít ladicí příkazy (<see cref="Commands.DebugCommand"/>)?
        /// Volba zápasu (<see cref="MatchSettings.AllowDebugCommands"/>). DETERMINISMUS:
        /// rozhoduje o platnosti příkazů, proto patří do stavu, hashe i snapshotu.
        /// </summary>
        public bool DebugCommandsAllowed { get; private set; }

        /// <summary>Nejdelší id rasy, které snapshot přijme (pojistka proti poškozenému souboru).</summary>
        private const int MaxSnapshotRaceIdLength = 64;

        /// <summary>
        /// Vytvoří svět na kroku 0: generátor náhody ze seedu zápasu, mapa
        /// a ložiska surovin podle mapy. Jednotky zatím žádné.
        /// </summary>
        /// <remarks>
        /// Ložiska dostanou ID 1, 2, 3… v pořadí ze souboru mapy – dřív než
        /// jakákoli jednotka. DETERMINISMUS: stejná mapa = stejná ID ložisek.
        /// </remarks>
        /// <param name="seed">Seed zápasu.</param>
        /// <param name="map">Mapa zápasu (herní vrstva).</param>
        public World(ulong seed, Map map)
            : this(seed, map, Array.Empty<int>())
        {
        }

        /// <summary>
        /// Vytvoří svět na kroku 0 s rozdělením hráčů do týmů.
        /// </summary>
        /// <param name="seed">Seed zápasu.</param>
        /// <param name="map">Mapa zápasu (herní vrstva).</param>
        /// <param name="playerTeams">
        /// Tým hráče podle PlayerId (např. 2v2: <c>{ 0, 0, 1, 1 }</c>). Hráči, kteří
        /// v seznamu chybí, hrají každý sám za sebe (tým = jejich PlayerId).
        /// Čísla týmů 0 až <see cref="GameWorld.Map.MaxPlayers"/> − 1.
        /// </param>
        /// <exception cref="ArgumentException">Pro příliš dlouhý seznam nebo neplatné číslo týmu.</exception>
        public World(ulong seed, Map map, IReadOnlyList<int> playerTeams)
            : this(SimRandom.FromSeed(seed), map)
        {
            if (playerTeams == null)
            {
                throw new ArgumentNullException(nameof(playerTeams));
            }

            if (playerTeams.Count > GameWorld.Map.MaxPlayers)
            {
                throw new ArgumentException("Hráčů může být nejvýš " + GameWorld.Map.MaxPlayers + ".", nameof(playerTeams));
            }

            for (int player = 0; player < playerTeams.Count; player++)
            {
                if (!IsValidPlayer(playerTeams[player]))
                {
                    throw new ArgumentException("Neplatné číslo týmu " + playerTeams[player] + ".", nameof(playerTeams));
                }

                teams[player] = playerTeams[player];
            }

            CreateInitialDeposits(NeutralPercent);
        }

        /// <summary>
        /// Vytvoří svět na kroku 0 podle nastavení zápasu: týmy hráčů, zásoby
        /// surovin hráčů podle rasy a volby startovních surovin, ložiska mapy
        /// se zásobou vynásobenou bohatostí surovin (CLAUDE.md, „Nastavení zápasu“).
        /// </summary>
        /// <remarks>
        /// Násobení je celočíselné a zaokrouhluje dolů
        /// (<see cref="MatchOptions.ApplyPercent"/>): ložisko 5 při bohatosti
        /// 50 % má 2. DETERMINISMUS: žádný float, výsledek je na všech počítačích stejný.
        /// </remarks>
        /// <param name="seed">Seed zápasu.</param>
        /// <param name="map">Mapa zápasu, načtená se stejnými daty <paramref name="data"/>.</param>
        /// <param name="data">Herní data (rasy, volby zápasu).</param>
        /// <param name="settings">Nastavení zápasu.</param>
        /// <exception cref="ArgumentException">
        /// Pro víc hráčů, než má mapa startů, neplatný tým, neznámou rasu nebo
        /// volbu, nebo mapu načtenou s jinými daty.
        /// </exception>
        public World(ulong seed, Map map, GameData data, MatchSettings settings)
            : this(SimRandom.FromSeed(seed), map)
        {
            if (data == null)
            {
                throw new ArgumentNullException(nameof(data));
            }

            if (settings == null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            if (!ReferenceEquals(map.Movement, data.Movement))
            {
                throw new ArgumentException("Mapa byla načtena s jinými herními daty.", nameof(data));
            }

            if (settings.Players.Count > map.PlayerCount)
            {
                throw new ArgumentException("Hráčů je " + settings.Players.Count + ", mapa má jen " + map.PlayerCount + " startů.", nameof(settings));
            }

            DebugCommandsAllowed = settings.AllowDebugCommands;
            PopulationLimit = data.Match.PopulationLimit;
            MaxBuildersPerSite = data.Match.MaxBuildersPerSite;
            ProductionQueueLimit = data.Match.ProductionQueueLimit;
            PercentOption richness = data.Match.FindResourceRichness(settings.ResourceRichness)
                ?? throw new ArgumentException("Neznámá bohatost surovin \"" + settings.ResourceRichness + "\".", nameof(settings));
            PercentOption starting = data.Match.FindStartingResources(settings.StartingResources)
                ?? throw new ArgumentException("Neznámé startovní suroviny \"" + settings.StartingResources + "\".", nameof(settings));

            for (int player = 0; player < settings.Players.Count; player++)
            {
                PlayerSetup setup = settings.Players[player];
                if (!IsValidPlayer(setup.Team))
                {
                    throw new ArgumentException("Neplatné číslo týmu " + setup.Team + " hráče " + player + ".", nameof(settings));
                }

                RaceDef race;
                try
                {
                    race = data.GetRace(setup.RaceId);
                }
                catch (KeyNotFoundException exception)
                {
                    throw new ArgumentException("Hráč " + player + ": " + exception.Message, nameof(settings), exception);
                }

                teams[player] = setup.Team;
                playerRaces[player] = race.Id;
                var amounts = new int[race.Resources.Count];
                for (int i = 0; i < amounts.Length; i++)
                {
                    amounts[i] = MatchOptions.ApplyPercent(race.GetStartingAmount(race.Resources[i]), starting.Percent);
                }

                playerResources[player] = new PlayerResources(race.Resources, amounts);
            }

            CreateInitialDeposits(richness.Percent);
        }

        /// <summary>
        /// Vytvoří ložiska mapy se zásobou vynásobenou <paramref name="richnessPercent"/>.
        /// </summary>
        /// <remarks>
        /// Ložiska dostanou ID 1, 2, 3… v pořadí ze souboru mapy – dřív než
        /// jakákoli jednotka. DETERMINISMUS: stejná mapa = stejná ID ložisek.
        /// </remarks>
        private void CreateInitialDeposits(int richnessPercent)
        {
            foreach (MapDeposit mapDeposit in Map.Deposits)
            {
                int amount = Math.Max(MinScaledDepositAmount, MatchOptions.ApplyPercent(mapDeposit.Amount, richnessPercent));
                var deposit = new ResourceDeposit(AllocateId(), mapDeposit.Type, mapDeposit.Origin, amount);
                AddDeposit(deposit);

                // Počáteční stav mapy znají všechny týmy (rozhodnutí úkolu 3.6) –
                // v mlze je neznámá jen ZMĚNA, ne to, co na mapě bylo od začátku.
                for (int team = 0; team < FogOfWar.TeamCount; team++)
                {
                    fog.GetKnowledge(team).AddInitial(deposit);
                }
            }
        }

        private World(SimRandom random, Map map)
        {
            Random = random;
            Map = map ?? throw new ArgumentNullException(nameof(map));
            obstacles = new ObstacleLayer(map.Width, map.Height);
            fog = new FogOfWar(map, obstacles);
        }

        /// <summary>
        /// Herní vrstva mapy (terén, starty, oblasti dosažitelnosti).
        /// Neměnná, není v hashi ani ve snapshotu.
        /// </summary>
        public Map Map { get; }

        /// <summary>
        /// Číslo kroku, který se bude provádět jako příští. Na začátku 0;
        /// každé <see cref="Simulation.Step"/> ho zvýší o 1.
        /// </summary>
        public int CurrentTick { get; internal set; }

        /// <summary>Jediný zdroj náhody simulace. Jeho stav je součástí stavu světa.</summary>
        public SimRandom Random { get; private set; }

        /// <summary>
        /// Všechny entity seřazené vzestupně podle <see cref="EntityId"/>.
        /// Jen pro čtení – v tomto pořadí je zpracovávají všechny systémy.
        /// </summary>
        public IReadOnlyList<Entity> Entities => entities;

        /// <summary>Ložiska surovin seřazená vzestupně podle <see cref="EntityId"/>.</summary>
        public IReadOnlyList<ResourceDeposit> Deposits => deposits;

        /// <summary>Budovy seřazené vzestupně podle ID (úkol 4.2), včetně rozestavěných a základů.</summary>
        public IReadOnlyList<Building> Buildings => buildings;

        /// <summary>
        /// Hlášky pro hráče vzniklé v posledním kroku (odmítnutý příkaz, stavba
        /// nezahájena, stavba hotová). Na začátku každého kroku se vyprázdní.
        /// </summary>
        public IReadOnlyList<PlayerNotification> Notifications => notifications;

        /// <summary>
        /// Přidá hlášku pro hráče (výstup kroku, ne stav). <paramref name="template"/>
        /// je česká šablona (klíč překladu), <paramref name="arguments"/> hodnoty
        /// za <c>{0}</c>, <c>{1}</c>… (viz <see cref="PlayerNotification"/>).
        /// </summary>
        internal void Notify(int playerId, NotificationKind kind, BuildProblem problem, string template, params string[] arguments)
        {
            notifications.Add(new PlayerNotification(playerId, CurrentTick, kind, problem, template, arguments));
        }

        /// <summary>Přidá hlášku o výrobě (úkol 4.4) s důvodem <paramref name="problem"/>.</summary>
        internal void Notify(int playerId, NotificationKind kind, ProductionProblem problem, string template, params string[] arguments)
        {
            notifications.Add(new PlayerNotification(playerId, CurrentTick, kind, problem, template, arguments));
        }

        /// <summary>Přidá hlášku bez důvodu (souboj a konec zápasu, úkol 5.1).</summary>
        internal void Notify(int playerId, NotificationKind kind, string template, params string[] arguments)
        {
            notifications.Add(new PlayerNotification(playerId, CurrentTick, kind, BuildProblem.None, template, arguments));
        }

        /// <summary>Přidá hlášku týkající se jednotky <paramref name="subject"/> (schopnosti 5.2, stavitel bez práce 6.3).</summary>
        internal void Notify(int playerId, NotificationKind kind, EntityId subject, string template, params string[] arguments)
        {
            notifications.Add(new PlayerNotification(playerId, CurrentTick, kind, subject, template, arguments));
        }

        /// <summary>Vyprázdní hlášky – volá <see cref="Simulation.Step"/> na začátku kroku.</summary>
        internal void ClearNotifications()
        {
            notifications.Clear();
        }

        /// <summary>
        /// Skutečné překážky na dlaždicích (ložiska, později budovy). Řídí se jimi
        /// skutečné kolize; hledání cesty plánuje podle znalosti týmu (<see cref="Fog"/>).
        /// </summary>
        public ObstacleLayer Obstacles => obstacles;

        /// <summary>Mlha války: viditelnost a znalost dynamické vrstvy po týmech.</summary>
        public FogOfWar Fog => fog;

        /// <summary>
        /// Kolikrát se kvůli změně znalosti týmu přeplánovala cesta jednotky nebo
        /// přepočítal flow field skupiny. Diagnostika pro testy a měření – není
        /// to stav hry (není v hashi ani ve snapshotu).
        /// </summary>
        public int KnowledgeReplanCount { get; internal set; }

        /// <summary>
        /// Známé překážky týmu jako pole „ID objektu na dlaždici“ – vstup pro
        /// hledání cesty (pathfinder neví víc než hráč).
        /// </summary>
        internal int[] KnownObstacles(int team) => fog.GetKnowledge(team).KnownAt;

        /// <summary>
        /// Zásoba surovin hráče <paramref name="playerId"/> (sada podle rasy a částky).
        /// Prezentace ji jen čte (HUD); mění ji jen simulace.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public PlayerResources GetResources(int playerId)
        {
            if (!IsValidPlayer(playerId))
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), "Neplatné číslo hráče " + playerId + ".");
            }

            return playerResources[playerId];
        }

        /// <summary>
        /// Id rasy hráče <paramref name="playerId"/> z nastavení zápasu; prázdný
        /// text, když svět vznikl bez nastavení zápasu nebo hráč v něm není.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public string GetRace(int playerId)
        {
            if (!IsValidPlayer(playerId))
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), "Neplatné číslo hráče " + playerId + ".");
            }

            return playerRaces[playerId];
        }

        /// <summary>True pro platné číslo hráče (i týmu): 0 až <see cref="GameWorld.Map.MaxPlayers"/> − 1.</summary>
        public static bool IsValidPlayer(int playerId) => playerId >= 0 && playerId < GameWorld.Map.MaxPlayers;

        /// <summary>Tým hráče <paramref name="playerId"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public int TeamOf(int playerId)
        {
            if (!IsValidPlayer(playerId))
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), "Neplatné číslo hráče " + playerId + ".");
            }

            return teams[playerId];
        }

        /// <summary>
        /// True, pokud jsou hráči spojenci – hrají ve stejném týmu (hráč je
        /// spojencem i sám sobě). Spojenci se při pohybu propouštějí
        /// (CLAUDE.md, sekce Pohyb) a později sdílejí výhled.
        /// </summary>
        public bool AreAllies(int playerA, int playerB) => TeamOf(playerA) == TeamOf(playerB);

        /// <summary>
        /// Vytvoří novou entitu s dalším volným ID a přidá ji do světa.
        /// </summary>
        /// <remarks>
        /// Volají ho systémy simulace a příprava zápasu (počáteční jednotky
        /// z nastavení zápasu). Prezentace ho volat nesmí – mimo přípravu
        /// zápasu se stav mění jen přes Commandy.
        /// </remarks>
        /// <param name="ownerId">Hráč, kterému entita patří.</param>
        /// <param name="position">Počáteční pozice v dlaždicích.</param>
        /// <param name="moveSpeed">Rychlost v dlaždicích za krok (z herních dat).</param>
        /// <param name="movementIndex">Způsob pohybu – index do <see cref="MovementRules.MovementTypes"/>.</param>
        /// <param name="collisionRadius">Poloměr kolize v dlaždicích (0 až <see cref="DataLimits.MaxCollisionRadius"/>).</param>
        /// <returns>Nově vytvořená entita.</returns>
        /// <exception cref="ArgumentOutOfRangeException">
        /// Pro zápornou rychlost, neplatný způsob pohybu nebo poloměr, pozici mimo
        /// svět nebo na dlaždici, kam způsob pohybu nesmí (jednotka by tam uvízla).
        /// </exception>
        public Entity CreateEntity(int ownerId, FixVec2 position, Fix moveSpeed, int movementIndex, Fix collisionRadius)
        {
            return CreateEntity(ownerId, position, moveSpeed, movementIndex, collisionRadius, Fix.Zero);
        }

        /// <summary>
        /// Vytvoří novou entitu s dohledem <paramref name="sightRange"/> (mlha války).
        /// </summary>
        /// <param name="ownerId">Hráč, kterému entita patří.</param>
        /// <param name="position">Počáteční pozice v dlaždicích.</param>
        /// <param name="moveSpeed">Rychlost v dlaždicích za krok.</param>
        /// <param name="movementIndex">Způsob pohybu.</param>
        /// <param name="collisionRadius">Poloměr kolize v dlaždicích.</param>
        /// <param name="sightRange">Dohled v dlaždicích (0 = vidí jen svou dlaždici).</param>
        /// <returns>Nově vytvořená entita.</returns>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné hodnoty nebo pozici na neprůchozí dlaždici či překážce.</exception>
        public Entity CreateEntity(int ownerId, FixVec2 position, Fix moveSpeed, int movementIndex, Fix collisionRadius, Fix sightRange)
        {
            if (sightRange < Fix.Zero || sightRange > DataLimits.MaxDistance)
            {
                throw new ArgumentOutOfRangeException(nameof(sightRange), "Dohled je mimo povolený rozsah.");
            }

            if (!IsValidPlayer(ownerId))
            {
                throw new ArgumentOutOfRangeException(nameof(ownerId), "Neplatné číslo hráče " + ownerId + ".");
            }

            if (moveSpeed < Fix.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(moveSpeed), "Rychlost nesmí být záporná.");
            }

            if (movementIndex < 0 || movementIndex >= Map.Movement.MovementTypes.Count)
            {
                throw new ArgumentOutOfRangeException(nameof(movementIndex), "Neznámý způsob pohybu " + movementIndex + ".");
            }

            if (collisionRadius < Fix.Zero || collisionRadius > DataLimits.MaxCollisionRadius)
            {
                throw new ArgumentOutOfRangeException(nameof(collisionRadius), "Poloměr kolize je mimo povolený rozsah.");
            }

            if (!IsInsideWorld(position))
            {
                throw new ArgumentOutOfRangeException(nameof(position), "Pozice je mimo svět.");
            }

            TileCoord tile = TileCoord.FromPosition(position);
            if (!Map.IsPassable(movementIndex, tile.X, tile.Y))
            {
                throw new ArgumentOutOfRangeException(nameof(position), "Dlaždice " + tile + " je pro tento způsob pohybu neprůchozí.");
            }

            if (Map.Movement.MovementTypes[movementIndex].UsesPathfinding && obstacles.IsBlocked(tile))
            {
                throw new ArgumentOutOfRangeException(nameof(position), "Na dlaždici " + tile + " stojí překážka.");
            }

            var entity = new Entity(AllocateId(), ownerId, position, moveSpeed, movementIndex, collisionRadius, sightRange);
            Add(entity);
            return entity;
        }

        /// <summary>
        /// Vytvoří jednotku podle jejích herních dat (rychlost, způsob pohybu, poloměr).
        /// Stavitel (role <c>builder</c>) dostane komponenty těžby (<see cref="Gatherer"/>)
        /// a stavby (<see cref="Constructor"/>).
        /// </summary>
        /// <param name="ownerId">Hráč, kterému jednotka patří.</param>
        /// <param name="unit">Definice jednotky z <c>/data</c>.</param>
        /// <param name="position">Počáteční pozice v dlaždicích.</param>
        /// <returns>Nově vytvořená jednotka.</returns>
        /// <exception cref="ArgumentException">Když způsob pohybu jednotky na mapě neexistuje.</exception>
        public Entity CreateUnit(int ownerId, UnitDef unit, FixVec2 position)
        {
            if (unit == null)
            {
                throw new ArgumentNullException(nameof(unit));
            }

            int movementIndex = Map.Movement.IndexOfMovement(unit.MovementType);
            if (movementIndex < 0)
            {
                throw new ArgumentException("Způsob pohybu \"" + unit.MovementType + "\" jednotky " + unit.Id + " neexistuje.", nameof(unit));
            }

            Entity entity = CreateEntity(ownerId, position, unit.MoveSpeed, movementIndex, unit.CollisionRadius, unit.SightRange);
            entity.UnitType = unit;

            // Souboj (úkol 5.1): každá jednotka z dat má životy a může útočit;
            // od úkolu 5.2 i manu, cooldowny schopností a počítadla aur.
            // Mana při vzniku: 50 % max_mana zaokrouhleno dolů (rozhodnuto 12/2026, v datech).
            entity.Combatant = new Combatant(unit, Map.AuraAbilities.Count, Map.Combat.StartingMana(unit.MaxMana));
            if (unit.Role == UnitRole.Builder)
            {
                // Komponenta těžby jen pro stavitele (úkol 4.2).
                entity.Gatherer = new Gatherer(unit.GatherRate, unit.CarryCapacity);
                entity.Constructor = new Constructor(unit.CanBuild);
            }

            return entity;
        }

        /// <summary>
        /// Vytvoří ložisko typu <paramref name="type"/> s levým horním rohem
        /// <paramref name="origin"/> a plnou zásobou z typu. Je to změna dynamické
        /// vrstvy: týmy, které místo právě vidí, ji poznají hned, ostatní až ve
        /// chvíli, kdy místo uvidí (CLAUDE.md, „Mlha války a znalost týmu“).
        /// </summary>
        /// <remarks>
        /// Slouží i jako „testovací blokující objekt“ (úkol 3.6), dokud nejsou
        /// budovy. Jako <see cref="CreateEntity(int, FixVec2, Fix, int, Fix)"/> ho
        /// volají systémy simulace, příprava zápasu a testy – ne prezentace.
        /// Stanoviště jednotek, která by skončila pod ložiskem, se zapomenou
        /// (jednotka zůstane stát, kde je) – PROVIZORNÍ; budovy je už nahrazují
        /// nejbližším volným místem (úkol 4.3, <see cref="ReplaceHomesInside"/>).
        /// </remarks>
        /// <returns>Nové ložisko.</returns>
        /// <exception cref="ArgumentException">
        /// Když ložisko přesahuje mapu, překrývá se s jiným objektem nebo by
        /// zakrylo pozemní, vodní či hybridní jednotku (ta by v něm uvízla).
        /// </exception>
        public ResourceDeposit CreateDeposit(DepositTypeDef type, TileCoord origin)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            if (Map.FindDepositType(type.Id) != type)
            {
                throw new ArgumentException("Typ ložiska \"" + type.Id + "\" nepatří k datům mapy.", nameof(type));
            }

            if (!IsAreaFree(origin, type.Width, type.Height))
            {
                throw new ArgumentException("Ložisko na " + origin + " přesahuje mapu nebo se překrývá s jiným objektem.", nameof(origin));
            }

            var deposit = new ResourceDeposit(AllocateId(), type, origin, type.Amount);
            foreach (Entity entity in entities)
            {
                if (Map.Movement.MovementTypes[entity.MovementIndex].UsesPathfinding && deposit.Covers(TileCoord.FromPosition(entity.Position)))
                {
                    throw new ArgumentException("Ložisko na " + origin + " by zakrylo jednotku " + entity.Id + ".", nameof(origin));
                }
            }

            foreach (Entity entity in entities)
            {
                if (entity.HasHome && deposit.Covers(TileCoord.FromPosition(entity.Home)))
                {
                    entity.ClearHome();
                }
            }

            AddDeposit(deposit);
            Systems.VisionSystem.OnRealityChanged(this, deposit.Origin, deposit.Width, deposit.Height);
            return deposit;
        }

        /// <summary>
        /// Odstraní ložisko z mapy a uvolní jeho dlaždice (vytěžený strom
        /// s <c>on_depleted: remove</c>, testovací objekt). Týmy, které místo
        /// nevidí, si ložisko pamatují dál a obcházejí ho, dokud místo neuvidí.
        /// </summary>
        /// <exception cref="ArgumentException">Když ložisko neexistuje.</exception>
        public void RemoveDeposit(EntityId id)
        {
            if (!depositsById.TryGetValue(id, out ResourceDeposit? deposit))
            {
                throw new ArgumentException("Ložisko " + id + " neexistuje.", nameof(id));
            }

            deposits.Remove(deposit);
            depositsById.Remove(id);
            obstacles.Clear(deposit.Origin, deposit.Width, deposit.Height);
            Systems.VisionSystem.OnRealityChanged(this, deposit.Origin, deposit.Width, deposit.Height);
        }

        /// <summary>
        /// Zásoba ložiska se změnila (těžba): týmy, které ložisko právě vidí,
        /// si zapamatují novou zásobu. Ostatní mají dál naposledy viděný stav.
        /// </summary>
        /// <remarks>
        /// Tým „vidí“ objekt, když vidí aspoň jednu jeho dlaždici (rozhodnutí 3.6).
        /// Na průchodnost to vliv nemá, přeplánování proto není potřeba.
        /// </remarks>
        internal void OnDepositAmountChanged(ResourceDeposit deposit)
        {
            for (int team = 0; team < FogOfWar.TeamCount; team++)
            {
                TeamKnowledge knowledge = fog.GetKnowledge(team);
                if (knowledge.Find(deposit.Id) != null && IsAnyTileVisible(team, deposit.Origin, deposit.Width, deposit.Height))
                {
                    knowledge.UpdateAmount(deposit.Id, deposit.Amount);
                }
            }
        }

        /// <summary>
        /// Postaví HOTOVOU budovu typu <paramref name="type"/> pro hráče
        /// <paramref name="ownerId"/> s levým horním rohem <paramref name="origin"/>
        /// (příprava zápasu – startovní hlavní budova – a testy; ve hře budovy
        /// vznikají stavbou, <see cref="Systems.ConstructionSystem"/>).
        /// </summary>
        /// <remarks>
        /// <para>
        /// Budova je změna dynamické vrstvy jako ložisko: zablokuje dlaždice,
        /// týmy, které místo vidí, ji poznají hned. Tým VLASTNÍKA ji zná vždy
        /// (CLAUDE.md: „vlastní a spojenecké objekty zná vždy“). Budova má
        /// dohled (<see cref="BuildingDef.SightRange"/>) jako jednotka.
        /// </para>
        /// <para>
        /// Kontroluje jen to, co hlídá i ložisko (mapa, překryv, jednotky pod
        /// budovou) – povolený terén a cenu hlídá až stavba (úkol 4.3).
        /// Stanoviště jednotek pod budovou se nahradí nejbližším volným místem.
        /// </para>
        /// <para>
        /// Volají ho příprava zápasu, systémy simulace a testy – ne prezentace.
        /// </para>
        /// </remarks>
        /// <returns>Nová budova.</returns>
        /// <exception cref="ArgumentException">
        /// Pro typ, který nepatří k datům mapy, budovu přesahující mapu nebo
        /// překrývající jiný objekt, nebo zakrývající pozemní, vodní či hybridní jednotku.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public Building CreateBuilding(int ownerId, BuildingDef type, TileCoord origin)
        {
            if (type == null)
            {
                throw new ArgumentNullException(nameof(type));
            }

            if (!IsValidPlayer(ownerId))
            {
                throw new ArgumentOutOfRangeException(nameof(ownerId), "Neplatné číslo hráče " + ownerId + ".");
            }

            if (Map.FindBuildingType(type.Id) != type)
            {
                throw new ArgumentException("Typ budovy \"" + type.Id + "\" nepatří k datům mapy.", nameof(type));
            }

            if (!IsAreaFree(origin, type.Width, type.Height))
            {
                throw new ArgumentException("Budova na " + origin + " přesahuje mapu nebo se překrývá s jiným objektem.", nameof(origin));
            }

            var building = new Building(AllocateId(), ownerId, type, origin, BuildingState.Complete, type.BuildTime * Systems.ConstructionSystem.WorkUnitsPerTick, Array.Empty<ResourceAmount>());
            foreach (Entity entity in entities)
            {
                if (Map.Movement.MovementTypes[entity.MovementIndex].UsesPathfinding && building.Covers(TileCoord.FromPosition(entity.Position)))
                {
                    throw new ArgumentException("Budova na " + origin + " by zakryla jednotku " + entity.Id + ".", nameof(origin));
                }
            }

            AddBuilding(building);
            playerHadBuilding[ownerId] = true;
            ReplaceHomesInside(building.Origin, building.Width, building.Height);
            Systems.VisionSystem.OnRealityChanged(this, building.Origin, building.Width, building.Height, TeamOf(ownerId));
            return building;
        }

        /// <summary>
        /// Zahájí stavbu: vytvoří ZÁKLADY budovy (úkol 4.3). Základy ještě
        /// neblokují pohyb – jednotky na ploše z ní nejdřív odejdou
        /// (<see cref="Systems.ConstructionSystem"/>), pak se plocha zablokuje
        /// (<see cref="PlaceFoundation"/>). Kontrolu místa a odečtení ceny dělá volající;
        /// budova si zaplacenou cenu <paramref name="paidCost"/> uloží (vracení při zrušení, úkol 4.5).
        /// </summary>
        internal Building StartConstruction(int ownerId, BuildingDef type, TileCoord origin, IReadOnlyList<ResourceAmount> paidCost)
        {
            var building = new Building(AllocateId(), ownerId, type, origin, BuildingState.Foundation, 0, paidCost);
            buildings.Add(building);
            buildingsById.Add(building.Id, building);
            playerHadBuilding[ownerId] = true;
            return building;
        }

        /// <summary>
        /// Plocha základů je prázdná: budova se zapíše do překážek a je „ve stavbě“.
        /// Stanoviště uvnitř se nahradí nejbližším volným místem; tým vlastníka
        /// budovu zná hned, ostatní týmy až ji uvidí.
        /// </summary>
        internal void PlaceFoundation(Building building)
        {
            building.State = BuildingState.UnderConstruction;
            obstacles.Place(building.Id.Value, building.Origin, building.Width, building.Height);
            ReplaceHomesInside(building.Origin, building.Width, building.Height);
            Systems.VisionSystem.OnRealityChanged(this, building.Origin, building.Width, building.Height, TeamOf(building.OwnerId));
        }

        /// <summary>
        /// Odstraní jednotku ze světa – smrt v souboji nebo zánik jednotek poraženého
        /// hráče (úkol 5.1). ID se už nikdy nepoužije znovu.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Nic dalšího se uklízet nemusí, a to záměrně – všechno, co na jednotku
        /// odkazuje, je buď odvozené, nebo odkaz přes ID:
        /// rezervace u ložisek a místa u staveb se odvozují z fází stavitelů
        /// (mrtvý stavitel místo prostě přestane držet), skupina pohybu bez jednotek
        /// zanikne v příštím kroku pohybu, dohled jednotky odrazítkuje příští
        /// <see cref="FogOfWar.Restamp"/> a ostatní jednotky, které na ni útočily
        /// nebo jí uhýbaly, zjistí přes <see cref="TryGetEntity"/>, že už neexistuje.
        /// </para>
        /// <para>
        /// DETERMINISMUS: <c>List.Remove</c> zachová pořadí ostatních jednotek,
        /// seznam zůstane seřazený podle ID. VÝKON: O(počet entit) na jednu smrt –
        /// při hromadném umírání volej <see cref="RemoveEntities"/>.
        /// </para>
        /// </remarks>
        /// <exception cref="ArgumentException">Když entita neexistuje.</exception>
        internal void RemoveEntity(EntityId id)
        {
            if (!byId.Remove(id, out Entity? entity))
            {
                throw new ArgumentException("Entita " + id + " neexistuje.", nameof(id));
            }

            entities.Remove(entity);
        }

        /// <summary>
        /// Odstraní všechny entity, pro které <paramref name="shouldRemove"/> vrátí true,
        /// jedním průchodem (O(počet entit) celkem, ne na každou smrt).
        /// </summary>
        /// <returns>Počet odstraněných entit.</returns>
        internal int RemoveEntities(Predicate<Entity> shouldRemove)
        {
            // DETERMINISMUS: RemoveAll zachová pořadí zbylých prvků (seřazené podle ID).
            int removed = entities.RemoveAll(entity =>
            {
                if (!shouldRemove(entity))
                {
                    return false;
                }

                byId.Remove(entity.Id);
                return true;
            });
            return removed;
        }

        /// <summary>
        /// Zničí budovu (úkol 4.4; souboj ji volá od úkolu 5.1): vlastníkovi
        /// se vrátí 100 % ZAPLACENÉ ceny VŠECH položek fronty výroby (i rozpracované,
        /// úkol 4.5), fronta i bod shromáždění zaniknou s budovou a dlaždice se
        /// uvolní. Tým vlastníka to ví hned, nepřítel si budovu pamatuje, dokud
        /// místo neuvidí.
        /// </summary>
        /// <remarks>
        /// Rozestavěná budova (základy i stavba) nevrací NIC (rozhodnuto 12/2026:
        /// riziko stavění pod útokem nese stavitel; zachránit 50 % jde jen včasným
        /// zrušením). Stavitelé, kteří na ní pracovali nebo u ní čekali, zůstanou
        /// stát na místě bez úkolu (<see cref="Systems.ConstructionSystem.ReleaseBuilders"/>).
        /// Stavitelé, kteří do budovy nosili suroviny, na její zmizení reagují
        /// v těžbě (sklad podle ID nenajdou).
        /// </remarks>
        /// <exception cref="ArgumentException">Když budova neexistuje.</exception>
        public void DestroyBuilding(EntityId id)
        {
            if (!buildingsById.TryGetValue(id, out Building? building))
            {
                throw new ArgumentException("Budova " + id + " neexistuje.", nameof(id));
            }

            // DETERMINISMUS: vrací se v pořadí fronty; sčítání je komutativní,
            // ale pevné pořadí drží výsledek zřejmý i při případném přetečení.
            PlayerResources resources = playerResources[building.OwnerId];
            foreach (ProductionItem item in building.ProductionQueue)
            {
                resources.Refund(item.PaidCost);
            }

            Systems.ConstructionSystem.ReleaseBuilders(this, building);
            RemoveBuilding(id);
        }

        /// <summary>
        /// Odstraní budovu z mapy a uvolní její dlaždice – BEZ vracení surovin
        /// z fronty výroby (to dělá <see cref="DestroyBuilding"/>, kterou má
        /// používat hra). Tým vlastníka to ví hned, nepřítel si budovu pamatuje,
        /// dokud místo neuvidí.
        /// </summary>
        /// <exception cref="ArgumentException">Když budova neexistuje.</exception>
        internal void RemoveBuilding(EntityId id)
        {
            if (!buildingsById.TryGetValue(id, out Building? building))
            {
                throw new ArgumentException("Budova " + id + " neexistuje.", nameof(id));
            }

            buildings.Remove(building);
            buildingsById.Remove(id);
            if (building.IsPlaced)
            {
                obstacles.Clear(building.Origin, building.Width, building.Height);
                Systems.VisionSystem.OnRealityChanged(this, building.Origin, building.Width, building.Height, TeamOf(building.OwnerId));
            }
        }

        /// <summary>
        /// Populace hráče = součet <c>population</c> jeho EXISTUJÍCÍCH jednotek
        /// (úkol 4.4: jednotka se započítá až ve chvíli, kdy skutečně vznikne).
        /// </summary>
        /// <remarks>
        /// Odvozená hodnota – počítá se z jednotek, takže se nemůže rozejít se
        /// skutečností (zánik jednotky, převod vlastníka). VÝKON: O(počet entit),
        /// volá se jen při zařazení do fronty a dokončení jednotky.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public int GetPopulation(int playerId)
        {
            if (!IsValidPlayer(playerId))
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), "Neplatné číslo hráče " + playerId + ".");
            }

            int total = 0;
            foreach (Entity entity in entities)
            {
                if (entity.OwnerId == playerId)
                {
                    total += entity.Population;
                }
            }

            return total;
        }

        /// <summary>
        /// Populace REZERVOVANÁ ve frontách výroby hráče: součet <c>population</c>
        /// všech položek front jeho budov (i rozpracovaných a čekajících na výstup).
        /// Zařazení do fronty kontroluje populaci + rezervu + novou jednotku
        /// proti limitu (rozhodnutí úkolu 4.4).
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">Pro neplatné číslo hráče.</exception>
        public int GetReservedPopulation(int playerId)
        {
            if (!IsValidPlayer(playerId))
            {
                throw new ArgumentOutOfRangeException(nameof(playerId), "Neplatné číslo hráče " + playerId + ".");
            }

            int total = 0;
            foreach (Building building in buildings)
            {
                if (building.OwnerId != playerId)
                {
                    continue;
                }

                foreach (ProductionItem item in building.ProductionQueue)
                {
                    total += item.UnitType.Population;
                }
            }

            return total;
        }

        /// <summary>
        /// Je obdélník na mapě a volný – bez ložiska, budovy i základů?
        /// (Základy nejsou ve vrstvě překážek, proto se kontrolují zvlášť.)
        /// </summary>
        public bool IsAreaFree(TileCoord origin, int width, int height)
        {
            if (!obstacles.IsFree(origin, width, height))
            {
                return false;
            }

            foreach (Building building in buildings)
            {
                if (!building.IsPlaced && building.Overlaps(origin, width, height))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Najde nejbližší volnou dlaždici VNĚ obdélníku, na kterou smí jednotka
        /// se způsobem pohybu <paramref name="movementIndex"/>: průchozí terén,
        /// žádný objekt ani základy, stejná oblast dosažitelnosti jako
        /// <paramref name="from"/>. Nejbližší k bodu <paramref name="from"/>.
        /// </summary>
        /// <remarks>
        /// Prohledává soustředné „prstence“ kolem obdélníku do vzdálenosti
        /// <see cref="MaxFreeTileSearchRadius"/>; první prstenec s vhodnou
        /// dlaždicí vyhrává (bližší prstenec = kratší cesta ven).
        /// DETERMINISMUS: pevné pořadí dlaždic (řádky shora, zleva) a nahrazení
        /// jen ostře bližší dlaždicí.
        /// Používá skutečnost: volá se jen pro vlastní a spojenecké jednotky
        /// u vlastní stavby, kterou tým zná celou.
        /// </remarks>
        /// <returns>Dlaždice, nebo null, když v dosahu žádná není.</returns>
        internal TileCoord? FindFreeTileOutside(TileCoord origin, int width, int height, int movementIndex, FixVec2 from)
        {
            TileCoord fromTile = TileCoord.FromPosition(from);
            for (int ring = 1; ring <= MaxFreeTileSearchRadius; ring++)
            {
                TileCoord? best = null;
                long bestDistance = long.MaxValue;
                for (int y = origin.Y - ring; y <= origin.Y + height - 1 + ring; y++)
                {
                    for (int x = origin.X - ring; x <= origin.X + width - 1 + ring; x++)
                    {
                        bool onRing = x == origin.X - ring || x == origin.X + width - 1 + ring
                            || y == origin.Y - ring || y == origin.Y + height - 1 + ring;
                        var tile = new TileCoord(x, y);
                        if (!onRing || !Map.IsInside(tile) || !Map.IsPassable(movementIndex, x, y)
                            || !IsAreaFree(tile, 1, 1)
                            || (Map.IsInside(fromTile) && !Map.Regions.AreConnected(movementIndex, fromTile, tile)))
                        {
                            continue;
                        }

                        FixVec2 offset = tile.Center - from;
                        long distance = (offset.X.Raw * offset.X.Raw) + (offset.Y.Raw * offset.Y.Raw);
                        if (distance < bestDistance)
                        {
                            best = tile;
                            bestDistance = distance;
                        }
                    }
                }

                if (best != null)
                {
                    return best;
                }
            }

            return null;
        }

        /// <summary>
        /// Stanoviště, která leží v obdélníku nové překážky, se nahradí nejbližším
        /// volným místem (CLAUDE.md: „stanoviště, které se stane neplatným, se
        /// nahradí nejbližším volným místem“). Nenajde-li se, stanoviště se zapomene.
        /// </summary>
        private void ReplaceHomesInside(TileCoord origin, int width, int height)
        {
            foreach (Entity entity in entities)
            {
                if (!entity.HasHome)
                {
                    continue;
                }

                TileCoord home = TileCoord.FromPosition(entity.Home);
                bool inside = home.X >= origin.X && home.X < origin.X + width && home.Y >= origin.Y && home.Y < origin.Y + height;
                if (!inside)
                {
                    continue;
                }

                TileCoord? free = FindFreeTileOutside(origin, width, height, entity.MovementIndex, entity.Home);
                if (free != null)
                {
                    entity.ReplaceHome(free.Value.Center);
                }
                else
                {
                    entity.ClearHome();
                }
            }
        }

        /// <summary>Skupiny pohybu se společným flow fieldem, seřazené vzestupně podle čísla.</summary>
        public IReadOnlyList<MoveGroup> MoveGroups => moveGroups;

        /// <summary>
        /// Odvozená data pohybu (hledání cesty, cache flow fieldů, prostorová
        /// mřížka). Nejsou stavem – po načtení snapshotu začínají prázdná.
        /// Vytvoří se líně: alokují pole velikosti mapy, která svět bez pohybu
        /// (např. v testech dat) nepotřebuje.
        /// </summary>
        internal NavigationRuntime Navigation => navigation ??= new NavigationRuntime(Map);

        /// <summary>
        /// Ladicí pohled na odvozená data pohybu (flow fieldy, cílová místa,
        /// prostorová mřížka) pro ladicí panel prezentace (úkol 6.1). Jen čte.
        /// </summary>
        public NavigationDebugView NavigationDebug => new NavigationDebugView(this);

        /// <summary>Najde skupinu pohybu podle čísla.</summary>
        /// <returns>True a skupinu, pokud existuje; jinak false.</returns>
        public bool TryGetMoveGroup(int id, [MaybeNullWhen(false)] out MoveGroup group)
        {
            return moveGroupsById.TryGetValue(id, out group);
        }

        /// <summary>
        /// Přidělí číslo novému rozkazu k pohybu (nebo skupině).
        /// DETERMINISMUS: čísla rostou, rozkazy se vykonávají v pevném pořadí,
        /// takže stejný průběh hry dá stejná čísla na všech počítačích.
        /// </summary>
        internal int AllocateMoveOrderId()
        {
            int id = nextMoveOrderId;
            nextMoveOrderId = checked(nextMoveOrderId + 1);
            return id;
        }

        /// <summary>
        /// Vytvoří skupinu pohybu s už spočítaným flow fieldem (ten jde do cache).
        /// </summary>
        internal MoveGroup AddMoveGroup(int movementIndex, int team, TileCoord requestedGoal, FlowField field)
        {
            var group = new MoveGroup(AllocateMoveOrderId(), movementIndex, team, requestedGoal, field.Goal, field.CostLimit);
            AddMoveGroupToStores(group);
            Navigation.StoreFlowField(group.Id, field);
            return group;
        }

        /// <summary>
        /// Smaže skupiny pohybu, na které už žádná jednotka neukazuje
        /// (všechny dorazily nebo dostaly jiný rozkaz), a uvolní jejich flow fieldy.
        /// Volá se na konci kroku pohybu.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: množina <c>UsedGroups</c> slouží jen k dotazu „je
        /// použitá?“, prochází se seřazený seznam skupin.
        /// </remarks>
        internal void RemoveUnusedMoveGroups()
        {
            if (moveGroups.Count == 0)
            {
                return;
            }

            HashSet<int> used = Navigation.UsedGroups;
            used.Clear();
            foreach (Entity entity in entities)
            {
                if (entity.MoveMode == MoveMode.FlowField)
                {
                    used.Add(entity.MoveGroupId);
                }
            }

            for (int i = moveGroups.Count - 1; i >= 0; i--)
            {
                MoveGroup group = moveGroups[i];
                if (!used.Contains(group.Id))
                {
                    moveGroups.RemoveAt(i);
                    moveGroupsById.Remove(group.Id);
                    Navigation.ForgetFlowField(group.Id);
                }
            }
        }

        /// <summary>
        /// Najde entitu podle ID.
        /// </summary>
        /// <returns>True a entitu, pokud existuje; jinak false.</returns>
        public bool TryGetEntity(EntityId id, [MaybeNullWhen(false)] out Entity entity)
        {
            return byId.TryGetValue(id, out entity);
        }

        /// <summary>
        /// Najde ložisko suroviny podle ID.
        /// </summary>
        /// <returns>True a ložisko, pokud existuje; jinak false.</returns>
        public bool TryGetDeposit(EntityId id, [MaybeNullWhen(false)] out ResourceDeposit deposit)
        {
            return depositsById.TryGetValue(id, out deposit);
        }

        /// <summary>
        /// Najde budovu podle ID.
        /// </summary>
        /// <returns>True a budovu, pokud existuje; jinak false.</returns>
        public bool TryGetBuilding(EntityId id, [MaybeNullWhen(false)] out Building building)
        {
            return buildingsById.TryGetValue(id, out building);
        }

        /// <summary>
        /// Vrátí entitu podle ID. Použij jen tam, kde entita existovat MUSÍ
        /// (např. v <c>Execute</c> po úspěšné validaci) – jinak <see cref="TryGetEntity"/>.
        /// </summary>
        /// <exception cref="KeyNotFoundException">Když entita neexistuje (chyba v kódu simulace).</exception>
        public Entity GetEntity(EntityId id)
        {
            return byId.TryGetValue(id, out Entity? entity)
                ? entity
                : throw new KeyNotFoundException("Entita " + id + " neexistuje.");
        }

        /// <summary>
        /// True, pokud bod leží uvnitř světa = na mapě
        /// (0 ≤ X &lt; šířka, 0 ≤ Y &lt; výška, viz <see cref="GameWorld.Map.IsInside(FixVec2)"/>).
        /// </summary>
        public bool IsInsideWorld(FixVec2 point) => Map.IsInside(point);

        /// <summary>
        /// Spočítá 64bitový hash celého dynamického stavu (FNV-1a).
        /// Dvě simulace se stejným hashem jsou (s pravděpodobností hraničící
        /// s jistotou) ve stejném stavu. Používá se pro test determinismu
        /// a pro detekci desyncu v multiplayeru.
        /// </summary>
        /// <remarks>
        /// Obsah: číslo kroku, příští ID entity a rozkazu, stav generátoru náhody,
        /// týmy, rasy a zásoby surovin hráčů v pořadí PlayerId, skupiny pohybu v pořadí čísla, počet entit a každá entita v pořadí ID,
        /// pak počet ložisek a každé ložisko v pořadí ID, pak budovy v pořadí ID.
        /// Počty jsou v hashi kvůli jednoznačnosti – bez nich by se teoreticky
        /// mohly „slít“ hranice mezi daty různých entit.
        /// Statická mapa (terén) v hashi NENÍ (CLAUDE.md, sekce 4 „Hash stavu“):
        /// nemění se, takže by jen zdržovala. Shodu map hlídá <see cref="GameWorld.Map.Fingerprint"/>.
        /// DETERMINISMUS: iterují se seřazené seznamy, ne slovníky.
        /// </remarks>
        public ulong ComputeHash()
        {
            var hasher = new StateHasher();
            hasher.Add(CurrentTick);
            hasher.Add(nextEntityId);
            hasher.Add(nextMoveOrderId);
            hasher.Add(Random.State);
            hasher.Add(PopulationLimit);
            hasher.Add(MaxBuildersPerSite);
            hasher.Add(ProductionQueueLimit);
            hasher.Add(DebugCommandsAllowed);

            foreach (int team in teams)
            {
                hasher.Add(team);
            }

            // Rasy a zásoby surovin hráčů v pořadí PlayerId (úkol 4.1).
            foreach (string race in playerRaces)
            {
                hasher.Add(race);
            }

            // Prohra hráčů a výsledek zápasu (úkol 5.1).
            for (int player = 0; player < playerDefeated.Length; player++)
            {
                hasher.Add(playerHadBuilding[player]);
                hasher.Add(playerDefeated[player]);
            }

            hasher.Add(IsMatchOver);
            hasher.Add(WinningTeam);

            foreach (PlayerResources resources in playerResources)
            {
                resources.AddToHash(ref hasher);
            }

            hasher.Add(moveGroups.Count);
            foreach (MoveGroup group in moveGroups)
            {
                group.AddToHash(ref hasher);
            }

            hasher.Add(entities.Count);

            foreach (Entity entity in entities)
            {
                entity.AddToHash(ref hasher);
            }

            hasher.Add(deposits.Count);
            foreach (ResourceDeposit deposit in deposits)
            {
                deposit.AddToHash(ref hasher);
            }

            hasher.Add(buildings.Count);
            foreach (Building building in buildings)
            {
                building.AddToHash(ref hasher);
            }

            // Mlha války: prozkoumané dlaždice a znalost týmů (úkol 3.6).
            fog.AddToHash(ref hasher);
            return hasher.Value;
        }

        /// <summary>
        /// Uloží celý stav světa do proudu (snapshot – uložení hry).
        /// </summary>
        /// <remarks>
        /// <c>BinaryWriter</c> zapisuje čísla vždy v pořadí little-endian,
        /// takže soubor je stejný na všech počítačích. Odvozená data
        /// (slovníky pro hledání, flow fieldy, prostorová mřížka) se neukládají –
        /// po načtení se přepočítají.
        /// Mapa se neukládá celá, jen její otisk: snapshot jde načíst jen
        /// se stejnou mapou.
        /// </remarks>
        public void WriteSnapshot(BinaryWriter writer)
        {
            writer.Write(SnapshotMagic);
            writer.Write(SnapshotVersion);
            writer.Write(Map.Fingerprint);
            writer.Write(CurrentTick);
            writer.Write(nextEntityId);
            writer.Write(nextMoveOrderId);
            writer.Write(Random.State);
            writer.Write(PopulationLimit);
            writer.Write(MaxBuildersPerSite);
            writer.Write(ProductionQueueLimit);
            writer.Write(DebugCommandsAllowed);

            foreach (int team in teams)
            {
                writer.Write(team);
            }

            foreach (string race in playerRaces)
            {
                writer.Write(race);
            }

            for (int player = 0; player < playerDefeated.Length; player++)
            {
                writer.Write(playerHadBuilding[player]);
                writer.Write(playerDefeated[player]);
            }

            writer.Write(IsMatchOver);
            writer.Write(WinningTeam);

            foreach (PlayerResources resources in playerResources)
            {
                resources.WriteTo(writer);
            }

            // Skupiny před entitami: při načítání pak jde u každé jednotky
            // hned ověřit, že její skupina existuje.
            writer.Write(moveGroups.Count);
            foreach (MoveGroup group in moveGroups)
            {
                group.WriteTo(writer);
            }

            writer.Write(entities.Count);

            foreach (Entity entity in entities)
            {
                entity.WriteTo(writer);
            }

            writer.Write(deposits.Count);
            foreach (ResourceDeposit deposit in deposits)
            {
                deposit.WriteTo(writer);
            }

            writer.Write(buildings.Count);
            foreach (Building building in buildings)
            {
                building.WriteTo(writer);
            }

            fog.WriteTo(writer);
        }

        /// <summary>
        /// Načte svět ze snapshotu vytvořeného <see cref="WriteSnapshot"/>.
        /// Výsledek má stejný <see cref="ComputeHash"/> jako uložený svět
        /// a dál se vyvíjí naprosto stejně.
        /// </summary>
        /// <param name="reader">Zdroj dat snapshotu.</param>
        /// <param name="map">Mapa zápasu – musí být stejná jako při uložení.</param>
        /// <exception cref="InvalidDataException">Pro poškozený nebo cizí soubor nebo jinou mapu.</exception>
        public static World ReadSnapshot(BinaryReader reader, Map map)
        {
            if (map == null)
            {
                throw new ArgumentNullException(nameof(map));
            }

            if (reader.ReadInt32() != SnapshotMagic)
            {
                throw new InvalidDataException("Nejde o snapshot světa.");
            }

            int version = reader.ReadInt32();
            if (version != SnapshotVersion)
            {
                throw new InvalidDataException("Nepodporovaná verze snapshotu: " + version + ".");
            }

            if (reader.ReadUInt64() != map.Fingerprint)
            {
                // Pokračovat na jiné mapě by znamenalo jednotky ve skalách
                // a ložiska na nesmyslných místech – raději odmítnout hned.
                throw new InvalidDataException("Snapshot patří k jiné mapě (nesouhlasí otisk mapy).");
            }

            int tick = reader.ReadInt32();
            int nextId = reader.ReadInt32();
            int nextOrderId = reader.ReadInt32();
            ulong randomState = reader.ReadUInt64();
            int populationLimit = reader.ReadInt32();
            int maxBuilders = reader.ReadInt32();
            int queueLimit = reader.ReadInt32();
            bool debugCommands = reader.ReadBoolean();

            if (tick < 0 || nextId < 1 || nextOrderId < 1 || populationLimit < 1 || populationLimit > DataLimits.MaxPopulationLimit
                || maxBuilders < 1 || maxBuilders > DataLimits.MaxBuildersPerSite
                || queueLimit < 1 || queueLimit > DataLimits.MaxProductionQueueLimit)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou hlavičku.");
            }

            var world = new World(SimRandom.FromState(randomState), map)
            {
                CurrentTick = tick,
                nextEntityId = nextId,
                nextMoveOrderId = nextOrderId,
                PopulationLimit = populationLimit,
                DebugCommandsAllowed = debugCommands,
                MaxBuildersPerSite = maxBuilders,
                ProductionQueueLimit = queueLimit,
            };

            for (int player = 0; player < world.teams.Length; player++)
            {
                world.teams[player] = reader.ReadInt32();
                if (!IsValidPlayer(world.teams[player]))
                {
                    throw new InvalidDataException("Snapshot obsahuje neplatný tým hráče " + player + ".");
                }
            }

            for (int player = 0; player < world.playerRaces.Length; player++)
            {
                world.playerRaces[player] = reader.ReadString();
                if (world.playerRaces[player].Length > MaxSnapshotRaceIdLength)
                {
                    throw new InvalidDataException("Snapshot obsahuje neplatnou rasu hráče " + player + ".");
                }
            }

            for (int player = 0; player < world.playerDefeated.Length; player++)
            {
                world.playerHadBuilding[player] = reader.ReadBoolean();
                world.playerDefeated[player] = reader.ReadBoolean();
                if (world.playerDefeated[player] && !world.playerHadBuilding[player])
                {
                    throw new InvalidDataException("Snapshot: hráč " + player + " je poražený, ale nikdy neměl budovu.");
                }
            }

            world.IsMatchOver = reader.ReadBoolean();
            world.WinningTeam = reader.ReadInt32();
            if (world.WinningTeam != NoTeam && (!world.IsMatchOver || !IsValidPlayer(world.WinningTeam)))
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný výsledek zápasu.");
            }

            for (int player = 0; player < world.playerResources.Length; player++)
            {
                world.playerResources[player] = PlayerResources.ReadFrom(reader);
            }

            int groupCount = reader.ReadInt32();
            if (groupCount < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný počet skupin pohybu.");
            }

            int previousGroup = 0;
            for (int i = 0; i < groupCount; i++)
            {
                MoveGroup group = MoveGroup.ReadFrom(reader, map);
                if (group.Id <= previousGroup || group.Id >= nextOrderId)
                {
                    throw new InvalidDataException("Snapshot má skupiny pohybu v neplatném pořadí.");
                }

                world.AddMoveGroupToStores(group);
                previousGroup = group.Id;
            }

            int count = reader.ReadInt32();
            if (count < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný počet entit.");
            }

            EntityId previous = EntityId.None;
            for (int i = 0; i < count; i++)
            {
                Entity entity = Entity.ReadFrom(reader, map);

                // Kontrola, že seznam zůstane seřazený a ID nepřesahují nextEntityId –
                // jinak by se porušilo pravidlo pevného pořadí iterace.
                if (entity.Id.Value <= previous.Value || entity.Id.Value >= nextId || !map.IsInside(entity.Position))
                {
                    throw new InvalidDataException("Snapshot má entity v neplatném pořadí nebo mimo mapu.");
                }

                // Rozkaz z budoucnosti nebo odkaz na neexistující skupinu = poškozená data.
                if (entity.MoveOrderId >= nextOrderId || entity.ArrivalGroupId >= nextOrderId
                    || (entity.MoveMode == MoveMode.FlowField && !world.moveGroupsById.ContainsKey(entity.MoveGroupId)))
                {
                    throw new InvalidDataException("Snapshot: entita " + entity.Id + " odkazuje na neexistující rozkaz nebo skupinu.");
                }

                world.Add(entity);
                previous = entity.Id;
            }

            int depositCount = reader.ReadInt32();
            if (depositCount < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný počet ložisek.");
            }

            previous = EntityId.None;
            for (int i = 0; i < depositCount; i++)
            {
                ResourceDeposit deposit = ResourceDeposit.ReadFrom(reader, map);

                // Stejná kontrola pořadí jako u entit; navíc ID nesmí patřit
                // zároveň entitě (řada ID je společná).
                if (deposit.Id.Value <= previous.Value || deposit.Id.Value >= nextId || world.byId.ContainsKey(deposit.Id))
                {
                    throw new InvalidDataException("Snapshot má ložiska v neplatném pořadí.");
                }

                if (!world.obstacles.IsFree(deposit.Origin, deposit.Width, deposit.Height))
                {
                    throw new InvalidDataException("Snapshot má překrývající se ložiska.");
                }

                world.AddDeposit(deposit);
                previous = deposit.Id;
            }

            int buildingCount = reader.ReadInt32();
            if (buildingCount < 0)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatný počet budov.");
            }

            previous = EntityId.None;
            for (int i = 0; i < buildingCount; i++)
            {
                Building building = Building.ReadFrom(reader, map, queueLimit);

                // Řada ID je společná – budova nesmí mít ID entity ani ložiska.
                if (building.Id.Value <= previous.Value || building.Id.Value >= nextId
                    || world.byId.ContainsKey(building.Id) || world.depositsById.ContainsKey(building.Id))
                {
                    throw new InvalidDataException("Snapshot má budovy v neplatném pořadí.");
                }

                if (!world.IsAreaFree(building.Origin, building.Width, building.Height))
                {
                    throw new InvalidDataException("Snapshot má budovu překrývající jiný objekt.");
                }

                // Skupina cílových míst bodu shromáždění je z řady čísel rozkazů.
                if (building.RallyArrivalGroup >= nextOrderId)
                {
                    throw new InvalidDataException("Snapshot: budova " + building.Id + " odkazuje na skupinu míst z budoucnosti.");
                }

                if (building.IsPlaced)
                {
                    world.AddBuilding(building);
                }
                else
                {
                    world.buildings.Add(building);
                    world.buildingsById.Add(building.Id, building);
                }
                previous = building.Id;
            }

            world.fog.ReadFrom(reader, map);

            // Razítka dohledu (odvozená data) se tu neobnovují – udělá to sladění
            // viditelnosti na začátku prvního kroku (Simulation.Step), stejně jako
            // v původní hře. Hash načteného světa tak odpovídá uloženému přesně.
            return world;
        }

        /// <summary>
        /// Přidělí další volné ID (společná řada pro entity i ložiska).
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: ID se přidělují vzestupně, takže přidání nového
        /// objektu na konec seznamu zachová seřazení podle ID.
        /// </remarks>
        private EntityId AllocateId()
        {
            var id = new EntityId(nextEntityId);
            nextEntityId = checked(nextEntityId + 1);
            return id;
        }

        /// <summary>Přidá entitu do obou úložišť (seznam i slovník).</summary>
        private void Add(Entity entity)
        {
            entities.Add(entity);
            byId.Add(entity.Id, entity);
        }

        /// <summary>Výchozí týmy: každý hráč sám za sebe (tým = PlayerId).</summary>
        private static int[] DefaultTeams()
        {
            var result = new int[GameWorld.Map.MaxPlayers];
            for (int player = 0; player < result.Length; player++)
            {
                result[player] = player;
            }

            return result;
        }

        /// <summary>Výchozí rasy: žádný hráč rasu nemá (prázdný text).</summary>
        private static string[] EmptyRaces()
        {
            var result = new string[GameWorld.Map.MaxPlayers];
            Array.Fill(result, string.Empty);
            return result;
        }

        /// <summary>Výchozí zásoby: každý hráč má prázdnou sadu surovin.</summary>
        private static PlayerResources[] EmptyResources()
        {
            var result = new PlayerResources[GameWorld.Map.MaxPlayers];
            for (int player = 0; player < result.Length; player++)
            {
                result[player] = PlayerResources.Empty();
            }

            return result;
        }

        /// <summary>
        /// Přidá skupinu pohybu do obou úložišť. Čísla skupin rostou, takže
        /// přidání na konec zachová seřazení.
        /// </summary>
        private void AddMoveGroupToStores(MoveGroup group)
        {
            moveGroups.Add(group);
            moveGroupsById.Add(group.Id, group);
        }

        /// <summary>
        /// Přidá budovu do obou úložišť a zapíše její dlaždice do vrstvy
        /// skutečných překážek. Nové ID je vždy nejvyšší – seřazení zůstane.
        /// </summary>
        private void AddBuilding(Building building)
        {
            buildings.Add(building);
            buildingsById.Add(building.Id, building);
            obstacles.Place(building.Id.Value, building.Origin, building.Width, building.Height);
        }

        /// <summary>Vidí tým aspoň jednu dlaždici obdélníku?</summary>
        internal bool IsAnyTileVisible(int team, TileCoord origin, int rectWidth, int rectHeight)
        {
            for (int y = origin.Y; y < origin.Y + rectHeight; y++)
            {
                for (int x = origin.X; x < origin.X + rectWidth; x++)
                {
                    if (fog.IsVisible(team, (y * Map.Width) + x))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Přidá ložisko do obou úložišť (seznam i slovník) a zapíše jeho dlaždice
        /// do vrstvy skutečných překážek. Nové ID je vždy nejvyšší, takže
        /// přidání na konec zachová seřazení.
        /// </summary>
        private void AddDeposit(ResourceDeposit deposit)
        {
            deposits.Add(deposit);
            depositsById.Add(deposit.Id, deposit);
            obstacles.Place(deposit.Id.Value, deposit.Origin, deposit.Width, deposit.Height);
        }
    }
}
