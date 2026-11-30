using Godot;

namespace GrimSpace.Battle.Presentation.Graphics;

internal static class StrokeMesh
{
	public static ArrayMesh Create(IReadOnlyList<Vector3> points, float radius)
	{
		var vertices = new List<Vector3>();
		var indices = new List<int>();
		for (var i = 0; i < points.Count; i++)
		{
			var tangent = (points[System.Math.Min(i + 1, points.Count - 1)]
				- points[System.Math.Max(i - 1, 0)]).Normalized();
			var across = tangent.Cross(Vector3.Back).Normalized();
			for (var side = 0; side < 6; side++)
			{
				var angle = Mathf.Tau * side / 6;
				vertices.Add(points[i] + radius * (across * Mathf.Cos(angle) + Vector3.Back * Mathf.Sin(angle)));
			}
			if (i > 0)
				AddSegmentIndices(indices, i);
		}

		var arrays = new Godot.Collections.Array();
		arrays.Resize((int)Mesh.ArrayType.Max);
		arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
		arrays[(int)Mesh.ArrayType.Index] = indices.ToArray();
		var mesh = new ArrayMesh();
		mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
		return mesh;
	}

	private static void AddSegmentIndices(List<int> indices, int segment)
	{
		for (var side = 0; side < 6; side++)
		{
			var a = (segment - 1) * 6 + side;
			var b = (segment - 1) * 6 + (side + 1) % 6;
			var c = segment * 6 + side;
			var d = segment * 6 + (side + 1) % 6;
			indices.AddRange([a, c, b, b, c, d]);
		}
	}
}
