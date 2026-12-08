using Godot;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Units;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Specs;

namespace GrimSpace.Dev;

public partial class NebulaHazardPreview : Node3D
{
	private const string NebulaPath = "res://assets/textures/messier_17.jpg";
	private static readonly Vector3 Center = WorldMapping.ToWorld(Coord.Zero);

	private Camera3D _camera = null!;
	private float _angle;
	private float _elevation;
	private float _distance = 12f;

	public override void _Ready()
	{
		AddChild(SpaceBackdrop.CreateWorldEnvironment());
		AddChild(new DirectionalLight3D
		{
			RotationDegrees = new Vector3(-48, -28, 0),
			LightEnergy = 1.8f,
		});
		_camera = new Camera3D { Current = true, Fov = 40 };
		AddChild(_camera);
		UpdateCamera();

		var nebula = GD.Load<Texture2D>(NebulaPath)
			?? throw new InvalidOperationException($"Could not load nebula texture '{NebulaPath}'.");
		var purple = GD.Load<Texture2D>(CryoPlumeView.PurpleNebulaPath)
			?? throw new InvalidOperationException($"Could not load nebula texture '{CryoPlumeView.PurpleNebulaPath}'.");
		var textures = new[] { nebula, purple };
		var materials = new List<ShaderMaterial>();
		for (var slot = 0; slot < 2; slot++)
		{
			var cloudCenter = Center + new Vector3((slot == 0 ? -1f : 1f) * 1.6f, 0f, 0f);
			var adjusted = slot == 1;
			var cloud = CryoPlumeView.CreateCloud(0, source =>
			{
				var material = new ShaderMaterial { Shader = CryoPlumeView.IonShader };
				material.SetShaderParameter("nebula_texture", textures[0]);
				material.SetShaderParameter("cloud_texture", source.AlbedoTexture);
				material.SetShaderParameter("cloud_color", source.AlbedoColor);
				material.SetShaderParameter("cloud_center", cloudCenter);
				material.SetShaderParameter("cell_size", WorldMapping.CellSize);
				material.SetShaderParameter("adjusted_color", adjusted);
				materials.Add(material);
				return material;
			});
			cloud.Name = adjusted ? "AdjustedCloud" : "OriginalCloud";
			cloud.Position = cloudCenter;
			AddChild(cloud);

			var state = State.FromShipInstance(
				ShipInstance.FromSpec($"nebula-preview-{slot}", FighterSpec.Instance, ShipCatalog.FullFighterLoadout()),
				Coord.Zero);
			var ship = new UnitView();
			AddChild(ship);
			ship.Bind(state, Colors.White);
			ship.Position += cloudCenter - Center;

			var comparisonLabel = new Label3D
			{
				Position = cloudCenter + new Vector3(0f, -1.15f, 0f),
				Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
				FontSize = 32,
				PixelSize = 0.006f,
				Text = adjusted ? "Adjusted" : "Original",
			};
			AddChild(comparisonLabel);
		}

		var layer = new CanvasLayer();
		AddChild(layer);
		var label = new Label
		{
			Position = new Vector2(24, 24),
			Text = "Ion cloud color comparison\n"
				+ "Left/Right: orbit | Up/Down: elevation | Mouse wheel: zoom",
		};
		label.AddThemeFontSizeOverride("font_size", 22);
		layer.AddChild(label);

		var controls = new VBoxContainer { Position = new Vector2(24, 105) };
		layer.AddChild(controls);
		var texturePicker = new OptionButton { CustomMinimumSize = new Vector2(260, 0) };
		texturePicker.AddItem("Messier 17");
		texturePicker.AddItem("Purple Nebula 1");
		texturePicker.ItemSelected += index =>
		{
			foreach (var material in materials)
				material.SetShaderParameter("nebula_texture", textures[(int)index]);
		};
		controls.AddChild(texturePicker);

		var lightning = new CheckButton { Text = "Lightning flashes", ButtonPressed = true };
		lightning.Toggled += enabled =>
		{
			foreach (var material in materials)
				material.SetShaderParameter("lightning_enabled", enabled);
		};
		controls.AddChild(lightning);

		controls.AddChild(new Label { Text = "Cloud opacity" });
		var opacity = new HSlider { MinValue = 0.01, MaxValue = 0.35, Step = 0.01, Value = 0.1 };
		opacity.ValueChanged += value =>
		{
			foreach (var material in materials)
				material.SetShaderParameter("opacity", (float)value);
		};
		controls.AddChild(opacity);
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;

		switch (key.Keycode)
		{
			case Key.Left: _angle -= 0.3f; break;
			case Key.Right: _angle += 0.3f; break;
			case Key.Up: _elevation = Mathf.Min(1.3f, _elevation + 0.15f); break;
			case Key.Down: _elevation = Mathf.Max(-1.3f, _elevation - 0.15f); break;
			default: return;
		}
		UpdateCamera();
		GetViewport().SetInputAsHandled();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventMouseButton { Pressed: true } mouse)
			return;

		switch (mouse.ButtonIndex)
		{
			case MouseButton.WheelUp: _distance = Mathf.Max(3f, _distance * 0.85f); break;
			case MouseButton.WheelDown: _distance = Mathf.Min(30f, _distance / 0.85f); break;
			default: return;
		}
		UpdateCamera();
		GetViewport().SetInputAsHandled();
	}

	private void UpdateCamera()
	{
		_camera.Position = Center + new Vector3(
			Mathf.Sin(_angle) * Mathf.Cos(_elevation),
			Mathf.Sin(_elevation),
			Mathf.Cos(_angle) * Mathf.Cos(_elevation)) * _distance;
		_camera.LookAt(Center);
	}
}
