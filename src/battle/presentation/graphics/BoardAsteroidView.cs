using Godot;
using GrimSpace.Battle.World;
using GrimSpace.Math.Grid;
using BoundedGrid = GrimSpace.Math.Grid.Grid;

namespace GrimSpace.Battle.Presentation.Graphics;

public partial class BoardAsteroidView : Node3D
{
	private const string PackPath = "res://assets/models/asteroids/asteroids_pack_metallic_version.glb";
	private const string MetallicPackPath = "res://assets/models/asteroids/wandering_asteroids_of_andromeda.glb";
	private const float CellFit = 0.96f;
	private const float OccludedTransparency = 0.72f;
	private const float TransparencyChangePerSecond = 4f;
	private const int DecorationMinDistanceCells = 18;
	private const int DecorationMaxDistanceCells = 40;
	private static RockVariant[]? _rocks;
	private static RockVariant[]? _metallicRocks;
	private readonly List<MeshInstance3D> _asteroidVisuals = [];
	private IReadOnlyList<Vector3> _occlusionTargets = [];
	private Camera3D _camera = null!;

	private static readonly Color[] RockBases =
	[
		new(0.76f, 0.52f, 0.32f),
		new(0.57f, 0.42f, 0.34f),
		new(0.68f, 0.61f, 0.38f),
		new(0.39f, 0.57f, 0.52f),
		new(0.42f, 0.51f, 0.68f),
		new(0.58f, 0.49f, 0.57f),
	];
	private static readonly Color[] MetallicBases =
	[
		new(0.76f, 0.81f, 0.87f),
		new(0.86f, 0.71f, 0.44f),
		new(0.58f, 0.74f, 0.76f),
	];

	public void Build(Camera3D camera, IReadOnlyList<Asteroid> asteroids)
	{
		_camera = camera;
		if (asteroids.Count > 0)
			EnsureLoaded();

		foreach (var asteroid in asteroids)
		{
			var visual = CreateAsteroid(asteroid.Id, asteroid.Center, asteroid.Cells);
			_asteroidVisuals.Add(visual);
			AddChild(visual);
		}
	}

	public void BuildDecorations(Camera3D camera, BoundedGrid grid, int seed)
	{
		_camera = camera;
		EnsureLoaded();
		var rng = new Random(seed);
		for (var i = 0; i < 48; i++)
		{
			var x = rng.Next(grid.Width);
			var y = rng.Next(grid.Height);
			var z = rng.Next(grid.Depth);
			var distance = rng.Next(DecorationMinDistanceCells, DecorationMaxDistanceCells + 1);
			switch (rng.Next(6))
			{
				case 0: x = -distance; break;
				case 1: x = grid.Width - 1 + distance; break;
				case 2: y = -distance; break;
				case 3: y = grid.Height - 1 + distance; break;
				case 4: z = -distance; break;
				case 5: z = grid.Depth - 1 + distance; break;
			}

			var center = new Coord(x, y, z);
			var cells = Coord.OffsetsInCube(rng.Next(1, 3)).Select(offset => center + offset).ToArray();
			var visual = CreateAsteroid($"DecorativeAsteroid{i}", center, cells);
			_asteroidVisuals.Add(visual);
			AddChild(visual);
		}
	}

	public void SetOcclusionTargets(IReadOnlyList<Vector3> targets) =>
		_occlusionTargets = targets;

	public int CountOccludedTargets(Vector3 cameraPosition, IReadOnlyList<Vector3> targets) =>
		targets.Count(target => _asteroidVisuals.Any(visual => IntersectsVisual(visual, cameraPosition, target)));

	public override void _Process(double delta)
	{
		if (!IsInstanceValid(_camera))
			return;

		var cameraPosition = _camera.GlobalPosition;
		var change = TransparencyChangePerSecond * (float)delta;
		foreach (var visual in _asteroidVisuals)
		{
			var occluded = _occlusionTargets.Any(target =>
				IntersectsVisual(visual, cameraPosition, target));
			visual.Transparency = Mathf.MoveToward(
				visual.Transparency,
				occluded ? OccludedTransparency : 0f,
				change);
		}
	}

	private static MeshInstance3D CreateAsteroid(string id, Coord cell, IReadOnlyCollection<Coord> cells)
	{
		var rng = RngFor(cell);
		var metallic = rng.Randf() < 0.18f;
		var variants = metallic ? _metallicRocks! : _rocks!;
		var variant = variants[rng.Randi() % variants.Length];
		var minX = cells.Min(position => position.X);
		var minY = cells.Min(position => position.Y);
		var minZ = cells.Min(position => position.Z);
		var maxX = cells.Max(position => position.X);
		var maxY = cells.Max(position => position.Y);
		var maxZ = cells.Max(position => position.Z);
		var center = (WorldMapping.ToWorld(new Coord(minX, minY, minZ))
			+ WorldMapping.ToWorld(new Coord(maxX, maxY, maxZ))) * 0.5f;
		var availableSize = new Vector3(
			maxX - minX + 1, maxY - minY + 1, maxZ - minZ + 1) * (WorldMapping.CellSize * CellFit);
		var large = Mathf.Max(maxX - minX, Mathf.Max(maxY - minY, maxZ - minZ)) >= 9;
		var rotation = large
			? Basis.FromEuler(new Vector3(0f, rng.RandiRange(0, 3) * Mathf.Pi * 0.5f, 0f))
			: Basis.FromEuler(new Vector3(
				rng.Randf() * Mathf.Tau,
				rng.Randf() * Mathf.Tau,
				rng.Randf() * Mathf.Tau));
		var rotatedSize = rotation.X.Abs() * variant.Bounds.Size.X
			+ rotation.Y.Abs() * variant.Bounds.Size.Y
			+ rotation.Z.Abs() * variant.Bounds.Size.Z;
		var scale = Mathf.Min(
			availableSize.X / rotatedSize.X,
			Mathf.Min(availableSize.Y / rotatedSize.Y, availableSize.Z / rotatedSize.Z));
		var sizeScale = large
			? new Vector3(
				rotation.X.Abs().Dot(availableSize) / variant.Bounds.Size.X,
				rotation.Y.Abs().Dot(availableSize) / variant.Bounds.Size.Y,
				rotation.Z.Abs().Dot(availableSize) / variant.Bounds.Size.Z)
			: Vector3.One * scale;
		var palette = metallic ? MetallicBases : RockBases;
		var color = palette[rng.RandiRange(0, palette.Length - 1)];

		return new MeshInstance3D
		{
			Name = id,
			Position = center - rotation * (variant.Bounds.GetCenter() * sizeScale),
			Basis = rotation.ScaledLocal(sizeScale),
			Mesh = variant.Mesh,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = CreateRockMaterial(variant.Mesh, color, rng, metallic),
		};
	}

	private static StandardMaterial3D CreateRockMaterial(
		Mesh mesh,
		Color color,
		RandomNumberGenerator rng,
		bool metallic)
	{
		if (mesh.SurfaceGetMaterial(0) is not StandardMaterial3D source)
			throw new InvalidOperationException("Battle asteroid mesh has no standard material.");

		var material = (StandardMaterial3D)source.Duplicate();
		material.DiffuseMode = BaseMaterial3D.DiffuseModeEnum.Toon;
		material.SpecularMode = BaseMaterial3D.SpecularModeEnum.Toon;
		material.AlbedoColor *= Colors.White.Lerp(color, metallic ? 0.5f : 0.65f)
			* rng.RandfRange(0.85f, 1.12f);
		material.Roughness = metallic
			? rng.RandfRange(0.28f, 0.4f)
			: Mathf.Max(material.Roughness, 0.92f);
		material.Metallic = metallic
			? rng.RandfRange(0.65f, 0.8f)
			: Mathf.Min(material.Metallic, 0.1f);
		return material;
	}

	private static bool IntersectsVisual(
		MeshInstance3D visual,
		Vector3 segmentStart,
		Vector3 segmentEnd)
	{
		var toLocal = visual.GlobalTransform.AffineInverse();
		return SegmentIntersectsBounds(
			toLocal * segmentStart,
			toLocal * segmentEnd,
			visual.Mesh.GetAabb());
	}

	internal static bool SegmentIntersectsBounds(Vector3 start, Vector3 end, Aabb bounds)
	{
		var direction = end - start;
		var minimum = bounds.Position;
		var maximum = bounds.End;
		var enter = 0f;
		var exit = 1f;

		for (var axis = 0; axis < 3; axis++)
		{
			var origin = start[axis];
			var delta = direction[axis];
			if (Mathf.IsZeroApprox(delta))
			{
				if (origin < minimum[axis] || origin > maximum[axis])
					return false;
				continue;
			}

			var near = (minimum[axis] - origin) / delta;
			var far = (maximum[axis] - origin) / delta;
			if (near > far)
				(near, far) = (far, near);
			enter = Mathf.Max(enter, near);
			exit = Mathf.Min(exit, far);
			if (enter > exit)
				return false;
		}

		return true;
	}

	private static void EnsureLoaded()
	{
		if (_rocks is not null && _metallicRocks is not null)
			return;

		_rocks = LoadRocks(PackPath);
		_metallicRocks = LoadRocks(MetallicPackPath);
	}

	private static RockVariant[] LoadRocks(string path)
	{
		var scene = GD.Load<PackedScene>(path)
			?? throw new InvalidOperationException($"Could not load asteroid pack '{path}'.");
		var root = scene.Instantiate<Node3D>();
		try
		{
			var rocks = root.FindChildren("*", "MeshInstance3D", true, false)
				.OfType<MeshInstance3D>()
				.OrderBy(node => node.Name.ToString(), StringComparer.Ordinal)
				.Select(node => node.Mesh is { } mesh
					? new RockVariant(mesh, mesh.GetAabb())
					: throw new InvalidOperationException($"Asteroid '{node.Name}' has no mesh."))
				.ToArray();
			if (rocks.Length == 0)
				throw new InvalidOperationException($"Asteroid pack '{path}' has no meshes.");
			return rocks;
		}
		finally
		{
			root.Free();
		}
	}

	private static RandomNumberGenerator RngFor(Coord center)
	{
		var rng = new RandomNumberGenerator();
		rng.Seed = (ulong)(center.X * 73856093 ^ center.Y * 19349663 ^ center.Z * 83492791);
		return rng;
	}

	private readonly record struct RockVariant(Mesh Mesh, Aabb Bounds);
}
