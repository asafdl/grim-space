using GrimSpace.Core.Engine;
using GrimSpace.Math.Grid;
using GrimSpace.Run.Items;
using RunPilotRegistry = GrimSpace.Run.RunPilotRegistry;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Events;
using GrimSpace.World.StarSystem.Generation;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Pathfinding;
using GrimSpace.World.StarSystem.Traffic;
using GrimSpace.World.StarSystem.Objectives;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Ids;
using GrimSpace.World.StarSystem.Landmarks;
using GrimSpace.World.StarSystem.Units;
namespace GrimSpace.World.StarSystem;

public sealed class StarMap : IWorld<StarMap>, IActorWorld, IActorStateWorld<State, StarMap>
{
	public const int MapWidth = 1024;
	public const int MapHeight = 1024;
	public const int RouteHalfWidth = 24;

	public StarSystemBlueprint Blueprint { get; }
	public EFaction ControllingFaction => Blueprint.ControllingFaction;
	public int Seed => Blueprint.Seed;
	public int Width => Blueprint.Width;
	public int Height => Blueprint.Height;
	public IReadOnlyList<PointOfInterest> PointsOfInterest { get; }
	public IReadOnlyList<NavigationLandmark> NavigationLandmarks { get; }
	public Timeline Timeline { get; }
	public IReadOnlyDictionary<string, Dock> DocksById { get; }
	public IReadOnlyDictionary<string, Dock> DocksByPoiId { get; }
	public IReadOnlyDictionary<Coord, Dock> DocksByPosition { get; }
	public IReadOnlyDictionary<string, SpaceRoute> RoutesById { get; }
	public FleetRegistry FleetRegistry { get; }
	public IEnumerable<string> ActorIds
	{
		get
		{
			yield return StarSystemActorIds.Contracts;
			yield return StarSystemActorIds.FleetSpawner;
			yield return StarSystemActorIds.TravelEconomy;
			yield return StarSystemActorIds.SalaryPayroll;
			yield return StarSystemActorIds.WorldEvents;
			foreach (var id in FleetRegistry.Ids)
				yield return id;
		}
	}
	public ContractRegistry ContractRegistry { get; }
	public StoryObjectiveRegistry StoryObjectives { get; }
	public PlayerResources PlayerResources { get; }
	public StarMarket Market { get; }
	public Inventory? ItemInventory { get; }
	public RunPilotRegistry? PilotRegistry { get; set; }
	public GrimSpace.Run.PilotIdentityAllocator? PilotIdentity { get; set; }
	public PathfindingTerrain PathfindingTerrain { get; }
	private double _difficultyMultiplier = 1.0;
	public double DifficultyMultiplier
	{
		get => _difficultyMultiplier;
		set
		{
			if (!double.IsFinite(value) || value <= 0)
				throw new ArgumentOutOfRangeException(nameof(value), value, "Difficulty multiplier must be finite and positive.");
			_difficultyMultiplier = value;
		}
	}

	public bool WaitingForPlayerInput { get; internal set; }

	public PendingWorldEvent? PendingWorldEvent { get; internal set; }

	internal int DebugAdditionalCompletedContracts { get; private set; }

	internal void BumpDebugDangerProgression() =>
		DebugAdditionalCompletedContracts += StarSystemDangerProgression.CompletionsPerTier;

	internal void ResetDebugDangerProgression() =>
		DebugAdditionalCompletedContracts = 0;

	public State StateOf(string unitId) => FleetRegistry.FleetOf(unitId).State;

	public Dock? DockAt(State state) =>
		state.Travel is FleetTravel.AtRest atRest
		&& DocksByPosition.TryGetValue(atRest.Position, out var dock)
			? dock
			: null;

	internal StarMap(
		StarSystemBlueprint blueprint,
		IReadOnlyList<PointOfInterest> pointsOfInterest,
		IReadOnlyList<NavigationLandmark> navigationLandmarks,
		Timeline timeline,
		IReadOnlyDictionary<string, Dock> docksById,
		IReadOnlyDictionary<string, Dock> docksByPoiId,
		IReadOnlyDictionary<string, SpaceRoute> routesById,
		FleetRegistry fleetRegistry,
		ContractRegistry contractRegistry,
		StoryObjectiveRegistry storyObjectives,
		PlayerResources playerResources,
		StarMarket market,
		PathfindingTerrain pathfindingTerrain,
		Inventory? itemInventory = null,
		bool waitingForPlayerInput = false,
		PendingWorldEvent? pendingWorldEvent = null)
	{
		Blueprint = blueprint;
		PointsOfInterest = pointsOfInterest;
		NavigationLandmarks = navigationLandmarks;
		Timeline = timeline;
		DocksById = docksById;
		DocksByPoiId = docksByPoiId;
		DocksByPosition = docksById.Values
			.GroupBy(dock => dock.Position)
			.ToDictionary(group => group.Key, group => group.Single());
		RoutesById = routesById;
		FleetRegistry = fleetRegistry;
		ContractRegistry = contractRegistry;
		StoryObjectives = storyObjectives;
		PlayerResources = playerResources;
		Market = market;
		PathfindingTerrain = pathfindingTerrain;
		ItemInventory = itemInventory;
		WaitingForPlayerInput = waitingForPlayerInput;
		PendingWorldEvent = pendingWorldEvent;
	}

	public bool IsInBounds(Coord point) =>
		point.Y == 0
		&& point.X >= 0 && point.X < Width
		&& point.Z >= 0 && point.Z < Height;

	public bool TryGetPointOfInterest(string poiId, out PointOfInterest poi)
	{
		poi = PointsOfInterest.FirstOrDefault(candidate =>
			string.Equals(candidate.Id, poiId, StringComparison.Ordinal))!;
		return poi is not null;
	}

	public PointOfInterest GetPointOfInterest(string poiId)
	{
		if (!TryGetPointOfInterest(poiId, out var poi))
			throw new InvalidOperationException($"Unknown POI '{poiId}'.");

		return poi;
	}

	public StarMap Fork() => Fork(Timeline.Clone());

	public StarMap ForkForSimulation() => Fork(Timeline.CloneSnapshot());

	private StarMap Fork(Timeline timeline) =>
		new(
			Blueprint,
			PointsOfInterest.Select(poi => poi.Fork()).ToList(),
			NavigationLandmarks,
			timeline,
			DocksById,
			DocksByPoiId,
			RoutesById,
			FleetRegistry.CloneForFork(),
			ContractRegistry.CloneForFork(),
			StoryObjectives.CloneForFork(),
			PlayerResources.CloneForFork(),
			Market.CloneForFork(),
			PathfindingTerrain,
			ItemInventory?.CloneForFork(),
			WaitingForPlayerInput,
			PendingWorldEvent)
		{
			DifficultyMultiplier = DifficultyMultiplier,
			DebugAdditionalCompletedContracts = DebugAdditionalCompletedContracts,
			PilotRegistry = PilotRegistry?.CloneForFork(),
			PilotIdentity = PilotIdentity?.CloneForFork(),
		};

	public static bool PoisOverlap(PointOfInterest a, PointOfInterest b)
	{
		var dx = a.PlacedCenter.X - b.PlacedCenter.X;
		var dz = a.PlacedCenter.Z - b.PlacedCenter.Z;
		var distanceSquared = (long)dx * dx + (long)dz * dz;
		var combined = a.Radius + b.Radius;
		return distanceSquared < (long)combined * combined;
	}

	public static StarMap Create(
		int seed = 0,
		Inventory? itemInventory = null) =>
		StarSystemGenerator.Generate(
			seed,
			EStarSystemClass.Supply,
			itemInventory);
}
