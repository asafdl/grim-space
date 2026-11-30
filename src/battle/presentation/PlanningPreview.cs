using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ai;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Movement;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Battle.Presentation.Picking;
using GrimSpace.Battle.Player;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.Abilities;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Defenses;

namespace GrimSpace.Battle.Presentation;

/// <summary>
/// Sim-derived planning previews for presentation. Hover-sensitive fields peek the planning sim locally.
/// </summary>
public sealed class PlanningPreview
{
	private const string PreviewVoidBombId = "__preview_void_bomb__";

	private BattleSimulation? _lastSim;
	private int _pickWorldVersion = -1;
	private IReadOnlyList<IAction> _pickActions = [];
	private string? _pickActorId;
	private string? _pickEnemyId;
	private Func<Coord, MovementPickPreference>? _pickPreference;
	private BattleSimulation? _envelopeCacheSim;
	private int _envelopeCacheWorldVersion;
	private IReadOnlyList<IAction> _envelopeCacheActions = [];
	private readonly Dictionary<VoidBombAction, IReadOnlyList<IReadOnlySet<Coord>>> _envelopeCache = [];

	public IReadOnlyDictionary<string, UnitDisplayState> PreviewUnits(
		BattleSimulation sim,
		string playerId) =>
		PreviewUnitSnapshot(sim, playerId).Units;

	public UnitPreviewSnapshot PreviewUnitSnapshot(BattleSimulation sim, string playerId)
	{
		var units = UnitRegistry.For(PreviewWorld(sim, playerId)).All.ToArray();
		return new UnitPreviewSnapshot(
			units.ToDictionary(
				unit => unit.State.Id,
				unit => UnitDisplayState.Capture(unit.State, sim.RuntimeFor(unit.State.Id))),
			units.ToDictionary(unit => unit.State.Id, unit => unit.Team));
	}

	/// <summary>Projects ability origins and continuous movement runs without drawing across ability jumps.</summary>
	public static (IReadOnlyList<UnitDisplayState> Origins, UnitDisplayState? AimResult,
		IReadOnlyList<IReadOnlyList<MoveCheckpoint>> MovePaths) AbilityDisplacements(
		BattleSimulation sim,
		string actorId,
		IAction? aimedAction)
	{
		var origins = new List<UnitDisplayState>();
		var paths = new List<IReadOnlyList<MoveCheckpoint>>();
		List<MoveCheckpoint>? path = null;
		MoveCheckpoint? pendingStart = null;
		var projection = sim.ForkFromAnchor();
		foreach (var action in sim.Actions)
		{
			var before = UnitDisplayState.Capture(
				projection.World.StateOf(actorId), projection.RuntimeFor(actorId));
			if (!projection.TryEnqueue(action))
				throw new InvalidOperationException($"Cannot project queued action {action}.");
			var after = projection.World.StateOf(actorId);
			if (action.ActorId == actorId && action is MoveStepAction)
			{
				if (path is null)
				{
					path = [pendingStart ?? new MoveCheckpoint(before.Position,
						GridBasis.From(before.Fore, before.Dorsal, Coord.Cross(before.Dorsal, before.Fore)))];
					paths.Add(path);
				}
				path.Add(new MoveCheckpoint(after.Position, GridBasis.From(after.Fore, after.Dorsal, after.Starboard)));
			}
			else if (action.ActorId == actorId && action is HeadingTurnAction or RollAction)
				pendingStart ??= new MoveCheckpoint(before.Position,
					GridBasis.From(before.Fore, before.Dorsal, Coord.Cross(before.Dorsal, before.Fore)));
			else
			{
				path = null;
				pendingStart = null;
			}
			if (action.ActorId == actorId
				&& action is RamAction or RoadsWeDontNeedRoadsAction or GoopGunAction
				&& after.Position != before.Position)
				origins.Add(before);
		}

		UnitDisplayState? aimResult = null;
		if (aimedAction is RamAction or RoadsWeDontNeedRoadsAction or GoopGunAction
			&& aimedAction.ActorId == actorId)
		{
			var before = UnitDisplayState.Capture(sim.World.StateOf(actorId), sim.RuntimeFor(actorId));
			var peek = sim.Peek(aimedAction)
				?? throw new InvalidOperationException($"Cannot preview illegal ability {aimedAction}.");
			aimResult = UnitDisplayState.Capture(peek.World.StateOf(actorId), peek.Runtimes.For(actorId));
			if (aimResult.Position != before.Position)
				origins.Add(before);
		}
		return (origins, aimResult, paths);
	}

	/// <summary>
	/// Aggregates impacts from the aimed ability (all targets) plus the player's queued actions
	/// (reticle target only). Queued records live on the sim queue, so undo clears them.
	/// </summary>
	public IReadOnlyDictionary<string, AbilityDamagePreview> AbilityDamage(
		BattleSimulation sim,
		string playerId,
		IAction? aimedAction,
		string? reticleTargetId)
	{
		var aimed = aimedAction is null
			? []
			: (sim.Peek(aimedAction)
				?? throw new InvalidOperationException("Cannot preview damage for an illegal ability action.")).Records;
		var queued = reticleTargetId is null
			? []
			: Enumerable.Range(0, sim.Actions.Count)
				.Where(i => sim.Actions[i].ActorId == playerId)
				.SelectMany(sim.RecordsFor)
				.OfType<Record<ImpactFacts>>()
				.Where(record => record.Value.TargetId == reticleTargetId);
		var damage = new Dictionary<string, AbilityDamagePreview>(StringComparer.Ordinal);
		foreach (var impacts in queued
			.Concat(aimed.OfType<Record<ImpactFacts>>())
			.Select(record => record.Value)
			.GroupBy(impact => impact.TargetId))
		{
			var hullDamage = 0;
			var shieldDamage = new FaceShieldPoints();
			var shieldBefore = new FaceShieldPoints();
			foreach (var impact in impacts)
			{
				hullDamage += impact.HullDamage;
				if (shieldDamage[impact.Face] == 0)
					shieldBefore[impact.Face] = impact.ShieldBefore;
				shieldDamage[impact.Face] += impact.ShieldDamage;
			}
			if (hullDamage > 0 || shieldDamage.MaxOnAnyFace > 0)
				damage.Add(impacts.Key, new AbilityDamagePreview(
					hullDamage,
					shieldDamage,
					impacts.First().HullBefore,
					shieldBefore,
					impacts.Any(impact => impact.IsLethal)));
		}

		return damage;
	}

	public IReadOnlyList<MovePathOption> MoveOptions(
		BattleSimulation sim,
		MovePreviewCache moveCache,
		string playerId,
		string focusId,
		bool isPlanning)
	{
		if (!isPlanning)
			return [];

		EnsureSim(sim);
		var inspecting = focusId != playerId;
		var previewWorld = PreviewWorld(sim, playerId);
		if (inspecting && !CaptureUnits(sim, previewWorld).ContainsKey(focusId))
			return [];

		if (inspecting)
		{
			return MovePathEndpoints.DiscoverExtensions(sim, focusId)
				.Select(path => ToMovePathOption(sim, path))
				.ToList();
		}

		return moveCache.GetPaths(sim, playerId)
			.Select(route => ToMovePathOption(sim, route.Session))
			.ToList();
	}

	private static MovePathOption ToMovePathOption(BattleSimulation sim, MovePathSession path) =>
		new(
			path.Steps,
			path.Checkpoints,
			path.EndPosition,
			path.EndBasis,
			path.ExtensionApCost,
			path.ExtensionMpCost,
			path.RemainingAp,
			path.RemainingMp,
			UnitDisplayState.Capture(path.ResultState, sim.RuntimeFor(path.ResultState.Id)));

	public IReadOnlyList<PoseHitOpportunity> PoseHitOpportunities(
		BattleSimulation sim,
		string playerId,
		MovePathOption selectedMove)
	{
		EnsureSim(sim);
		return new RouteHitPreview(selectedMove.Steps).GetHitOpportunities(sim, playerId);
	}

	/// <summary>
	/// Lazily scores destinations across reachable poses without selecting a heading.
	/// Reuses scores only while the planning simulation, world version, actions, actor, and target match.
	/// </summary>
	public Func<Coord, MovementPickPreference> MovementPickPreferences(
		BattleSimulation sim,
		string actorId,
		string enemyId,
		IReadOnlyList<MovePathOption> paths)
	{
		EnsureSim(sim);
		if (_pickPreference is not null
			&& _pickWorldVersion == sim.WorldVersion
			&& _pickActorId == actorId
			&& _pickEnemyId == enemyId
			&& _pickActions.SequenceEqual(sim.Actions))
			return _pickPreference;

		var enemyPosition = sim.World.StateOf(enemyId).Position;
		var options = paths.Where(path => path.Steps.Count > 0)
			.GroupBy(path => path.EndPosition)
			.ToDictionary(group => group.Key, group => group.ToArray());
		var preferences = new Dictionary<Coord, MovementPickPreference>();
		_pickWorldVersion = sim.WorldVersion;
		_pickActions = sim.Actions.ToArray();
		_pickActorId = actorId;
		_pickEnemyId = enemyId;
		_pickPreference = coordinate =>
		{
			if (preferences.TryGetValue(coordinate, out var cached))
				return cached;
			if (!options.TryGetValue(coordinate, out var reachable))
				throw new InvalidOperationException($"No movement preview for assisted pick {coordinate}.");

			// Only queried destinations are simulated. Heading remains a separate player choice.
			var canHit = reachable.Any(option =>
				PoseHitOpportunities(sim, actorId, option).Any(hit => hit.TargetId == enemyId));
			var preference = MovementPick.Alignment(coordinate, enemyPosition, canHit);
			preferences.Add(coordinate, preference);
			return preference;
		};
		return _pickPreference;
	}

	public IReadOnlyList<MoveCheckpoint> CommittedMoveCheckpoints(BattleSimulation sim, string playerId) =>
		MovePathIndex.ProjectCheckpoints(
			sim.ForkFromAnchor(),
			playerId,
			sim.Actions,
			includeStart: false);

	public WeaponPeek Weapons(BattleSimulation sim, string actorId)
		=> Weapons(Capabilities.LegalCapabilities(sim, actorId));

	public AbilityLegality Abilities(BattleSimulation sim, string actorId)
		=> Abilities(Capabilities.LegalCapabilities(sim, actorId));

	public static AbilityLegality Abilities(IReadOnlyList<IAction> actions) =>
		new(
			Weapons(actions),
			actions.Any(action => action is SpawnRepurposedMinerAction),
			actions.Any(action => action is DetonateAction),
			actions.Any(action => action is ShieldsUpAction),
			actions.Any(action => action is OverchargeEnginesAction),
			actions.Any(action => action is BraceAction),
			actions.Any(action => action is ProtectionDroneAction),
			actions.Any(action => action is HeatVentsAction),
			actions.Any(action => action is RoadsWeDontNeedRoadsAction),
			actions.Any(action => action is MarkWeakspotAction));

	public static WeaponPeek Weapons(IReadOnlyList<IAction> actions)
	{
		var portScrapDroneSwarm = false;
		var starboardScrapDroneSwarm = false;
		var lightningCannon = false;
		var goopGun = false;
		var ram = false;
		var highVelocityRod = false;
		var sting = false;
		var torpedoMounts = new HashSet<ESpatialOrientation>();

		foreach (var action in actions)
		{
			switch (action)
			{
				case ScrapDroneSwarmAction { MountedOn: ESpatialOrientation.Port }:
					portScrapDroneSwarm = true;
					break;
				case ScrapDroneSwarmAction { MountedOn: ESpatialOrientation.Starboard }:
					starboardScrapDroneSwarm = true;
					break;
				case LightningCannonAction:
					lightningCannon = true;
					break;
				case GoopGunAction:
					goopGun = true;
					break;
				case RamAction:
					ram = true;
					break;
				case HighVelocityRodAction:
					highVelocityRod = true;
					break;
				case StingAction:
					sting = true;
					break;
				case VoidBombAction torpedo:
					torpedoMounts.Add(torpedo.MountedOn);
					break;
			}
		}

		return new WeaponPeek(
			portScrapDroneSwarm,
			starboardScrapDroneSwarm,
			lightningCannon,
			goopGun,
			torpedoMounts,
			ram,
			highVelocityRod,
			sting);
	}

	public AreaActionPreviews AreaPreviews(
		BattleSimulation sim,
		string actorId,
		IReadOnlyList<IAction> legalCapabilities)
	{
		var aim = new List<AreaActionPreview>();
		foreach (var action in legalCapabilities)
		{
			if (AreaDefinition(action) is { } definition)
				aim.Add(AreaPreview(action, sim.World, definition));
		}

		var queued = new List<AreaActionPreview>();
		for (var i = 0; i < sim.Actions.Count; i++)
		{
			var action = sim.Actions[i];
			if (action.ActorId != actorId || AreaDefinition(action) is not { } definition)
				continue;

			queued.Add(AreaPreview(action, sim.ReplayWorld(i), definition));
		}

		return new AreaActionPreviews(aim, queued);
	}

	public HashSet<string> ThreatenedUnitIds(
		BattleSimulation sim,
		string playerId,
		IAction? hoveredAbilityAction = null)
	{
		var targets = new HashSet<string>();

		if (hoveredAbilityAction is not null
			&& AreaDefinition(hoveredAbilityAction) is not null)
		{
			targets.UnionWith(ImpactTargets(sim.Peek(hoveredAbilityAction)));
		}
		for (var i = 0; i < sim.Actions.Count; i++)
		{
			if (sim.Actions[i].ActorId != playerId
				|| AreaDefinition(sim.Actions[i]) is null)
				continue;

			targets.UnionWith(ImpactTargets(sim.RecordsFor(i)));
		}

		return targets;
	}

	public TurnVolumePreviews VoidBombPreviews(
		BattleSimulation sim,
		string playerId,
		IAction? hoveredAbilityAction = null)
	{
		EnsureSim(sim);
		TurnVolumePreview? aim = null;
		var effectiveMount = (hoveredAbilityAction as VoidBombAction)?.MountedOn;
		if (effectiveMount is ESpatialOrientation aimMount)
		{
			var ship = sim.World.StateOf(playerId);
			var (launchCell, _, _) = VoidBombMount.LaunchPose(ship, aimMount);
			aim = TurnVolumePreview.FromCumulativeReach(
				launchCell,
				EnvelopeLayersForMount(sim, playerId, aimMount));
		}

		return new TurnVolumePreviews(aim, null);
	}

	private void EnsureSim(BattleSimulation sim)
	{
		if (ReferenceEquals(sim, _lastSim))
			return;

		ClearCaches();
		_lastSim = sim;
	}

	public void ClearCaches()
	{
		_pickPreference = null;
		_pickActions = [];
		_pickActorId = null;
		_pickEnemyId = null;
		_envelopeCacheSim = null;
		_envelopeCacheActions = [];
		_envelopeCache.Clear();
		_lastSim = null;
	}

	private IReadOnlyList<IReadOnlySet<Coord>> EnvelopeLayersForMount(
		BattleSimulation sim,
		string playerId,
		ESpatialOrientation mountedOn)
	{
		var request = new VoidBombAction(playerId, mountedOn, PreviewVoidBombId);
		if (TryGetEnvelopeCache(sim, request, out var cached))
			return cached;

		var peek = sim.Peek(request);
		if (peek is null
			|| !UnitRegistry.For(peek.Value.World).TryGet(PreviewVoidBombId, out var spawned))
			return CacheEnvelope(sim, request, []);

		var session = new BattleSimulation(peek.Value.World, peek.Value.Runtimes, sim.Rules);
		session.Begin(sim.AnchorTick, sim.WorldVersion);
		return CacheEnvelope(sim, request, VoidBombReachEnvelope.Build(session, spawned.State.Id).Layers);
	}

	private bool TryGetEnvelopeCache(
		BattleSimulation sim,
		VoidBombAction request,
		out IReadOnlyList<IReadOnlySet<Coord>> layers)
	{
		RefreshEnvelopeCache(sim);
		return _envelopeCache.TryGetValue(request, out layers!);
	}

	private IReadOnlyList<IReadOnlySet<Coord>> CacheEnvelope(
		BattleSimulation sim,
		VoidBombAction request,
		IReadOnlyList<IReadOnlySet<Coord>> layers)
	{
		RefreshEnvelopeCache(sim);
		_envelopeCache[request] = layers;
		return layers;
	}

	private void RefreshEnvelopeCache(BattleSimulation sim)
	{
		if (ReferenceEquals(sim, _envelopeCacheSim)
			&& sim.WorldVersion == _envelopeCacheWorldVersion
			&& sim.Actions.SequenceEqual(_envelopeCacheActions))
		{
			return;
		}

		_envelopeCacheSim = sim;
		_envelopeCacheWorldVersion = sim.WorldVersion;
		_envelopeCacheActions = sim.Actions.ToArray();
		_envelopeCache.Clear();
	}

	private static BattleWorld PreviewWorld(BattleSimulation sim, string playerId) => sim.World;

	private static Dictionary<string, UnitDisplayState> CaptureUnits(BattleSimulation sim, BattleWorld world) =>
		UnitRegistry.For(world).All.ToDictionary(
			unit => unit.State.Id,
			unit => UnitDisplayState.Capture(unit.State, sim.RuntimeFor(unit.State.Id)));

	private static AreaActionPreview AreaPreview(
		IAction action,
		BattleWorld world,
		IAreaActionDef definition) =>
		new(
			action,
			new CellVolumePreview(
				world.StateOf(action.ActorId).Position,
				definition.AffectedCells(action, world)));

	private static IAreaActionDef? AreaDefinition(IAction action) =>
		action is IAction<BattleWorld, ActorRuntime> typed
			? typed.Definition as IAreaActionDef
			: null;

	private static HashSet<string> ImpactTargets(PeekFrame<BattleWorld, ActorRuntime>? peek)
	{
		var targets = new HashSet<string>(StringComparer.Ordinal);
		if (peek is { } frame)
			RouteHitPreview.GetImpactIds(frame.Records, targets);
		return targets;
	}

	private static HashSet<string> ImpactTargets(IReadOnlyList<IRecord> records)
	{
		var targets = new HashSet<string>(StringComparer.Ordinal);
		RouteHitPreview.GetImpactIds(records, targets);
		return targets;
	}
}
