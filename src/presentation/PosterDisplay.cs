using Godot;

namespace GrimSpace.Presentation;

[Tool]
public partial class PosterDisplay : Polygon2D
{
	private bool _invalid;

	public override string[] _GetConfigurationWarnings() => _invalid
		? ["Keep four corners in order, without crossing edges or folding a corner inward."]
		: [];

	// Polygon2D queues a redraw for native handle edits, including undo/redo.
	public override void _Draw()
	{
		var points = Polygon;
		bool valid = TryGetProjection(points, out var projection);
		if (_invalid == valid)
		{
			_invalid = !valid;
			UpdateConfigurationWarnings();
			if (_invalid && !Engine.IsEditorHint())
				GD.PushWarning($"{GetPath()}: {_GetConfigurationWarnings()[0]}");
		}

		// Derived render state, not serialized overrides on the shared material.
		var item = GetCanvasItem();
		RenderingServer.CanvasItemSetInstanceShaderParameter(item, "poster_u", projection.Row0);
		RenderingServer.CanvasItemSetInstanceShaderParameter(item, "poster_v", projection.Row1);
		RenderingServer.CanvasItemSetInstanceShaderParameter(item, "poster_q", projection.Row2);
	}

	private bool TryGetProjection(Vector2[] points, out Basis projection)
	{
		projection = default;
		if (points.Length != 4)
			return false;

		// A convex quad's diagonals intersect strictly inside both segments.
		var ac = points[2] - points[0];
		var bd = points[3] - points[1];
		var ab = points[1] - points[0];
		float det = ac.Cross(bd);
		if (Mathf.IsZeroApprox(det))
			return false;
		float t = ab.Cross(bd) / det;
		float s = ab.Cross(ac) / det;
		if (t <= 0 || t >= 1 || s <= 0 || s >= 1)
			return false;

		// Weight corners so A + C = B + D in homogeneous coordinates.
		// Invert the resulting unit-square-to-polygon transform once per edit.
		Vector3 Corner(int i) => new(points[i].X + Offset.X, points[i].Y + Offset.Y, 1);
		var a = Corner(0) * (1 - t);
		var b = Corner(1) * (1 - s);
		var d = Corner(3) * s;
		projection = new Basis(b - a, d - a, a).Inverse();
		return true;
	}
}
