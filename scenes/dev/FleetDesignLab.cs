using Godot;
using GrimSpace.Components;
using GrimSpace.Math.Camera;
using GrimSpace.World.StarSystem.Generation;
using GrimSpace.World.StarSystem.Poi.Concrete;
using GrimSpace.World.StarSystem.Presentation.Atmosphere;
using GrimSpace.World.StarSystem.Presentation.Camera;
using GrimSpace.World.StarSystem.Presentation.Director;
using GrimSpace.World.StarSystem.Presentation.Map;
using GrimSpace.World.StarSystem.Presentation.Picking;

public partial class FleetDesignLab : Node3D
{
	private const float FlagSizeMultiplier = 1.1f;
	private MapCamera _camera = null!;
	private MapView _mapView = null!;
	private WorldMapDirector _director = null!;
	private readonly CinematicPresentationMode _cinematic = new();
	private readonly FleetMarkerGraphics _fleetGraphics = new();
	private float _overviewBlend;

	public override void _ExitTree() => _fleetGraphics.Dispose();

	public override void _Ready()
	{
		var blueprint = SupplySystemGenerator.CreateBlueprint(42) with { UnitSpawns = [] };
		var world = StarSystemBuilder.Build(blueprint);
		var atmosphere = MapAtmosphereSettings.Default;

		var backdrop = new MapBackdrop();
		backdrop.Build(atmosphere);
		AddChild(backdrop);
		MoveChild(backdrop, 0);

		_mapView = GetNode<MapView>("MapView");
		_mapView.ConfigureAtmosphere(atmosphere);
		_mapView.Build(world);
		GetNode<NavigationLandmarksView>("NavigationLandmarksView").Build(world);
		GetNode<RoutesView>("RoutesView").Build(world);
		MapStarLighting.Configure(
			GetNode<DirectionalLight3D>("DirectionalLight3D"),
			GetNode<DirectionalLight3D>("FillDirectionalLight3D"),
			world.PointsOfInterest.OfType<Star>().First(),
			world.Width,
			world.Height,
			atmosphere);

		_camera = GetNode<MapCamera>("CameraPivot/SpringArm3D/Camera3D");
		var halfX = world.Width * MapMapping.WorldUnitsPerPoint * 0.5f;
		var halfZ = world.Height * MapMapping.WorldUnitsPerPoint * 0.5f;
		_camera.Configure(Vector3.Zero, halfX, halfZ);
		BuildExamples();

		var context = new MapPresentationContext
		{
			Map = () => world,
			ResolvePlayerTravelSample = () => new PlayerTravelSample(new Vector3(2.4f, 0f, 1.9f), null, false),
			ResolveDockedPoiId = () => null,
			CanAccessFacilities = () => false,
			ViewportSize = () =>
			{
				var size = GetViewport().GetVisibleRect().Size;
				return (size.X, size.Y);
			},
			Camera = _camera,
			ResolveCameraPose = () => _camera.CurrentPose,
			IsCameraAnimating = () => _camera.IsAnimating,
			ApplyCameraDistanceDelta = _camera.ApplyDistanceDelta,
			View = _mapView,
			BoundsHalfX = halfX,
			BoundsHalfZ = halfZ,
			ApplyLimits = _camera.ApplyLimits,
			SetOcclusionEnabled = _camera.SetOcclusionEnabled,
			SnapToPose = (pose, limits) => _camera.SnapToPose(pose, limits),
			TweenToPose = (pose, limits, onComplete) =>
			{
				pose.Clamp(limits);
				var targetBlend = _director.CurrentModeId == CinematicPresentationMode.ModeId ? 1f : 0f;
				var duration = CameraTransition.Duration(_camera.CurrentPose, pose);
				CreateTween().TweenMethod(
						Callable.From<float>(value => _overviewBlend = value),
						_overviewBlend, targetBlend, duration)
					.SetTrans(Tween.TransitionType.Quad)
					.SetEase(Tween.EaseType.Out);
				_camera.TweenToPose(pose, limits, () =>
				{
					_overviewBlend = targetBlend;
					onComplete?.Invoke();
				});
			},
			SetPlayerBeaconHidden = _ => { },
		};
		_director = new WorldMapDirector(context);
		_director.RegisterMode(_cinematic);
		_director.RegisterMode(new OverviewPresentationMode());
		_director.SetInitialMode(CinematicPresentationMode.ModeId);
	}

	public override void _Process(double delta)
	{
		_mapView.SetCameraDistance(_camera.Distance);
		_camera.ApplyInputPolicy(_director.EffectiveInputPolicy, false);
		_director.Update(delta);
		var flagScale = FlagSizeMultiplier * Mathf.Lerp(1f, 1.5f, Mathf.Clamp(
			Mathf.InverseLerp(_cinematic.Limits.MinDistance, _cinematic.Limits.MaxDistance, _camera.Distance), 0f, 1f));
		foreach (var marker in GetNode<Node3D>("WorkshopUnits").GetChildren().OfType<Node3D>())
		{
			var depth = -_camera.ToLocal(marker.GlobalPosition).Z;
			marker.Scale = Vector3.One * Mathf.Clamp(depth / 6f, 1f, 2f);
			var hull = marker.GetNode<GeometryInstance3D>("Hull");
			hull.Visible = _overviewBlend < 1f;
			hull.Transparency = _overviewBlend;
			var flag = marker.GetNode<Sprite3D>("Flag");
			flag.Visible = _overviewBlend < 1f;
			flag.Modulate = new Color(1f, 1f, 1f, 1f - _overviewBlend);
			flag.Scale = Vector3.One * flagScale;
			flag.Offset = new Vector2(47f, 0f).Lerp(new Vector2(-24f, -25f), _overviewBlend);
			flag.Position = new Vector3(0f, Mathf.Lerp(0.1f + 0.0855f * (flagScale - 1f), 0.01f, _overviewBlend), 0f);
			var overviewFlag = marker.GetNode<Sprite3D>("OverviewFlag");
			overviewFlag.Visible = _overviewBlend > 0f;
			overviewFlag.Modulate = new Color(1f, 1f, 1f, _overviewBlend);
		}
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event.IsActionPressed("map_zoom_in", false, true)
			|| @event.IsActionPressed("map_zoom_out", false, true))
		{
			_director.OnWheelZoom(@event.IsActionPressed("map_zoom_in", false, true) ? 1 : -1);
			GetViewport().SetInputAsHandled();
			return;
		}

		if (@event is not InputEventMouseButton { Pressed: true } mouse)
			return;

		if (mouse.ButtonIndex == MouseButton.WheelUp)
			_director.OnWheelZoom(1);
		else if (mouse.ButtonIndex == MouseButton.WheelDown)
			_director.OnWheelZoom(-1);
	}

	private void BuildExamples()
	{
		var root = GetNode<Node3D>("WorkshopUnits");
		AddExample("Miner fleet", new Vector3(2.4f, 0f, 1.9f),
			new Color(0.42f, 0.72f, 0.76f), FleetMarkerRole.Miner, FleetMarkerPalette.Optimality);
		AddExample("Pirate fleet", new Vector3(4f, 0f, 1.9f),
			new Color(0.72f, 0.22f, 0.58f), FleetMarkerRole.Pirate, FleetMarkerPalette.Pirate);
		AddExample("Black market meeting", new Vector3(3.2f, 0f, 1.0f),
			new Color(0.65f, 0.65f, 0.65f), FleetMarkerRole.Meeting, FleetMarkerPalette.Neutral);
		AddExample("Refinery hauler", new Vector3(0.8f, 0f, 1.0f),
			new Color(0.65f, 0.7f, 0.72f), FleetMarkerRole.Hauler, FleetMarkerPalette.Optimality);
		AddExample("Export freighter", new Vector3(1.6f, 0f, 1.0f),
			new Color(0.65f, 0.7f, 0.72f), FleetMarkerRole.Freighter, FleetMarkerPalette.Optimality);
		AddExample("Cargo shuttle", new Vector3(2.4f, 0f, 1.0f),
			new Color(0.65f, 0.7f, 0.72f), FleetMarkerRole.Shuttle, FleetMarkerPalette.Optimality);
		AddExample("Service vessel", new Vector3(0.8f, 0f, 1.9f),
			new Color(0.65f, 0.7f, 0.72f), FleetMarkerRole.Service, FleetMarkerPalette.Optimality);
		AddExample("Compliance vessel", new Vector3(1.6f, 0f, 1.9f),
			new Color(0.65f, 0.7f, 0.72f), FleetMarkerRole.Compliance, FleetMarkerPalette.Optimality);

		void AddExample(string name, Vector3 position, Color color, FleetMarkerRole role, FleetMarkerPalette palette)
		{
			var marker = CreateMarker(root, name, position, color);
			marker.AddChild(FleetMarkerGraphics.CreateHull(role));
			var (flag, overviewFlag) = _fleetGraphics.CreateFlags(new FleetMarkerAppearance(role, palette));
			overviewFlag.Scale = Vector3.One * FlagSizeMultiplier;
			marker.AddChild(flag);
			marker.AddChild(overviewFlag);
		}
	}

	private static Node3D CreateMarker(Node3D root, string name, Vector3 position, Color color)
	{
		var marker = new Node3D { Name = name, Position = position };
		root.AddChild(marker);
		var ringMaterial = new StandardMaterial3D
		{
			ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
			Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
			AlbedoColor = color with { A = 0.42f },
		};
		marker.AddChild(new MeshInstance3D
		{
			Name = "Ring",
			Mesh = new TorusMesh { InnerRadius = 0.093f, OuterRadius = 0.097f },
			MaterialOverride = ringMaterial,
		});
		AddBox(marker, "Trail", new Vector3(0.006f, 0.002f, 0.3f),
			new Vector3(0f, 0f, -0.25f), ringMaterial);
		return marker;
	}

	private static void AddBox(Node3D parent, string name, Vector3 size, Vector3 position, Material material) =>
		parent.AddChild(new MeshInstance3D
		{
			Name = name,
			Position = position,
			Mesh = new BoxMesh { Size = size },
			MaterialOverride = material,
		});
}
