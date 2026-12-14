using Godot;
using GrimSpace.Application;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Interaction;
using GrimSpace.Battle.Presentation.Picking;
using GrimSpace.Battle.Presentation.Domains.Move;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Presentation.Camera;
using GrimSpace.Battle.Abilities;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Maneuvering;

namespace GrimSpace.Battle.Presentation.Scene;

/// <summary>
/// Maps HUD and world user input to <see cref="IActionSink"/> commands.
/// Does not own presentation state or apply frames.
/// </summary>
public sealed partial class UserIntentTranslator : Node
{
	private string _actorId;
	private IActionSink _actions;
	private readonly Controller _camera;
	private readonly BattleHud _hud;
	private readonly Control _rollButton;
	private readonly AbilitySourcePickerView _abilitySourcePicker;
	private readonly IReadOnlyDictionary<string, UnitView> _unitViews;

	private bool _enabled;
	private bool _canIssueActions;
	private bool _isInspecting;
	private double _rollScrollButtonCooldownMs;
	private EPlayerMode _mode = EPlayerMode.Move;
	private IReadOnlyList<MovePathOption> _moveOptions = [];
	private Func<Coord, MovementPickPreference>? _movePickPreference;
	private IReadOnlySet<Coord>? _isolatedMoveCells;
	private bool _isolateHeld;
	private bool _movementIsolationEnabled;
	private Vector2? _stickyHoverPointer;
	private IReadOnlyList<AbilityActivationChoice> _abilityChoices = [];
	private int? _abilityHoveredIndex;
	private TargetPickFrame? _targetPick;
	private bool _requiresFacePickAfterTargets;
	private bool _facePickActive;
	private Coord? _moveHoveredCell;
	private MovePathOption? _displayedHoveredMove;
	private MovementHoverSnapshot? _displayedHoverSnapshot;
	private Vector2I _lastViewportSize;
	private MoveInputSnapshot _moveInput;
	private Coord? _reopenMoveCell;
	private readonly MoveReopenHoldTracker _reopenHold = new();

	const int DEFAULT_ROLL_COOLDOWN_MS = 140;

	private readonly record struct MoveInputSnapshot(
		MovePathOption? Selected,
		Coord? Destination,
		IReadOnlyList<GridBasis> ReachableBases,
		IReadOnlyList<Coord> ReachableHeadings,
		bool IsPoseSelectionActive,
		GridBasis? RequiredBasis);

	public UserIntentTranslator(
		string actorId,
		IActionSink actions,
		Controller camera,
		BattleHud hud,
		Control rollButton,
		AbilitySourcePickerView abilitySourcePicker,
		IReadOnlyDictionary<string, UnitView> unitViews)
	{
		_actorId = actorId;
		_actions = actions;
		_camera = camera;
		_hud = hud;
		_rollButton = rollButton;
		_abilitySourcePicker = abilitySourcePicker;
		_unitViews = unitViews;
	}

	public void Bind(string actorId, IActionSink actions)
	{
		ArgumentException.ThrowIfNullOrEmpty(actorId);
		ArgumentNullException.ThrowIfNull(actions);
		_actorId = actorId;
		_actions = actions;
		_reopenHold.Cancel();
	}

	public event Action<EPlayerMode>? ModeRequested;
	public event Action<Coord?>? MoveHoverChanged;
	public event Action<IReadOnlyList<MovementPickCandidate>?>? MoveIsolationRequested;
	public event Action<Coord, GridBasis>? MoveSelectionStarted;
	public event Action<GridBasis>? MovePoseRequested;
	public event Action? MoveSelectionCanceled;
	public event Action? HeadingPickAttentionRequested;
	public event Action<MovePose.Mismatch>? RequiredMovePoseAttentionRequested;
	public event Action? MoveSelectionCompleted;
	public event Action<int?, int>? AbilityHoverChanged;
	public event Action? CycleEnemyRequested;
	public event Action? ReturnToPlayerRequested;
	public event Action? FocusCameraRequested;
	public event Action? UndoRequested;
	public event Action? UndoShortcutRequested;
	public event Action? EndTurnRequested;
	public event Action? ActionFailed;
	public event Action? RestartRequested;
	public event Action? RetireRequested;
	public event Action<Coord>? MoveReopenRequested;
	public event Action<AbilityActivationChoice>? AbilityConfirmed;
	public event Action<string>? TargetCandidateRequested;
	public event Action? TargetPickConfirmRequested;
	public event Action? TargetPickUndoRequested;
	public event Action<string>? FacePickRequested;
	public event Action? FacePickUndoRequested;

	public bool IsMovePoseLocked =>
		_moveInput.IsPoseSelectionActive && _moveInput.RequiredBasis is not null;

	public void SetPresentation(
		bool enabled,
		bool canIssueActions,
		bool isInspecting,
		EPlayerMode mode,
		IReadOnlyList<MovePathOption> moveOptions,
		MovePathOption? hoveredMove,
		Coord? moveHoveredCell,
		MovePathOption? selectedMove,
		Coord? moveDestination,
		bool movePoseSelectionActive,
		IReadOnlyList<AbilityActivationChoice> abilityChoices,
		int? abilityHoveredIndex,
		TargetPickFrame? targetPick,
		Coord? reopenMoveCell,
		bool requiresFacePickAfterTargets = false,
		bool facePickActive = false,
		Func<Coord, MovementPickPreference>? movementPickPreference = null,
		IReadOnlySet<Coord>? isolatedMoveCells = null,
		GridBasis? requiredMoveBasis = null)
	{
		_enabled = enabled;
		_canIssueActions = canIssueActions;
		_isInspecting = isInspecting;
		_mode = mode;
		if (!enabled || !canIssueActions || isInspecting || mode != EPlayerMode.Move
			|| reopenMoveCell is null || reopenMoveCell != _reopenMoveCell || movePoseSelectionActive)
			_reopenHold.Cancel();
		_reopenMoveCell = reopenMoveCell;
		_moveOptions = moveOptions;
		_movePickPreference = movementPickPreference;
		_isolatedMoveCells = isolatedMoveCells;
		_abilityChoices = abilityChoices;
		_abilityHoveredIndex = abilityHoveredIndex;
		_targetPick = targetPick;
		_requiresFacePickAfterTargets = requiresFacePickAfterTargets;
		_facePickActive = facePickActive;
		_moveHoveredCell = moveHoveredCell;
		_displayedHoveredMove = hoveredMove;
		var reachableBases = moveDestination is { } destination
			? moveOptions
				.Where(option => option.EndPosition == destination)
				.Select(option => option.EndBasis)
				.Distinct()
				.ToList()
			: [];
		_moveInput = new MoveInputSnapshot(
			selectedMove,
			moveDestination,
			reachableBases,
			reachableBases
			.Select(basis => basis.Forward)
			.Distinct()
			.ToList(),
			movePoseSelectionActive,
			requiredMoveBasis);

		if (!enabled || mode != EPlayerMode.Move)
			_moveHoveredCell = null;

		UpdateDisplayedHoverSnapshot();
		if (_camera.GestureInputBlocked != IsMovePoseLocked)
			_camera.SetGestureInputBlocked(IsMovePoseLocked);
	}

	public void OnCameraManualInputStarted()
	{
		if (_camera.IsManualGestureActive)
		{
			ClearMoveHover();
			if (_hud.IsMountSelectorOpen)
				_hud.SetMountFaceHover(null);
			return;
		}

		_displayedHoverSnapshot = null;
	}

	public override void _Process(double delta)
	{
		UpdateMovementIsolation();
		if(_rollScrollButtonCooldownMs > 0) {
			_rollScrollButtonCooldownMs -= delta * 1000;
		}

		InvalidateHoverSnapshotIfViewportChanged();
		TickMoveReopenHold(delta);
		if (!_enabled
			|| !_canIssueActions
			|| _moveInput.IsPoseSelectionActive
			|| _camera.IsPanning)
			return;

		if (_mode != EPlayerMode.Move)
		{
			UpdateAbilityHover();
			return;
		}

		if (_hud.IsPauseMenuOpen || IsPointerOverHud())
		{
			ClearMoveHover();
			return;
		}

		if (_camera.IsManualGestureActive)
		{
			ClearMoveHover();
			return;
		}

		var pointer = GetViewport().GetMousePosition();
		if (_stickyHoverPointer is { } sticky
			&& sticky.DistanceSquaredTo(pointer) < 0.25f)
			return;
		_stickyHoverPointer = null;

		var resolved = ResolveMoveCoordinate(pointer, _moveHoveredCell);
		if (resolved == _moveHoveredCell)
			return;

		_moveHoveredCell = resolved;
		MoveHoverChanged?.Invoke(resolved);
	}

	public override void _Input(InputEvent @event)
	{
		if (!_enabled)
			return;

		if (@event.IsActionReleased("battle_primary_click"))
			_reopenHold.Cancel();

		UpdateMovementIsolation();
		if (_movementIsolationEnabled && @event.IsAction("battle_isolate_movement"))
		{
			GetViewport().SetInputAsHandled();
			return;
		}
		if (_isolatedMoveCells is not null)
			@event = GameInputBindings.WithoutHeldActionModifiers(@event, "battle_isolate_movement");

		if (@event is InputEventMouse hintPointer
			&& Session.Instance.HintDialogHost.ContainsPoint(hintPointer.Position))
			return;

		if (!_hud.IsPauseMenuOpen
			&& @event is InputEventKey { Pressed: true, Echo: false } cycleEnemy
			&& cycleEnemy.IsActionPressed("battle_cycle_enemy", false, true))
		{
			CycleEnemyRequested?.Invoke();
			GetViewport().SetInputAsHandled();
			return;
		}

		if (_mode == EPlayerMode.Move
			&& !_hud.IsPauseMenuOpen
			&& _rollButton.IsVisibleInTree()
			&& @event is InputEventMouse pointer
			&& _rollButton.GetGlobalRect().HasPoint(pointer.Position))
		{
			if (@event is InputEventMouseMotion)
				return;

			if (@event is InputEventMouseButton { Pressed: true } rollClick
				&& rollClick.IsActionPressed("battle_primary_click", false, true))
			{
				if (_canIssueActions && !_hud.IsPauseMenuOpen)
					WithCooldown(() => RequestRoll(1), ref _rollScrollButtonCooldownMs, DEFAULT_ROLL_COOLDOWN_MS);
				GetViewport().SetInputAsHandled();
				return;
			}
		}

		if ((_moveInput.IsPoseSelectionActive || _hud.IsMountSelectorOpen) && !_hud.IsPauseMenuOpen)
		{
			if (@event is InputEventMouse mouse && IsWhitelistedPointer(mouse))
				return;

			switch (@event)
			{
				case InputEventMouseMotion motion:
					if (_camera.IsManualGestureActive)
						return;

					UpdateDirectionPick(motion.Position, confirm: false);
					GetViewport().SetInputAsHandled();
					return;
				case InputEvent rollCw
					when _moveInput.IsPoseSelectionActive
						&& rollCw.IsPressed() && rollCw.IsActionPressed("battle_roll_clockwise", false, true):
					WithCooldown(() => RequestRoll(1), ref _rollScrollButtonCooldownMs, DEFAULT_ROLL_COOLDOWN_MS);
					GetViewport().SetInputAsHandled();
					return;
				case InputEvent rollCcw
					when _moveInput.IsPoseSelectionActive
						&& rollCcw.IsPressed() && rollCcw.IsActionPressed("battle_roll_counterclockwise", false, true):
					WithCooldown(() => RequestRoll(-1), ref _rollScrollButtonCooldownMs, DEFAULT_ROLL_COOLDOWN_MS);
					GetViewport().SetInputAsHandled();
					return;
				case InputEventMouseButton { Pressed: true } confirm
					when confirm.IsActionPressed("battle_primary_click", false, true):
					if (!_camera.IsManualGestureActive)
						UpdateDirectionPick(confirm.Position, confirm: true);
					GetViewport().SetInputAsHandled();
					return;
			}
		}

	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!_enabled)
			return;

		if (_hud.IsPauseMenuOpen)
		{
			if (@event is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape }
				&& !_hud.PauseMenu.IsSettingsOpen
				&& !_hud.PauseMenu.IsReportDialogOpen)
			{
				_hud.ClosePauseMenu();
				GetViewport().SetInputAsHandled();
			}

			return;
		}

		if (@event.IsActionPressed("battle_undo", false, true) && _hud.CommandHud.CanUndo)
		{
			if (_mode != EPlayerMode.Move)
				UndoInAbilityMode();
			else if (_moveInput.IsPoseSelectionActive)
				CancelMoveSelection();
			else
				UndoShortcutRequested?.Invoke();
			GetViewport().SetInputAsHandled();
			return;
		}

		if (_isolatedMoveCells is not null)
			@event = GameInputBindings.WithoutHeldActionModifiers(@event, "battle_isolate_movement");

		if (@event is InputEventKey { Pressed: true, Echo: false } key)
		{
			if (HandleKey(key))
				GetViewport().SetInputAsHandled();
			return;
		}

		if (!_canIssueActions && !_isInspecting)
			return;

		if (@event is InputEventMouseButton { Pressed: true } click
			&& IsPrimarySelectClick(click))
		{
			if (IsWhitelistedPointer(click))
				return;

			HandleClick(click.Position);
			GetViewport().SetInputAsHandled();
		}
	}

	public void OnEndTurn()
	{
		if (!_hud.CommandHud.CanExecute)
			return;

		if (_moveInput.Destination is null)
			EndTurnRequested?.Invoke();
	}

	public void TryCommitTargetPick()
	{
		if (_targetPick is not { CanLockIn: true } targetPick)
			return;

		LockInTargets(targetPick);
	}

	public void OnUndo()
	{
		if (_mode != EPlayerMode.Move)
		{
			UndoInAbilityMode();
			return;
		}

		if (_moveInput.IsPoseSelectionActive)
		{
			CancelMoveSelection();
			return;
		}

		_moveHoveredCell = null;
		_displayedHoverSnapshot = null;
		UndoRequested?.Invoke();
	}

	public void OnFocusCamera() => FocusCameraRequested?.Invoke();

	public void OnReturnToPlayer() => ReturnToPlayerRequested?.Invoke();

	public void OnRestart() => RestartRequested?.Invoke();

	public void OnRetire() => RetireRequested?.Invoke();

	public void OnMountFaceHovered(ESpatialOrientation? face)
	{
		var index = face is { } mountedOn
			? IndexOfAbilityChoice(mountedOn)
			: null;
		if (index == _abilityHoveredIndex)
			return;

		_abilityHoveredIndex = index;
		AbilityHoverChanged?.Invoke(index, _abilityChoices.Count);
	}

	private void OnMountFaceSelected(ESpatialOrientation face)
	{
		if (IndexOfAbilityChoice(face) is { } index)
			TryConfirmAbilityChoice(index);
	}

	public void OnAbilityChoiceSelected(AbilityActivationChoice choice)
	{
		if (IndexOfAbilityChoice(choice) is { } index)
			TryConfirmAbilityChoice(index);
	}

	private bool HandleKey(InputEventKey key)
	{
		switch (key.Keycode)
		{
			case Key.Escape when _isInspecting:
				OnReturnToPlayer();
				return true;
			case Key.Escape when _facePickActive:
				FacePickUndoRequested?.Invoke();
				return true;
			case Key.Escape when _mode != EPlayerMode.Move:
				return TryCancelAbilityMode();
			case Key.Escape when IsMovePoseLocked:
				_hud.TogglePauseMenu();
				return true;
			case Key.Escape when _moveInput.Destination is not null:
				CancelMoveSelection();
				return true;
			case Key.Escape when _reopenHold.IsPending:
				_reopenHold.Cancel();
				return true;
			case Key.Escape:
				ClearMoveHover();
				_hud.TogglePauseMenu();
				return true;
			default:
				break;
		}

		for (var slot = 1; slot <= GameInputBindings.AbilitySlotCount; slot++)
		{
			if (key.IsActionPressed(GameInputBindings.AbilityAction(slot), false, true))
				return _hud.CommandHud.TryActivateAbilityHotkey(slot);
		}
		if (key.IsActionPressed("battle_end_turn", false, true))
		{
			OnEndTurn();
			return true;
		}

		if (key.IsActionPressed("battle_focus", false, true))
			return _hud.CommandHud.TryFocus();

		return false;
	}

	private void UndoInAbilityMode()
	{
		if (_facePickActive)
			FacePickUndoRequested?.Invoke();
		else if (_targetPick is { PickedIds.Count: > 0 })
			TargetPickUndoRequested?.Invoke();
		else
			TryCancelAbilityMode();
	}

	private void LockInTargets(TargetPickFrame targetPick)
	{
		if (_requiresFacePickAfterTargets
			&& targetPick.PickedIds is [var targetId])
		{
			FacePickRequested?.Invoke(targetId);
			return;
		}

		if (!Enqueue(targetPick.Def.Bind(_actorId, targetPick.PickedIds)))
		{
			ActionFailed?.Invoke();
			return;
		}

		ModeRequested?.Invoke(EPlayerMode.Move);
	}

	private void HandleTargetClick(TargetPickFrame targetPick, Vector2 screenPosition)
	{
		if (UnitPick.Pick(_camera, screenPosition, _unitViews) is not { } unitId
			|| !targetPick.LegalIds.Contains(unitId))
			return;

		if (unitId != targetPick.CandidateId)
			TargetCandidateRequested?.Invoke(unitId);
		else if (targetPick.CanConfirmPick)
			TargetPickConfirmRequested?.Invoke();
	}

	private bool TryCancelAbilityMode()
	{
		if (_mode == EPlayerMode.Move)
			return false;

		ModeRequested?.Invoke(EPlayerMode.Move);
		return true;
	}

	private void UpdateAbilityHover()
	{
		if (_hud.IsMountSelectorOpen)
			return;

		var abilityHoveredIndex = _hud.IsPauseMenuOpen
			|| _camera.IsManualGestureActive
			|| IsPointerOverHud()
			? null
			: _abilitySourcePicker.PickIndex(GetViewport().GetMousePosition());
		if (abilityHoveredIndex != _abilityHoveredIndex)
		{
			_abilityHoveredIndex = abilityHoveredIndex;
			AbilityHoverChanged?.Invoke(abilityHoveredIndex, _abilityChoices.Count);
		}
	}

	private void HandleClick(Vector2 screenPosition)
	{
		if (_mode == EPlayerMode.Move)
		{
			HandleMoveClick(screenPosition);
			return;
		}

		if (!_canIssueActions)
			return;

		if (_targetPick is { } targetPick)
		{
			HandleTargetClick(targetPick, screenPosition);
			return;
		}

		var index = _abilitySourcePicker.PickIndex(screenPosition);
		if (index is not int choiceIndex
			|| choiceIndex < 0
			|| choiceIndex >= _abilityChoices.Count)
		{
			return;
		}

		TryConfirmAbilityChoice(choiceIndex);
	}

	private void TryConfirmAbilityChoice(int choiceIndex)
	{
		if (!_canIssueActions
			|| choiceIndex < 0
			|| choiceIndex >= _abilityChoices.Count)
			return;

		var choice = _abilityChoices[choiceIndex];
		var action = AbilityActivation.CreateExecutionAction(choice);
		if (!Enqueue(action))
		{
			ActionFailed?.Invoke();
			return;
		}

		AbilityConfirmed?.Invoke(choice);
		ModeRequested?.Invoke(EPlayerMode.Move);
	}

	private int? IndexOfAbilityChoice(ESpatialOrientation face)
		=> AbilityActivation.IndexOfOrientedChoice(_abilityChoices, face);

	private int? IndexOfAbilityChoice(AbilityActivationChoice choice)
	{
		for (var i = 0; i < _abilityChoices.Count; i++)
		{
			if (ReferenceEquals(_abilityChoices[i], choice))
				return i;
		}

		return null;
	}

	private void HandleMoveClick(Vector2 screenPosition)
	{
		if (_isInspecting || !_canIssueActions)
			return;

		if (_hud.IsPauseMenuOpen || IsPointerOverHud())
			return;

		if (_camera.IsManualGestureActive)
			return;

		if (_reopenMoveCell is { } reopenCell
			&& MoveReopenPick.MatchesCell(
				_camera,
				GetViewport(),
				screenPosition,
				reopenCell))
		{
			_moveHoveredCell = null;
			_displayedHoverSnapshot = null;
			_reopenHold.Arm(reopenCell);
			return;
		}

		var selected = ResolveMoveOptionForClick(screenPosition);
		if (selected is null)
		{
			PresentationDiagnostics.LogMovePickMiss(_moveOptions.Count);
			return;
		}

		MoveSelectionStarted?.Invoke(selected.EndPosition, selected.EndBasis);
		_moveHoveredCell = null;
		_displayedHoverSnapshot = null;
	}

	private MovePathOption? ResolveMoveOptionForClick(Vector2 screenPosition)
	{
		var viewport = GetViewport();
		var viewportSize = viewport.GetVisibleRect().Size;
		var cameraTransform = _camera.GlobalTransform;
		if ((_isolatedMoveCells is null
				|| _displayedHoveredMove is { } displayed && _isolatedMoveCells.Contains(displayed.EndPosition))
			&& MovementHoverReuse.CanReuseDisplayedHover(
			_displayedHoverSnapshot,
			screenPosition,
			cameraTransform,
			ToViewportSize(viewportSize),
			_displayedHoveredMove))
		{
			return _displayedHoveredMove;
		}

		var coordinate = ResolveMoveCoordinate(screenPosition, _moveHoveredCell);
		if (coordinate != _moveHoveredCell)
		{
			_moveHoveredCell = coordinate;
			MoveHoverChanged?.Invoke(coordinate);
		}

		return MovementSelection.ResolveOption(_moveOptions, coordinate);
	}

	private Coord? ResolveMoveCoordinate(Vector2 screenPosition, Coord? currentHovered) =>
		MovementSelection.PickCoordinate(
			_camera,
			GetViewport(),
			screenPosition,
			_moveOptions,
			currentHovered,
			_movePickPreference,
			_isolatedMoveCells);

	public void SetMovementIsolationEnabled(bool enabled)
	{
		_movementIsolationEnabled = enabled;
		_camera.HeldGestureModifierAction = enabled ? "battle_isolate_movement" : "";
		if (!enabled && _isolatedMoveCells is not null)
			MoveIsolationRequested?.Invoke(null);
	}

	private void UpdateMovementIsolation()
	{
		var held = Input.IsActionPressed("battle_isolate_movement") && GetWindow().HasFocus();
		var canIsolate = _movementIsolationEnabled && _enabled && _canIssueActions
			&& _mode == EPlayerMode.Move && !_hud.IsPauseMenuOpen && GetWindow().HasFocus();
		if ((!held || !canIsolate) && _isolatedMoveCells is not null)
		{
			_stickyHoverPointer = GetViewport().GetMousePosition();
			MoveIsolationRequested?.Invoke(null);
		}
		if (held && !_isolateHeld && canIsolate
			&& !_moveInput.IsPoseSelectionActive && !_camera.IsManualGestureActive && !IsPointerOverHud())
		{
			_displayedHoverSnapshot = null;
			_stickyHoverPointer = null;
			MoveIsolationRequested?.Invoke(MovementSelection.BuildCandidates(
				_camera, GetViewport(), GetViewport().GetMousePosition(), _moveOptions));
		}
		_isolateHeld = held;
	}

	/// <summary>
	/// macOS delivers Ctrl+LMB as RMB; while move isolation is held, treat that as a primary select.
	/// </summary>
	private bool IsPrimarySelectClick(InputEventMouseButton click)
	{
		if (click.IsActionPressed("battle_primary_click", false, true))
			return true;

		return OperatingSystem.IsMacOS()
			&& Input.IsKeyPressed(Key.Ctrl)
			&& _isolatedMoveCells is not null
			&& _isolateHeld
			&& click.ButtonIndex == MouseButton.Right
			&& Input.IsActionPressed("battle_isolate_movement");
	}

	private void CancelMoveSelection()
	{
		if (IsMovePoseLocked)
		{
			NudgeRequiredMovePose();
			return;
		}

		MoveSelectionCanceled?.Invoke();
	}

	public void NudgeRequiredMovePose()
	{
		if (IsMovePoseLocked && _moveInput.Selected is { } selected)
			RequiredMovePoseAttentionRequested?.Invoke(
				MovePose.RequiredMismatch(_moveInput.RequiredBasis, selected.EndBasis));
	}

	private void QueueMoveSelection()
	{
		if (_moveInput.Selected is not { } selected)
			return;

		if (MovePose.RequiredMismatch(_moveInput.RequiredBasis, selected.EndBasis) != MovePose.Mismatch.None)
		{
			NudgeRequiredMovePose();
			return;
		}

		if (!_actions.TryEnqueue(selected.Steps.Cast<IAction>().ToArray()))
		{
			ActionFailed?.Invoke();
			return;
		}

		MoveSelectionCompleted?.Invoke();
	}

	private void RequestRoll(int delta)
	{
		if (_moveInput.Selected is not { } selected
			|| MovePose.CycleRoll(_moveInput.ReachableBases, selected.EndBasis, delta) is not { } basis
			|| basis == selected.EndBasis)
			return;


		MovePoseRequested?.Invoke(basis);

	}

	private void UpdateDirectionPick(Vector2 screenPosition, bool confirm)
	{
		if (_hud.IsMountSelectorOpen)
		{
			var (face, outside) = _hud.PickMountFace(screenPosition);
			_hud.SetMountFaceHover(face);
			if (confirm && face is { } selected)
				OnMountFaceSelected(selected);
			else if (confirm && outside)
				_hud.NudgeMountSelector();
			return;
		}

		if (TryRequestMoveHeading(screenPosition))
		{
			if (confirm)
				QueueMoveSelection();
		}
		else if (confirm && IsOutsideMoveHeadingPicker(screenPosition))
		{
			HeadingPickAttentionRequested?.Invoke();
		}
	}

	private bool TryRequestMoveHeading(Vector2 screenPosition)
	{
		if (_moveInput.Destination is not { } destination
			|| _moveInput.Selected is not { } selected
			|| MovementSelection.PickHeadingHandle(
				_camera,
				screenPosition,
				destination,
				_moveInput.ReachableHeadings) is not { } heading
			|| MovePose.SelectHeading(
				_moveInput.ReachableBases,
				selected.EndBasis,
				heading) is not { } basis)
			return false;

		if (basis != selected.EndBasis)
			MovePoseRequested?.Invoke(basis);
		return true;
	}

	private bool IsOutsideMoveHeadingPicker(Vector2 screenPosition) =>
		_moveInput.Destination is { } destination
		&& MovementSelection.IsOutsideHeadingPicker(
			_camera,
			screenPosition,
			destination,
			_moveInput.ReachableHeadings);

	private bool Enqueue(params IAction[] actions) =>
		_canIssueActions && _actions.TryEnqueue(actions);

	private bool IsWhitelistedPointer(InputEventMouse mouse) =>
		GetViewport().GuiGetHoveredControl() is not null
		|| _hud.ContainsInteractivePoint(mouse.GlobalPosition)
		|| Session.Instance.HintDialogHost.ContainsPoint(mouse.Position)
		|| Session.Instance.TutorialDialogHost.IsButtonAt(mouse.Position);

	private bool IsPointerOverHud() =>
		Session.Instance.HintDialogHost.ContainsPoint(GetViewport().GetMousePosition())
		|| (GetViewport().GuiGetHoveredControl() is { } hovered && _hud.IsAncestorOf(hovered));

	private void ClearMoveHover()
	{
		_stickyHoverPointer = null;
		if (_moveHoveredCell is null)
			return;

		_moveHoveredCell = null;
		_displayedHoverSnapshot = null;
		MoveHoverChanged?.Invoke(null);
	}

	private void InvalidateHoverSnapshotIfViewportChanged()
	{
		var viewportSize = ToViewportSize(GetViewport().GetVisibleRect().Size);
		if (viewportSize == _lastViewportSize)
			return;

		_lastViewportSize = viewportSize;
		_displayedHoverSnapshot = null;
	}

	private void UpdateDisplayedHoverSnapshot()
	{
		if (_displayedHoveredMove is not MovePathOption hovered)
		{
			_displayedHoverSnapshot = null;
			return;
		}

		var viewport = GetViewport();
		_lastViewportSize = ToViewportSize(viewport.GetVisibleRect().Size);
		_displayedHoverSnapshot = new MovementHoverSnapshot(
			viewport.GetMousePosition(),
			hovered.EndPosition,
			hovered.EndBasis,
			hovered.Steps.Count,
			_camera.GlobalTransform,
			_lastViewportSize);
	}

	private static Vector2I ToViewportSize(Vector2 size) =>
		new((int)size.X, (int)size.Y);

	private void WithCooldown(Action cb, ref double current, double defaultTime) {
		if(current <= 0){
			cb.Invoke();
			current = defaultTime;
		}
	}

	private void TickMoveReopenHold(double delta)
	{
		if (!_reopenHold.IsPending)
			return;

		if (!_enabled
			|| !_canIssueActions
			|| _isInspecting
			|| _mode != EPlayerMode.Move
			|| _moveInput.IsPoseSelectionActive
			|| _reopenMoveCell is null
			|| !GetWindow().HasFocus()
			|| _hud.IsPauseMenuOpen
			|| IsPointerOverHud()
			|| _camera.IsManualGestureActive)
		{
			_reopenHold.Cancel();
			return;
		}

		if (_reopenHold.TryAdvance(
			delta,
			Input.IsActionPressed("battle_primary_click", true),
			out var activatedCell))
			MoveReopenRequested?.Invoke(activatedCell);
	}
}
