using Godot;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Scene;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Components;
using GrimSpace.Math.Grid;
using GrimSpace.Pilots;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Units.Loadouts.Defenses;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class BattleStatusHudPreview : Control
{
	private BattleCommandHud _hud = null!;
	private State _player = null!;
	private State _enemy = null!;
	private bool _inspecting;
	private readonly TurnFlowBar _flow = new();
	private IReadOnlyList<TurnFlowEntry> _timeline = [];
	private int _activation = 4;

	public override void _Ready()
	{
		UiHudPreviewChrome.Attach(
			this,
			"Battle status HUD preview",
			"Hover for effects. Space: inspect. R: shields.\nLeft/right: step activations. Wheel over bar: browse.");
		var flowCenter = new CenterContainer();
		AddChild(flowCenter);
		flowCenter.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		flowCenter.OffsetBottom = -280;
		flowCenter.MouseFilter = MouseFilterEnum.Ignore;
		flowCenter.AddChild(_flow);
		_hud = new BattleCommandHud
		{
			AnchorLeft = 0.5f,
			AnchorTop = 1f,
			AnchorRight = 0.5f,
			AnchorBottom = 1f,
			GrowHorizontal = GrowDirection.Both,
			GrowVertical = GrowDirection.Begin,
			Theme = HudThemes.Load(HudThemeFamily.Battle),
		};
		AddChild(_hud);
		_hud.ReturnToPlayerRequested += () =>
		{
			_inspecting = false;
			Refresh();
		};
		_player = State.FromShipInstance(ShipInstance.FromCatalog("preview_player", EType.Fighter), Coord.Zero);
		EPilotCapabilityId[] passives =
		[
			EPilotCapabilityId.ScrapDroneSwarmDamageBonus,
			EPilotCapabilityId.HealingSkillRangeBonus,
			EPilotCapabilityId.LightningShieldDamageBonus,
			EPilotCapabilityId.AdjacentDamageBonus,
			EPilotCapabilityId.ReinforcedHull,
			EPilotCapabilityId.InTheFray,
			EPilotCapabilityId.ReactiveShields,
			EPilotCapabilityId.StationaryDamageDeflection,
			EPilotCapabilityId.ShieldDynamo,
			EPilotCapabilityId.OneWithTheVoid,
		];
		foreach (var capability in passives)
			_player.Statuses.Add(BattleStatusMaterializer.Create(capability));
		_player.StatusOf<ReactiveShields>()!.Stacks = 3;
		_player.Overdrive = true;
		_player.Statuses.Add(new ProtectionDroneBuff(ProtectionDroneSpec.Baseline.DamageTakenPercent));
		_player.Statuses.Add(ShieldBrace.CreateStatus(
			_player.Id, ESpatialOrientation.Forward, new FaceShieldPoints(), 42));
		TemporaryShields.GrantPerFace(_player, "first", 10);
		TemporaryShields.GrantPerFace(_player, "second", 20);
		_enemy = State.FromShipInstance(ShipInstance.FromCatalog("preview_enemy", EType.Fighter), Coord.Zero);
		_enemy.Overheat = true;
		string[] order = [_player.Id, _enemy.Id];
		_timeline = TurnFlowTimeline.Build([order, order, order], order);
		_flow.EnableTurnGrouping();
		GradientTexture2D? halo = null;
		_flow.SetUnitVisualResolver(id =>
		{
			var ship = id == _enemy.Id ? _enemy : _player;
			var tint = ShipGearTierTint.ModulateFor(ShipLoadoutGearTier.FromLoadout(ship.Loadout, ship.Type));
			if (ship == _player)
				return BattleController.CreatePilotTurnVisual("robot_v1:42", ship.Type, tint);
			var icon = UnitPortraitCatalog.For(ship.Type) ?? throw new InvalidOperationException("Missing enemy portrait.");
			return BattleController.CreateEnemyTurnVisual(icon, tint, ref halo);
		});
		_flow.SetTimeline(_timeline);
		_flow.SetIndex(_activation);
		_flow.SetPlayerPlanning(_timeline[_activation].UnitId == _player.Id);
		Refresh();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;
		switch (key.Keycode)
		{
			case Key.Left:
			case Key.Right:
				GetViewport().SetInputAsHandled();
				if (_flow.IsAnimating)
					return;
				var next = Mathf.Clamp(_activation + (key.Keycode == Key.Left ? -1 : 1), 0, _timeline.Count - 1);
				if (next > _activation)
					_flow.AnimateHandoff(next);
				else
					_flow.SetIndex(next);
				_activation = next;
				_flow.SetPlayerPlanning(_timeline[_activation].UnitId == _player.Id);
				return;
			case Key.Space:
				_inspecting = !_inspecting;
				break;
			case Key.R:
				_player.StatusOf<ReactiveShields>()!.Stacks++;
				break;
			default:
				return;
		}
		Refresh();
		GetViewport().SetInputAsHandled();
	}

	private void Refresh()
	{
		var state = _inspecting ? _enemy : _player;
		var unit = UnitDisplayState.Capture(state, new ActorRuntime());
		_hud.ApplyPilotPortrait(_inspecting ? null : "robot_v1:42");
		_hud.ApplyResources(unit.CurrentActionPoints, unit.BaseActionPoints, unit.CurrentManeuverPoints, unit.BaseManeuverPoints, unit);
		_hud.ApplyDefenses(unit.CurrentHullPoints, unit.BaseHullPoints, unit.CurrentShieldPoints, unit.Loadout.BaseShieldPoints, unit.ShieldRegenerationPerTurn);
		_hud.ApplyMainActions(EPlayerMode.Move, false, unit, AbilityLegality.Empty);
		_hud.ApplyCommands(_inspecting, false, false, false, false, false);
		_hud.StatusBar.Apply(unit);
	}
}
