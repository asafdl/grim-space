using Godot;
using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Presentation.Graphics;

/// <summary>
/// Short-lived replay burst animations — transient only, nothing persists on screen.
/// Weapon dots reuse <see cref="WeaponPreviewMaterials"/> from planning previews.
/// </summary>
public partial class HazardBurstView : Node3D
{
	private const float DotRadius = WorldMapping.CellSize * 0.22f;
	private const int ShotDotCount = 4;
	private const int RadialRingCount = 4;

	public void Clear()
	{
		foreach (var spray in GetChildren().OfType<GoopSprayEffect>())
			spray.Cancel();
		foreach (var rod in GetChildren().OfType<HighVelocityRodEffect>())
			rod.Cancel();
		foreach (var sting in GetChildren().OfType<StingShotEffect>())
			sting.Cancel();
	}

	public void PlayStingShot(Coord origin, Coord destination, Coord dorsal, double speed = 1) =>
		PlayStingShot(WorldMapping.ToWorld(origin), destination, dorsal, speed);

	public void PlayStingShot(Vector3 start, Coord destination, Coord dorsal, double speed = 1)
	{
		var end = WorldMapping.ToWorld(destination);
		if (start == end)
			return;
		var direction = (end - start).Normalized();
		var up = new Vector3(dorsal.X, dorsal.Y, dorsal.Z);
		var shot = new StingShotEffect
		{
			ShotLength = start.DistanceTo(end),
			Position = start,
			Basis = new Basis(-direction, up, (-direction).Cross(up)),
		};
		AddChild(shot);
		shot.Play(speed);
	}

	public void PlayRodShot(Coord origin, Coord destination, Coord dorsal, double speed = 1)
	{
		var start = WorldMapping.ToWorld(origin);
		var end = WorldMapping.ToWorld(destination);
		if (start == end)
			return;
		var direction = (end - start).Normalized();
		var up = new Vector3(dorsal.X, dorsal.Y, dorsal.Z);
		var rod = new HighVelocityRodEffect
		{
			ShaftLength = start.DistanceTo(end),
			Position = start,
			Basis = new Basis(-direction, up, (-direction).Cross(up)),
		};
		AddChild(rod);
		rod.Play(speed);
	}

	public void PlayShotBurst(
		Coord origin,
		Vector3 direction,
		float reachCells,
		Color tint,
		double duration)
	{
		var worldOrigin = WorldMapping.ToWorld(origin);
		var dir = direction.Normalized();
		var maxReach = reachCells * WorldMapping.CellSize;
		var mesh = CreateDotMesh();

		for (var i = 0; i < ShotDotCount; i++)
		{
			var delay = duration * 0.07 * i;
			var reach = maxReach * (i + 1) / ShotDotCount;
			var endScale = 0.55f + i * 0.28f;
			SpawnExpandingDot(mesh, worldOrigin, tint, duration, delay, endScale,
				endPos: worldOrigin + dir * reach);
		}
	}

	public double PlayVoidBomb(Coord origin, int radiusCells, double speed = 1)
	{
		return VoidBombEffect.Play(
			this,
			WorldMapping.ToWorld(origin),
			radiusCells * WorldMapping.CellSize,
			speed);
	}

	public void PlayRadialBurst(
		Coord origin,
		int radiusCells,
		Color tint,
		double duration)
	{
		var worldOrigin = WorldMapping.ToWorld(origin);
		var maxScale = radiusCells * WorldMapping.CellSize / DotRadius;
		var mesh = CreateDotMesh();

		for (var i = 0; i < RadialRingCount; i++)
		{
			var delay = duration * 0.09 * i;
			var endScale = maxScale * (i + 1) / RadialRingCount;
			SpawnExpandingDot(mesh, worldOrigin, tint, duration, delay, endScale);
		}
	}

	private void SpawnExpandingDot(
		SphereMesh mesh,
		Vector3 startPos,
		Color tint,
		double duration,
		double delay,
		float endScale,
		Vector3? endPos = null)
	{
		var material = WeaponPreviewMaterials.CreateDotted(tint);
		var marker = new MeshInstance3D
		{
			Mesh = mesh,
			MaterialOverride = material,
			Position = startPos,
			Scale = Vector3.Zero,
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
		};
		PresentationLayers.MarkUx(marker);
		AddChild(marker);

		var moveDuration = duration * 0.55;
		var tween = CreateTween();
		tween.TweenInterval(delay);
		tween.TweenProperty(marker, "scale", Vector3.One * endScale, moveDuration)
			.SetTrans(Tween.TransitionType.Quad)
			.SetEase(Tween.EaseType.Out);

		if (endPos is Vector3 target && target != startPos)
			tween.Parallel().TweenProperty(marker, "position", target, moveDuration)
				.SetTrans(Tween.TransitionType.Quad)
				.SetEase(Tween.EaseType.Out);

		PresentationTween.ParallelFadeShaderStrength(
			tween,
			material,
			1f,
			0f,
			duration * 0.35,
			delay + moveDuration * 0.35);
		PresentationTween.ChainFree(tween, marker);
	}

	private static SphereMesh CreateDotMesh() =>
		new()
		{
			Radius = DotRadius,
			Height = DotRadius * 2f,
		};
}
