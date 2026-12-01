using System.Numerics;

namespace GrimSpace.Battle.Presentation.Replay;

/// <summary>Pure path sampling for replay movement. Godot-free so tests can call it.</summary>
internal static class ReplayPathSampling
{
	internal static Vector3 SampleRoundedPath(IReadOnlyList<Vector3> points, float progress, float rounding)
	{
		var index = System.Math.Min((int)progress, points.Count - 2);
		var bend = (int)MathF.Round(progress);
		if (bend > 0 && bend < points.Count - 1 && MathF.Abs(progress - bend) < rounding)
		{
			var weight = (progress - bend + rounding) / (2f * rounding);
			var entry = Vector3.Lerp(points[bend - 1], points[bend], 1f - rounding);
			var exit = Vector3.Lerp(points[bend], points[bend + 1], rounding);
			return Vector3.Lerp(
				Vector3.Lerp(entry, points[bend], weight),
				Vector3.Lerp(points[bend], exit, weight),
				weight);
		}

		return Vector3.Lerp(points[index], points[index + 1], System.Math.Clamp(progress - index, 0f, 1f));
	}

	internal static float CornerLean(Vector3 from, Vector3 corner, Vector3 to, Vector3 up)
	{
		var incoming = Vector3.Normalize(corner - from);
		var outgoing = Vector3.Normalize(to - corner);
		return -Vector3.Dot(Vector3.Cross(incoming, outgoing), up) * 0.3f;
	}
}
