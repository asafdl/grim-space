using System.Collections.Frozen;
using System.Collections.Immutable;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Movement;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Interaction;
using GrimSpace.Battle.Presentation.Picking;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Abilities;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Defenses;

namespace GrimSpace.Battle.Presentation.Ui;

public sealed class PresentationFrame
{
	public required EPlayerMode Mode { get; init; }
	public required string FocusId { get; init; }
	public required UnitDisplayState FocusState { get; init; }
	public bool IsInspecting { get; init; }
	public bool ShowMovePreview { get; init; }
	public required IReadOnlyList<MovePathOption> MovePaths { get; init; }
	public Func<Coord, MovementPickPreference>? MovementPickPreference { get; init; }
	public required IReadOnlyDictionary<string, UnitDisplayState> PreviewUnits { get; init; }
	public required IReadOnlyDictionary<string, ETeam> PreviewUnitTeams { get; init; }
	public required ImmutableArray<GravityWellPresentation> GravityWells { get; init; }
	public required ImmutableArray<Coord> IonStormCells { get; init; }
	public required ImmutableArray<AsteroidBelt> AsteroidBelts { get; init; }
	public EnemyRangeTarget? RangeEnemy { get; init; }
	public TargetPickFrame? TargetPick { get; init; }
	public string? FacePickTargetId { get; init; }
	public string? TargetingFocusId => FacePickTargetId ?? TargetPick?.CandidateId;
	public required WeaponPeek Weapons { get; init; }
	public required AreaActionPreviews AreaActions { get; init; }
	public required AbilityLegality Abilities { get; init; }
	public required IReadOnlyList<AbilityActivationChoice> AbilityChoices { get; init; }
	public int? AbilityHoveredIndex { get; init; }
	public AbilityActivationChoice? HoveredAbilityChoice { get; init; }
	public IReadOnlyDictionary<string, AbilityDamagePreview> AbilityDamage { get; init; } =
		new Dictionary<string, AbilityDamagePreview>();
	public required IReadOnlySet<string> ThreatenedUnitIds { get; init; }
	public required TurnVolumePreviews VoidBombPreviews { get; init; }
	public ActionInstruction Instruction { get; init; }
	public required IReadOnlyList<MoveCheckpoint> MoveCheckpoints { get; init; }
	public Coord? MoveTarget { get; init; }
	public MovePathOption? HoveredMove { get; init; }
	public MovePathOption? SelectedMove { get; init; }
	public Coord? MoveDestination { get; init; }
	public IReadOnlySet<Coord>? IsolatedMoveCells { get; init; }
	public UnitDisplayState? MoveGhostState { get; init; }
	public required IReadOnlySet<Coord> ReachableMoveHeadings { get; init; }
	public bool IsMovePoseSelectionActive { get; init; }
	public int SimulationTick { get; init; }
	public int TurnNumber { get; init; }
	public Coord? ReinforcementApproach { get; init; }
	public bool CanAct { get; init; }
	public bool CanFocusCamera { get; init; }
	public bool CanUndo { get; init; }
	public bool ShowOutcomeOverlay { get; init; }
	public bool ShowWeaponPreviews { get; init; }
	public EBattleResult Outcome { get; init; }
	public required IReadOnlyList<ActionLog.Entry> ActionLogEntries { get; init; }
	public required IReadOnlyList<PoseHitOpportunity> PoseHitOpportunities { get; init; }
	public Coord? ReopenMoveCell { get; init; }
}

public readonly record struct GravityWellPresentation(
	string Id,
	Coord Center,
	BodyFrame Frame,
	FrozenSet<GravityWellFace> Faces);

public readonly record struct EnemyRangeTarget(string EnemyId, float SeparationMeters);

public sealed record AbilityDamagePreview(
	int HullDamage,
	FaceShieldPoints ShieldDamage,
	int HullBefore,
	FaceShieldPoints ShieldBefore,
	bool IsLethal);

public sealed record TargetPickFrame(
	ITargetedActionDef Def,
	int MinPicks,
	int MaxPicks,
	string? CandidateId,
	IReadOnlyList<string> PickedIds,
	IReadOnlyList<string> LegalIds,
	bool CanConfirmPick,
	bool CanLockIn)
{
	public bool IsExactQuota => MinPicks == MaxPicks;

	public bool RequiresManualCommit => !IsExactQuota;
}
