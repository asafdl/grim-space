using Godot;
using BoundedGrid = GrimSpace.Math.Grid.Grid;

namespace GrimSpace.Battle.Presentation.Graphics;

public sealed partial class SpaceBackdrop : Node3D
{
	internal const string StarsTexturePath = "res://assets/textures/8k_stars.jpg";
	private const string PlanetTexturePath = "res://assets/textures/2k_venus_surface.jpg";
	private const float PlanetDistanceScale = 2.65f;
	private const float PlanetRadiusScale = 0.22f;

	public void Build(BoundedGrid grid, Camera3D camera)
	{
		var center = WorldMapping.GridCenter(grid);
		var halfExtent = new Vector3(
			grid.Width * WorldMapping.CellSize,
			grid.Height * WorldMapping.CellSize,
			grid.Depth * WorldMapping.CellSize) * 0.5f;
		var chamberRadius = halfExtent.Length();

		AddChild(CreateWorldEnvironment());
		var ruinedCarrier = RuinedCarrierBackdrop.Create(center, chamberRadius, camera);
		AddChild(ruinedCarrier);
		AddChild(RedDwarfSun.CreateVisual(center, chamberRadius));
		AddChild(CreatePlanet(center, chamberRadius));
	}

	internal static WorldEnvironment CreateWorldEnvironment()
	{
		var stars = GD.Load<Texture2D>(StarsTexturePath);
		var sky = new Sky
		{
			SkyMaterial = new PanoramaSkyMaterial
			{
				Panorama = stars,
				EnergyMultiplier = 0.65f,
			},
			ProcessMode = Sky.ProcessModeEnum.Quality,
		};

		return new WorldEnvironment
		{
			Name = "SpaceEnvironment",
			Environment = new Godot.Environment
			{
				BackgroundMode = Godot.Environment.BGMode.Sky,
				Sky = sky,
				AmbientLightSource = Godot.Environment.AmbientSource.Color,
				AmbientLightColor = new Color(0.025f, 0.03f, 0.045f),
				AmbientLightEnergy = 0.025f,
				ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
				TonemapMode = Godot.Environment.ToneMapper.Filmic,
				GlowEnabled = true,
				GlowIntensity = 0.5f,
				GlowBloom = 0f,
				GlowHdrThreshold = 1.5f,
				FogEnabled = false,
			},
		};
	}

	private static DirectionalLight3D CreatePlanetLight(Vector3 gridCenter) =>
		new()
		{
			Name = "PurplePlanetLight",
			Position = gridCenter,
			Basis = Basis.LookingAt(-RedDwarfSun.LightDirection, Vector3.Up),
			LightColor = new Color(0.34f, 0.42f, 0.62f),
			LightEnergy = 0.08f,
			LightCullMask = PresentationLayers.World,
			ShadowEnabled = false,
		};

	private static Node3D CreatePlanet(Vector3 gridCenter, float chamberRadius)
	{
		var radius = chamberRadius * PlanetRadiusScale;
		var root = new Node3D
		{
			Name = "PurplePlanet",
			Position = gridCenter + RedDwarfSun.LightDirection * chamberRadius * PlanetDistanceScale,
			RotationDegrees = new Vector3(-12f, 28f, 8f),
		};
		var texture = GD.Load<Texture2D>(PlanetTexturePath);
		root.AddChild(new MeshInstance3D
		{
			Name = "Surface",
			Mesh = CreateSphere(radius, radialSegments: 48, rings: 24),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = CreatePlanetSurfaceMaterial(texture),
		});
		root.AddChild(new MeshInstance3D
		{
			Name = "Atmosphere",
			Mesh = CreateSphere(radius * 1.06f, radialSegments: 48, rings: 24),
			CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
			MaterialOverride = CreatePlanetAtmosphereMaterial(),
		});
		return root;
	}

	private static SphereMesh CreateSphere(float radius, int radialSegments, int rings) =>
		new()
		{
			Radius = radius,
			Height = radius * 2f,
			RadialSegments = radialSegments,
			Rings = rings,
		};

	private static ShaderMaterial CreatePlanetSurfaceMaterial(Texture2D texture)
	{
		var material = new ShaderMaterial
		{
			Shader = new Shader
			{
				Code =
					"""
					shader_type spatial;

					uniform sampler2D surface_texture : source_color;

					void fragment()
					{
						vec3 source = texture(surface_texture, UV).rgb;
						float detail = dot(source, vec3(0.299, 0.587, 0.114));
						float tone = smoothstep(0.08, 0.95, detail);
						float posterized = floor(tone * 6.0 + 0.5) / 6.0;
						tone = mix(tone, posterized, 0.42);
						ALBEDO = mix(
							vec3(0.055, 0.018, 0.09),
							vec3(0.58, 0.23, 0.72),
							tone);
						ROUGHNESS = 0.94;
					}
					""",
			},
		};
		material.SetShaderParameter("surface_texture", texture);
		return material;
	}

	private static ShaderMaterial CreatePlanetAtmosphereMaterial() =>
		new()
		{
			Shader = new Shader
			{
				Code =
					"""
					shader_type spatial;

					render_mode
						unshaded,
						blend_add,
						depth_draw_never,
						cull_back,
						shadows_disabled,
						fog_disabled;

					void fragment()
					{
						float rim = pow(
							1.0 - max(dot(normalize(NORMAL), normalize(VIEW)), 0.0),
							2.2);
						vec3 haze = vec3(0.48, 0.16, 0.78);
						ALBEDO = haze;
						EMISSION = haze * rim * 0.45;
						ALPHA = rim * 0.34;
					}
					""",
			},
		};

	internal static Vector3 RandomUnit(RandomNumberGenerator rng)
	{
		var y = rng.RandfRange(-1f, 1f);
		var azimuth = rng.RandfRange(0f, Mathf.Tau);
		var radius = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
		return new Vector3(
			radius * Mathf.Cos(azimuth),
			y,
			radius * Mathf.Sin(azimuth));
	}
}
