using Godot;
using GrimSpace.Battle.Presentation.Graphics;

namespace GrimSpace.Dev;

public partial class EffectColorComparison : Node3D
{
	private static readonly Color[] SteelBoom =
	[
		new(0.92f, 0.95f, 1f),
		new(0.42f, 0.50f, 0.62f),
		new(0.70f, 0.78f, 0.86f),
	];
	private static readonly Color[] ElectricBoom =
	[
		new(0.78f, 0.96f, 1f),
		new(0.15f, 0.31f, 0.83f),
		new(0.16f, 0.80f, 0.95f),
	];
	private static readonly Color[] CoralBoom =
	[
		new(1f, 0.89f, 0.84f),
		new(0.80f, 0.20f, 0.22f),
		new(1f, 0.51f, 0.45f),
	];
	private static readonly Color[] MintBoom =
	[
		new(0.86f, 1f, 0.94f),
		new(0.11f, 0.51f, 0.43f),
		new(0.35f, 0.86f, 0.69f),
	];
	private static readonly Color[] VioletBoom =
	[
		new(0.96f, 0.91f, 1f),
		new(0.39f, 0.20f, 0.65f),
		new(0.75f, 0.52f, 0.94f),
	];

	public override void _Ready()
	{
		AddChild(new WorldEnvironment
		{
			Environment = new Godot.Environment
			{
				BackgroundMode = Godot.Environment.BGMode.Color,
				BackgroundColor = Colors.Black,
			},
		});
		AddChild(new DirectionalLight3D
		{
			RotationDegrees = new Vector3(-48f, -28f, 0f),
			LightEnergy = 1.8f,
		});
		AddChild(new Camera3D
		{
			Position = new Vector3(0f, 0f, 20f),
			Projection = Camera3D.ProjectionType.Orthogonal,
			Size = 16f,
			Current = true,
		});
		AddLabel("BOOM: original", new Vector3(-5f, 6.5f, 0f));
		AddLabel("BOOM: steel", new Vector3(5f, 6.5f, 0f));
		AddLabel("BOOM: electric", new Vector3(-5f, 1.5f, 0f));
		AddLabel("BOOM: coral", new Vector3(5f, 1.5f, 0f));
		AddLabel("BOOM: mint", new Vector3(-5f, -3.5f, 0f));
		AddLabel("BOOM: violet", new Vector3(5f, -3.5f, 0f));

		PlayEffects();
	}

	private void AddLabel(string text, Vector3 position) =>
		AddChild(new Label3D
		{
			Text = text,
			Position = position,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			FontSize = 32,
			PixelSize = 0.008f,
		});

	private void PlayEffects()
	{
		PlayBoom(new Vector3(-5f, 4.8f, 0f), null);
		PlayBoom(new Vector3(5f, 4.8f, 0f), SteelBoom);
		PlayBoom(new Vector3(-5f, -0.2f, 0f), ElectricBoom);
		PlayBoom(new Vector3(5f, -0.2f, 0f), CoralBoom);
		PlayBoom(new Vector3(-5f, -5.2f, 0f), MintBoom);
		PlayBoom(new Vector3(5f, -5.2f, 0f), VioletBoom);
	}

	private void PlayBoom(Vector3 position, Color[]? colors)
	{
		var host = new Node3D { ProcessMode = ProcessModeEnum.Disabled };
		AddChild(host);
		OneShotParticles.PlaySmokeExplosion(host, position, 1f);
		var text = host.FindChild("BoomText", true, false) as MeshInstance3D
			?? throw new InvalidOperationException("BOOM preview could not find the text mesh.");
		text.Transparency = 0f;
		text.Scale /= 0.82f;
		if (colors is null)
		{
			var originalScene = GD.Load<PackedScene>("res://assets/vfx/boom-godot.glb")
				?? throw new InvalidOperationException("Could not load original BOOM asset.");
			var original = originalScene.Instantiate<Node3D>();
			try
			{
				var originalText = original.FindChild("BoomText", true, false) as MeshInstance3D
					?? throw new InvalidOperationException("Original BOOM asset has no text mesh.");
				if (text.Mesh.GetSurfaceCount() != originalText.Mesh.GetSurfaceCount())
					throw new InvalidOperationException("Original BOOM material surfaces do not match.");
				for (var surface = 0; surface < text.Mesh.GetSurfaceCount(); surface++)
				{
					var source = originalText.GetActiveMaterial(surface) as BaseMaterial3D
						?? throw new InvalidOperationException($"Original BOOM surface {surface} has no 3D material.");
					var material = (BaseMaterial3D)source.Duplicate();
					material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled;
					material.BillboardKeepScale = true;
					text.SetSurfaceOverrideMaterial(surface, material);
				}
			}
			finally
			{
				original.Free();
			}
		}
		else
		{
			if (text.Mesh.GetSurfaceCount() != colors.Length)
				throw new InvalidOperationException("BOOM preview expects three text material surfaces.");
			for (var surface = 0; surface < colors.Length; surface++)
			{
				var source = text.GetActiveMaterial(surface) as BaseMaterial3D
					?? throw new InvalidOperationException($"BOOM surface {surface} has no 3D material.");
				var material = (BaseMaterial3D)source.Duplicate();
				material.AlbedoColor = colors[surface];
				material.Emission = colors[surface];
				text.SetSurfaceOverrideMaterial(surface, material);
			}
		}
	}

}
