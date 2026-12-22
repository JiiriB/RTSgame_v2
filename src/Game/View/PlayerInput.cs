using System.Collections.Generic;
using Godot;
using Rts.Game.Logic;
using Rts.Sim.Commands;
using Rts.Sim.Core;
using Rts.Sim.Data;
using Rts.Sim.GameWorld;

namespace Rts.Game.View
{
    /// <summary>
    /// Ovládání myší a klávesnicí (úkol 6.2): výběr (klik, obdélník, Shift, dvojklik),
    /// kontextový příkaz pravým tlačítkem, útok za pohybu (A + levé), stavba (nabídka
    /// v panelu nebo B + levé), schopnosti (ikona nebo Q–R + levé) a skupiny (Ctrl + 1–9, 1–9, dvojí stisk = kamera na skupinu).
    /// </summary>
    /// <remarks>
    /// <para>
    /// Uzel stav simulace jen čte; jediné, co do ní posílá, jsou Commandy přes
    /// <see cref="GameSession.Issue"/> (se zpožděním – <see cref="CommandScheduler"/>).
    /// Rozhodování („co znamená tenhle klik“) je v testované logice
    /// (<see cref="ObjectPicker"/>, <see cref="OrderResolver"/>, <see cref="Selection"/>);
    /// tady je jen převod událostí Godotu a promítání na obrazovku.
    /// </para>
    /// <para>
    /// Technika „režimy vstupu“ (input modes / stavový automat): levé tlačítko znamená
    /// v běžném režimu „vyber“, v režimu útoku za pohybu „sem zaútoč“ a v režimu stavby
    /// „tady stav“, v režimu schopnosti „na tohohle sešli“. Pravé tlačítko nebo Esc režim zruší.
    /// </para>
    /// </remarks>
    public partial class PlayerInput : Node
    {
        /// <summary>O kolik pixelů se musí myš pohnout, aby se z kliknutí stal obdélník výběru.</summary>
        private const float DragThresholdPixels = 6f;

        /// <summary>Nejmenší „klikací“ poloměr jednotky na obrazovce (vzdálená jednotka jde trefit).</summary>
        private const float MinUnitRadiusPixels = 8f;

        /// <summary>Výška bodu, který se u jednotky promítá (střed těla, ne nohy).</summary>
        private const float UnitPickHeight = 0.6f;

        /// <summary>Jak dlouho zůstane v nápovědě důvod odmítnuté stavby (s).</summary>
        private const double RejectionHintSeconds = 2.5;

        private readonly List<ScreenUnit> screenUnits = new List<ScreenUnit>();
        private readonly ControlGroups groups = new ControlGroups();

        private InputMode mode = InputMode.Normal;
        private BuildingDef? buildType;
        private AbilityDef? ability;
        private EntityId abilityCaster;
        private bool pressing;
        private bool dragging;
        private bool doubleClick;
        private Vector2 pressPosition;

        /// <summary>
        /// Poslední poloha myši z událostí. Bere se z událostí, ne ze systémového kurzoru,
        /// aby poloha vždy odpovídala zpracovávané události (a šly podstrčit umělé události).
        /// </summary>
        private Vector2 mousePosition;
        private string rejection = string.Empty;
        private double rejectionUntil;

        /// <summary>Režimy levého tlačítka.</summary>
        private enum InputMode
        {
            /// <summary>Výběr.</summary>
            Normal,

            /// <summary>Levé tlačítko = cíl útoku za pohybu.</summary>
            AttackMove,

            /// <summary>Levé tlačítko = místo stavby.</summary>
            Build,

            /// <summary>Levé tlačítko = cíl schopnosti.</summary>
            Ability,
        }

        /// <summary>Relace (stav a fronta příkazů).</summary>
        public GameSession Session { get; set; } = null!;

        /// <summary>Kamera (paprsky myši, přesun na skupinu).</summary>
        public RtsCamera Camera { get; set; } = null!;

        /// <summary>Zobrazení objektů (co je nakreslené, to jde vybrat).</summary>
        public EntityView Entities { get; set; } = null!;

        /// <summary>Odezva (značky, obdélník, duch stavby, nápověda).</summary>
        public InputFeedback Feedback { get; set; } = null!;

        /// <summary>Výběr místního hráče.</summary>
        public Selection Selection { get; } = new Selection();

        private int Player => Session.Viewer.LocalPlayerId;

        /// <summary>
        /// Po kroku simulace: zapomene z výběru mrtvé a nevidané objekty.
        /// </summary>
        public void AfterTick()
        {
            World world = Session.World;
            Selection.Prune(id =>
            {
                if (world.TryGetEntity(id, out Entity? unit))
                {
                    return Session.Viewer.IsUnitVisible(world, unit);
                }

                foreach (StaticObjectInfo info in Entities.ShownStatic)
                {
                    if (info.Id == id)
                    {
                        return true;
                    }
                }

                return false;
            });

            if (Selection.Kind != SelectionKind.OwnUnits && mode != InputMode.Normal)
            {
                SetMode(InputMode.Normal);
            }
        }

        /// <summary>
        /// Rozpracovaný výběr myší (tlačítko je držené): pohyb a puštění se čtou DŘÍV
        /// než GUI. Tah začatý na mapě může skončit nad panelem HUD (úkol 6.4) – Godot
        /// by pak pohyb i puštění předal ovládacímu prvku pod kurzorem a do
        /// <see cref="_UnhandledInput"/> by nedošly: obdélník výběru by „visel“.
        /// </summary>
        public override void _Input(InputEvent @event)
        {
            if (Session == null || !pressing)
            {
                return;
            }

            if (@event is InputEventMouse mouse)
            {
                mousePosition = mouse.Position;
            }

            if (@event is InputEventMouseMotion)
            {
                OnMouseMotion(mousePosition);
            }
            else if (@event.IsActionReleased(InputActions.Select))
            {
                OnSelectReleased();
                GetViewport().SetInputAsHandled();
            }
        }

        /// <summary>Události myši a kláves, které nespotřebovalo UI (ladicí panel, HUD).</summary>
        public override void _UnhandledInput(InputEvent @event)
        {
            if (Session == null)
            {
                return;
            }

            if (@event is InputEventMouse mouse)
            {
                mousePosition = mouse.Position;
            }

            if (@event is InputEventMouseMotion)
            {
                OnMouseMotion(mousePosition);
                return;
            }

            if (@event.IsActionPressed(InputActions.Select))
            {
                OnSelectPressed(@event as InputEventMouseButton);
            }
            else if (@event.IsActionReleased(InputActions.Select))
            {
                OnSelectReleased();
            }
            else if (@event.IsActionPressed(InputActions.Command))
            {
                OnCommand();
            }
            else if (@event.IsActionPressed(InputActions.Cancel))
            {
                SetMode(InputMode.Normal);
            }
            else if (@event.IsActionPressed(InputActions.AttackMove))
            {
                if (Selection.Kind == SelectionKind.OwnUnits)
                {
                    SetMode(InputMode.AttackMove);
                }
            }
            else if (@event.IsActionPressed(InputActions.BuildBarracks))
            {
                StartBuildMode();
            }
            else if (!HandleAbilityKeys(@event))
            {
                HandleGroupKeys(@event);
                return;
            }

            GetViewport().SetInputAsHandled();
        }

        /// <summary>Duch stavby sleduje myš, nápověda se obnovuje.</summary>
        public override void _Process(double delta)
        {
            if (Session == null)
            {
                return;
            }

            if (mode == InputMode.Ability && AbilityTool.CasterOf(Session.World, Player, Selection)?.Id != abilityCaster)
            {
                SetMode(InputMode.Normal); // výběr se změnil (skupina, minimapa, smrt sesílatele)
            }

            UpdateBuildGhost();
            UpdateHint();
        }

        private void OnMouseMotion(Vector2 position)
        {
            if (pressing && (dragging || position.DistanceTo(pressPosition) > DragThresholdPixels))
            {
                dragging = true;
                Feedback.ShowBox(pressPosition, position);
            }
        }

        private void OnSelectPressed(InputEventMouseButton? button)
        {
            Vector2 mouse = mousePosition;
            switch (mode)
            {
                case InputMode.AttackMove:
                    if (TryGroundPoint(mouse, out FixVec2 ground, out Vector3 marker))
                    {
                        IssueAttackMove(ground, marker);
                    }

                    SetMode(InputMode.Normal);
                    return;

                case InputMode.Build:
                    PlaceBuilding(mouse);
                    return;

                case InputMode.Ability:
                    CastAbility(mouse);
                    return;
            }

            pressing = true;
            dragging = false;
            doubleClick = button?.DoubleClick ?? false;
            pressPosition = mouse;
        }

        private void OnSelectReleased()
        {
            if (!pressing)
            {
                return;
            }

            pressing = false;
            Vector2 mouse = mousePosition;
            bool add = Input.IsActionPressed(InputActions.SelectionAdd);
            CollectScreenUnits();
            if (dragging)
            {
                dragging = false;
                Feedback.HideBox();
                List<EntityId> inside = ObjectPicker.UnitsInRectangle(screenUnits, Player, pressPosition.X, pressPosition.Y, mouse.X, mouse.Y);
                if (add)
                {
                    Selection.AddUnits(inside);
                }
                else
                {
                    Selection.SetUnits(inside);
                }

                return;
            }

            ClickSelect(mouse, add);
        }

        /// <summary>Klik levým: jednotka, budova, nebo nic.</summary>
        private void ClickSelect(Vector2 mouse, bool add)
        {
            EntityId unitId = ObjectPicker.PickUnit(screenUnits, mouse.X, mouse.Y);
            if (unitId.IsValid)
            {
                ScreenUnit picked = screenUnits.Find(u => u.Id == unitId);
                if (picked.OwnerId != Player)
                {
                    Selection.SetSingle(unitId, SelectionKind.Foreign);
                }
                else if (doubleClick)
                {
                    // Dvojklik: všechny vlastní jednotky stejného typu na obrazovce.
                    Selection.SetUnits(ObjectPicker.SameType(screenUnits, picked));
                }
                else if (add)
                {
                    Selection.ToggleUnit(unitId);
                }
                else
                {
                    Selection.SetUnits(new[] { unitId });
                }

                return;
            }

            if (TryPickStatic(mouse, out StaticObjectInfo info) && info.Kind == KnownObjectKind.Building)
            {
                Selection.SetSingle(info.Id, info.OwnerId == Player ? SelectionKind.OwnBuilding : SelectionKind.Foreign);
                return;
            }

            if (!add)
            {
                Selection.Clear();
            }
        }

        /// <summary>Pravé tlačítko: v režimu ho zruší, jinak kontextový příkaz.</summary>
        private void OnCommand()
        {
            if (mode != InputMode.Normal)
            {
                SetMode(InputMode.Normal);
                return;
            }

            Vector2 mouse = mousePosition;
            if (!TryGroundPoint(mouse, out FixVec2 ground, out Vector3 marker))
            {
                return;
            }

            PickTarget target = PickAt(mouse);
            IssuedOrder order = OrderResolver.Resolve(Session.World, Player, Session.CommandTick, Selection, target, ground);
            Vector3 markerPosition = target.Kind == PickKind.None
                ? marker
                : OnSurface(order.Marker);
            Issue(order, markerPosition);
        }

        /// <summary>
        /// Pravé tlačítko na minimapě (úkol 6.5): příkaz do místa na zemi – jednotky jdou,
        /// vybraná budova nastaví bod shromáždění. Objekty se z minimapy nevybírají
        /// (značka je zvětšená, klik by neurčil, co přesně hráč myslel). V režimu útoku
        /// za pohybu nebo stavby režim zruší – stejně jako na mapě.
        /// </summary>
        /// <param name="point">Bod mapy (x, z) v dlaždicích.</param>
        public void CommandAtMapPoint(Vector2 point)
        {
            if (mode != InputMode.Normal)
            {
                SetMode(InputMode.Normal);
                return;
            }

            // DETERMINISMUS: float se na Fix převádí jen tady, u hráče, který klikl.
            FixVec2 ground = FixConvert.GroundPoint(point.X, point.Y, Session.Map);
            IssuedOrder order = OrderResolver.Resolve(Session.World, Player, Session.CommandTick, Selection, PickTarget.None, ground);
            Issue(order, OnSurface(ground));
        }

        /// <summary>Čeká levé tlačítko na cíl útoku za pohybu?</summary>
        public bool IsAttackMoveMode => mode == InputMode.AttackMove;

        /// <summary>
        /// Útok za pohybu zadaný na minimapě (A + levé tlačítko, rozhodnuto 12/2026).
        /// Stejně jako na mapě režim po zadání skončí.
        /// </summary>
        /// <param name="point">Bod mapy (x, z) v dlaždicích.</param>
        public void AttackMoveAtMapPoint(Vector2 point)
        {
            // DETERMINISMUS: float se na Fix převádí jen tady, u hráče, který klikl.
            FixVec2 ground = FixConvert.GroundPoint(point.X, point.Y, Session.Map);
            IssueAttackMove(ground, OnSurface(ground));
            SetMode(InputMode.Normal);
        }

        private void IssueAttackMove(FixVec2 ground, Vector3 marker)
            => Issue(OrderResolver.AttackMove(Session.World, Player, Session.CommandTick, Selection, ground), marker);

        private void StartBuildMode()
        {
            if (Selection.Kind != SelectionKind.OwnUnits)
            {
                return;
            }

            BuildingDef? barracks = BuildTool.BarracksFor(Session.World, Session.Data, Selection.LiveUnits(Session.World));
            if (barracks != null)
            {
                StartBuild(barracks.Id);
            }
        }

        /// <summary>
        /// Začne umisťovat budovu – klik v nabídce staveb panelu (úkol 6.4) i klávesa B.
        /// Zda ji vybraní stavitelé umí a zda je na ni dost surovin, ověří až příkaz.
        /// </summary>
        public void StartBuild(string buildingId)
        {
            if (Selection.Kind == SelectionKind.OwnUnits)
            {
                buildType = Session.Data.GetBuilding(buildingId);
                SetMode(InputMode.Build);
            }
        }

        /// <summary>Shift + klik v mřížce panelu: odebere jednotku z výběru.</summary>
        public void RemoveUnit(EntityId id) => Selection.RemoveUnit(id);

        /// <summary>
        /// Začne vybírat cíl schopnosti (ikona v panelu nebo Q–R, úkol 6.4). Nepřipravená
        /// schopnost (cooldown, mana, suroviny) režim nezapne a hráč hned vidí důvod.
        /// </summary>
        /// <param name="slot">Číslo klávesy (<see cref="AbilityTool.Hotkeys"/>).</param>
        /// <returns>False, když vybraná jednotka na té klávese nic nemá.</returns>
        public bool StartAbility(int slot)
        {
            Entity? caster = AbilityTool.CasterOf(Session.World, Player, Selection);
            AbilityDef? chosen = caster == null ? null : AbilityTool.InSlot(caster.UnitType!, slot);
            if (chosen == null)
            {
                return false;
            }

            AbilityProblem problem = UseAbilityCommand.CheckCaster(Session.World, Player, caster!.Id, chosen.Id);
            if (problem != AbilityProblem.None)
            {
                SetMode(InputMode.Normal);
                Reject("Schopnost nelze použít: " + AbilityProblemText.Describe(problem));
                return true;
            }

            ability = chosen;
            abilityCaster = caster.Id;
            SetMode(InputMode.Ability);
            return true;
        }

        /// <summary>Je zapnuté vybírání cíle schopnosti? (Kontrola HUD.)</summary>
        public bool IsAbilityMode => mode == InputMode.Ability;

        /// <summary>Právě umisťovaná budova, nebo null (kontrola HUD).</summary>
        public BuildingDef? PlacedBuilding => mode == InputMode.Build ? buildType : null;

        private bool HandleAbilityKeys(InputEvent @event)
        {
            for (int slot = 0; slot < AbilityTool.Hotkeys.Count; slot++)
            {
                if (@event.IsActionPressed(InputActions.Ability(slot)))
                {
                    return StartAbility(slot);
                }
            }

            return false;
        }

        /// <summary>Levé tlačítko v režimu schopnosti; při špatném cíli režim zůstane, ať jde zkusit jiný.</summary>
        private void CastAbility(Vector2 mouse)
        {
            PickTarget target = PickAt(mouse);
            IssuedOrder order = OrderResolver.Ability(Session.World, Player, Session.CommandTick, Selection, ability!.Id, target, out AbilityProblem problem);
            if (problem != AbilityProblem.None)
            {
                Reject("Schopnost nelze použít: " + AbilityProblemText.Describe(problem));
                return;
            }

            Issue(order, OnSurface(order.Marker));
            SetMode(InputMode.Normal);
        }

        /// <summary>Ukáže na chvíli v nápovědě, proč klik nic neudělal.</summary>
        private void Reject(string reason)
        {
            rejection = reason;
            rejectionUntil = Time.GetTicksMsec() / 1000.0 + RejectionHintSeconds;
        }

        private void PlaceBuilding(Vector2 mouse)
        {
            if (buildType == null || !Camera.TryGroundUnderMouse(mouse, out Vector3 point))
            {
                return;
            }

            TileCoord origin = BuildTool.OriginUnderCursor(point.X, point.Z, buildType.Width, buildType.Height);
            IssuedOrder order = OrderResolver.Build(Session.World, Player, Session.CommandTick, Selection, buildType, origin, out BuildProblem problem);
            if (problem != BuildProblem.None)
            {
                // Místo nejde – příkaz se nepošle, hráč hned vidí důvod (krok 1 podle znalosti týmu).
                Reject("Stavbu nelze zadat: " + BuildProblemText.Describe(problem));
                return;
            }

            Issue(order, OnSurface(order.Marker));
            SetMode(InputMode.Normal);
        }

        /// <summary>Ctrl + číslo uloží skupinu, číslo ji vybere, dvojí stisk přesune kameru.</summary>
        private void HandleGroupKeys(InputEvent @event)
        {
            for (int group = 1; group <= ControlGroups.GroupCount; group++)
            {
                if (!@event.IsActionPressed(InputActions.Group(group)))
                {
                    continue;
                }

                GetViewport().SetInputAsHandled();
                if (Input.IsActionPressed(InputActions.GroupAssign))
                {
                    if (Selection.Kind == SelectionKind.OwnUnits)
                    {
                        groups.Assign(group, Selection.Units);
                    }

                    return;
                }

                World world = Session.World;
                IReadOnlyList<EntityId> units = groups.Recall(group, Time.GetTicksMsec() / 1000.0, id => world.TryGetEntity(id, out _), out bool doublePress);
                if (units.Count == 0)
                {
                    return;
                }

                Selection.SetUnits(units);
                if (doublePress)
                {
                    Camera.SetFocus(GroupCenter(units));
                }

                return;
            }
        }

        /// <summary>
        /// Vybere vlastní jednotky zvenku – klik na hlášku v HUD (úkol 6.3, „Stavitel
        /// nemá co těžit“). Rozpracovaný režim (útok za pohybu, stavba) se zruší,
        /// protože patřil k předchozímu výběru. Prázdný seznam nic nezmění.
        /// </summary>
        public void SelectUnits(IReadOnlyList<EntityId> units)
        {
            if (units.Count == 0)
            {
                return;
            }

            Selection.SetUnits(units);
            SetMode(InputMode.Normal);
        }

        /// <summary>Průměrná poloha jednotek skupiny (kam přesunout kameru).</summary>
        private Vector2 GroupCenter(IReadOnlyList<EntityId> units)
        {
            Vector2 sum = Vector2.Zero;
            int count = 0;
            foreach (EntityId id in units)
            {
                if (Session.Interpolator.TryGet(id, Session.Clock.Alpha, out float x, out float z))
                {
                    sum += new Vector2(x, z);
                    count++;
                }
            }

            return count > 0 ? sum / count : Camera.Focus;
        }

        /// <summary>Objekt pod kurzorem: nejdřív jednotka (na obrazovce), pak budova / ložisko (dlaždice).</summary>
        private PickTarget PickAt(Vector2 mouse)
        {
            CollectScreenUnits();
            EntityId unitId = ObjectPicker.PickUnit(screenUnits, mouse.X, mouse.Y);
            if (unitId.IsValid && Session.World.TryGetEntity(unitId, out Entity? unit))
            {
                return PickTarget.ForUnit(unit);
            }

            return TryPickStatic(mouse, out StaticObjectInfo info) ? PickTarget.ForStatic(info) : PickTarget.None;
        }

        private bool TryPickStatic(Vector2 mouse, out StaticObjectInfo info)
        {
            info = default;
            return Camera.TryGroundUnderMouse(mouse, out Vector3 point)
                && ObjectPicker.TryPickStatic(Entities.ShownStatic, Mathf.FloorToInt(point.X), Mathf.FloorToInt(point.Z), out info);
        }

        /// <summary>Bod na zemi pod kurzorem jako fixed-point (pro Command) i jako bod pro značku.</summary>
        private bool TryGroundPoint(Vector2 mouse, out FixVec2 ground, out Vector3 marker)
        {
            ground = FixVec2.Zero;
            if (!Camera.TryGroundUnderMouse(mouse, out marker))
            {
                return false;
            }

            ground = FixConvert.GroundPoint(marker.X, marker.Z, Session.Map);
            marker = OnSurface(ground);
            return true;
        }

        /// <summary>
        /// Promítne viditelné jednotky na obrazovku (jen ty v okně a před kamerou).
        /// Volá se při kliknutí, ne každý snímek.
        /// </summary>
        private void CollectScreenUnits()
        {
            screenUnits.Clear();
            Camera3D camera = Camera.Camera;
            Rect2 screen = GetViewport().GetVisibleRect();
            World world = Session.World;
            float alpha = Session.Clock.Alpha;
            foreach (Entity entity in world.Entities)
            {
                if (!Session.Viewer.IsUnitVisible(world, entity) || !Session.Interpolator.TryGet(entity.Id, alpha, out float x, out float z))
                {
                    continue;
                }

                var center = new Vector3(x, Session.Heights.UnitBase(entity.MovementIndex, x, z) + UnitPickHeight, z);
                if (camera.IsPositionBehind(center))
                {
                    continue;
                }

                Vector2 point = camera.UnprojectPosition(center);
                if (!screen.HasPoint(point))
                {
                    continue;
                }

                // Poloměr na obrazovce: promítnout bod o poloměr vedle středu.
                float radius = PositionInterpolator.ToFloat(entity.CollisionRadius);
                float pixels = camera.UnprojectPosition(center + new Vector3(radius, 0, 0)).DistanceTo(point);
                screenUnits.Add(new ScreenUnit(
                    entity.Id,
                    entity.OwnerId,
                    entity.UnitType?.Id ?? string.Empty,
                    point.X,
                    point.Y,
                    Mathf.Max(pixels, MinUnitRadiusPixels),
                    camera.GlobalPosition.DistanceTo(center)));
            }
        }

        /// <summary>Bod mapy na viditelném povrchu (terén nebo hladina) – místo pro značku rozkazu.</summary>
        private Vector3 OnSurface(FixVec2 point)
        {
            float x = PositionInterpolator.ToFloat(point.X);
            float z = PositionInterpolator.ToFloat(point.Y);
            return new Vector3(x, Session.Heights.SurfaceAt(x, z), z);
        }

        private void Issue(IssuedOrder order, Vector3 marker)
        {
            if (order.Commands.Count == 0)
            {
                return;
            }

            Session.Issue(order);
            Feedback.AddMarker(marker, order.Kind);
        }

        private void SetMode(InputMode newMode)
        {
            mode = newMode;
            if (mode != InputMode.Build)
            {
                Feedback.HideGhost();
            }

            // PROVIZORNÍ „vlastní kurzor“ útoku za pohybu: systémový křížek (grafika kurzoru přijde s HUD).
            Input.SetDefaultCursorShape(mode is InputMode.AttackMove or InputMode.Ability ? Input.CursorShape.Cross : Input.CursorShape.Arrow);
        }

        private void UpdateBuildGhost()
        {
            if (mode != InputMode.Build || buildType == null)
            {
                return;
            }

            if (!Camera.TryGroundUnderMouse(mousePosition, out Vector3 point))
            {
                Feedback.HideGhost();
                return;
            }

            TileCoord origin = BuildTool.OriginUnderCursor(point.X, point.Z, buildType.Width, buildType.Height);
            OrderResolver.Build(Session.World, Player, Session.CommandTick, Selection, buildType, origin, out BuildProblem problem);
            Feedback.ShowGhost(origin.X, origin.Y, buildType.Width, buildType.Height, problem == BuildProblem.None, Session.Heights.Footprint(origin.X, origin.Y, buildType.Width, buildType.Height).Average);
        }

        private void UpdateHint()
        {
            string text = mode switch
            {
                InputMode.AttackMove => "Útok za pohybu: levé tlačítko = cíl, pravé tlačítko / Esc = zrušit",
                InputMode.Build => "Stavba: " + buildType?.Name + " – levé tlačítko = postavit, pravé tlačítko / Esc = zrušit",
                InputMode.Ability => ability?.Name + ": levé tlačítko = nepřátelská jednotka, pravé tlačítko / Esc = zrušit",
                _ => string.Empty,
            };

            if (Time.GetTicksMsec() / 1000.0 < rejectionUntil)
            {
                text = text.Length > 0 ? text + "\n" + rejection : rejection;
            }

            Feedback.SetHint(text);
        }
    }
}
