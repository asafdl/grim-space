using Godot;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Units;
using ShipType = GrimSpace.Units.Enums.EType;

namespace GrimSpace.World.StarSystem.Presentation.Map;

internal enum FleetMarkerRole { Miner, Hauler, Freighter, Shuttle, Service, Compliance, Patrol, Pirate, Meeting }
internal enum FleetMarkerPalette { Optimality, Pirate, Neutral }
internal readonly record struct FleetMarkerAppearance(FleetMarkerRole Role, FleetMarkerPalette Palette);

internal static class OptimalityPalette
{
	// Faction flag
	public const string GoldLight = "#f4d36a";
	public const string GoldDark = "#bc861c";
	public const string IvoryLight = "#e8e1d1";
	public const string IvoryDark = "#bcb5a6";

	// Artwork accents
	public const string Parchment = "#fff4d6";
	public const string Bronze = "#804c28";
	public const string Umber = "#37251e";
	public const string WarningCrimson = "#ac2632";
}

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
	// Ambient traffic currently belongs to The Optimality. The gold-and-ivory version
	// of this notched flag is its faction flag; the overlaid icon identifies the fleet's role.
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
		    <g fill="#fffdf5" stroke="#091322" stroke-width="4" stroke-linejoin="round" stroke-linecap="round">
		      {{ICON}}
		    </g>
		  </g>
		</svg>
		""";
	private const string MinerIcon = """
		<g transform="rotate(32 62 38)">
		  <path d="M57 29 V58 H67 V29 Z"/>
		  <path d="M36 38 Q42 21 62 21 Q82 21 88 38 Q62 25 36 38 Z"/>
		</g>
		""";
	private const string HaulerIcon = """
		<path d="M38 55 L42 40 H58 L62 55 Z M62 55 L66 40 H82 L86 55 Z M50 40 L54 25 H70 L74 40 Z"/>
		""";
	private const string FreighterIcon = """
		<circle cx="52" cy="39" r="17"/>
		<path d="M35 39 H69 M52 22 C43 29 43 49 52 56 C61 49 61 29 52 22" fill="none" stroke-width="3"/>
		<path d="M75 54 V36 H69 L80 23 L91 36 H85 V54 Z"/>
		""";
	private const string ShuttleIcon = """
		<path d="M38 30 L57 21 L76 30 V48 L57 57 L38 48 Z"/>
		<path d="M38 30 L57 39 L76 30 M57 39 V57" fill="none" stroke-width="3.5"/>
		<circle cx="77" cy="48" r="11" fill="#091322"/>
		<path d="M70 48 L75 53 L84 43" fill="none" stroke="white" stroke-width="4.5"/>
		""";
	private const string ServiceIcon = """
		<path d="M74 20 L64 30 L71 37 L81 27 Q85 46 66 46 L54 58 C47 64 38 55 44 48 L56 36 Q55 17 74 20 Z"/>
		""";
	private const string ComplianceIcon = """
		<path d="M41 53 H65 V59 H41 Z"/>
		<g transform="rotate(-40 59 33)">
		  <rect x="54" y="36" width="10" height="26" rx="3"/>
		  <rect x="43" y="26" width="32" height="14" rx="2"/>
		</g>
		""";
	private const string MeetingIcon = """
		<circle cx="54" cy="36" r="16"/>
		<path d="M54 26 V36 L60 40" fill="none"/>
		<path d="M65 40 V34 H76 V40" fill="none"/>
		<rect x="55" y="40" width="31" height="18" rx="3"/>
		<path d="M55 47 H86 M70 47 V50" fill="none" stroke-width="3"/>
		""";
	private const string PirateIcon = """
		<path d="M50 57 V49 C37 43 39 19 62 19 C85 19 87 43 74 49 V57 Z"/>
		<g fill="#091322" stroke="none">
		  <circle cx="54" cy="36" r="5.5"/><circle cx="70" cy="36" r="5.5"/>
		  <path d="M62 41 L58 47 H66 Z M56 51 H60 V58 H56 Z M64 51 H68 V58 H64 Z"/>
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
			FleetMarkerPalette.Optimality => (OptimalityPalette.GoldLight, OptimalityPalette.GoldDark,
				OptimalityPalette.IvoryLight, OptimalityPalette.IvoryDark),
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
			FleetMarkerRole.Pirate => (PirateIcon, null),
			FleetMarkerRole.Meeting => (MeetingIcon, null),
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
