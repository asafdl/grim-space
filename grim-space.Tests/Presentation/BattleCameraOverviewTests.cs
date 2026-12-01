using Godot;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Camera;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Math.Camera;
using GrimSpace.Math.Grid;

namespace GrimSpace.Tests.Presentation;

[BattleTestSuite]
public sealed class BattleCameraOverviewTests
{
	private static readonly OrbitLimits Limits = new(8f, 80f, -1.5f, 1.5f);
	private static readonly OrbitPose Source = new() { Distance = 22f };

	[Fact]
	public void UnobstructedScreen_ExcludesVisiblePanelsAndClipsThemToViewport()
	{
		var viewport = new Rect2(0, 0, 1000, 800);
		Rect2[] panels = [new(-10, -10, 1020, 110), new(800, 100, 250, 700), new(0, 700, 800, 150)];

		var available = BattleCameraPoses.UnobstructedScreen(viewport, panels);

		Assert.Equal(new Rect2(0, 100, 800, 600), available);
	}

	[Fact]
	public void UnobstructedScreen_UsesTheWholeViewportWithoutPanels()
	{
		var viewport = new Rect2(10, 20, 1000, 800);

		Assert.Equal(viewport, BattleCameraPoses.UnobstructedScreen(viewport, []));
	}

	[Fact]
	public void Overview_WithZoomLimitKeepsThePivotNearTheBattle()
	{
		Vector3[] points = [new(-1000, 0, 0), new(1000, 0, 0)];
		var screen = new Rect2(0, 0.1f, 0.4f, 0.8f);

		var pose = BattleCameraPoses.Overview(points, Source, 55f, 16f / 9f, Limits, points, usableScreen: screen);

		Assert.Equal(Limits.MaxDistance, pose.Distance);
		Assert.True(pose.Pivot.Length() < 150f);
	}

	[Theory]
	[InlineData(0.05f, 0.1f, 0.65f, 0.6f, 16f / 9f)]
	[InlineData(0.25f, 0.2f, 0.7f, 0.65f, 4f / 3f)]
	public void Overview_FitsPaddedShipsInsideAsymmetricUsableScreen(
		float x, float y, float width, float height, float aspect)
	{
		Vector3[] points = [new(-8, -4, 3), new(7, 5, -6), new(1, 0, 8)];
		var screen = new Rect2(x, y, width, height);

		var pose = BattleCameraPoses.Overview(points, Source, 55f, aspect, Limits, points, usableScreen: screen);

		Assert.True(pose.Distance < Limits.MaxDistance);
		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right).Normalized();
		var verticalTan = MathF.Tan(55f * MathF.PI / 360f);
		var inset = screen.Size * 0.1f;
		var paddedScreen = new Rect2(screen.Position + inset, screen.Size - 2f * inset);
		foreach (var point in points)
		{
			var relative = point - pose.Pivot;
			var depth = pose.Distance - relative.Dot(direction);
			Assert.True(depth > 0);
			var projectedX = 0.5f + relative.Dot(right) / (2f * depth * verticalTan * aspect);
			var projectedY = 0.5f - relative.Dot(up) / (2f * depth * verticalTan);
			var paddingX = 1f / (2f * depth * verticalTan * aspect);
			var paddingY = 1f / (2f * depth * verticalTan);
			Assert.True(projectedX - paddingX >= paddedScreen.Position.X - 0.0001f);
			Assert.True(projectedX + paddingX <= paddedScreen.End.X + 0.0001f);
			Assert.True(projectedY - paddingY >= paddedScreen.Position.Y - 0.0001f);
			Assert.True(projectedY + paddingY <= paddedScreen.End.Y + 0.0001f);
		}
	}

	[Theory]
	[InlineData(0, 0, 1, 0, 1, 0)]
	[InlineData(1, 0, 0, 0, 1, 0)]
	[InlineData(0, 0, 1, 1, 0, 0)]
	[InlineData(0, 0, 1, -1, 0, 0)]
	public void FirstPlayerPoseKeepsTheTeamOpeningRetroAngle(
		int fx, int fy, int fz, int dx, int dy, int dz)
	{
		var state = BattleTestFixture.Player(new Coord(3, 4, 5)).State;
		state.Fore = new Coord(fx, fy, fz);
		state.Dorsal = new Coord(dx, dy, dz);

		var opening = BattleCameraPoses.PlayerTeamOpening(
			state, [WorldMapping.ToWorld(state.Position)], 55f, 16f / 9f);
		var pose = BattleCameraPoses.PlayerRetro(state);

		Assert.Equal(opening.Yaw, pose.Yaw);
		Assert.Equal(opening.Pitch, pose.Pitch);
		Assert.Equal(WorldMapping.ToWorld(state.Position), pose.Pivot);
		Assert.Equal(opening.Distance, pose.Distance);
	}

	[Theory]
	[InlineData(0, 0, 1, 0, 1, 0)]
	[InlineData(1, 0, 0, 0, 1, 0)]
	[InlineData(0, 1, 0, 0, 0, -1)]
	[InlineData(0, 0, 1, 1, 0, 0)]
	public void TeamOpeningLooksMostlyFromRetroWithSlightSideAndDorsalOffsets(
		int fx, int fy, int fz, int dx, int dy, int dz)
	{
		var lead = BattleTestFixture.Player(new Coord(3, 4, 5)).State;
		lead.Fore = new Coord(fx, fy, fz);
		lead.Dorsal = new Coord(dx, dy, dz);
		var fore = new Vector3(fx, fy, fz);
		var dorsal = new Vector3(dx, dy, dz);
		var position = WorldMapping.ToWorld(lead.Position);

		var pose = BattleCameraPoses.PlayerTeamOpening(lead, [position], 55f, 16f / 9f);

		var direction = pose.Offset().Normalized();
		Assert.InRange(direction.Dot(-fore), 0.95f, 0.96f);
		Assert.InRange(MathF.Atan2(direction.Dot(dorsal.Cross(fore)), direction.Dot(-fore))
			* 180f / MathF.PI, 14.99f, 15.01f);
		Assert.InRange(MathF.Asin(direction.Dot(dorsal)) * 180f / MathF.PI, 9.99f, 10.01f);
		Assert.Equal(position, pose.Pivot);
		Assert.InRange(pose.Distance, 30f, Limits.MaxDistance);
	}

	[Theory]
	[InlineData(16f / 9f)]
	[InlineData(3f / 4f)]
	public void TeamOpeningFitsEveryShipWithPaddingWithoutChangingRearAngle(float aspect)
	{
		var lead = BattleTestFixture.Player(new Coord(3, 4, 5)).State;
		Vector3[] points = [new(-12, -8, 3), new(12, 8, -6), new(1, 0, 14)];
		var single = BattleCameraPoses.PlayerTeamOpening(lead, [points[0]], 55f, aspect);

		var pose = BattleCameraPoses.PlayerTeamOpening(lead, points, 55f, aspect);

		Assert.Equal(single.Yaw, pose.Yaw);
		Assert.Equal(single.Pitch, pose.Pitch);
		Assert.InRange(pose.Distance, single.Distance, Limits.MaxDistance);
		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right).Normalized();
		var verticalTan = MathF.Tan(55f * MathF.PI / 360f);
		foreach (var point in points)
		{
			var relative = point - pose.Pivot;
			var depth = pose.Distance - relative.Dot(direction);
			Assert.True(depth > 0);
			Assert.True((MathF.Abs(relative.Dot(right)) + 1f) / (depth * verticalTan * aspect) <= 0.8001f);
			Assert.True((MathF.Abs(relative.Dot(up)) + 1f) / (depth * verticalTan) <= 0.8001f);
		}
	}

	[Theory]
	[InlineData(16f / 9f)]
	[InlineData(4f / 3f)]
	public void TutorialSideViewKeepsDestinationAndEnemyVisibleAndSeparatesTheFiringLine(float aspect)
	{
		var lead = BattleTestFixture.Player(new Coord(5, 7, 10)).State;
		lead.Fore = new Coord(1, 0, 0);
		lead.Dorsal = Coord.Up;
		Vector3[] points =
		[
			WorldMapping.ToWorld(lead.Position),
			WorldMapping.ToWorld(new Coord(8, 10, 10)),
			WorldMapping.ToWorld(new Coord(5, 10, 10)),
		];

		var pose = BattleCameraPoses.TutorialSide(lead, 20f);

		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right).Normalized();
		var verticalTan = MathF.Tan(55f * MathF.PI / 360f);
		foreach (var point in points)
		{
			var relative = point - pose.Pivot;
			var depth = pose.Distance - relative.Dot(direction);
			Assert.True(depth > 0);
			Assert.InRange(relative.Dot(right) / (depth * verticalTan * aspect), -0.7f, 0.7f);
			Assert.InRange(relative.Dot(up) / (depth * verticalTan), -0.7f, 0.7f);
		}
		var enemy = points[1] - pose.Pivot;
		var destination = points[2] - pose.Pivot;
		var enemyScreenX = enemy.Dot(right)
			/ ((pose.Distance - enemy.Dot(direction)) * verticalTan * aspect);
		var destinationScreenX = destination.Dot(right)
			/ ((pose.Distance - destination.Dot(direction)) * verticalTan * aspect);
		Assert.True(MathF.Abs(enemyScreenX - destinationScreenX) > 0.25f);
	}

	[Theory]
	[InlineData(1, 0, 0, 0, 1, 0)]
	[InlineData(0, 0, -1, 0, 1, 0)]
	[InlineData(0, 1, 0, 0, 0, -1)]
	[InlineData(0, 0, 1, 1, 0, 0)]
	public void TutorialSideViewIsPerpendicularToShipForeAndSlightlyElevated(
		int fx, int fy, int fz, int dx, int dy, int dz)
	{
		var lead = BattleTestFixture.Player(new Coord(5, 7, 10)).State;
		lead.Fore = new Coord(fx, fy, fz);
		lead.Dorsal = new Coord(dx, dy, dz);

		var pose = BattleCameraPoses.TutorialSide(lead, 20f);

		var direction = pose.Offset().Normalized();
		Assert.InRange(MathF.Abs(direction.Dot(new Vector3(fx, fy, fz))), 0f, 0.0001f);
		Assert.InRange(MathF.Asin(direction.Dot(new Vector3(dx, dy, dz))) * 180f / MathF.PI, 9.99f, 10.01f);
		Assert.Equal(WorldMapping.ToWorld(lead.Position), pose.Pivot);
	}

	[Fact]
	public void Overview_ChoosesAnAngleThatDoesNotLookAlongTheBattleAxis()
	{
		Vector3[] points = [new(-10, 0, -10), new(10, 0, 10)];

		var pose = BattleCameraPoses.Overview(points, Source, 55f, 16f / 9f, Limits);

		Assert.True(MathF.Abs(pose.Offset().Normalized().Dot((points[1] - points[0]).Normalized())) < 0.01f);
	}

	[Theory]
	[InlineData(16f / 9f)]
	[InlineData(3f / 4f)]
	public void Overview_FitsShipsInTheUsableViewportWhenWithinZoomLimit(float aspect)
	{
		Vector3[] points = [new(-8, -4, 3), new(7, 5, -6), new(1, 0, 8)];

		var pose = BattleCameraPoses.Overview(points, Source, 55f, aspect, Limits);
		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right);
		var verticalTan = MathF.Tan(55f * MathF.PI / 360f);
		foreach (var point in points)
		{
			var relative = point - pose.Pivot;
			var depth = pose.Distance - relative.Dot(direction);
			Assert.True(depth > 0);
			Assert.True(MathF.Abs(relative.Dot(right)) / (depth * verticalTan * aspect) <= 0.8f);
			Assert.True(MathF.Abs(relative.Dot(up)) / (depth * verticalTan) <= 0.8f);
		}
	}

	[Fact]
	public void Overview_RespectsZoomLimitForWidelySeparatedShips()
	{
		Vector3[] points = [new(-1000, 0, 0), new(1000, 0, 0)];

		var pose = BattleCameraPoses.Overview(points, Source, 55f, 16f / 9f, Limits);

		Assert.Equal(Limits.MaxDistance, pose.Distance);
	}

	[Fact]
	public void Overview_ZoomsCloserWhenTheCurrentViewIsUnnecessarilyFar()
	{
		var source = Source;
		source.Distance = 40f;

		var pose = BattleCameraPoses.Overview([Vector3.Zero, Vector3.Right], source, 55f, 16f / 9f, Limits);

		Assert.Equal(22f, pose.Distance);
	}

	[Fact]
	public void Overview_KeepsPriorityShipsReadableInsteadOfZoomingOutForADistantShip()
	{
		Vector3[] priority = [Vector3.Zero, new Vector3(10, 0, 0)];
		Vector3[] points = [priority[0], priority[1], new Vector3(200, 0, 0)];

		var pose = BattleCameraPoses.Overview(points, Source, 55f, 16f / 9f, Limits, priority);

		Assert.True(pose.Distance <= 36f);
		Assert.True(pose.Pivot.DistanceTo(priority[0]) < 20f);
		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right);
		var verticalTan = MathF.Tan(55f * MathF.PI / 360f);
		foreach (var point in priority)
		{
			var relative = point - pose.Pivot;
			var depth = pose.Distance - relative.Dot(direction);
			Assert.True(depth > 0);
			Assert.True(MathF.Abs(relative.Dot(right)) / (depth * verticalTan * 16f / 9f) <= 0.8f);
			Assert.True(MathF.Abs(relative.Dot(up)) / (depth * verticalTan) <= 0.8f);
		}
	}

	[Fact]
	public void Overview_IncludesNearbyShipsWithoutExceedingComfortableDistance()
	{
		Vector3[] priority = [Vector3.Zero, new Vector3(10, 0, 0)];
		Vector3[] points = [priority[0], priority[1], new Vector3(12, 0, 5)];

		var pose = BattleCameraPoses.Overview(points, Source, 55f, 16f / 9f, Limits, priority);
		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right);
		var verticalTan = MathF.Tan(55f * MathF.PI / 360f);
		foreach (var point in points)
		{
			var relative = point - pose.Pivot;
			var depth = pose.Distance - relative.Dot(direction);
			Assert.True(MathF.Abs(relative.Dot(right)) / (depth * verticalTan * 16f / 9f) <= 0.8f);
			Assert.True(MathF.Abs(relative.Dot(up)) / (depth * verticalTan) <= 0.8f);
		}
		Assert.True(pose.Distance <= 36f);
	}

	[Fact]
	public void Overview_AvoidsAsteroidsBlockingPriorityShips()
	{
		Vector3[] points = [new(-5, 0, 0), new(5, 0, 0)];
		var asteroid = new Aabb(new Vector3(8, -100, -100), new Vector3(100, 200, 200));
		int CountOccluded(Vector3 camera, IReadOnlyList<Vector3> targets) =>
			targets.Count(target => BoardAsteroidView.SegmentIntersectsBounds(camera, target, asteroid));

		var pose = BattleCameraPoses.Overview(points, Source, 55f, 16f / 9f, Limits, points, CountOccluded);

		Assert.Equal(0, CountOccluded(pose.CameraPosition(), points));
	}

	[Fact]
	public void Overview_StillFramesPriorityShipsWhenEveryDirectionIsOccluded()
	{
		Vector3[] points = [Vector3.Zero, new Vector3(10, 0, 0)];

		var pose = BattleCameraPoses.Overview(
			points, Source, 55f, 16f / 9f, Limits, points, (_, targets) => targets.Count);

		Assert.InRange(pose.Distance, Limits.MinDistance, 36f);
		Assert.True(pose.Pivot.DistanceTo(points[0]) < 20f);
	}

	[Theory]
	[InlineData(1.2f)]
	[InlineData(-1.2f)]
	public void Overview_PrefersTheCurrentSideOfTheBattle(float pitch)
	{
		Vector3[] points = [new(-8, -4, 3), new(7, 5, -6), new(1, 0, 8)];
		var source = Source;
		source.Pitch = pitch;

		var pose = BattleCameraPoses.Overview(points, source, 55f, 16f / 9f, Limits);

		Assert.True(pose.Pitch * pitch > 0);
	}

	[Fact]
	public void Overview_PreservesAnOverheadViewForAsymmetricShipPositions()
	{
		Vector3[] points = [new(-13, 6, -6), new(3, -5, -9), new(-4, 7, 9)];
		var source = Source;
		source.Pitch = 1.2f;

		var pose = BattleCameraPoses.Overview(points, source, 55f, 16f / 9f, Limits);

		Assert.True(pose.Pitch > 0);
	}

	[Fact]
	public void Overview_ChangesSidesIfTheCurrentSideIsObstructed()
	{
		Vector3[] points = [new(-5, 0, 0), new(5, 0, 0)];
		var source = Source;
		source.Pitch = 1.2f;

		var pose = BattleCameraPoses.Overview(
			points, source, 55f, 16f / 9f, Limits, points,
			(camera, targets) => camera.Y > 0 ? targets.Count : 0);

		Assert.True(pose.Pitch < 0);
	}

	[Fact]
	public void Overview_AdjustsAngleForAThreeDimensionalBattleAxis()
	{
		Vector3[] points = [new(-10, -10, -10), new(10, 10, 10)];

		var pose = BattleCameraPoses.Overview(points, Source, 55f, 16f / 9f, Limits);

		Assert.True(MathF.Abs(pose.Offset().Normalized().Dot((points[1] - points[0]).Normalized())) < 0.34f);
	}

	[Fact]
	public void Overview_RejectsAnEmptyParticipantSet()
	{
		Assert.Throws<ArgumentException>(() =>
			BattleCameraPoses.Overview([], Source, 55f, 16f / 9f, Limits));
	}
}
