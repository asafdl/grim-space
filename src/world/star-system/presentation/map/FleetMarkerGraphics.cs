using Godot;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Presentation.Ui;
using GrimSpace.World.StarSystem.Units;
using ShipType = GrimSpace.Units.Enums.EType;

namespace GrimSpace.World.StarSystem.Presentation.Map;

internal enum FleetMarkerRole { Miner, Hauler, Freighter, Shuttle, Service, Compliance, Pirate, Meeting }
internal enum FleetMarkerPalette { Optimality, Pirate, Neutral }
internal readonly record struct FleetMarkerAppearance(FleetMarkerRole Role, FleetMarkerPalette Palette);

internal sealed class FleetMarkerGraphics : IDisposable
{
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
		          fill="none" stroke="#52c9c8" stroke-width="2.8" stroke-linejoin="round"/>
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

	internal static FleetMarkerAppearance Resolve(EType type, EFaction faction, bool blackMarketMeeting)
	{
		if (blackMarketMeeting)
			return new(FleetMarkerRole.Meeting, FleetMarkerPalette.Neutral);
		var role = type switch
		{
			EType.MiningBarge or EType.RepurposedMiner => FleetMarkerRole.Miner,
			EType.RefineryHauler => FleetMarkerRole.Hauler,
			EType.ExportFreighter => FleetMarkerRole.Freighter,
			EType.CargoShuttle => FleetMarkerRole.Shuttle,
			EType.ServiceVessel => FleetMarkerRole.Service,
			EType.ComplianceVessel => FleetMarkerRole.Compliance,
			EType.PirateFleet => FleetMarkerRole.Pirate,
			_ => throw new ArgumentOutOfRangeException(nameof(type), type, null),
		};
		var palette = faction switch
		{
			EFaction.TheOptimality => FleetMarkerPalette.Optimality,
			EFaction.Pirates => FleetMarkerPalette.Pirate,
			EFaction.Player => FleetMarkerPalette.Neutral,
			_ => throw new ArgumentOutOfRangeException(nameof(faction), faction, null),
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
			FleetMarkerRole.Shuttle => (CarrierMesh.CreateHullInstance(), 0.04f),
			FleetMarkerRole.Service or FleetMarkerRole.Meeting => (ShipMesh.CreateHull(ShipType.Fighter), 0.1111f),
			FleetMarkerRole.Compliance => (ShipMesh.CreateHull(ShipType.Rogue), 0.1852f),
			FleetMarkerRole.Pirate => (ShipMesh.CreateHull(ShipType.Buzz), 0.18f),
			_ => throw new ArgumentOutOfRangeException(nameof(role), role, null),
		};
		hull.Name = "Hull";
		hull.Position *= scale;
		hull.Scale *= scale;
		return hull;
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
			FleetMarkerRole.Pirate => ("", TargetOpportunityOverlay.LethalIconPath),
			FleetMarkerRole.Meeting => ("", ContractHudOverlay.LeadRewardIconPath),
			_ => throw new ArgumentOutOfRangeException(nameof(appearance), appearance, null),
		};
		var offset = includeBeam ? 31 : 0;
		var content = FlagSvg.Replace("{{BEAM}}", includeBeam ? ProjectionSvg : "")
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
