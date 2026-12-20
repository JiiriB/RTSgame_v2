using System;
using System.Collections.Generic;
using System.IO;
using Rts.Sim.Core;

namespace Rts.Sim.GameWorld
{
    /// <summary>
    /// Jedna herní entita (zatím jen jednotka). Drží VŠECHNA data entity
    /// jako čisté hodnoty – žádné odkazy na jiné objekty, žádné delegáty.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Settery jsou <c>internal</c> nebo <c>private</c>: měnit stav smí jen kód
    /// simulace (systémy a Commandy ve stejném sestavení). Prezentace (Godot)
    /// i testy vidí jen gettery – pravidlo „prezentace stav jen čte“
    /// (CLAUDE.md, sekce 2) tak hlídá překladač.
    /// </para>
    /// <para>
    /// Zatím je to jednoduchá třída s poli. S přibývajícími mechanikami
    /// (souboj, těžba, stavba) se data rozdělí do komponent (entity-component).
    /// Pravidla zůstanou stejná: každé nové pole se musí přidat do
    /// <see cref="AddToHash"/>, <see cref="WriteTo"/> a <see cref="ReadFrom"/>.
    /// </para>
    /// <para>
    /// <b>Stav pohybu</b> (úkol 3.2): <see cref="MoveMode"/> říká, jak jednotka
    /// jde k cíli; podle něj platí buď <see cref="Path"/> + <see cref="PathIndex"/>
    /// (vlastní cesta A*), nebo <see cref="MoveGroupId"/> (společný flow field).
    /// Pole, která pro daný režim neplatí, jsou VŽDY vynulovaná – hash tak nezávisí
    /// na „zbytcích“ starého rozkazu, které na chování nemají vliv.
    /// </para>
    /// <para>
    /// <b>Stanoviště</b> (úkol 3.4): stojící jednotka, která uhnula procházejícímu
    /// spojenci, si pamatuje <see cref="Home"/> a vrátí se tam. Je to stav hry
    /// (hash, snapshot) – po načtení se jednotka musí vracet na stejné místo.
    /// </para>
    /// </remarks>
    public sealed class Entity
    {
        /// <summary>Cesta jednotky (dlaždice od startu po cíl). Prázdná mimo režim <see cref="MoveMode.Path"/>.</summary>
        private TileCoord[] path = Array.Empty<TileCoord>();

        /// <summary>
        /// Hash cesty <see cref="path"/>, spočítaný jednou při jejím vzniku
        /// (<see cref="ComputePathHash"/>). Odvozená hodnota – neukládá se,
        /// po načtení se spočítá znovu z cesty.
        /// </summary>
        private ulong pathHash = ComputePathHash(Array.Empty<TileCoord>());

        /// <summary>Vytvoří entitu. Volá jen <see cref="World"/> (vytvoření, načtení).</summary>
        internal Entity(EntityId id, int ownerId, FixVec2 position, Fix moveSpeed, int movementIndex, Fix collisionRadius, Fix sightRange)
        {
            SightRange = sightRange;
            Id = id;
            OwnerId = ownerId;
            Position = position;
            MoveSpeed = moveSpeed;
            MovementIndex = movementIndex;
            CollisionRadius = collisionRadius;
        }

        /// <summary>Jedinečné ID entity. Po vytvoření se nemění.</summary>
        public EntityId Id { get; }

        /// <summary>
        /// Dohled v dlaždicích (<c>sight_range</c> z dat). Dlaždice, jejichž střed
        /// leží v kruhu o tomto poloměru kolem středu dlaždice jednotky, vidí
        /// celý tým (<see cref="FogOfWar"/>). 0 = vidí jen dlaždici, na které stojí.
        /// </summary>
        public Fix SightRange { get; }

        /// <summary>
        /// Hráč, kterému entita patří. Setter je interní – vlastník se
        /// změní např. při odchodu hráče z týmové hry (převod jednotek).
        /// </summary>
        public int OwnerId { get; internal set; }

        /// <summary>Pozice na mapě v dlaždicích (fixed-point).</summary>
        public FixVec2 Position { get; internal set; }

        /// <summary>Základní rychlost pohybu v dlaždicích za krok (před násobením terénem). Nezáporná.</summary>
        public Fix MoveSpeed { get; internal set; }

        /// <summary>Způsob pohybu – index do <see cref="Data.MovementRules.MovementTypes"/>.</summary>
        public int MovementIndex { get; }

        /// <summary>Poloměr kolize v dlaždicích (pro odpuzování jednotek). Nezáporný.</summary>
        public Fix CollisionRadius { get; }

        /// <summary>Jak se jednotka právě pohybuje; <see cref="MoveMode.None"/> = stojí.</summary>
        public MoveMode MoveMode { get; private set; }

        /// <summary>True, pokud se entita právě pohybuje k <see cref="MoveTarget"/>.</summary>
        public bool HasMoveTarget => MoveMode != MoveMode.None;

        /// <summary>
        /// Konečný bod pohybu. Platný jen když <see cref="HasMoveTarget"/> je true;
        /// jinak <see cref="FixVec2.Zero"/>. Když hráčem zadaný cíl není
        /// dosažitelný, je to střed nejbližší dosažitelné dlaždice.
        /// </summary>
        public FixVec2 MoveTarget { get; private set; }

        /// <summary>
        /// Číslo rozkazu, který jednotka plní, nebo který naposledy SPLNILA
        /// (dorazila). 0 = žádný (např. po <c>StopCommand</c>). Podle něj
        /// jednotka pozná „spoluhráče ze stejného rozkazu, který už dorazil“.
        /// </summary>
        public int MoveOrderId { get; private set; }

        /// <summary>
        /// Skupina cílových míst (úkol 4.4): jednotky se stejnou skupinou sdílejí
        /// šestiúhelníkovou mřížku míst u cíle (3.2, 3.6–3.10) a navzájem se
        /// poznají jako „dorazivší spoluhráč“ (záloha 3.9). U běžného rozkazu je
        /// to číslo rozkazu (<see cref="MoveOrderId"/>); jednotky poslané na bod
        /// shromáždění mají každá vlastní rozkaz, ale společnou skupinu budovy
        /// (<see cref="Building.RallyArrivalGroup"/>). Dorazivší jednotka si ji
        /// nechá jako číslo rozkazu; 0 = žádný rozkaz.
        /// </summary>
        /// <remarks>
        /// Proč zvlášť od <see cref="MoveOrderId"/>: číslo rozkazu řídí přednost
        /// (pravidlo B – dřívější rozkaz má přednost), a to má zůstat po jednotkách;
        /// rozmístění u cíle má být společné pro všechny jednotky z jedné budovy.
        /// </remarks>
        public int ArrivalGroupId { get; private set; }

        /// <summary>
        /// Typ jednotky z herních dat, nebo null u entity vytvořené bez dat
        /// (<see cref="World.CreateEntity(int, FixVec2, Fix, int, Fix)"/> v testech
        /// pohybu). Podle typu se počítá populace hráče (úkol 4.4).
        /// </summary>
        public Data.UnitDef? UnitType { get; internal set; }

        /// <summary>Populace jednotky (<c>population</c> z dat); 0 u entity bez typu.</summary>
        public int Population => UnitType?.Population ?? 0;

        /// <summary>Skupina s flow fieldem (<see cref="MoveGroup.Id"/>), nebo 0 mimo režim <see cref="MoveMode.FlowField"/>.</summary>
        public int MoveGroupId { get; private set; }

        /// <summary>Body cesty z A* (dlaždice od startu po cíl včetně). Prázdné mimo režim <see cref="MoveMode.Path"/>.</summary>
        public IReadOnlyList<TileCoord> Path => path;

        /// <summary>Index dalšího bodu <see cref="Path"/>, ke kterému jednotka míří (= <c>Path.Count</c> po vstupu na cílovou dlaždici).</summary>
        public int PathIndex { get; private set; }

        /// <summary>
        /// Pravidlo B (úkol 3.5): číslo DŘÍVĚJŠÍHO rozkazu, kterému tato jdoucí
        /// jednotka dává přednost (uhýbá nebo couvá), nebo 0. Dokud je v blízkosti
        /// jednotka toho rozkazu, nejde jednotka k cíli; pak pokračuje.
        /// Vždy menší než <see cref="MoveOrderId"/>; nový rozkaz ho ruší.
        /// </summary>
        public int GivingWayTo { get; private set; }

        /// <summary>
        /// Úkol 5.0 A – přednost ve skupině: <see cref="EntityId"/> (hodnota)
        /// jednotky TÉHOŽ rozkazu, které tato jdoucí jednotka uhnula, protože je
        /// blíž k cíli (menší cena cesty), nebo 0. Dokud je ta jednotka blízko
        /// a přednost trvá, tato jednotka nejde k cíli (drží); pak pokračuje.
        /// Odkaz přes ID, ne přes objekt – stav musí jít uložit (CLAUDE.md, sekce 2).
        /// </summary>
        public int YieldingToUnit { get; private set; }

        /// <summary>
        /// Krok, od kterého jednotka souvisle uhýbá podle <see cref="YieldingToUnit"/>
        /// (0, když neuhýbá). Změna jednotky, které se uhýbá, čas nenuluje.
        /// </summary>
        public int YieldingSince { get; private set; }

        /// <summary>
        /// Kolik kroků po sobě se jdoucí jednotka nepřiblížila k cíli
        /// (trpělivost příchodu, úkol 3.5; tvrdý strop čekání 4.9a). Kroky,
        /// kdy ji blokuje nepřítel, se nepočítají. 0 u stojící jednotky.
        /// </summary>
        public int BlockedTicks { get; private set; }

        /// <summary>
        /// Společný cíl rozkazu pro jednotky se stejným způsobem pohybu (střed
        /// cílových míst, pravidla 3.6–3.8). Platný jen u jdoucí jednotky;
        /// ve fázi 1 (bez místa) je to zároveň <see cref="MoveTarget"/>.
        /// </summary>
        public FixVec2 ArrivalCenter { get; private set; }

        /// <summary>
        /// Index přiděleného cílového místa (pravidlo 3.7), nebo <see cref="NoSlot"/>
        /// = fáze 1 (jde ke společnému cíli), nebo dorazila bez místa (záloha 3.9).
        /// Dorazivší jednotka si index nechá – místo zůstává obsazené, dokud
        /// jednotka nedostane jiný rozkaz (obsazenost se odvozuje z jednotek).
        /// </summary>
        public int SlotIndex { get; private set; } = NoSlot;

        /// <summary>Kolik cílových míst má rozkaz (jednotek se stejným způsobem pohybu při vydání). 0 u stojící jednotky.</summary>
        public int SlotCount { get; private set; }

        /// <summary>Rozteč cílových míst rozkazu (2 × největší poloměr + mezera). 0 u stojící jednotky.</summary>
        public Fix SlotSpacing { get; private set; }

        /// <summary>
        /// True, pokud stojící jednotka uhnula procházejícímu spojenci a chce
        /// se vrátit na své stanoviště <see cref="Home"/> (úkol 3.4).
        /// Jdoucí jednotka stanoviště nikdy nemá – nový rozkaz ho ruší.
        /// </summary>
        public bool HasHome { get; private set; }

        /// <summary>
        /// Stanoviště: kde jednotka stála, než uhnula. Platné jen když
        /// <see cref="HasHome"/>; jinak <see cref="FixVec2.Zero"/>.
        /// </summary>
        public FixVec2 Home { get; private set; }

        /// <summary>
        /// Kolik kroků se ještě smí jednotka vracet na stanoviště (pojistka 4.9).
        /// Na nule to vzdá a zůstane, kde je (viz <see cref="Systems.Movement.HomeReturn"/>).
        /// 0 bez stanoviště.
        /// </summary>
        public int ReturnTicksLeft { get; private set; }

        /// <summary>
        /// Kolik kroků už jednotka stanoviště má (včetně čekání na procházející).
        /// Tvrdý strop 4.9a – viz <see cref="Systems.Movement.HomeReturn"/>. 0 bez stanoviště.
        /// </summary>
        public int HomeTicks { get; private set; }

        /// <summary>
        /// Komponenta těžby (úkol 4.2) – jen u stavitelů, jinak null.
        /// Nastaví ji <see cref="World.CreateUnit"/> podle role v datech.
        /// </summary>
        public Gatherer? Gatherer { get; internal set; }

        /// <summary>
        /// Komponenta stavby (úkol 4.3) – jen u stavitelů, jinak null.
        /// Nastaví ji <see cref="World.CreateUnit"/> podle role v datech.
        /// </summary>
        public Constructor? Constructor { get; internal set; }

        /// <summary>
        /// Komponenta souboje (úkol 5.1) – životy a útok. Má ji každá jednotka
        /// s typem z dat (<see cref="World.CreateUnit"/>); entita bez typu (testy
        /// pohybu) ji nemá, nedá se napadnout a sama neútočí.
        /// </summary>
        public Combatant? Combatant { get; internal set; }

        /// <summary>
        /// Komponenta následování (úkol 5.5) – jen u jednotky, která právě následuje
        /// spřátelenou jednotku (<see cref="Commands.FollowCommand"/>), jinak null.
        /// Každý jiný příkaz hráče ji zruší.
        /// </summary>
        public Follower? Follow { get; internal set; }

        /// <summary>Hodnota <see cref="SlotIndex"/> „bez cílového místa“.</summary>
        public const int NoSlot = -1;

        /// <summary>Začne přímý let k cíli (způsob pohybu bez hledání cesty).</summary>
        internal void StartDirect(int orderId, FixVec2 target)
        {
            ResetMovement();
            MoveMode = MoveMode.Direct;
            MoveOrderId = orderId;
            ArrivalGroupId = orderId;
            MoveTarget = target;
        }

        /// <summary>
        /// Začne pohyb po vlastní cestě. Bod 0 cesty je dlaždice, na které
        /// jednotka stojí, proto se míří rovnou na bod 1.
        /// </summary>
        internal void StartPath(int orderId, FixVec2 target, TileCoord[] waypoints)
        {
            ResetMovement();
            MoveMode = MoveMode.Path;
            MoveOrderId = orderId;
            ArrivalGroupId = orderId;
            MoveTarget = target;
            ReplacePath(waypoints);
        }

        /// <summary>Začne pohyb po společném flow fieldu skupiny <paramref name="groupId"/>.</summary>
        internal void StartFlowField(int orderId, FixVec2 target, int groupId)
        {
            ResetMovement();
            MoveMode = MoveMode.FlowField;
            MoveOrderId = orderId;
            ArrivalGroupId = orderId;
            MoveTarget = target;
            MoveGroupId = groupId;
        }

        /// <summary>
        /// Nahradí cestu novou (přepočet po vytlačení z cesty, nebo přechod
        /// z flow fieldu na záložní A*). Rozkaz i cíl zůstávají.
        /// </summary>
        internal void ReplacePath(TileCoord[] waypoints)
        {
            MoveMode = MoveMode.Path;
            MoveGroupId = 0;
            path = waypoints;
            pathHash = ComputePathHash(waypoints);
            PathIndex = Math.Min(1, waypoints.Length);
        }

        /// <summary>
        /// Nastaví společný cíl a parametry cílových míst rozkazu (fáze 1,
        /// pravidlo 3.6). Volá se hned po Start*.
        /// </summary>
        internal void SetArrival(FixVec2 center, int slotCount, Fix spacing)
        {
            SetArrival(center, slotCount, spacing, MoveOrderId);
        }

        /// <summary>
        /// Jako <see cref="SetArrival(FixVec2, int, Fix)"/>, ale se zadanou skupinou
        /// cílových míst (bod shromáždění, úkol 4.4).
        /// </summary>
        internal void SetArrival(FixVec2 center, int slotCount, Fix spacing, int arrivalGroupId)
        {
            ArrivalGroupId = arrivalGroupId;
            ArrivalCenter = center;
            SlotCount = slotCount;
            SlotSpacing = spacing;
            SlotIndex = NoSlot;
        }

        /// <summary>
        /// Přidělí jednotce cílové místo (fáze 2, pravidlo 3.7): odteď míří na
        /// něj a dorazí, když na ně dojde. Cesta se nastaví zvlášť.
        /// </summary>
        internal void AssignSlot(int slotIndex, FixVec2 slot)
        {
            SlotIndex = slotIndex;
            MoveTarget = slot;
        }

        /// <summary>
        /// Změní konečný bod pohybu (cíl rozkazu nebo cílové místo), když ho
        /// přeplánování podle nové znalosti týmu nahradilo jiným – např. na
        /// cílové dlaždici tým uviděl novou překážku. Rozkaz i cesta zůstávají.
        /// </summary>
        internal void SetMoveTarget(FixVec2 target)
        {
            MoveTarget = target;
        }

        /// <summary>Posune ukazatel na další bod cesty.</summary>
        internal void SetPathIndex(int index)
        {
            PathIndex = index;
        }

        /// <summary>
        /// Jednotka DORAZILA: zastaví, ale zapamatuje si číslo splněného
        /// rozkazu – další jednotky téhož rozkazu, které se jí dotknou, zastaví také.
        /// </summary>
        /// <param name="keepSlot">
        /// True = jednotka stojí na svém cílovém místě a to zůstává obsazené;
        /// false = zastavila jinde (záloha 3.9, vzdání) a místo se uvolní.
        /// </param>
        internal void Arrive(bool keepSlot)
        {
            int order = MoveOrderId;
            int group = ArrivalGroupId;
            int slot = keepSlot ? SlotIndex : NoSlot;
            ResetMovement();
            MoveOrderId = order;
            ArrivalGroupId = group;
            SlotIndex = slot;
        }

        /// <summary>Zruší pohyb i rozkaz – jednotka zůstane stát (StopCommand, cesta neexistuje).</summary>
        internal void Stop()
        {
            ResetMovement();
        }

        /// <summary>
        /// Zapamatuje si stanoviště (stojící jednotka právě začala uhýbat).
        /// Volá se jen u stojící jednotky bez stanoviště – první uhnutí určuje,
        /// kam se vrátit; další uhýbání ho nemění.
        /// </summary>
        internal void SetHome(FixVec2 home, int returnTicks)
        {
            HasHome = true;
            Home = home;
            ReturnTicksLeft = returnTicks;
            HomeTicks = 0;
        }

        /// <summary>
        /// Nahradí stanoviště jiným místem (původní se stalo neplatným – na jeho
        /// místě vznikla budova, úkol 4.3). Limity návratu běží dál.
        /// </summary>
        internal void ReplaceHome(FixVec2 home)
        {
            Home = home;
        }

        /// <summary>Uplynul další krok se stanovištěm (tvrdý strop 4.9a).</summary>
        internal void CountHomeTick()
        {
            if (HomeTicks < int.MaxValue)
            {
                HomeTicks++;
            }
        }

        /// <summary>Jednotka je doma, nebo to vzdala – stanoviště se zapomene.</summary>
        internal void ClearHome()
        {
            HasHome = false;
            Home = FixVec2.Zero;
            ReturnTicksLeft = 0;
            HomeTicks = 0;
        }

        /// <summary>
        /// Začne dávat přednost rozkazu <paramref name="order"/> (pravidlo B).
        /// Když už ustupuje jinému, platí ten dřívější. Stojící jednotka ani
        /// pozdější rozkaz nic nemění.
        /// </summary>
        internal void GiveWayTo(int order)
        {
            if (!HasMoveTarget || order <= 0 || order >= MoveOrderId)
            {
                return;
            }

            GivingWayTo = GivingWayTo == 0 ? order : Math.Min(GivingWayTo, order);
        }

        /// <summary>
        /// Začne (nebo dál) uhýbat jednotce <paramref name="unitId"/> téhož rozkazu
        /// (úkol 5.0 A). Čas začátku se zachová, pokud už jednotka uhýbá.
        /// </summary>
        /// <param name="unitId">Hodnota <see cref="EntityId"/> jednotky s předností.</param>
        /// <param name="tick">Současný krok simulace.</param>
        internal void StartYieldingTo(int unitId, int tick)
        {
            if (!HasMoveTarget || unitId <= 0 || unitId == Id.Value)
            {
                return;
            }

            if (YieldingToUnit == 0)
            {
                YieldingSince = tick;
            }

            YieldingToUnit = unitId;
        }

        /// <summary>Přestane uhýbat jednotce téhož rozkazu (úkol 5.0 A) – pokračuje k cíli.</summary>
        internal void StopYielding()
        {
            YieldingToUnit = 0;
            YieldingSince = 0;
        }

        /// <summary>Jednotka se v tomto kroku k cíli nepřiblížila.</summary>
        internal void CountBlockedTick()
        {
            if (BlockedTicks < int.MaxValue)
            {
                BlockedTicks++;
            }
        }

        /// <summary>Jednotka se k cíli přiblížila – počítadlo se vynuluje.</summary>
        internal void ResetBlockedTicks()
        {
            BlockedTicks = 0;
        }

        /// <summary>Cesta je volná – jednotka přestane dávat přednost a pokračuje k cíli.</summary>
        internal void StopGivingWay()
        {
            GivingWayTo = 0;
        }

        /// <summary>Obnoví limit návratu na <paramref name="returnTicks"/> kroků (kolem ještě procházejí jednotky – návrat začne znovu).</summary>
        internal void RestoreReturnTime(int returnTicks)
        {
            ReturnTicksLeft = returnTicks;
        }

        /// <summary>Spotřebuje jeden krok limitu návratu (4.9); když dojde, stanoviště se zapomene.</summary>
        internal void SpendReturnTime()
        {
            ReturnTicksLeft--;
            if (ReturnTicksLeft <= 0)
            {
                ClearHome();
            }
        }

        /// <summary>Vynuluje všechna pole pohybu (viz poznámka u třídy).</summary>
        private void ResetMovement()
        {
            MoveMode = MoveMode.None;
            MoveTarget = FixVec2.Zero;
            MoveOrderId = 0;
            ArrivalGroupId = 0;
            MoveGroupId = 0;
            path = Array.Empty<TileCoord>();
            pathHash = ComputePathHash(path);
            PathIndex = 0;
            GivingWayTo = 0;
            YieldingToUnit = 0;
            YieldingSince = 0;
            BlockedTicks = 0;
            ArrivalCenter = FixVec2.Zero;
            SlotIndex = NoSlot;
            SlotCount = 0;
            SlotSpacing = Fix.Zero;
            ClearHome();
        }

        /// <summary>
        /// Hash cesty: všechny body v pořadí (FNV-1a, viz <see cref="StateHasher"/>).
        /// </summary>
        /// <remarks>
        /// <para>
        /// VÝKON: cesty jsou největší část stavu (1 600 jednotek × stovky
        /// dlaždic). Cesta se ale po vzniku NEMĚNÍ – mění se jen ukazatel
        /// <see cref="PathIndex"/>, nová cesta je vždy nové pole přes
        /// <see cref="ReplacePath"/>. Stačí ji tedy zahashovat jednou a do hashe
        /// stavu pak přidávat jen toto jedno číslo. Hash stavu je tak „hash
        /// z hashů“ – na změnu jediné dlaždice cesty reaguje pořád.
        /// </para>
        /// <para>
        /// Obě souřadnice jdou v jednom 64bitovém čísle = poloviční počet bajtů.
        /// Jednoznačné: souřadnice jsou 0 až 1023, X se posune do horních
        /// 32 bitů a s Y se nepřekrývá.
        /// </para>
        /// <para>
        /// Kde se dělají chyby: kdyby někdo cestu upravil „na místě“ (zápisem
        /// do pole), uložený hash by přestal odpovídat. Proto je pole soukromé
        /// a ven jde jen jako <see cref="IReadOnlyList{T}"/>.
        /// </para>
        /// </remarks>
        internal static ulong ComputePathHash(TileCoord[] waypoints)
        {
            var hasher = new StateHasher();
            hasher.Add(waypoints.Length);
            foreach (TileCoord tile in waypoints)
            {
                hasher.Add(((long)tile.X << 32) | (uint)tile.Y);
            }

            return hasher.Value;
        }

        /// <summary>
        /// Přidá všechna data entity do hashe stavu.
        /// </summary>
        /// <remarks>
        /// DETERMINISMUS: pořadí polí je pevné. Zapomenuté pole = desync,
        /// který hash neodhalí – proto stejné pořadí jako v <see cref="WriteTo"/>.
        /// Cesta je v hashi celá (přes svůj předpočítaný hash <see cref="ComputePathHash"/>):
        /// dvě jednotky na stejném místě s jinou cestou se budou dál chovat
        /// jinak, takže jde o jiný stav.
        /// </remarks>
        internal void AddToHash(ref StateHasher hasher)
        {
            hasher.Add(Id);
            hasher.Add(OwnerId);
            hasher.Add(Position);
            hasher.Add(MoveSpeed);
            hasher.Add(MovementIndex);
            hasher.Add(CollisionRadius);
            hasher.Add(SightRange);
            hasher.Add((int)MoveMode);
            hasher.Add(MoveTarget);
            hasher.Add(MoveOrderId);
            hasher.Add(ArrivalGroupId);
            hasher.Add(UnitType?.Id ?? string.Empty);
            hasher.Add(MoveGroupId);
            hasher.Add(PathIndex);
            hasher.Add(path.Length);
            hasher.Add(pathHash);
            hasher.Add(GivingWayTo);
            hasher.Add(YieldingToUnit);
            hasher.Add(YieldingSince);
            hasher.Add(BlockedTicks);
            hasher.Add(ArrivalCenter);
            hasher.Add(SlotIndex);
            hasher.Add(SlotCount);
            hasher.Add(SlotSpacing);
            hasher.Add(HasHome);
            hasher.Add(Home);
            hasher.Add(ReturnTicksLeft);
            hasher.Add(HomeTicks);

            // Komponenty: příznak „má komponentu“ a pak její data – jednotka
            // bez komponenty a se „samými nulami“ v ní jsou různé stavy.
            hasher.Add(Gatherer != null);
            Gatherer?.AddToHash(ref hasher);
            hasher.Add(Constructor != null);
            Constructor?.AddToHash(ref hasher);
            hasher.Add(Combatant != null);
            Combatant?.AddToHash(ref hasher);
            hasher.Add(Follow != null);
            Follow?.AddToHash(ref hasher);
        }

        /// <summary>Zapíše entitu do snapshotu (binárně, little-endian).</summary>
        internal void WriteTo(BinaryWriter writer)
        {
            writer.Write(Id.Value);
            writer.Write(OwnerId);
            writer.Write(Position.X.Raw);
            writer.Write(Position.Y.Raw);
            writer.Write(MoveSpeed.Raw);
            writer.Write(MovementIndex);
            writer.Write(CollisionRadius.Raw);
            writer.Write(SightRange.Raw);
            writer.Write((byte)MoveMode);
            writer.Write(MoveTarget.X.Raw);
            writer.Write(MoveTarget.Y.Raw);
            writer.Write(MoveOrderId);
            writer.Write(ArrivalGroupId);
            writer.Write(UnitType?.Id ?? string.Empty);
            writer.Write(MoveGroupId);
            writer.Write(PathIndex);
            writer.Write(path.Length);
            foreach (TileCoord tile in path)
            {
                writer.Write(tile.X);
                writer.Write(tile.Y);
            }

            writer.Write(GivingWayTo);
            writer.Write(YieldingToUnit);
            writer.Write(YieldingSince);
            writer.Write(BlockedTicks);
            writer.Write(ArrivalCenter.X.Raw);
            writer.Write(ArrivalCenter.Y.Raw);
            writer.Write(SlotIndex);
            writer.Write(SlotCount);
            writer.Write(SlotSpacing.Raw);
            writer.Write(HasHome);
            writer.Write(Home.X.Raw);
            writer.Write(Home.Y.Raw);
            writer.Write(ReturnTicksLeft);
            writer.Write(HomeTicks);

            writer.Write(Gatherer != null);
            Gatherer?.WriteTo(writer);
            writer.Write(Constructor != null);
            Constructor?.WriteTo(writer);
            writer.Write(Combatant != null);
            Combatant?.WriteTo(writer);
            writer.Write(Follow != null);
            Follow?.WriteTo(writer);
        }

        /// <summary>
        /// Načte entitu ze snapshotu – přesný opak <see cref="WriteTo"/>.
        /// Ověří i vnitřní soulad (režim pohybu odpovídá vyplněným polím),
        /// aby poškozený soubor nevyrobil jednotku, se kterou systémy neumí pracovat.
        /// </summary>
        /// <exception cref="InvalidDataException">Při neplatných datech.</exception>
        internal static Entity ReadFrom(BinaryReader reader, Map map)
        {
            var id = new EntityId(reader.ReadInt32());
            int ownerId = reader.ReadInt32();
            var position = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            Fix moveSpeed = Fix.FromRaw(reader.ReadInt64());
            int movementIndex = reader.ReadInt32();
            Fix collisionRadius = Fix.FromRaw(reader.ReadInt64());
            Fix sightRange = Fix.FromRaw(reader.ReadInt64());
            var mode = (MoveMode)reader.ReadByte();
            var moveTarget = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            int orderId = reader.ReadInt32();
            int arrivalGroupId = reader.ReadInt32();
            string unitTypeId = reader.ReadString();
            int groupId = reader.ReadInt32();
            int pathIndex = reader.ReadInt32();
            int pathLength = reader.ReadInt32();

            bool valid = id.IsValid
                && moveSpeed >= Fix.Zero
                && collisionRadius >= Fix.Zero
                && collisionRadius <= Data.DataLimits.MaxCollisionRadius
                && sightRange >= Fix.Zero
                && sightRange <= Data.DataLimits.MaxDistance
                && movementIndex >= 0
                && movementIndex < map.Movement.MovementTypes.Count
                && mode >= MoveMode.None && mode <= MoveMode.FlowField
                && orderId >= 0
                && arrivalGroupId >= 0
                && (orderId == 0) == (arrivalGroupId == 0)
                && pathLength >= 0
                && pathLength <= map.Width * map.Height;

            if (!valid)
            {
                throw new InvalidDataException("Snapshot obsahuje neplatnou entitu " + id + ".");
            }

            var waypoints = pathLength == 0 ? Array.Empty<TileCoord>() : new TileCoord[pathLength];
            for (int i = 0; i < pathLength; i++)
            {
                waypoints[i] = new TileCoord(reader.ReadInt32(), reader.ReadInt32());
                if (!map.IsInside(waypoints[i]))
                {
                    throw new InvalidDataException("Snapshot: cesta entity " + id + " vede mimo mapu.");
                }
            }

            int givingWayTo = reader.ReadInt32();
            if (givingWayTo < 0 || (givingWayTo > 0 && (mode == MoveMode.None || givingWayTo >= orderId)))
            {
                throw new InvalidDataException("Snapshot: entita " + id + " dává přednost neplatnému rozkazu.");
            }

            int yieldingTo = reader.ReadInt32();
            int yieldingSince = reader.ReadInt32();
            if (yieldingTo < 0 || yieldingSince < 0 || yieldingTo == id.Value
                || (yieldingTo == 0 && yieldingSince != 0)
                || (yieldingTo > 0 && mode == MoveMode.None))
            {
                throw new InvalidDataException("Snapshot: entita " + id + " uhýbá neplatné jednotce.");
            }

            int blockedTicks = reader.ReadInt32();
            if (blockedTicks < 0 || (blockedTicks > 0 && mode == MoveMode.None))
            {
                throw new InvalidDataException("Snapshot: entita " + id + " má neplatné počítadlo zablokování.");
            }

            var arrivalCenter = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            int slotIndex = reader.ReadInt32();
            int slotCount = reader.ReadInt32();
            Fix slotSpacing = Fix.FromRaw(reader.ReadInt64());

            // Cílová místa: jdoucí jednotka má parametry rozkazu a index místa
            // menší než jejich počet; stojící jen (případně) index místa
            // splněného rozkazu.
            bool slotsConsistent = mode != MoveMode.None
                ? slotCount > 0 && slotSpacing > Fix.Zero && slotIndex >= NoSlot && slotIndex < slotCount && map.IsInside(arrivalCenter)
                : slotCount == 0 && slotSpacing == Fix.Zero && arrivalCenter == FixVec2.Zero && slotIndex >= NoSlot && (slotIndex == NoSlot || orderId > 0);
            if (!slotsConsistent)
            {
                throw new InvalidDataException("Snapshot: entita " + id + " má nesouhlasná cílová místa.");
            }

            bool hasHome = reader.ReadBoolean();
            var home = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            int returnTicks = reader.ReadInt32();
            int homeTicks = reader.ReadInt32();

            // Stanoviště má jen stojící jednotka; bez stanoviště jsou pole vynulovaná.
            bool homeConsistent = hasHome
                ? mode == MoveMode.None && returnTicks > 0 && homeTicks >= 0 && map.IsInside(home)
                : home == FixVec2.Zero && returnTicks == 0 && homeTicks == 0;
            if (!homeConsistent)
            {
                throw new InvalidDataException("Snapshot: entita " + id + " má nesouhlasné stanoviště.");
            }

            // Soulad režimu a polí – stejná pravidla, jaká dodržují metody Start*/Arrive/Stop.
            bool consistent = mode switch
            {
                MoveMode.None => groupId == 0 && pathLength == 0 && pathIndex == 0 && moveTarget == FixVec2.Zero,
                MoveMode.Direct => groupId == 0 && pathLength == 0 && pathIndex == 0 && orderId > 0,
                MoveMode.Path => groupId == 0 && pathLength > 0 && pathIndex >= 0 && pathIndex <= pathLength && orderId > 0,
                _ => groupId > 0 && pathLength == 0 && pathIndex == 0 && orderId > 0,
            };

            if (!consistent)
            {
                throw new InvalidDataException("Snapshot: entita " + id + " má nesouhlasný stav pohybu.");
            }

            Data.UnitDef? unitType = null;
            if (unitTypeId.Length > 0)
            {
                unitType = map.FindUnitType(unitTypeId)
                    ?? throw new InvalidDataException("Snapshot: entita " + id + " má neznámý typ jednotky \"" + unitTypeId + "\".");
            }

            Gatherer? gatherer = reader.ReadBoolean() ? Gatherer.ReadFrom(reader, map) : null;
            Constructor? constructor = reader.ReadBoolean() ? Constructor.ReadFrom(reader, map) : null;
            Combatant? combatant = null;
            if (reader.ReadBoolean())
            {
                // Životy se kontrolují proti max_hp typu – bez typu komponenta nedává smysl.
                combatant = unitType == null
                    ? throw new InvalidDataException("Snapshot: entita " + id + " má souboj, ale nemá typ jednotky.")
                    : Combatant.ReadFrom(reader, map, unitType);
            }

            Follower? follow = reader.ReadBoolean() ? Follower.ReadFrom(reader, map) : null;
            if (follow != null && follow.TargetId == id)
            {
                throw new InvalidDataException("Snapshot: entita " + id + " následuje sama sebe.");
            }

            return new Entity(id, ownerId, position, moveSpeed, movementIndex, collisionRadius, sightRange)
            {
                UnitType = unitType,
                Gatherer = gatherer,
                Constructor = constructor,
                Combatant = combatant,
                Follow = follow,
                MoveMode = mode,
                MoveTarget = moveTarget,
                MoveOrderId = orderId,
                ArrivalGroupId = arrivalGroupId,
                MoveGroupId = groupId,
                path = waypoints,
                pathHash = ComputePathHash(waypoints),
                PathIndex = pathIndex,
                GivingWayTo = givingWayTo,
                YieldingToUnit = yieldingTo,
                YieldingSince = yieldingSince,
                BlockedTicks = blockedTicks,
                ArrivalCenter = arrivalCenter,
                SlotIndex = slotIndex,
                SlotCount = slotCount,
                SlotSpacing = slotSpacing,
                HasHome = hasHome,
                Home = home,
                ReturnTicksLeft = returnTicks,
                HomeTicks = homeTicks,
            };
        }
    }
}
