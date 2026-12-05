using Godot;
using GrimSpace.Battle;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation.Domains.Move;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Units;
using GrimSpace.Education;
using GrimSpace.Math.Grid;

namespace GrimSpace.Tutorials;

public sealed class BattleTutorialAdapter : IDisposable
{
	private readonly TutorialController _controller;
	private readonly BattleOrchestrator _battle;
	private readonly UserExecutionAgent _battleAgent;
	private readonly PosedUnitGhostView _ghostView;
	private TutorialPresentationBinding? _presentation;
	private ITutorialDialog? _dialog;
	private HintDialogHost? _hints;
	private BattleTutorialObjective? _objective;
	private PosedUnitGhostSpec? _ghostSpec;
	private bool _ghostSuppressed;
	private bool _pickingRequiredMove;
	private bool _pickingWrongMove;
	private bool _trackingKillStep;
	private int _killStepUndosOrCancellations;
	private int _lastKillStepActionCount;

	public event Action? MoveSelectionCancellationRequested;

	public BattleTutorialAdapter(
		TutorialController controller,
		BattleOrchestrator battle,
		PosedUnitGhostView battleGhost)
	{
		_controller = controller;
		_battle = battle;
		_battleAgent = battle.PlayerAgent;
		_ghostView = battleGhost;
		_battleAgent.PlanningChanged += OnBattlePlanningChanged;
		_controller.AssistanceRequested += OnAssistanceRequested;
		_controller.StepPresented += OnStepPresented;
	}

	private bool IsActive => _controller.ActiveFlow?.Id == FirstBattleTutorial.Id;

	private bool TargetDestroyed => _objective is { } objective
		&& (!UnitRegistry.For(_battle.Engine.World).TryGet(objective.TargetId, out var target)
			|| !target.State.IsAlive);

	public bool AllowsEndTurn =>
		!IsActive
		|| _controller.ActiveStep?.TargetId == FirstBattleTutorial.GoodLuckPilot
		|| (_controller.ActiveStep?.TargetId == FirstBattleTutorial.ExecuteTargetId
			&& _objective is { } objective
			&& BattleTutorialObjectives.HasQueuedKill(_battleAgent.Sim, _battle.PlayerId, objective.TargetId));

	public bool ResetsPlanOnUndo => IsActive
		&& _controller.ActiveStep?.TargetId == FirstBattleTutorial.UndoTargetId;

	public GridBasis? RequiredMoveBasis(Coord? destination) =>
		IsActive
		&& _controller.ActiveStep?.TargetId == FirstBattleTutorial.ShieldApproachTargetId
		&& _objective is { } objective
		&& destination == objective.Destination
			? objective.RequiredBasis
			: null;

	public CommandHighlights Highlights => !IsActive ? default : _controller.ActiveStep?.TargetId switch
	{
		FirstBattleTutorial.ShieldShotTargetId => new(Ability: EPlayerMode.LightningCannon),
		FirstBattleTutorial.UndoTargetId => new(Undo: true),
		FirstBattleTutorial.ExecuteTargetId => new(Execute: AllowsEndTurn),
		_ => default,
	};

	public void Attach(
		ITutorialDialog dialog,
		HintDialogHost hints,
		IWorldFocus worldFocus,
		IWorldIndicator worldIndicator)
	{
		_dialog = dialog;
		_hints = hints;
		_presentation = new TutorialPresentationBinding(
			_controller,
			dialog,
			new WorldLinkNavigator(worldFocus, worldIndicator));
		_controller.ReconcileFromWorldState(cancelBattleFlowWhenOffBattlefield: false);

		if (_controller.State.IsFlowCompleted(FirstBattleTutorial.Id))
			return;

		if (IsActive)
		{
			if (_controller.ActiveStep?.TargetId == FirstBattleTutorial.GoodLuckPilot)
				_presentation.Attach();
			else if (ResolveObjective())
			{
				_presentation.Attach();
				AdvanceBattleStepIfReady();
				if (TargetDestroyed)
					NotifyBattlePhaseChanged(_battle.Phase);
			}
		}
		else if (!_controller.IsActive && ResolveObjective()
			&& _controller.TryStartFlow(FirstBattleTutorial.Create()))
			_presentation.Attach();
	}

	private bool ResolveObjective()
	{
		var result = BattleTutorialObjectives.ResolveShieldApproach(_battle);
		if (result is BattleTutorialObjectiveResult.Unreachable unreachable)
		{
			GD.PushWarning($"First battle tutorial setup failed: {unreachable.Reason}");
			if (IsActive)
				_controller.CancelActive();
			return false;
		}

		_objective = ((BattleTutorialObjectiveResult.Resolved)result).Objective;
		return true;
	}

	public void Detach()
	{
		if (_pickingRequiredMove)
			_hints?.CloseHint();
		_pickingRequiredMove = false;
		_pickingWrongMove = false;
		_trackingKillStep = false;
		_controller.ReconcileFromWorldState(cancelBattleFlowWhenOffBattlefield: true);
		_presentation?.Dispose();
		_presentation = null;
		_dialog = null;
		_hints = null;
		SetGhostSpec(null);
	}

	private void OnStepPresented(TutorialFlow flow, TutorialStep step, bool _)
	{
		if (flow.Id != FirstBattleTutorial.Id)
			return;

		if (step.TargetId == FirstBattleTutorial.FindKillTargetId)
		{
			if (!_trackingKillStep)
			{
				_trackingKillStep = true;
				_killStepUndosOrCancellations = 0;
				_lastKillStepActionCount = _battleAgent.Sim.Actions.Count;
				SetGhostSpec(null);
			}
			return;
		}

		_trackingKillStep = false;
		var showGhost = step.TargetId is FirstBattleTutorial.ShieldApproachTargetId
			or FirstBattleTutorial.ShieldShotTargetId;
		if (!showGhost || _objective is not { } objective)
		{
			SetGhostSpec(null);
			return;
		}

		var player = _battle.Engine.World.StateOf(_battle.PlayerId);
		SetGhostSpec(new PosedUnitGhostSpec(
			player.Type,
			objective.Destination,
			objective.RequiredBasis.Forward,
			objective.RequiredBasis.Up,
			Colors.Cyan));
	}

	private void OnBattlePlanningChanged()
	{
		if (!IsActive || !_battleAgent.IsPlanning)
			return;

		if (_trackingKillStep)
		{
			var actionCount = _battleAgent.Sim.Actions.Count;
			if (actionCount < _lastKillStepActionCount)
				RecordKillStepUndoOrCancellation();
			_lastKillStepActionCount = actionCount;
		}

		if (_battleAgent.Sim.Actions.Count == 0)
			RestoreGhost();

		AdvanceBattleStepIfReady();
	}

	private void RecordKillStepUndoOrCancellation()
	{
		_killStepUndosOrCancellations++;
		if (_ghostSpec is not null)
			RestoreGhost();
		else if (_killStepUndosOrCancellations >= 3)
			ShowKillingShotGhost();
	}

	private void ShowKillingShotGhost()
	{
		if (_objective is not { } objective)
			return;

		var sim = _battleAgent.Sim;
		var solution = BattleTutorialObjectives.FindKillingShot(sim, _battle.PlayerId, objective.TargetId);
		if (solution is null && sim.Actions.Count > 0)
			solution = BattleTutorialObjectives.FindKillingShot(
				sim.ForkFromAnchor(), _battle.PlayerId, objective.TargetId);
		if (solution is null)
		{
			GD.PushWarning("First battle tutorial could not find a killing-shot position.");
			return;
		}

		var player = sim.StateOf<State>(_battle.PlayerId);
		SetGhostSpec(new PosedUnitGhostSpec(
			player.Type,
			solution.Destination,
			solution.RequiredBasis.Forward,
			solution.RequiredBasis.Up,
			Colors.Cyan));
	}

	private void AdvanceBattleStepIfReady()
	{
		if (!IsActive || _objective is not { } objective)
			return;

		var sim = _battleAgent.Sim;
		var ready = _controller.ActiveStep?.TargetId switch
		{
			FirstBattleTutorial.ShieldApproachTargetId =>
				BattleTutorialObjectives.MatchesQueuedMovement(sim, _battle.PlayerId, sim.Actions, objective),
			FirstBattleTutorial.ShieldShotTargetId =>
				BattleTutorialObjectives.HasQueuedShieldShot(sim, _battle.PlayerId, objective),
			FirstBattleTutorial.UndoTargetId => sim.Actions.Count == 0,
			FirstBattleTutorial.FindKillTargetId =>
				BattleTutorialObjectives.HasQueuedKill(sim, _battle.PlayerId, objective.TargetId),
			_ => false,
		};
		if (ready)
		{
			_controller.ClearAssistance();
			_controller.AdvanceActive();
			AdvanceBattleStepIfReady();
			return;
		}

		var assistance = _controller.ActiveStep?.TargetId switch
		{
			FirstBattleTutorial.ShieldApproachTargetId when sim.Actions.Count > 0 =>
				TutorialCopy.MoveToMarkedGhostAssistance,
			FirstBattleTutorial.ShieldShotTargetId when sim.Actions.Count > 0
				&& !BattleTutorialObjectives.MatchesQueuedMovement(sim, _battle.PlayerId, sim.Actions, objective) =>
				TutorialCopy.QueueShieldShotAssistance,
			FirstBattleTutorial.ExecuteTargetId
				when !BattleTutorialObjectives.HasQueuedKill(sim, _battle.PlayerId, objective.TargetId) =>
				TutorialCopy.QueueKillShotAssistance,
			_ => null,
		};
		if (assistance is null)
			_controller.ClearAssistance();
		else
			_controller.ShowAssistance(new TutorialAssistanceContent(
				$"{assistance}\n\n{TutorialCopy.UndoAndRetryAssistance}",
				TutorialCopy.TryAgainAction));
	}

	private void OnAssistanceRequested()
	{
		if (!IsActive)
			return;

		if (_pickingWrongMove)
		{
			MoveSelectionCancellationRequested?.Invoke();
			return;
		}

		if (!_battleAgent.Undo())
			GD.PushWarning("Tutorial could not undo the invalid battle plan.");
	}

	public void NotifyMoveSelectionStarted(Coord destination, Vector2 hintPosition)
	{
		_pickingRequiredMove = RequiredMoveBasis(destination) is not null;
		_pickingWrongMove = IsActive
			&& _controller.ActiveStep?.TargetId == FirstBattleTutorial.ShieldApproachTargetId
			&& _objective is { } objective
			&& destination != objective.Destination;
		var keepMarkedGhost = IsActive
			&& (_controller.ActiveStep?.TargetId == FirstBattleTutorial.ShieldApproachTargetId
				|| _trackingKillStep);
		_ghostSuppressed = !keepMarkedGhost || _ghostSpec?.Position == destination;
		ApplyGhost();
		if (_pickingWrongMove)
		{
			_ghostView.NudgeReticle();
			_controller.ShowAssistance(new TutorialAssistanceContent(
				$"{TutorialCopy.MoveToMarkedGhostAssistance}\n\n{TutorialCopy.UndoAndRetryAssistance} You can also press Esc.",
				TutorialCopy.TryAgainAction));
			return;
		}
		if (!_pickingRequiredMove || _hints is null)
			return;

		if (_hints.ShowHint(
			TutorialCopy.PickMoveHeading,
			hintPosition,
			new Vector2(0.5f, 1f)))
			_dialog?.Close();
	}

	public void PositionMoveHint(Vector2 position)
	{
		if (_pickingRequiredMove)
			_hints?.MoveHint(position);
	}

	public void NotifyMoveSelectionCanceled()
	{
		if (IsActive && _trackingKillStep)
			RecordKillStepUndoOrCancellation();

		if (_pickingWrongMove)
		{
			_pickingWrongMove = false;
			AdvanceBattleStepIfReady();
		}
		if (_pickingRequiredMove)
		{
			_hints?.CloseHint();
			_pickingRequiredMove = false;
			_controller.RepresentActiveStep();
		}
		RestoreGhost();
	}

	public void NotifyMoveSelectionCompleted()
	{
		if (_pickingWrongMove)
		{
			_pickingWrongMove = false;
			AdvanceBattleStepIfReady();
		}

		if (_trackingKillStep && _ghostSpec is { } ghost)
		{
			var player = _battleAgent.Sim.StateOf<State>(_battle.PlayerId);
			_ghostSuppressed = player.Position == ghost.Position
				&& player.Fore == ghost.Fore
				&& player.Dorsal == ghost.Dorsal;
			ApplyGhost();
		}

		if (!_pickingRequiredMove)
			return;

		_hints?.CloseHint();
		_pickingRequiredMove = false;
	}

	public void NotifyMovePoseChanged(GridBasis basis)
	{
		if (_pickingRequiredMove && _objective is { } objective)
			NotifyMovePoseMismatch(MovePose.RequiredMismatch(objective.RequiredBasis, basis));
	}

	public void NotifyMovePoseMismatch(MovePose.Mismatch mismatch) =>
		_hints?.UpdateHint(
			mismatch switch
			{
				MovePose.Mismatch.Heading => TutorialCopy.FixMoveHeading,
				MovePose.Mismatch.Roll => TutorialCopy.FixMoveRoll,
				_ => TutorialCopy.ConfirmMoveHeading,
			});

	public void NotifyBattlePhaseChanged(EBattlePhase phase)
	{
		if (!IsActive || _controller.ActiveStep?.TargetId != FirstBattleTutorial.ExecuteTargetId)
			return;

		if (phase == EBattlePhase.Resolving)
			_controller.RepresentActiveStep(openDialog: false);
		else if (phase is EBattlePhase.PlayerTurn or EBattlePhase.BattleOver)
		{
			if (TargetDestroyed)
				_controller.AdvanceActive();
			else
			{
				GD.PushWarning("The tutorial target survived the predicted killing shot; ending the scripted guidance.");
				_controller.CancelActive();
				_presentation?.Detach();
				SetGhostSpec(null);
			}
		}
	}

	private void SetGhostSpec(PosedUnitGhostSpec? spec)
	{
		_ghostSpec = spec;
		_ghostSuppressed = false;
		ApplyGhost();
	}

	private void RestoreGhost()
	{
		_ghostSuppressed = false;
		ApplyGhost();
	}

	private void ApplyGhost() => _ghostView.Apply(_ghostSuppressed ? null : _ghostSpec);

	public void Dispose()
	{
		_battleAgent.PlanningChanged -= OnBattlePlanningChanged;
		_controller.AssistanceRequested -= OnAssistanceRequested;
		_controller.StepPresented -= OnStepPresented;
		Detach();
		if (GodotObject.IsInstanceValid(_ghostView))
			_ghostView.QueueFree();
	}
}
