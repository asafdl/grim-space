using Godot;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Math.Grid;

namespace GrimSpace.Dev;

public partial class StingShotPreview : Node3D
{
	public override void _Ready()
	{
		AddChild(new WorldEnvironment
		{
			Environment = new Godot.Environment
			{
				BackgroundMode = Godot.Environment.BGMode.Color,
				BackgroundColor = new Color(0.012f, 0.018f, 0.025f),
			},
		});
		var camera = new Camera3D
		{
			Current = true,
			Projection = Camera3D.ProjectionType.Orthogonal,
			Size = 6,
		};
		AddChild(camera);
		var arguments = OS.GetCmdlineUserArgs();
		if (arguments.Contains("--battle-scale"))
			camera.Size = 12;
		camera.Position = arguments.Contains("--opposite")
			? new Vector3(-4.2f, 2.4f, -6.4f)
			: arguments.Contains("--elevated")
				? new Vector3(0, 5, 6.4f)
				: arguments.Contains("--oblique")
					? new Vector3(4.2f, 2.4f, 6.4f)
					: Vector3.Back * 8;
		camera.LookAt(Vector3.Zero);
		if (arguments.Contains("--battle-shot"))
		{
			var bursts = new HazardBurstView { Position = new Vector3(-1, -1, -1) };
			AddChild(bursts);
			bursts.PlayStingShot(new Coord(1, 0, 0), new Coord(-2, 0, 0), Coord.Up);
		}
		else
		{
			var shot = new StingShotEffect { Position = Vector3.Right * 1.5f };
			if (arguments.Contains("--rotated"))
			{
				shot.RotateZ(Mathf.Pi / 2);
				shot.Position = Vector3.Up * 1.5f;
			}
			if (arguments.Contains("--overlap"))
				shot.Position += Vector3.Up;
			AddChild(shot);
			if (arguments.Contains("--animated"))
				shot.Play();
			if (arguments.Contains("--cancel"))
				GetTree().CreateTimer(0.1).Timeout += shot.Cancel;
			if (arguments.Contains("--overlap"))
				GetTree().CreateTimer(0.1).Timeout += () =>
				{
					var second = new StingShotEffect { Position = Vector3.Right * 1.5f + Vector3.Down };
					AddChild(second);
					second.Play();
				};
		}
	}
}
