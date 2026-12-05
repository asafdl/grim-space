using Godot;

namespace GrimSpace.Ui.Components;

public sealed partial class CommandTrail : Control
{
	internal const float PeriodSeconds = 1.15f;
	private const float TrailFraction = 0.28f;
	private const int SampleCount = 64;
	private const float LineWidth = 2.4f;
	private const float Inset = 3f;

	private static readonly Color HeadColor = new(1f, 0.94f, 0.72f, 1f);
	private static readonly Color TailColor = new(1f, 0.78f, 0.28f, 0f);

	private float _phase;
	private bool _active;

	public CommandTrail()
	{
		Name = "CommitTrail";
		MouseFilter = MouseFilterEnum.Ignore;
		SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
		GrowHorizontal = GrowDirection.Both;
		GrowVertical = GrowDirection.Both;
		Visible = false;
		SetProcess(false);
	}

	public void SetActive(bool active)
	{
		if (_active == active)
			return;

		_active = active;
		Visible = active;
		SetProcess(active);
		if (!active)
			_phase = 0f;
		QueueRedraw();
	}

	public override void _Process(double delta)
	{
		_phase = (_phase + (float)(delta / PeriodSeconds)) % 1f;
		QueueRedraw();
	}

	public override void _Draw()
	{
		if (!_active || Size.X < 4f || Size.Y < 4f)
			return;

		var rect = new Rect2(new Vector2(Inset, Inset), Size - new Vector2(Inset * 2f, Inset * 2f));
		Vector2[] corners =
		[
			rect.Position,
			rect.Position + new Vector2(rect.Size.X, 0f),
			rect.End,
			rect.Position + new Vector2(0f, rect.Size.Y),
		];
		DrawPath(this, corners, _phase);
	}

	internal static void DrawPath(CanvasItem canvas, IReadOnlyList<Vector2> points, float phase)
	{
		if (points.Count < 2)
			return;

		var perimeter = 0f;
		for (var i = 0; i < points.Count; i++)
			perimeter += points[i].DistanceTo(points[(i + 1) % points.Count]);
		if (perimeter <= 0f)
			return;

		var trailLength = perimeter * TrailFraction;
		var head = phase * perimeter;

		Vector2? previous = null;
		for (var i = 0; i <= SampleCount; i++)
		{
			var alongTrail = trailLength * (i / (float)SampleCount);
			var distance = (head - alongTrail + perimeter) % perimeter;
			var point = PointOnPath(points, distance);
			if (previous is { } from)
			{
				var t = i / (float)SampleCount;
				var color = HeadColor.Lerp(TailColor, t);
				canvas.DrawLine(from, point, color, LineWidth, antialiased: true);
			}

			previous = point;
		}
	}

	private static Vector2 PointOnPath(IReadOnlyList<Vector2> points, float distance)
	{
		for (var i = 0; i < points.Count; i++)
		{
			var from = points[i];
			var to = points[(i + 1) % points.Count];
			var length = from.DistanceTo(to);
			if (length > 0f && distance < length)
				return from.Lerp(to, distance / length);
			distance -= length;
		}

		return points[0];
	}
}
