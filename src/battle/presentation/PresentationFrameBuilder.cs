using System.Collections.Immutable;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Debug;
using GrimSpace.Battle.Presentation.Domains.Move;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Presentation.Interaction;
using GrimSpace.Battle.Targeting;
using GrimSpace.Battle.World;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Movement;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Abilities;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;

namespace GrimSpace.Battle.Presentation;

/// <summary>
/// Builds <see cref="PresentationFrame"/> from battle state, planning sim, and interaction state.
/// </summary>
public sealed class PresentationFrameBuilder
{
	private readonly PlanningPreview _preview = new();

	public InteractionState Interaction { get; } = new();

	private readonly List<ActionLog.Entry> _actionLogEntries = [];
	private readonly List<ITimelineEntry> _battleTimelineEntries = [];
	private int? _lastLoggedTurn;

	public IReadOnlyList<ActionLog.Entry> ActionLogEntries => _actionLogEntries;
	public IReadOnlyList<ITimelineEntry> BattleTimelineEntries => _battleTimelineEntries;

	public string FocusId(BattleOrchestrator battle) =>
		Interaction.FocusId ?? battle.PlayerId;

	public bool IsInspecting(BattleOrchestrator battle) =>
		FocusId(battle) != battle.PlayerId;

	public IReadOnlyList<MovePathOption> PreviewMoveOptions(BattleOrchestrator battle, UserExecutionAgent agent) =>
		_preview.MoveOptions(agent.Sim, battle.MovePreview, battle.PlayerId, FocusId(battle), agent.IsPlanning);

	public void AppendTurn(BattleOrchestrator battle, int turnNumber, IReadOnlyList<ITimelineEntry> history)
	{
		var units = UnitRegistry.For(battle.Engine.World);
		if (_lastLoggedTurn != turnNumber)
		{
			_actionLogEntries.Add(ActionLog.TurnHeader(turnNumber));
			_lastLoggedTurn = turnNumber;
		}
		_battleTimelineEntries.AddRange(history);
		var entries = ActionLog.Format(history, id => ActionLog.DisplayName(units, id));
		_actionLogEntries.AddRange(entries);
		StateLog.LogActionLog(turnNumber, entries);
	}

	public PresentationFrame BuildFrame(
		BattleOrchestrator battle,
		UserExecutionAgent agent,
		bool acceptsCommands)
	{
		var state = Interaction;
		var playerId = battle.PlayerId;
		var sim = agent.Sim;
		var isPlanning = agent.IsPlanning;
		var unitSnapshot = battle.Phase == EBattlePhase.BattleOver
			? CaptureLiveUnitSnapshot(battle)
			: _preview.PreviewUnitSnapshot(sim, playerId);
		var previewUnits = unitSnapshot.Units;
		var previewUnitTeams = unitSnapshot.Teams;
		var focusId = state.FocusId ?? playerId;
		var focusSim = sim;
		var liveFocus = focusId == playerId || TargetPickSpec.IsLiving(battle.Engine.World, focusId);
		if (!previewUnits.TryGetValue(focusId, out var focusUnit) || !focusUnit.IsAlive || !liveFocus)
		{
			if (focusId != playerId && liveFocus)
			{
				// Inspect live capabilities without undoing a predicted death in the player's plan.
				focusSim = battle.Engine.CreateSimulation();
				focusUnit = UnitDisplayState.Capture(
					focusSim.World.StateOf(focusId), focusSim.RuntimeFor(focusId));
			}
			else
			{
				state.ClearFocus();
				focusId = playerId;
				focusUnit = previewUnits[playerId];
			}
		}

		var isInspecting = focusId != playerId;
		if (state.RangeEnemyId is { } rangeEnemyId
			&& !IsBoardEnemy(battle, previewUnitTeams, rangeEnemyId))
			state.ClearRangeEnemy();
		var canControl = acceptsCommands && isPlanning && !isInspecting;
		var moveOptions = _preview.MoveOptions(focusSim, battle.MovePreview, playerId, focusId, isPlanning);
		var committedMoveCheckpoints = _preview.CommittedMoveCheckpoints(sim, playerId);
		var abilityActorId = canControl || isInspecting ? focusId : playerId;
		var legalCapabilities = canControl || isInspecting
			? Capabilities.LegalCapabilities(focusSim, abilityActorId)
			: [];
		var weapons = canControl || isInspecting
			? PlanningPreview.Weapons(legalCapabilities)
			: WeaponPeek.Empty;
		var abilities = canControl || isInspecting
			? PlanningPreview.Abilities(legalCapabilities)
			: AbilityLegality.Empty;
		var facePickTargetId = state.FacePickTargetId;
		var abilityChoices = canControl
			&& state.Mode != EPlayerMode.Move
			&& state.ActiveAbilitySpec is { } choiceSpec
			&& (choiceSpec.TargetPick is null || facePickTargetId is not null)
				? AbilityActivation.ResolveChoices(
					choiceSpec,
					focusUnit.ToState(),
					facePickTargetId is null
						? legalCapabilities
						: legalCapabilities.Where(action =>
							action is ITargetedAction targeted
							&& targeted.TargetId == facePickTargetId))
				: [];
		state.ClampAbilityHover(abilityChoices.Count);
		var targetPick = canControl
			&& facePickTargetId is null
			&& state.ActiveAbilitySpec is { TargetPick: not null } pickSpec
			? BuildTargetPick(state, pickSpec, sim.World, focusId)
			: null;
		var hoveredAbilityChoice = state.AbilityHoveredIndex is int abilityHoverIndex
			? abilityChoices[abilityHoverIndex]
			: null;
		var weaponQueued = sim.Actions.Any(action =>
			action.ActorId == playerId && !MovePathIndex.IsMovementAction(action));
		var selectedMove = state.MoveDestination is { } destination
			&& state.RequestedMoveBasis is { } requestedBasis
			? moveOptions.FirstOrDefault(option =>
				option.EndPosition == destination && option.EndBasis == requestedBasis)
			: null;
		MovePathOption? hoveredMove = null;
		var reachableMoveHeadings = state.MoveDestination is { } moveDestination
			? moveOptions
				.Where(option => option.EndPosition == moveDestination)
				.Select(option => option.EndBasis.Forward)
				.ToHashSet()
			: [];

		IReadOnlyList<MoveCheckpoint> moveCheckpoints;
		Coord? moveTarget;
		if (canControl || isInspecting)
		{
			if (isInspecting)
			{
				moveCheckpoints = [];
				moveTarget = null;
			}
			else
			{
				state.ValidateMoveHover(moveOptions);
				hoveredMove = state.MoveHoveredCell is Coord hoveredCell
					? moveOptions.FirstOrDefault(option =>
						option.EndPosition == hoveredCell && option.Steps.Count > 0)
					: null;
				(moveCheckpoints, moveTarget) = MoveUi.GetPathHighlights(
					moveOptions,
					hoveredMove,
					committedMoveCheckpoints,
					selectedMove);
			}
		}
		else
		{
			moveCheckpoints = [];
			moveTarget = null;
		}

		var showWeaponPreviews = acceptsCommands && !battle.IsBattleOver && !isInspecting;
		var aimedAbility = canControl && state.Mode != EPlayerMode.Move
			? hoveredAbilityChoice ?? AbilityActivation.ImmediateChoice(abilityChoices)
			: null;
		var areaActions = showWeaponPreviews
			? _preview.AreaPreviews(sim, playerId, legalCapabilities)
			: AreaActionPreviews.Empty;
		var threatenedUnitIds = showWeaponPreviews
			? _preview.ThreatenedUnitIds(
				sim,
				playerId,
				hoveredAbilityChoice?.Action)
			: new HashSet<string>();
		var torpedoPreviews = showWeaponPreviews
			? _preview.VoidBombPreviews(
				sim,
				playerId,
				hoveredAbilityChoice?.Action)
			: TurnVolumePreviews.Empty;

		var instruction = default(ActionInstruction);
		if (canControl && state.ActionError is { } actionError)
		{
			instruction = new ActionInstruction(
				Visible: true,
				Label: actionError);
		}
		else if (canControl && state.Mode != EPlayerMode.Move && targetPick is not null)
		{
			instruction = new ActionInstruction(
				Visible: true,
				Label: BattleHudCopy.PickTargets(
					targetPick.PickedIds.Count,
					targetPick.MaxPicks),
				Accent: state.ActiveAbilitySpec?.IconTint);
		}

		PresentationDiagnostics.LogMovePreview(
			sim.AnchorTick,
			source: "build_frame",
			isInspecting ? EPlayerMode.Move : state.Mode,
			acceptsCommands,
			hasPlanningActor: isPlanning,
			isPlanning,
			weaponQueued,
			focusUnit.Position,
			agent.CanUndo ? 1 : 0,
			moveOptions);

		var activeMovePreview = canControl
			&& state.Mode == EPlayerMode.Move
			&& !battle.IsBattleOver
				? selectedMove ?? hoveredMove
				: null;
		if (canControl && state.Mode == EPlayerMode.Move && selectedMove is { } poseMove)
			state.RefreshPoseHitOpportunities(_preview.PoseHitOpportunities(sim, playerId, poseMove));

		var poseHitOpportunities =
			canControl && state.Mode == EPlayerMode.Move && !isInspecting
				? state.PoseHitOpportunities
				: [];

		Coord? reopenMoveCell = null;
		// Choose assistance from the ship, not the hover: a pick must not switch its own reference enemy.
		var movementEnemy = canControl && state.Mode == EPlayerMode.Move
			? FindRangeEnemy(battle, previewUnits, previewUnitTeams, state.RangeEnemyId)
			: null;
		var rangeEnemy = targetPick is not null
			? SessionRangeTarget(previewUnits, playerId, targetPick.CandidateId)
			: FindRangeEnemy(
				battle,
				previewUnits,
				previewUnitTeams,
				movementEnemy?.EnemyId ?? state.RangeEnemyId,
				activeMovePreview?.ResultState.Position);
		if (canControl
			&& state.Mode == EPlayerMode.Move
			&& !isInspecting
			&& state.MoveDestination is null
			&& MoveUi.CanReopenLastMove(sim.Actions, sim.UndoGroups, playerId))
		{
			reopenMoveCell = sim.StateOf<ActorState>(playerId).Position;
		}

		return new PresentationFrame
		{
			Mode = isInspecting ? EPlayerMode.Move : state.Mode,
			FocusId = focusId,
			FocusState = focusUnit,
			IsInspecting = isInspecting,
			ShowMovePreview = !battle.IsBattleOver
				&& (isInspecting ? EPlayerMode.Move : state.Mode) == EPlayerMode.Move
				&& (canControl || isInspecting),
			MovePaths = moveOptions,
			MovementPickPreference = movementEnemy is { } assistEnemy
				&& previewUnits[assistEnemy.EnemyId].IsAlive
					? _preview.MovementPickPreferences(sim, playerId, assistEnemy.EnemyId, moveOptions)
					: null,
			PreviewUnits = previewUnits,
			PreviewUnitTeams = previewUnitTeams,
			GravityWells = battle.Engine.World.NonUnits.Values.OfType<GravityWell>()
				.OrderBy(well => well.Id, StringComparer.Ordinal)
				.Select(well => new GravityWellPresentation(well.Id, well.Center, well.Frame, well.Faces))
				.ToImmutableArray(),
			IonStormCells = battle.Engine.World.NonUnits.Values.OfType<IonStorm>()
				.OrderBy(storm => storm.Id, StringComparer.Ordinal)
				.Select(storm => storm.Center)
				.ToImmutableArray(),
			AsteroidBelts = (isPlanning ? sim.World : battle.Engine.World).NonUnits.Values
				.OfType<AsteroidBelt>()
				.OrderBy(belt => belt.Id, StringComparer.Ordinal)
				.ToImmutableArray(),
			RangeEnemy = rangeEnemy,
			TargetPick = targetPick,
			FacePickTargetId = facePickTargetId,
			Weapons = weapons,
			AreaActions = areaActions,
			Abilities = abilities,
			AbilityChoices = abilityChoices,
			AbilityHoveredIndex = canControl ? state.AbilityHoveredIndex : null,
			HoveredAbilityChoice = canControl ? hoveredAbilityChoice : null,
			AbilityDamage = canControl
				? _preview.AbilityDamage(sim, playerId, aimedAbility?.Action, rangeEnemy?.EnemyId)
				: new Dictionary<string, AbilityDamagePreview>(),
			ThreatenedUnitIds = threatenedUnitIds,
			VoidBombPreviews = torpedoPreviews,
			Instruction = instruction,
			MoveCheckpoints = moveCheckpoints,
			MoveTarget = moveTarget,
			HoveredMove = hoveredMove,
			SelectedMove = selectedMove,
			MoveDestination = state.MoveDestination,
			IsolatedMoveCells = state.IsolatedMoveCells,
			MoveGhostState = activeMovePreview?.ResultState,
			ReachableMoveHeadings = reachableMoveHeadings,
			IsMovePoseSelectionActive = state.IsMovePoseSelectionActive,
			SimulationTick = battle.TurnNumber,
			TurnNumber = battle.Phase == EBattlePhase.Replaying
				? battle.TurnNumber - 1
				: battle.TurnNumber,
			ReinforcementApproach = WarnedReinforcementApproach(battle.Engine.World, battle.Phase),
			CanAct = canControl,
			CanFocusCamera = canControl && isPlanning,
			CanUndo = canControl
				&& (state.Mode != EPlayerMode.Move
					|| state.IsMovePoseSelectionActive
					|| agent.CanUndo),
			ShowOutcomeOverlay = battle.Phase == EBattlePhase.BattleOver,
			ShowWeaponPreviews = showWeaponPreviews,
			ActionLogEntries = ActionLogEntries,
			Outcome = battle.Engine.World.battleResult,
			PoseHitOpportunities = poseHitOpportunities,
			ReopenMoveCell = reopenMoveCell,
		};
	}

	internal static Coord? WarnedReinforcementApproach(BattleWorld world, EBattlePhase phase)
	{
		if (phase != EBattlePhase.PlayerTurn || world.battleResult != EBattleResult.Ongoing
			|| world.PendingReinforcements.IsEmpty)
			return null;

		var next = world.PendingReinforcements[0].Wave;
		var turnsUntilArrival = next.DueTurn - world.Timeline.Clock.Current;
		return turnsUntilArrival is >= 0 and <= 2 ? next.Approach : null;
	}

	private static TargetPickFrame BuildTargetPick(
		InteractionState state,
		AbilityHudCatalog.Spec spec,
		BattleWorld world,
		string actorId)
	{
		var pick = spec.TargetPick!;
		state.PruneTargetPicks(id => TargetPickSpec.IsLiving(world, id));
		var legal = pick.LegalTargets(world, actorId, state.PickedTargetIds);
		if (state.TargetCandidateId is not { } candidate || !legal.Contains(candidate))
		{
			state.SetTargetCandidate(
				pick.CanPickMore(state.PickedTargetIds.Count) && legal.Count > 0
					? legal[0]
					: null);
		}

		var picked = state.PickedTargetIds.ToArray();
		return new TargetPickFrame(
			spec.TargetedDef!,
			pick.MinPicks,
			pick.MaxPicks,
			state.TargetCandidateId,
			picked,
			legal,
			CanConfirmPick: state.TargetCandidateId is { } current
				&& pick.CanPickMore(picked.Length)
				&& !picked.Contains(current),
			CanLockIn: pick.CanLockIn(picked.Length));
	}

	private static EnemyRangeTarget? SessionRangeTarget(
		IReadOnlyDictionary<string, UnitDisplayState> units,
		string actorId,
		string? candidateId) =>
		candidateId is { } id
		&& units.TryGetValue(actorId, out var actor)
		&& units.TryGetValue(id, out var candidate)
			? RangeTarget(id, actor.Position, candidate.Position)
			: null;

	private static UnitPreviewSnapshot CaptureLiveUnitSnapshot(BattleOrchestrator battle)
	{
		var units = UnitRegistry.For(battle.Engine.World).All.ToArray();
		return new UnitPreviewSnapshot(
			units.ToDictionary(
				unit => unit.State.Id,
				unit => UnitDisplayState.Capture(
					unit.State,
					battle.Engine.ActorRuntimes.For(unit.State.Id))),
			units.ToDictionary(unit => unit.State.Id, unit => unit.Team));
	}

	private static EnemyRangeTarget? FindRangeEnemy(
		BattleOrchestrator battle,
		IReadOnlyDictionary<string, UnitDisplayState> units,
		IReadOnlyDictionary<string, ETeam> teams,
		string? requestedEnemyId,
		Coord? sourcePosition = null)
	{
		if (battle.Phase is not (EBattlePhase.PlayerTurn or EBattlePhase.Resolving))
			return null;
		if (!units.TryGetValue(battle.PlayerId, out var player))
			return null;

		var source = sourcePosition ?? player.Position;
		if (requestedEnemyId is { } enemyId
			&& IsBoardEnemy(battle, teams, enemyId)
			&& units.TryGetValue(enemyId, out var requested))
			return RangeTarget(enemyId, source, requested.Position);

		EnemyRangeTarget? closest = null;
		foreach (var (id, team) in teams)
		{
			if (team != ETeam.Enemy
				|| !IsBoardEnemy(battle, teams, id)
				|| !units.TryGetValue(id, out var enemy))
				continue;

			var candidate = RangeTarget(id, source, enemy.Position);
			var distance = candidate.SeparationMeters;
			if (closest is null
				|| distance < closest.Value.SeparationMeters
				|| (distance == closest.Value.SeparationMeters
					&& string.CompareOrdinal(id, closest.Value.EnemyId) < 0))
				closest = candidate;
		}

		return closest;
	}

	/// <summary>
	/// Board presence for reticle / cycle: alive in the authoritative battle world.
	/// Planning-preview death must not drop a still-present enemy from RangeEnemy.
	/// </summary>
	internal static bool IsBoardEnemy(
		BattleOrchestrator battle,
		IReadOnlyDictionary<string, ETeam> teams,
		string unitId) =>
		teams.TryGetValue(unitId, out var team)
		&& team == ETeam.Enemy
		&& TargetPickSpec.IsLiving(battle.Engine.World, unitId);

	private static EnemyRangeTarget RangeTarget(string enemyId, Coord source, Coord target)
		=> new(enemyId, BattleDistance.SeparationMeters(source, target));
}
