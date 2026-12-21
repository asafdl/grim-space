using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.Ids;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Actions;

public sealed record SpawnReinforcementWaveAction(int WaveId) : IAction<BattleWorld, ActorRuntime>
{
	public string ActorId => BattleActorIds.Rules;
	public IActionDef<IAction, BattleWorld, ActorRuntime, IEffect<BattleWorld, ActorRuntime>> Definition =>
		SpawnReinforcementWaveDef.Instance;
}

public sealed class SpawnReinforcementWaveDef
	: IActionDef<IAction, BattleWorld, ActorRuntime, IEffect<BattleWorld, ActorRuntime>>
{
	public static SpawnReinforcementWaveDef Instance { get; } = new();

	public IEnumerable<IAction> Discover(BattleWorld world, ActorRuntime runtime, string actorId) => [];

	public SpawnReinforcementWaveAction Bind(string actorId) =>
		throw new NotSupportedException();

	public bool IsPossible(IAction action, BattleWorld world, ActorRuntime runtime) =>
		action is SpawnReinforcementWaveAction spawn && Head(world, spawn.WaveId) is not null;

	public bool IsLegal(IAction action, BattleWorld world, ActorRuntime runtime) =>
		action is SpawnReinforcementWaveAction spawn
		&& Head(world, spawn.WaveId) is { } pending
		&& TryPlace(pending.Wave, world, out _);

	public IReadOnlyList<IEffect<BattleWorld, ActorRuntime>> Resolve(
		IAction action, BattleWorld world, ActorRuntime runtime)
	{
		if (action is not SpawnReinforcementWaveAction spawn
			|| Head(world, spawn.WaveId) is not { } pending
			|| !TryPlace(pending.Wave, world, out var positions))
			throw new InvalidOperationException("Cannot resolve an unplaceable reinforcement wave.");

		var arrivals = pending.Wave.Arrivals;
		var units = new Unit[arrivals.Length];
		for (var i = 0; i < units.Length; i++)
			units[i] = Factory.Create(pending.Spawns[i], positions[i], arrivals[i].Fore, arrivals[i].Dorsal);

		return [new SpawnReinforcementWaveEffect(pending, units)];
	}

	private static PendingReinforcementWave? Head(BattleWorld world, int waveId) =>
		!world.PendingReinforcements.IsEmpty && world.PendingReinforcements[0].Wave.Id == waveId
			? world.PendingReinforcements[0]
			: null;

	private static bool TryPlace(BattleReinforcementWave wave, BattleWorld world, out Coord[] positions)
	{
		positions = [];
		if (wave.Arrivals.Length == 0
			|| wave.Arrivals.Any(arrival => world.UnitRegistry.Contains(arrival.ShipId)))
			return false;

		positions = new Coord[wave.Arrivals.Length];
		var reserved = new HashSet<Coord>();
		for (var i = 0; i < positions.Length; i++)
		{
			var planned = wave.Arrivals[i].Position;
			var selected = world.Grid.IsInBounds(planned) && !world.IsCellBlocked(planned) && !reserved.Contains(planned)
				? planned
				: FindAlternate(world, planned, wave.Approach, reserved);
			if (selected is not { } cell)
				return false;

			positions[i] = cell;
			reserved.Add(cell);
		}

		return true;
	}

	private static Coord? FindAlternate(BattleWorld world, Coord planned, Coord approach, HashSet<Coord> reserved)
	{
		var grid = world.Grid;
		var radius = System.Math.Max(grid.Width, System.Math.Max(grid.Height, grid.Depth)) - 1;
		return grid.EnumerateCube(planned, radius)
			.Where(cell => Coord.Dot(planned - cell, approach) >= 0
				&& !reserved.Contains(cell) && !world.IsCellBlocked(cell))
			.OrderBy(cell => Coord.Dot(planned - cell, approach))
			.ThenBy(cell => planned.ManhattanDistanceTo(cell))
			.Select(cell => (Coord?)cell)
			.FirstOrDefault();
	}
}
