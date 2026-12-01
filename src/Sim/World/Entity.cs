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
        internal Entity(EntityId id, int ownerId, FixVec2 position, Fix moveSpeed, int movementIndex, Fix collisionRadius)
        {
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

        /// <summary>Skupina s flow fieldem (<see cref="MoveGroup.Id"/>), nebo 0 mimo režim <see cref="MoveMode.FlowField"/>.</summary>
        public int MoveGroupId { get; private set; }

        /// <summary>Body cesty z A* (dlaždice od startu po cíl včetně). Prázdné mimo režim <see cref="MoveMode.Path"/>.</summary>
        public IReadOnlyList<TileCoord> Path => path;

        /// <summary>Index dalšího bodu <see cref="Path"/>, ke kterému jednotka míří (= <c>Path.Count</c> po vstupu na cílovou dlaždici).</summary>
        public int PathIndex { get; private set; }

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
        /// Kolik kroků se ještě smí jednotka vracet na stanoviště. Na nule
        /// to vzdá a zůstane, kde je (viz <see cref="Systems.Movement.HomeReturn"/>).
        /// 0 bez stanoviště.
        /// </summary>
        public int ReturnTicksLeft { get; private set; }

        /// <summary>Začne přímý let k cíli (způsob pohybu bez hledání cesty).</summary>
        internal void StartDirect(int orderId, FixVec2 target)
        {
            ResetMovement();
            MoveMode = MoveMode.Direct;
            MoveOrderId = orderId;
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
            MoveTarget = target;
            ReplacePath(waypoints);
        }

        /// <summary>Začne pohyb po společném flow fieldu skupiny <paramref name="groupId"/>.</summary>
        internal void StartFlowField(int orderId, FixVec2 target, int groupId)
        {
            ResetMovement();
            MoveMode = MoveMode.FlowField;
            MoveOrderId = orderId;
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

        /// <summary>Posune ukazatel na další bod cesty.</summary>
        internal void SetPathIndex(int index)
        {
            PathIndex = index;
        }

        /// <summary>
        /// Jednotka DORAZILA: zastaví, ale zapamatuje si číslo splněného
        /// rozkazu – další jednotky téhož rozkazu, které se jí dotknou, zastaví také.
        /// </summary>
        internal void Arrive()
        {
            int order = MoveOrderId;
            ResetMovement();
            MoveOrderId = order;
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
        }

        /// <summary>Jednotka je doma, nebo to vzdala – stanoviště se zapomene.</summary>
        internal void ClearHome()
        {
            HasHome = false;
            Home = FixVec2.Zero;
            ReturnTicksLeft = 0;
        }

        /// <summary>Obnoví limit návratu na <paramref name="returnTicks"/> kroků (kolem ještě procházejí jednotky).</summary>
        internal void RestoreReturnTime(int returnTicks)
        {
            ReturnTicksLeft = returnTicks;
        }

        /// <summary>Spotřebuje jeden krok limitu návratu; když dojde, stanoviště se zapomene.</summary>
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
            MoveGroupId = 0;
            path = Array.Empty<TileCoord>();
            pathHash = ComputePathHash(path);
            PathIndex = 0;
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
            hasher.Add((int)MoveMode);
            hasher.Add(MoveTarget);
            hasher.Add(MoveOrderId);
            hasher.Add(MoveGroupId);
            hasher.Add(PathIndex);
            hasher.Add(path.Length);
            hasher.Add(pathHash);
            hasher.Add(HasHome);
            hasher.Add(Home);
            hasher.Add(ReturnTicksLeft);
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
            writer.Write((byte)MoveMode);
            writer.Write(MoveTarget.X.Raw);
            writer.Write(MoveTarget.Y.Raw);
            writer.Write(MoveOrderId);
            writer.Write(MoveGroupId);
            writer.Write(PathIndex);
            writer.Write(path.Length);
            foreach (TileCoord tile in path)
            {
                writer.Write(tile.X);
                writer.Write(tile.Y);
            }

            writer.Write(HasHome);
            writer.Write(Home.X.Raw);
            writer.Write(Home.Y.Raw);
            writer.Write(ReturnTicksLeft);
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
            var mode = (MoveMode)reader.ReadByte();
            var moveTarget = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            int orderId = reader.ReadInt32();
            int groupId = reader.ReadInt32();
            int pathIndex = reader.ReadInt32();
            int pathLength = reader.ReadInt32();

            bool valid = id.IsValid
                && moveSpeed >= Fix.Zero
                && collisionRadius >= Fix.Zero
                && collisionRadius <= Data.DataLimits.MaxCollisionRadius
                && movementIndex >= 0
                && movementIndex < map.Movement.MovementTypes.Count
                && mode >= MoveMode.None && mode <= MoveMode.FlowField
                && orderId >= 0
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

            bool hasHome = reader.ReadBoolean();
            var home = new FixVec2(Fix.FromRaw(reader.ReadInt64()), Fix.FromRaw(reader.ReadInt64()));
            int returnTicks = reader.ReadInt32();

            // Stanoviště má jen stojící jednotka; bez stanoviště jsou pole vynulovaná.
            bool homeConsistent = hasHome
                ? mode == MoveMode.None && returnTicks > 0 && map.IsInside(home)
                : home == FixVec2.Zero && returnTicks == 0;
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

            return new Entity(id, ownerId, position, moveSpeed, movementIndex, collisionRadius)
            {
                MoveMode = mode,
                MoveTarget = moveTarget,
                MoveOrderId = orderId,
                MoveGroupId = groupId,
                path = waypoints,
                pathHash = ComputePathHash(waypoints),
                PathIndex = pathIndex,
                HasHome = hasHome,
                Home = home,
                ReturnTicksLeft = returnTicks,
            };
        }
    }
}
