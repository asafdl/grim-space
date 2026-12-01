using Godot;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Camera;
using GrimSpace.Math.Grid;

namespace GrimSpace.Battle.Presentation.Camera;

internal static class BattleCameraPoses
{
	private const float PlayerDistance = 18f;
	private const float PlanningDistance = 32f;
	private const float OverviewUsableScreen = 0.8f;
	private const float OverviewShipPadding = 1f;
	private const float OverviewPreferredDistance = 22f;
	private const float OverviewComfortDistance = 36f;

	public static OrbitPose PlayerRearQuarter(State state)
	{
		var direction = ToVector(Coord.Cross(state.Dorsal, state.Fore) - state.Fore);
		var (yaw, pitch) = Controller.OrbitAnglesForDirection(direction);
		return new OrbitPose
		{
			Pivot = WorldMapping.ToWorld(state.Position),
			Distance = PlayerDistance,
			Yaw = yaw,
			Pitch = pitch,
		};
	}

	public static OrbitPose PlayerRetro(State state)
	{
		var fore = ToVector(state.Fore);
		var dorsal = ToVector(state.Dorsal);
		var direction = (-fore + dorsal.Cross(fore) * MathF.Tan(Mathf.DegToRad(15f))).Normalized();
		direction = direction * MathF.Cos(Mathf.DegToRad(10f))
			+ dorsal * MathF.Sin(Mathf.DegToRad(10f));
		return new OrbitPose
		{
			Pivot = WorldMapping.ToWorld(state.Position),
			Distance = PlanningDistance,
			Yaw = MathF.Atan2(direction.X, direction.Z),
			Pitch = MathF.Asin(direction.Y),
		};
	}

	public static OrbitPose PlayerTeamOpening(
		State lead,
		IReadOnlyList<Vector3> positions,
		float verticalFovDegrees,
		float aspect)
	{
		ArgumentNullException.ThrowIfNull(positions);
		if (positions.Count == 0)
			throw new ArgumentException("Opening view requires at least one player ship.", nameof(positions));
		if (!float.IsFinite(verticalFovDegrees) || verticalFovDegrees <= 0f || verticalFovDegrees >= 180f)
			throw new ArgumentOutOfRangeException(nameof(verticalFovDegrees));
		if (!float.IsFinite(aspect) || aspect <= 0f)
			throw new ArgumentOutOfRangeException(nameof(aspect));

		var pose = PlayerRetro(lead);
		(pose.Pivot, pose.Distance) = Fit(positions, pose, verticalFovDegrees, aspect, pose.Distance);
		return pose;
	}

	public static OrbitPose TutorialSide(State state, float distance)
	{
		var elevation = Mathf.DegToRad(10f);
		var direction = ToVector(Coord.Cross(state.Dorsal, state.Fore)) * MathF.Cos(elevation)
			+ ToVector(state.Dorsal) * MathF.Sin(elevation);
		return new OrbitPose
		{
			Pivot = WorldMapping.ToWorld(state.Position),
			Distance = distance,
			Yaw = MathF.Atan2(direction.X, direction.Z),
			Pitch = MathF.Asin(direction.Y),
		};
	}

	public static OrbitPose Overview(
		IReadOnlyList<Vector3> points,
		OrbitPose source,
		float verticalFovDegrees,
		float aspect,
		in OrbitLimits limits,
		IReadOnlyList<Vector3>? priorityPoints = null,
		Func<Vector3, IReadOnlyList<Vector3>, int>? countOccluded = null,
		Rect2? usableScreen = null)
	{
		ArgumentNullException.ThrowIfNull(points);
		if (points.Count == 0)
			throw new ArgumentException("Overview requires at least one ship position.", nameof(points));
		if (!float.IsFinite(verticalFovDegrees) || verticalFovDegrees <= 0f || verticalFovDegrees >= 180f)
			throw new ArgumentOutOfRangeException(nameof(verticalFovDegrees));
		if (!float.IsFinite(aspect) || aspect <= 0f)
			throw new ArgumentOutOfRangeException(nameof(aspect));
		if (limits.MinDistance <= 0f || limits.MaxDistance < limits.MinDistance
			|| limits.MinPitch > limits.MaxPitch)
			throw new ArgumentException("Invalid camera limits.", nameof(limits));

		priorityPoints ??= points;
		if (priorityPoints.Count == 0 || priorityPoints.Any(point => !points.Contains(point)))
			throw new ArgumentException("Priority ships must be part of the overview.", nameof(priorityPoints));

		foreach (var point in points)
		{
			if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
				throw new ArgumentException("Ship positions must be finite.", nameof(points));
		}

		var preferredDirection = source.Offset().Normalized();
		var pitch = MathF.Asin(1f / MathF.Sqrt(3f));
		var best = default(OrbitPose);
		var bestIncluded = -1;
		var bestPriorityDistance = float.PositiveInfinity;
		var bestPriorityOccluded = int.MaxValue;
		var bestOccluded = int.MaxValue;
		var bestSideMismatch = true;
		var bestQuality = float.NegativeInfinity;
		var bestAlignment = float.NegativeInfinity;
		var minDistance = Mathf.Clamp(MathF.Min(source.Distance, OverviewPreferredDistance), limits.MinDistance, limits.MaxDistance);
		var additionalPoints = points.Where(point => !priorityPoints.Contains(point))
			.OrderBy(point => priorityPoints.Min(priority => point.DistanceSquaredTo(priority)))
			.ToArray();

		foreach (var pitchSign in new[] { 1f, -1f })
		for (var directionIndex = 0; directionIndex < 8; directionIndex++)
		{
			var candidate = new OrbitPose
			{
				Yaw = Mathf.DegToRad(directionIndex * 45f),
				Pitch = Mathf.Clamp(pitch * pitchSign, limits.MinPitch, limits.MaxPitch),
				Distance = 1f,
			};
			var direction = candidate.Offset();
			var included = priorityPoints.Distinct().ToList();
			var (center, requiredDistance) = Fit(included, candidate, verticalFovDegrees, aspect, minDistance, usableScreen, limits.MaxDistance);
			var priorityDistance = requiredDistance;
			var comfortLimit = MathF.Max(OverviewComfortDistance, priorityDistance);
			foreach (var point in additionalPoints)
			{
				included.Add(point);
				var expanded = Fit(included, candidate, verticalFovDegrees, aspect, minDistance, usableScreen, limits.MaxDistance);
				if (expanded.Distance > comfortLimit)
				{
					included.RemoveAt(included.Count - 1);
					continue;
				}
				(center, requiredDistance) = expanded;
			}

			var separation = 1f;
			for (var i = 0; i < included.Count; i++)
			for (var j = i + 1; j < included.Count; j++)
			{
				var delta = included[j] - included[i];
				var lengthSquared = delta.LengthSquared();
				if (lengthSquared > 0.0001f)
				{
					var depth = delta.Dot(direction);
					separation = MathF.Min(separation, 1f - depth * depth / lengthSquared);
				}
			}

			var alignment = direction.Dot(preferredDirection);
			var quality = separation * 0.65f
				- Mathf.Clamp((requiredDistance - minDistance) / OverviewComfortDistance, 0f, 1f) * 0.35f
				+ alignment * 0.15f;
			var sideMismatch = MathF.Abs(source.Pitch) >= 0.15f && source.Pitch * candidate.Pitch < 0f;
			var priorityOverflow = MathF.Max(0f, priorityDistance - limits.MaxDistance);
			candidate.Pivot = center;
			candidate.Distance = Mathf.Clamp(requiredDistance, limits.MinDistance, limits.MaxDistance);
			var cameraPosition = candidate.CameraPosition();
			var priorityOccluded = countOccluded?.Invoke(cameraPosition, priorityPoints) ?? 0;
			var occluded = countOccluded?.Invoke(cameraPosition, included) ?? 0;
			if (priorityOverflow > bestPriorityDistance + 0.0001f
				|| (MathF.Abs(priorityOverflow - bestPriorityDistance) <= 0.0001f
					&& (priorityOccluded > bestPriorityOccluded
						|| (priorityOccluded == bestPriorityOccluded
							&& (included.Count < bestIncluded
								|| (included.Count == bestIncluded && occluded > bestOccluded)
								|| (included.Count == bestIncluded && occluded == bestOccluded
									&& sideMismatch && !bestSideMismatch)
								|| (included.Count == bestIncluded && occluded == bestOccluded
									&& sideMismatch == bestSideMismatch
									&& quality < bestQuality - 0.0001f)
								|| (included.Count == bestIncluded && occluded == bestOccluded
									&& sideMismatch == bestSideMismatch
									&& MathF.Abs(quality - bestQuality) <= 0.0001f
									&& alignment <= bestAlignment))))))
				continue;

			best = candidate;
			bestPriorityDistance = priorityOverflow;
			bestPriorityOccluded = priorityOccluded;
			bestIncluded = included.Count;
			bestOccluded = occluded;
			bestSideMismatch = sideMismatch;
			bestQuality = quality;
			bestAlignment = alignment;
		}

		return best;
	}

	private static (Vector3 Center, float Distance) Fit(
		IReadOnlyList<Vector3> ships, OrbitPose pose, float verticalFovDegrees, float aspect, float minDistance,
		Rect2? usableScreen = null, float maxDistance = float.PositiveInfinity)
	{
		if (usableScreen is { } screen)
			return FitScreenRect(ships, pose, verticalFovDegrees, aspect, minDistance, maxDistance, screen);

		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right).Normalized();
		var verticalTan = MathF.Tan(Mathf.DegToRad(verticalFovDegrees) * 0.5f) * OverviewUsableScreen;
		var horizontalTan = verticalTan * aspect;
		var midpoint = BoundingMidpoint(ships);
		var distance = minDistance;
		foreach (var point in ships)
		{
			var relative = point - midpoint;
			distance = MathF.Max(distance, relative.Dot(direction) + MathF.Max(
				(MathF.Abs(relative.Dot(right)) + OverviewShipPadding) / horizontalTan,
				(MathF.Abs(relative.Dot(up)) + OverviewShipPadding) / verticalTan));
		}
		return (midpoint, distance);
	}

	internal static Rect2 UnobstructedScreen(Rect2 viewport, IReadOnlyList<Rect2> obstructions)
	{
		var clipped = obstructions.Select(rect => viewport.Intersection(rect))
			.Where(rect => rect.HasArea()).ToArray();
		var edges = clipped.SelectMany(rect => new[] { rect.Position.X, rect.End.X })
			.Append(viewport.Position.X).Append(viewport.End.X).Distinct().Order().ToArray();
		var best = new Rect2();
		var bestArea = 0f;
		var bestCenterDistance = float.PositiveInfinity;
		for (var left = 0; left < edges.Length - 1; left++)
		for (var right = left + 1; right < edges.Length; right++)
		{
			var top = viewport.Position.Y;
			var intervals = clipped.Where(rect => rect.Position.X < edges[right] && rect.End.X > edges[left])
				.OrderBy(rect => rect.Position.Y);
			foreach (var rect in intervals)
			{
				Consider(top, rect.Position.Y);
				top = MathF.Max(top, rect.End.Y);
			}
			Consider(top, viewport.End.Y);

			void Consider(float start, float end)
			{
				if (end <= start)
					return;
				var candidate = new Rect2(edges[left], start, edges[right] - edges[left], end - start);
				var area = candidate.Size.X * candidate.Size.Y;
				var centerDistance = candidate.GetCenter().DistanceSquaredTo(viewport.GetCenter());
				if (area > bestArea || (area == bestArea && centerDistance < bestCenterDistance))
				{
					best = candidate;
					bestArea = area;
					bestCenterDistance = centerDistance;
				}
			}
		}
		if (bestArea <= 0f)
			throw new InvalidOperationException("The battle HUD covers the entire viewport.");
		return best;
	}

	private static (Vector3 Center, float Distance) FitScreenRect(
		IReadOnlyList<Vector3> ships, OrbitPose pose, float verticalFovDegrees, float aspect,
		float minDistance, float maxDistance, Rect2 screen)
	{
		if (!screen.HasArea() || screen.Position.X < 0f || screen.Position.Y < 0f
			|| screen.End.X > 1f || screen.End.Y > 1f)
			throw new ArgumentException("Usable screen must be a non-empty normalized viewport rectangle.", nameof(screen));

		var direction = pose.Offset().Normalized();
		var right = Vector3.Up.Cross(direction).Normalized();
		var up = direction.Cross(right).Normalized();
		var inset = screen.Size * ((1f - OverviewUsableScreen) * 0.5f);
		screen = new Rect2(screen.Position + inset, screen.Size - 2f * inset);
		var verticalTan = MathF.Tan(Mathf.DegToRad(verticalFovDegrees) * 0.5f);
		var left = (2f * screen.Position.X - 1f) * verticalTan * aspect;
		var rightEdge = (2f * screen.End.X - 1f) * verticalTan * aspect;
		var bottom = (1f - 2f * screen.End.Y) * verticalTan;
		var top = (1f - 2f * screen.Position.Y) * verticalTan;
		var midpoint = BoundingMidpoint(ships);
		var distance = minDistance;
		foreach (var a in ships)
		{
			var relativeA = a - midpoint;
			var depthA = relativeA.Dot(direction);
			distance = MathF.Max(distance, depthA + 0.001f);
			foreach (var b in ships)
			{
				var relativeB = b - midpoint;
				var depthB = relativeB.Dot(direction);
				distance = MathF.Max(distance,
					(relativeA.Dot(right) - relativeB.Dot(right) + 2f * OverviewShipPadding
						+ rightEdge * depthA - left * depthB) / (rightEdge - left));
				distance = MathF.Max(distance,
					(relativeA.Dot(up) - relativeB.Dot(up) + 2f * OverviewShipPadding
						+ top * depthA - bottom * depthB) / (top - bottom));
			}
		}

		if (distance > maxDistance)
		{
			var centered = midpoint
				- right * ((left + rightEdge) * 0.5f * maxDistance)
				- up * ((bottom + top) * 0.5f * maxDistance);
			return (centered, distance);
		}

		var minX = float.NegativeInfinity;
		var maxX = float.PositiveInfinity;
		var minY = float.NegativeInfinity;
		var maxY = float.PositiveInfinity;
		foreach (var point in ships)
		{
			var relative = point - midpoint;
			var depth = distance - relative.Dot(direction);
			var x = relative.Dot(right);
			var y = relative.Dot(up);
			minX = MathF.Max(minX, x + OverviewShipPadding - rightEdge * depth);
			maxX = MathF.Min(maxX, x - OverviewShipPadding - left * depth);
			minY = MathF.Max(minY, y + OverviewShipPadding - top * depth);
			maxY = MathF.Min(maxY, y - OverviewShipPadding - bottom * depth);
		}
		return (midpoint + right * ((minX + maxX) * 0.5f) + up * ((minY + maxY) * 0.5f), distance);
	}

	private static Vector3 BoundingMidpoint(IReadOnlyList<Vector3> ships)
	{
		var min = ships[0];
		var max = ships[0];
		foreach (var point in ships)
		{
			if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
				throw new ArgumentException("Ship positions must be finite.", nameof(ships));
			min = new Vector3(MathF.Min(min.X, point.X), MathF.Min(min.Y, point.Y), MathF.Min(min.Z, point.Z));
			max = new Vector3(MathF.Max(max.X, point.X), MathF.Max(max.Y, point.Y), MathF.Max(max.Z, point.Z));
		}
		return (min + max) * 0.5f;
	}

	private static Vector3 ToVector(Coord coord) =>
		new(coord.X, coord.Y, coord.Z);
}
