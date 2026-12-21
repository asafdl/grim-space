using Godot;
using GrimSpace.Application;
using GrimSpace.Battle.Movement;
using GrimSpace.Battle.Objectives;
using GrimSpace.Components;
using GrimSpace.Presentation.Menu;
using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Presentation.Ui;

/// <summary>
/// Façade over combat HUD widgets driven by <see cref="PresentationFrame"/>.
/// </summary>
public partial class BattleHud : Node
{
	private const double PhaseFadeInSeconds = 0.8;
	private const double PhaseFadeOutSeconds = 0.3;

	public event Action? RetireRequested;
	public event Action? RestartRequested;
	public event Action? MainMenuRequested;
	public event Action<ESpatialOrientation?>? MountFaceHovered;
	public event Action<bool>? ReplaySpeedSelected;

	public BattleCommandHud CommandHud { get; private set; } = null!;
	public TurnFlowBar TurnFlowBar { get; private set; } = null!;
	internal BattleControlHints ControlHints => _controlHints;
	public BattleVictoryOverlay VictoryOverlay { get; private set; } = null!;
	public BattlePauseMenuOverlay PauseMenu { get; private set; } = null!;

	public bool IsPauseMenuOpen =>
		PauseMenu.Visible || PauseMenu.IsReportDialogOpen || PauseMenu.IsSettingsOpen;
	public bool IsMountSelectorOpen => _mountSelectorLayer.Visible;
	public Rect2? TurnFlowTransitionRect =>
		_turnFlowLayer.Layer > 90 && _turnFlowLayer.Visible ? TurnFlowBar.GetGlobalRect() : null;

	public IReadOnlyList<Rect2> VisibleCameraObstructions()
	{
		var bounds = new List<Rect2>();
		if (_topHud.Visible)
		{
			bounds.Add(_turnBadge.GetGlobalRect());
			if (_controlHints.Visible)
				bounds.Add(_controlHints.GetGlobalRect());
		}
		if (_turnFlowLayer.Visible)
			bounds.Add(TurnFlowBar.GetGlobalRect());
		if (_bottomHud.Visible)
			bounds.AddRange(CommandHud.VisibleCameraObstructions());
		if (_actionLogLayer.Visible)
			bounds.Add(_actionLogPanel.GetGlobalRect());
		if (_replayControlsLayer.Visible)
			bounds.Add(_replayButtons.GetGlobalRect());
		return bounds;
	}

	public bool ContainsInteractivePoint(Vector2 globalPosition) =>
		ContainsInteractivePoint(this, globalPosition);

	private static bool ContainsInteractivePoint(Node node, Vector2 globalPosition)
	{
		if (node is Control control
			&& control.IsVisibleInTree()
			&& control.MouseFilter != Control.MouseFilterEnum.Ignore
			&& control._HasPoint(control.GetGlobalTransformWithCanvas().AffineInverse() * globalPosition))
			return true;

		foreach (var child in node.GetChildren())
		{
			if (ContainsInteractivePoint(child, globalPosition))
				return true;
		}

		return false;
	}

	private bool _strategicBattle;

	private Control _turnBadge = null!;
	private Label _turnLabel = null!;
	private CanvasLayer _phaseLayer = null!;
	private ColorRect _planningVignette = null!;
	private Tween? _planningVignetteTween;
	private bool _planningVignetteTargetVisible;
	private CanvasLayer _topHud = null!;
	private CanvasLayer _turnFlowLayer = null!;
	private CanvasLayer _bottomHud = null!;
	private BattleControlHints _controlHints = null!;
	private bool _simulationVisualsEnabled;
	private bool _hideForReplay = true;
	private bool _hideForOutcome;
	private bool _turnFlowTransitionActive;
	private CanvasLayer _actionLogLayer = null!;
	private MarginContainer _actionLogHost = null!;
	private ActionLogPanel _actionLogPanel = null!;
	private CanvasLayer _mountSelectorLayer = null!;
	private MountFaceSelector _mountFaceSelector = null!;
	private CanvasLayer _replayControlsLayer = null!;
	private HBoxContainer _replayButtons = null!;
	private Button _replayNormalButton = null!;
	private Button _replayFastButton = null!;

	public void Build()
	{
		BuildPhaseOverlay();

		_topHud = new CanvasLayer { Layer = 10 };
		var topMargin = new MarginContainer
		{
			AnchorsPreset = (int)Control.LayoutPreset.TopLeft,
			GrowHorizontal = Control.GrowDirection.End,
			GrowVertical = Control.GrowDirection.End,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		topMargin.AddThemeConstantOverride("margin_left", 16);
		topMargin.AddThemeConstantOverride("margin_top", 16);
		_topHud.AddChild(topMargin);

		var turnRow = new HBoxContainer
		{
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
		};
		turnRow.AddThemeConstantOverride("separation", 8);
		topMargin.AddChild(turnRow);

		_turnBadge = new Control
		{
			CustomMinimumSize = new Vector2(157f, 46f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
			SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin,
			SizeFlagsVertical = Control.SizeFlags.ShrinkCenter,
		};
		var turnBadgeMaterial = new ShaderMaterial
		{
			Shader = GD.Load<Shader>("res://assets/ui/components/runtime/button_palette.gdshader")
				?? throw new InvalidOperationException("Could not load technical button palette shader."),
		};
		turnBadgeMaterial.SetShaderParameter("surface_color", HudPalettes.PurpleRed.DeepSurface);
		turnBadgeMaterial.SetShaderParameter("edge_color", HudPalettes.PurpleRed.Highlight);
		turnBadgeMaterial.SetShaderParameter("palette_mix", 1f);
		var turnBadgeBackground = new TextureRect
		{
			Texture = GD.Load<Texture2D>("res://assets/ui/components/runtime/button_technical_base.png")
				?? throw new InvalidOperationException("Could not load technical button background."),
			Material = turnBadgeMaterial,
			AnchorsPreset = (int)Control.LayoutPreset.FullRect,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
			StretchMode = TextureRect.StretchModeEnum.Scale,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_turnBadge.AddChild(turnBadgeBackground);
		_turnLabel = new Label
		{
			Text = BattleHudCopy.Turn(1),
			AnchorsPreset = (int)Control.LayoutPreset.FullRect,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			OffsetLeft = 16f,
			OffsetRight = -16f,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			ThemeTypeVariation = "Turn",
			Modulate = HudPalettes.PurpleRed.Primary,
		};
		_turnBadge.AddChild(_turnLabel);
		turnRow.AddChild(_turnBadge);
		_controlHints = new BattleControlHints();
		turnRow.AddChild(_controlHints);

		var flowCenter = new CenterContainer
		{
			AnchorsPreset = (int)Control.LayoutPreset.TopWide,
			AnchorRight = 1f,
			OffsetTop = 28f,
			OffsetBottom = 116f,
			GrowHorizontal = Control.GrowDirection.Both,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		TurnFlowBar = new TurnFlowBar();
		TurnFlowBar.EnableTurnGrouping();
		flowCenter.AddChild(TurnFlowBar);
		AddChild(_topHud);
		_turnFlowLayer = new CanvasLayer { Layer = 10 };
		_turnFlowLayer.AddChild(flowCenter);
		AddChild(_turnFlowLayer);

		_bottomHud = new CanvasLayer { Layer = 10 };

		CommandHud = new BattleCommandHud
		{
			AnchorLeft = 0.5f,
			AnchorTop = 1f,
			AnchorRight = 0.5f,
			AnchorBottom = 1f,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Begin,
		};
		_bottomHud.AddChild(CommandHud);

		AddChild(_bottomHud);
		BuildMountSelector();
		BuildReplayControls();

		_actionLogLayer = new CanvasLayer { Layer = 5 };
		_actionLogHost = new MarginContainer
		{
			AnchorsPreset = (int)Control.LayoutPreset.RightWide,
			AnchorLeft = 1f,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			OffsetLeft = -300f,
			OffsetTop = 56f,
			OffsetBottom = -250f,
			GrowHorizontal = Control.GrowDirection.Begin,
			GrowVertical = Control.GrowDirection.Both,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_actionLogHost.AddThemeConstantOverride("margin_right", 12);
		_actionLogPanel = new ActionLogPanel
		{
			SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
			SizeFlagsVertical = Control.SizeFlags.ExpandFill,
		};
		_actionLogHost.AddChild(_actionLogPanel);
		_actionLogLayer.AddChild(_actionLogHost);
		AddChild(_actionLogLayer);

		VictoryOverlay = new BattleVictoryOverlay();
		AddChild(VictoryOverlay);

		PauseMenu = new BattlePauseMenuOverlay();
		PauseMenu.VisibilityChanged += UpdateTurnFlowLayer;
		PauseMenu.ContinueRequested += ClosePauseMenu;
		PauseMenu.RetireRequested += () => RetireRequested?.Invoke();
		PauseMenu.RestartRequested += () => RestartRequested?.Invoke();
		PauseMenu.MainMenuRequested += () => MainMenuRequested?.Invoke();
		AddChild(PauseMenu);

		var battleTheme = HudThemes.Load(HudThemeFamily.Battle);
		topMargin.Theme = battleTheme;
		_actionLogHost.Theme = battleTheme;
		PauseMenu.ApplyTheme(MenuUi.Theme);
		CommandHud.Theme = battleTheme;
		_controlHints.Theme = battleTheme;
		UpdateHudVisibility();
	}

	private void BuildReplayControls()
	{
		_replayControlsLayer = new CanvasLayer { Layer = 10, Visible = false };
		var center = new CenterContainer
		{
			AnchorRight = 1f,
			AnchorTop = 1f,
			AnchorBottom = 1f,
			OffsetTop = -56f,
			OffsetBottom = -16f,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Begin,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Theme = HudThemes.Load(HudThemeFamily.Debug),
		};
		_replayButtons = new HBoxContainer
		{
			Alignment = BoxContainer.AlignmentMode.Center,
			MouseFilter = Control.MouseFilterEnum.Ignore,
		};
		_replayButtons.AddThemeConstantOverride("separation", HudStyles.HalfMargin);
		var group = new ButtonGroup();
		Button CreateButton(string iconPath, string label, string tooltip)
		{
			var button = new Button
			{
				ThemeTypeVariation = "DebugButton",
				CustomMinimumSize = new Vector2(label.Length == 0 ? 40f : 68f, 40f),
				ExpandIcon = true,
				Icon = GD.Load<Texture2D>(iconPath)
					?? throw new InvalidOperationException($"Could not load replay control icon '{iconPath}'."),
				Text = label,
				ToggleMode = true,
				ButtonGroup = group,
			};
			button.AddThemeColorOverride("icon_normal_color", HudStyles.AccentCyan);
			button.AddThemeColorOverride("icon_hover_color", HudStyles.AccentCyan);
			button.AddThemeColorOverride("icon_pressed_color", HudStyles.AccentCyan);
			button.AddThemeColorOverride("icon_focus_color", HudStyles.AccentCyan);
			HudTooltipCard.SetTooltip(button, tooltip);
			return button;
		}
		_replayNormalButton = CreateButton("res://assets/ui/map/time-play.svg", "", "Normal replay speed");
		_replayFastButton = CreateButton("res://assets/ui/map/time-fast-forward.svg", "2×", "2× replay speed");
		_replayNormalButton.Pressed += () => ReplaySpeedSelected?.Invoke(false);
		_replayFastButton.Pressed += () => ReplaySpeedSelected?.Invoke(true);
		_replayButtons.AddChild(_replayNormalButton);
		_replayButtons.AddChild(_replayFastButton);
		center.AddChild(_replayButtons);
		_replayControlsLayer.AddChild(center);
		AddChild(_replayControlsLayer);
	}

	public void SetReplayControlsVisible(bool visible) => _replayControlsLayer.Visible = visible;

	public void SetReplayFastForward(bool enabled)
	{
		_replayNormalButton.SetPressedNoSignal(!enabled);
		_replayFastButton.SetPressedNoSignal(enabled);
	}

	public void SetSimulationVisualsEnabled(bool enabled)
	{
		_simulationVisualsEnabled = enabled;
		_hideForReplay = !enabled;
		UpdateHudVisibility();
	}

	private void UpdateHudVisibility()
	{
		var showBattleHud = !_hideForOutcome && !_hideForReplay;
		_topHud.Visible = showBattleHud;
		_bottomHud.Visible = showBattleHud;
		_turnFlowLayer.Visible = !_hideForOutcome;
		_actionLogLayer.Visible = showBattleHud && GameSettings.ShowActionLog;
		_controlHints.Visible = showBattleHud && _simulationVisualsEnabled;
	}

	public void SetTurnFlowTransitionActive(bool active)
	{
		_turnFlowTransitionActive = active;
		UpdateTurnFlowLayer();
	}

	private void UpdateTurnFlowLayer() =>
		_turnFlowLayer.Layer = _turnFlowTransitionActive && !PauseMenu.Visible ? 91 : 10;

	private void BuildMountSelector()
	{
		_mountSelectorLayer = new CanvasLayer
		{
			Layer = 20,
			Visible = false,
		};
		_mountFaceSelector = new MountFaceSelector
		{
			Name = "MountFaceSelector",
			AnchorsPreset = (int)Control.LayoutPreset.FullRect,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Both,
		};
		_mountFaceSelector.FaceHovered += face => MountFaceHovered?.Invoke(face);
		_mountSelectorLayer.AddChild(_mountFaceSelector);
		AddChild(_mountSelectorLayer);
	}

	private void BuildPhaseOverlay()
	{
		_phaseLayer = new CanvasLayer { Layer = 9 };
		_planningVignette = new ColorRect
		{
			AnchorsPreset = (int)Control.LayoutPreset.FullRect,
			AnchorRight = 1f,
			AnchorBottom = 1f,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Both,
			MouseFilter = Control.MouseFilterEnum.Ignore,
			Material = new ShaderMaterial
			{
				Shader = new Shader
				{
					Code =
						"""
						shader_type canvas_item;

						void fragment() {
							vec2 edge_distance = min(UV, vec2(1.0) - UV);
							float nearest_edge = min(edge_distance.x, edge_distance.y);
							float strength = 1.0 - smoothstep(0.0, 0.14, nearest_edge);
							COLOR *= vec4(0.08, 0.42, 0.9, 0.24 * strength);
						}
						""",
				},
			},
			Modulate = new Color(1f, 1f, 1f, 0f),
			Visible = false,
		};
		_phaseLayer.AddChild(_planningVignette);
		AddChild(_phaseLayer);
	}

	public void TogglePauseMenu() => PauseMenu.Visible = !PauseMenu.Visible;

	public void ClosePauseMenu() => PauseMenu.Visible = false;

	public void ShowMountSelector(
		Vector2 center,
		IEnumerable<MountFaceSelectorOption> options)
	{
		if (_hideForReplay)
			return;
		_mountSelectorLayer.Visible = true;
		_mountFaceSelector.ShowProjected(center, options);
	}

	public void HideMountSelector()
	{
		_mountSelectorLayer.Visible = false;
		_mountFaceSelector.Dismiss();
	}

	public (ESpatialOrientation? Face, bool IsOutside) PickMountFace(Vector2 position) =>
		_mountFaceSelector.Pick(position);

	public void SetMountFaceHover(ESpatialOrientation? face) =>
		_mountFaceSelector.SetHoveredFace(face);

	public void NudgeMountSelector() => _mountFaceSelector.NudgeAttention();

	public void SetStrategicBattle(bool strategic)
	{
		_strategicBattle = strategic;
		PauseMenu.SetRestartEnabled(!strategic);
	}

	public void Apply(
		PresentationFrame frame,
		EBattlePhase phase,
		bool allowEndTurn,
		BattleVictorySummary? victorySummary = null,
		CommandHighlights highlights = default)
	{
		var hideHud = frame.ShowOutcomeOverlay;
		_hideForOutcome = hideHud;
		if (hideHud)
			ClosePauseMenu();

		FadePhaseVisual(
			_planningVignette,
			!hideHud && phase == EBattlePhase.PlayerTurn,
			ref _planningVignetteTargetVisible,
			ref _planningVignetteTween);
		UpdateHudVisibility();
		_turnLabel.Text = BattleHudCopy.Turn(frame.TurnNumber);

		var focusState = frame.FocusState;

		_actionLogPanel.SetEntries(frame.ActionLogEntries);

		VictoryOverlay.Visible = frame.ShowOutcomeOverlay;
		if (frame.ShowOutcomeOverlay)
		{
			if (victorySummary is null || frame.Outcome is not (EBattleResult.Win or EBattleResult.Lose))
				throw new InvalidOperationException("A finished battle requires a win or defeat scorecard.");

			VictoryOverlay.Sync(victorySummary, _strategicBattle, frame.Outcome);
		}

		_controlHints.Apply(frame);
		if (hideHud)
			return;

		CommandHud.ApplyResources(
			focusState.CurrentActionPoints,
			focusState.BaseActionPoints,
			focusState.CurrentManeuverPoints,
			focusState.BaseManeuverPoints,
			focusState);
		CommandHud.ApplyDefenses(
			focusState.CurrentHullPoints,
			focusState.BaseHullPoints,
			focusState.CurrentShieldPoints,
			focusState.Loadout.BaseShieldPoints,
			focusState.ShieldRegenerationPerTurn);
		CommandHud.ApplyPilotPortrait(focusState.PilotPortraitId);
		CommandHud.StatusBar.Apply(focusState);
		CommandHud.ApplyMainActions(
			frame.Mode,
			frame.CanAct,
			focusState,
			frame.Abilities,
			frame.TargetPick,
			highlights.Ability);
		CommandHud.ApplyCommands(
			frame.IsInspecting,
			frame.CanAct,
			frame.CanFocusCamera,
			frame.RangeEnemy is not null,
			frame.CanUndo,
			allowEndTurn,
			highlights.Undo,
			highlights.Execute);
	}

	private Tween? FadePhaseVisual(
		Control visual,
		bool visible,
		ref bool targetVisible,
		ref Tween? tween)
	{
		if (targetVisible == visible)
			return tween;

		targetVisible = visible;
		tween?.Kill();
		visual.Visible = true;
		tween = CreateTween();
		tween.SetEase(Tween.EaseType.InOut);
		tween.SetTrans(Tween.TransitionType.Sine);
		tween.TweenProperty(
			visual,
			"modulate:a",
			visible ? 1f : 0f,
			visible ? PhaseFadeInSeconds : PhaseFadeOutSeconds);
		if (!visible)
			tween.TweenCallback(Callable.From(() => visual.Visible = false));
		return tween;
	}

	public void SetTurnFlowTimeline(IReadOnlyList<TurnFlowEntry> timeline) =>
		TurnFlowBar.SetTimeline(timeline);

	public void SetTurnFlowIndex(int index) => TurnFlowBar.SetIndex(index);
}
