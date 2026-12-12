using Godot;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Units;
using ShipType = GrimSpace.Units.Enums.EType;

namespace GrimSpace.World.StarSystem.Presentation.Map;

internal enum FleetMarkerRole { Miner, Hauler, Freighter, Shuttle, Service, Compliance, Patrol, Pirate, Meeting }
internal enum FleetMarkerPalette { Optimality, Pirate, Neutral }
internal readonly record struct FleetMarkerAppearance(FleetMarkerRole Role, FleetMarkerPalette Palette);

internal sealed class FleetMarkerGraphics : IDisposable
{
	private const string PlayerHullPath = "res://assets/models/ships/spaceship_3.glb";
	private const float HullFillStrength = 0.8f;
	private const string FlagBorderColor = "#52c9c8";
	private const float FlagBorderWidth = 2.8f;
	private const string ProjectionSvg = """
		<defs><linearGradient id="light" x1="0%" y1="100%" x2="0%" y2="0%">
		  <stop offset="0%" stop-color="#c5ffff" stop-opacity=".82"/>
		  <stop offset="48%" stop-color="#75dade" stop-opacity=".38"/>
		  <stop offset="100%" stop-color="#94e9ff" stop-opacity=".18"/>
		</linearGradient></defs>
		<path d="M61 110 L71 82 Q76 69 61 65 H108 Q84 69 80 82 L69 110 Z" fill="url(#light)"/>
		<rect x="56" y="109" width="18" height="6" rx="2" fill="#28444a" stroke="#8bdde0" stroke-width="2"/>
		<path d="M59 109 H71" stroke="#e5ffff" stroke-width="3"/>
		""";
	private const string FlagSvg = """
		<svg xmlns="http://www.w3.org/2000/svg" width="144" height="128" viewBox="0 0 144 128">
		  <defs>
		    <linearGradient id="firstField" x1="0%" y1="0%" x2="0%" y2="100%">
		      <stop offset="0%" stop-color="{{FIRST_LIGHT}}"/>
		      <stop offset="48%" stop-color="{{FIRST_DARK}}" stop-opacity=".8"/>
		      <stop offset="100%" stop-color="{{FIRST_DARK}}" stop-opacity="0"/>
		    </linearGradient>
		    <linearGradient id="secondField" x1="0%" y1="0%" x2="0%" y2="100%">
		      <stop offset="0%" stop-color="{{SECOND_LIGHT}}"/>
		      <stop offset="48%" stop-color="{{SECOND_DARK}}" stop-opacity=".8"/>
		      <stop offset="100%" stop-color="{{SECOND_DARK}}" stop-opacity="0"/>
		    </linearGradient>
		  </defs>
		  {{BEAM}}
		  <g transform="translate({{FACE_OFFSET}} 0)">
		    <path d="M29 13 H88 L42 65 H29 L23 59 V19 Z" fill="url(#firstField)"/>
		    <path d="M88 13 H108 L93 39 L108 65 H42 Z" fill="url(#secondField)"/>
		    <path d="M{{GAP_LEFT}} 65 H29 L23 59 V19 L29 13 H108 L93 39 L108 65 H{{GAP_RIGHT}}"
		          fill="none" stroke="{{BORDER_COLOR}}" stroke-width="{{BORDER_WIDTH}}" stroke-linejoin="round"/>
		    <g fill="#fff8e9" stroke="#181c1e" stroke-width="3.5" stroke-linejoin="round" stroke-linecap="round">
		      {{ICON}}
		    </g>
		  </g>
		</svg>
		""";
	private const string MinerIcon = """
		<g transform="rotate(30 62 38)">
		  <path d="M62 32 V55" fill="none" stroke="#181c1e" stroke-width="10"/>
		  <path d="M62 32 V55" fill="none" stroke="#fff8e9" stroke-width="6"/>
		  <path d="M40 34 Q46 20 62 20 Q78 20 84 34 Q75 28 62 28 Q49 28 40 34 Z"/>
		</g>
		""";
	private const string HaulerIcon = """
		<path d="M40 49 L45 39 H61 L66 49 V53 H40 Z M61 49 L66 39 H79 L84 49 V53 H61 Z"/>
		<path d="M49 39 L54 28 H71 L76 39 V43 H49 Z"/>
		""";
	private const string FreighterIcon = """
		<circle cx="56" cy="39" r="15"/>
		<path d="M41 39 H71 M56 24 C46 30 46 48 56 54 M56 24 C66 30 66 48 56 54" fill="none"/>
		<path d="M76 45 V33 H72 L80 25 L88 33 H84 V45 Z"/>
		""";
	private const string ShuttleIcon = """
		<path d="M40 32 L57 24 L74 32 V47 L57 55 L40 47 Z"/>
		<path d="M40 32 L57 40 L74 32 M57 40 V55" fill="none"/>
		<circle cx="77" cy="47" r="9" fill="#181c1e"/>
		<path d="M73 47 L76 50 L82 43" fill="none" stroke="#fff8e9" stroke-width="3"/>
		""";
	private const string ServiceIcon = """
		<path d="M50 24 L50 33 L56 37 L62 33 V24 Q71 27 72 35 Q72 41 66 45 L66 54 Q64 57 60 57 Q56 57 54 54 V45 Q48 41 47 35 Q46 29 50 24 Z" transform="rotate(35 60 40)"/>
		""";
	private const string ComplianceIcon = """
		<path d="M46 51 H78 V55 H46 Z"/>
		<g transform="rotate(-40 62 39)">
		  <path d="M59 37 H65 V53 H59 Z"/>
		  <path d="M48 27 H76 V37 H48 Z"/>
		</g>
		""";

	private readonly Dictionary<FleetMarkerAppearance, (Texture2D Cinematic, Texture2D Overview)> _textures = [];

	internal static FleetMarkerAppearance Resolve(State fleet, bool blackMarketMeeting)
	{
		if (blackMarketMeeting)
			return new(FleetMarkerRole.Meeting, FleetMarkerPalette.Neutral);
		var role = fleet.Type switch
		{
			EType.MiningBarge or EType.RepurposedMiner => FleetMarkerRole.Miner,
			EType.RefineryHauler => FleetMarkerRole.Hauler,
			EType.ExportFreighter => FleetMarkerRole.Freighter,
			EType.CargoShuttle => FleetMarkerRole.Shuttle,
			EType.ServiceVessel => FleetMarkerRole.Service,
			EType.ComplianceVessel when fleet.RoutePatrol is not null => FleetMarkerRole.Patrol,
			EType.ComplianceVessel => FleetMarkerRole.Compliance,
			EType.PirateFleet => FleetMarkerRole.Pirate,
			_ => throw new ArgumentOutOfRangeException(nameof(fleet), fleet.Type, "Unsupported fleet marker type."),
		};
		var palette = fleet.Faction switch
		{
			EFaction.TheOptimality => FleetMarkerPalette.Optimality,
			EFaction.Pirates => FleetMarkerPalette.Pirate,
			EFaction.Player => FleetMarkerPalette.Neutral,
			_ => throw new ArgumentOutOfRangeException(nameof(fleet), fleet.Faction, "Unsupported fleet marker faction."),
		};
		return new(role, palette);
	}

	internal static MeshInstance3D CreateHull(FleetMarkerRole role)
	{
		var (hull, scale) = role switch
		{
			FleetMarkerRole.Miner => (RepurposedMinerMesh.CreateHullInstance(), 0.08f),
			FleetMarkerRole.Hauler => (IndustrialGooperMesh.CreateHullInstance(), 0.0714f),
			FleetMarkerRole.Freighter => (GunshipMesh.CreateHullInstance(), 0.0455f),
			FleetMarkerRole.Shuttle or FleetMarkerRole.Patrol => (CarrierMesh.CreateHullInstance(), 0.04f),
			FleetMarkerRole.Service or FleetMarkerRole.Meeting => (ShipMesh.CreateHull(ShipType.Fighter), 0.1111f),
			FleetMarkerRole.Compliance => (ShipMesh.CreateHull(ShipType.Rogue), 0.1852f),
			FleetMarkerRole.Pirate => (ShipMesh.CreateHull(ShipType.Buzz), 0.18f),
			_ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
		};
		hull.Name = "Hull";
		hull.Position *= scale;
		hull.Scale *= scale;
		ApplyHullFill(hull);
		foreach (var part in hull.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>())
			ApplyHullFill(part);
		return hull;
	}

	internal static Node3D CreatePlayerHull(float diameter)
	{
		var scene = GD.Load<PackedScene>(PlayerHullPath)
			?? throw new InvalidOperationException($"Could not load player fleet model '{PlayerHullPath}'.");
		var model = scene.Instantiate<Node3D>();
		try
		{
			var part = model.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Single();
			var mesh = part.Mesh
				?? throw new InvalidOperationException($"Player fleet model '{PlayerHullPath}' has an empty mesh.");
			ApplyHullFill(part);
			var transform = Transform3D.Identity;
			for (Node3D? node = part; node is not null; node = node.GetParent() as Node3D)
				transform = node.Transform * transform;

			// The imported nose points along +X; map headings use +Z.
			var rotation = new Basis(Vector3.Up, -Mathf.Pi / 2f);
			var bounds = new Transform3D(rotation, Vector3.Zero) * transform * mesh.GetAabb();
			var footprint = new Vector2(bounds.Size.X, bounds.Size.Z).Length();
			if (footprint <= 0f)
				throw new InvalidOperationException($"Player fleet model '{PlayerHullPath}' has no footprint.");

			var scale = diameter / footprint;
			var center = bounds.GetCenter();
			var hull = new Node3D
			{
				Name = "Hull",
				Basis = rotation.ScaledLocal(Vector3.One * scale),
				Position = new Vector3(-center.X * scale, 0.006f - bounds.Position.Y * scale, -center.Z * scale),
			};
			part.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
			hull.AddChild(model);
			return hull;
		}
		finally
		{
			if (model.GetParent() is null)
				model.Free();
		}
	}

	private static void ApplyHullFill(MeshInstance3D part)
	{
		if (part.Mesh is not { } mesh)
			return;

		for (var surface = 0; surface < mesh.GetSurfaceCount(); surface++)
		{
			if (part.GetActiveMaterial(surface) is not BaseMaterial3D source)
				throw new InvalidOperationException($"Starmap hull part '{part.Name}' needs a base material on surface {surface}.");

			var material = (BaseMaterial3D)source.Duplicate();
			if (source.EmissionEnabled)
			{
				// An additive pass lifts the hull without replacing its authored glow map.
				material.NextPass = new StandardMaterial3D
				{
					ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
					Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
					BlendMode = BaseMaterial3D.BlendModeEnum.Add,
					CullMode = source.CullMode,
					AlbedoColor = new Color(source.AlbedoColor, HullFillStrength),
					AlbedoTexture = source.AlbedoTexture,
					Uv1Scale = source.Uv1Scale,
					Uv1Offset = source.Uv1Offset,
					NextPass = source.NextPass,
				};
			}
			else
			{
				material.EmissionEnabled = true;
				material.EmissionOperator = BaseMaterial3D.EmissionOperatorEnum.Multiply;
				material.Emission = source.AlbedoColor;
				material.EmissionTexture = source.AlbedoTexture;
				material.EmissionEnergyMultiplier = HullFillStrength;
			}
			part.SetSurfaceOverrideMaterial(surface, material);
		}
	}

	private (Texture2D Cinematic, Texture2D Overview) GetTextures(FleetMarkerAppearance appearance)
	{
		if (_textures.TryGetValue(appearance, out var cached))
			return cached;
		var cinematic = CreateTexture(appearance, true);
		using var overviewImage = CreateTexture(appearance, false);
		var overview = new AtlasTexture
		{
			Atlas = overviewImage,
			Region = new Rect2(21f, 10f, 94f, 60f),
		};
		return _textures[appearance] = (cinematic, overview);
	}

	internal (Sprite3D Flag, Sprite3D OverviewFlag) CreateFlags(FleetMarkerAppearance appearance)
	{
		var (cinematic, overview) = GetTextures(appearance);
		return CreateFlags(cinematic, overview);
	}

	internal static (Sprite3D Flag, Sprite3D OverviewFlag) CreatePlayerFlags(Texture2D artwork, Color outlineColor)
	{
		using var source = artwork.GetImage();
		if (source.IsCompressed())
		{
			var error = source.Decompress();
			if (error != Error.Ok)
				throw new InvalidOperationException($"Could not decompress player fleet flag: {error}.");
		}
		var bounds = source.GetUsedRect();
		if (!bounds.HasArea())
			throw new InvalidOperationException("Player fleet flag artwork is empty.");
		using var face = source.GetRegion(bounds);
		face.Convert(Image.Format.Rgba8);

		using var projection = new Image();
		var result = projection.LoadSvgFromString(
			$"""<svg xmlns="http://www.w3.org/2000/svg" width="144" height="128">{ProjectionSvg}</svg>""");
		if (result != Error.Ok)
			throw new InvalidOperationException($"Could not create player fleet flag projection: {result}.");
		projection.Convert(Image.Format.Rgba8);
		var aspect = (float)face.GetHeight() / face.GetWidth();
		var height = Mathf.RoundToInt(85 * aspect);
		face.Resize(85, height, Image.Interpolation.Lanczos);
		using var cinematicFace = OutlineFlag(face, outlineColor);
		projection.BlendRect(cinematicFace, new Rect2I(Vector2I.Zero, cinematicFace.GetSize()),
			new Vector2I(54, 65 - height) - (cinematicFace.GetSize() - face.GetSize()) / 2);
		var cinematic = ImageTexture.CreateFromImage(projection);

		face.Resize(94, Mathf.RoundToInt(94 * aspect), Image.Interpolation.Lanczos);
		using var overviewFace = OutlineFlag(face, outlineColor);
		return CreateFlags(cinematic, ImageTexture.CreateFromImage(overviewFace));
	}

	private static Image OutlineFlag(Image face, Color color)
	{
		var padding = Mathf.CeilToInt(FlagBorderWidth);
		var size = face.GetSize();
		var outline = Image.CreateEmpty(size.X + 2 * padding, size.Y + 2 * padding, false, Image.Format.Rgba8);
		for (var y = 0; y < outline.GetHeight(); y++)
		for (var x = 0; x < outline.GetWidth(); x++)
		{
			var alpha = 0f;
			for (var dy = -padding; dy <= padding; dy++)
			for (var dx = -padding; dx <= padding; dx++)
			{
				var px = x + dx - padding;
				var py = y + dy - padding;
				if (px < 0 || px >= size.X || py < 0 || py >= size.Y)
					continue;
				var coverage = Mathf.Clamp(FlagBorderWidth + 0.5f - Mathf.Sqrt(dx * dx + dy * dy), 0f, 1f);
				alpha = Mathf.Max(alpha, face.GetPixel(px, py).A * coverage);
			}
			outline.SetPixel(x, y, new Color(color, alpha));
		}
		outline.BlendRect(face, new Rect2I(Vector2I.Zero, size), new Vector2I(padding, padding));
		return outline;
	}

	private static (Sprite3D Flag, Sprite3D OverviewFlag) CreateFlags(Texture2D cinematic, Texture2D overview)
	{
		var flag = new Sprite3D
		{
			Name = "Flag",
			Texture = cinematic,
			Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
			Shaded = false,
			PixelSize = 0.0015f,
			Offset = new Vector2(47f, 0f),
			Position = new Vector3(0f, 0.1f, 0f),
		};
		var overviewFlag = new Sprite3D
		{
			Name = "OverviewFlag",
			Texture = overview,
			Axis = Vector3.Axis.Y,
			Shaded = false,
			PixelSize = 0.00322f,
			Position = new Vector3(0f, 0.01f, 0f),
			Visible = false,
		};
		return (flag, overviewFlag);
	}

	public void Dispose()
	{
		foreach (var (cinematic, overview) in _textures.Values)
		{
			cinematic.Dispose();
			overview.Dispose();
		}
		_textures.Clear();
	}

	private static ImageTexture CreateTexture(FleetMarkerAppearance appearance, bool includeBeam)
	{
		var (firstLight, firstDark, secondLight, secondDark) = appearance.Palette switch
		{
			FleetMarkerPalette.Optimality => ("#f4d36a", "#bc861c", "#e8e1d1", "#bcb5a6"),
			FleetMarkerPalette.Pirate => ("#c62c4b", "#811630", "#b36b28", "#683511"),
			FleetMarkerPalette.Neutral => ("#93989b", "#656a6d", "#555a5d", "#34383a"),
			_ => throw new ArgumentOutOfRangeException(nameof(appearance), appearance, null),
		};
		var (icon, iconPath) = appearance.Role switch
		{
			FleetMarkerRole.Miner => (MinerIcon, (string?)null),
			FleetMarkerRole.Hauler => (HaulerIcon, null),
			FleetMarkerRole.Freighter => (FreighterIcon, null),
			FleetMarkerRole.Shuttle => (ShuttleIcon, null),
			FleetMarkerRole.Service => (ServiceIcon, null),
			FleetMarkerRole.Compliance => (ComplianceIcon, null),
			FleetMarkerRole.Patrol => ("", EconomyIconCatalog.HazardPayIconPath),
			FleetMarkerRole.Pirate => ("", TargetOpportunityOverlay.LethalIconPath),
			FleetMarkerRole.Meeting => ("", ContractHudOverlay.LeadRewardIconPath),
			_ => throw new ArgumentOutOfRangeException(nameof(appearance), appearance, null),
		};
		var offset = includeBeam ? 31 : 0;
		var content = FlagSvg.Replace("{{BEAM}}", includeBeam ? ProjectionSvg : "")
			.Replace("{{BORDER_COLOR}}", FlagBorderColor)
			.Replace("{{BORDER_WIDTH}}", FlagBorderWidth.ToString(System.Globalization.CultureInfo.InvariantCulture))
			.Replace("{{FACE_OFFSET}}", offset.ToString(System.Globalization.CultureInfo.InvariantCulture))
			.Replace("{{GAP_LEFT}}", includeBeam ? "30" : "40")
			.Replace("{{GAP_RIGHT}}", includeBeam ? "77" : "91")
			.Replace("{{ICON}}", icon)
			.Replace("{{FIRST_LIGHT}}", firstLight)
			.Replace("{{FIRST_DARK}}", firstDark)
			.Replace("{{SECOND_LIGHT}}", secondLight)
			.Replace("{{SECOND_DARK}}", secondDark);
		var image = new Image();
		var error = image.LoadSvgFromString(content);
		if (error != Error.Ok)
			throw new InvalidOperationException($"Could not create fleet marker {appearance}: {error}.");
		if (iconPath is not null)
		{
			var source = GD.Load<Texture2D>(iconPath)?.GetImage()
				?? throw new InvalidOperationException($"Could not load fleet marker icon '{iconPath}'.");
			source.Resize(42, 42, Image.Interpolation.Lanczos);
			for (var y = 0; y < 42; y++)
				for (var x = 0; x < 42; x++)
					source.SetPixel(x, y, new Color(1f, 1f, 1f, source.GetPixel(x, y).A));
			var outline = Image.CreateEmpty(46, 46, false, Image.Format.Rgba8);
			for (var y = 0; y < 46; y++)
				for (var x = 0; x < 46; x++)
				{
					var alpha = 0f;
					for (var dy = -2; dy <= 2; dy++)
						for (var dx = -2; dx <= 2; dx++)
						{
							var px = x - 2 + dx;
							var py = y - 2 + dy;
							if (px >= 0 && px < 42 && py >= 0 && py < 42)
								alpha = Mathf.Max(alpha, source.GetPixel(px, py).A);
						}
					outline.SetPixel(x, y, new Color(0.09f, 0.1f, 0.11f, alpha));
				}
			image.BlendRect(outline, new Rect2I(0, 0, 46, 46), new Vector2I(40 + offset, 16));
			image.BlendRect(source, new Rect2I(0, 0, 42, 42), new Vector2I(42 + offset, 18));
		}
		return ImageTexture.CreateFromImage(image);
	}
}
