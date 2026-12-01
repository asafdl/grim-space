using Godot;
using GrimSpace.Battle.Encounter;
using GrimSpace.Battle.NonUnits;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Camera;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Units;
using GrimSpace.Units.Enums;
using BoundedGrid = GrimSpace.Math.Grid.Grid;

namespace GrimSpace.Dev;

public partial class AsteroidEnclosurePreview : Node3D
{
	[Export]
	public int Seed { get; set; } = 42;

	private Controller _camera = null!;
	private SimulationBackdropView _backdrop = null!;

	public override void _Ready()
	{
		var size = BattleEncounter.DefaultGridSize;
		var grid = new BoundedGrid(size, size, size);
		var center = WorldMapping.GridCenter(grid);
		_camera = new Controller { Current = true, Fov = 55f };
		AddChild(_camera);
		_camera.SetFocus(center, 55f, Mathf.DegToRad(35f), Mathf.DegToRad(25f));

		_backdrop = new SimulationBackdropView { Name = "AsteroidBackdrop" };
		AddChild(_backdrop);
		_backdrop.Build(grid, Seed, _camera, decorativeAsteroids: true, denseAsteroidField: true);

		var light = new DirectionalLight3D();
		AddChild(light);
		RedDwarfSun.Configure(light, center, size * WorldMapping.CellSize * 0.5f);

		var encounter = BattleEncounter.DevDefault(Seed, asteroidTerrain: true);
		var asteroids = new BoardAsteroidView { Name = "TerrainAsteroids" };
		AddChild(asteroids);
		asteroids.Build(_camera, encounter.WorldHazards
			.Where(hazard => hazard.Kind == EBattleHazardKind.Asteroid)
			.Select(hazard => hazard.CreateNonUnit(grid))
			.OfType<Asteroid>().ToArray());
		asteroids.SetOcclusionTargets(encounter.Spawns
			.Select(spawn => WorldMapping.ToWorld(spawn.Position)).ToArray());

		foreach (var spawn in encounter.Spawns)
		{
			var ship = new UnitView();
			AddChild(ship);
			var color = spawn.Team == ETeam.Player
				? new Color(0.2f, 0.65f, 1f)
				: new Color(1f, 0.25f, 0.15f);
			ship.Bind(State.FromShipInstance(
				spawn.Ship, spawn.Position), color);
		}

		var overlay = new CanvasLayer();
		AddChild(overlay);
		overlay.AddChild(new Label
		{
			Text = "Dense asteroid field preview | Battle camera controls | Reference ships only",
			Position = new Vector2(20f, 20f),
			MouseFilter = Control.MouseFilterEnum.Ignore,
		});
	}

	public override void _Process(double delta) => _backdrop.SyncCamera(_camera);
}
