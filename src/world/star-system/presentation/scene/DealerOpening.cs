using Godot;
using GrimSpace.Pilots.Barks;
using GrimSpace.Run;
using GrimSpace.Ui.Components;
using GrimSpace.World.StarSystem.Presentation.Map;
using GrimSpace.World.StarSystem.Presentation.Ui;

namespace GrimSpace.World.StarSystem.Presentation.Scene;

public sealed partial class DealerOpening : Node
{
	private const string DealerId = "tutorial.dealer";
	private readonly FleetMarkerGraphics _graphics = new();
	private readonly Node3D _ship = new();
	private MeshInstance3D _hull = null!;
	private Sprite3D _flag = null!;
	private Camera3D _camera = null!;
	private PilotSpeechHost _speech = null!;
	private State _run = null!;
	private Pilot _lead = null!;
	private string _portrait = "";
	private Vector3 _velocity;
	private bool _departing;
	private bool _stopped;
	private bool _cameraReleased;

	public override void _Input(InputEvent @event)
	{
		if (_cameraReleased && @event is InputEventMouseMotion or InputEventMouseButton { ButtonIndex: MouseButton.Right })
			return;

		if (_cameraReleased && GetViewport().GuiGetHoveredControl() is null)
		{
			if (@event.IsActionPressed("map_zoom_in", false, true)
				|| @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp })
				ZoomRequested?.Invoke(1);
			else if (@event.IsActionPressed("map_zoom_out", false, true)
				|| @event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown })
				ZoomRequested?.Invoke(-1);
		}
		GetViewport().SetInputAsHandled();
	}

	public event Action<int>? ZoomRequested;
	public event Action? DealerGone;
	public event Action? Finished;

	public void Start(State run, Camera3D camera, StrategicHud hud, Vector3 playerPosition)
	{
		_run = run;
		_camera = camera;
		AddChild(_ship);
		_speech = hud.CreateOpeningSpeech(DealerId, DealerAnchor);
		AddChild(_speech);
		SetProcess(false);
		if (run.PilotRegistry.Assigned.FirstOrDefault() is not { } lead || camera.IsPositionBehind(playerPosition))
		{
			Abort("Missing lead pilot or player fleet outside camera view.");
			return;
		}

		_lead = lead;
		do
			_portrait = Pilot.RollRecruitPortraitId(Random.Shared);
		while (run.PilotRegistry.All.Any(pilot => pilot.PortraitId == _portrait));

		_hull = FleetMarkerGraphics.CreateHull(FleetMarkerRole.Pirate);
		_ship.AddChild(_hull);
		var flags = _graphics.CreateFlags(new(FleetMarkerRole.Pirate, FleetMarkerPalette.Pirate));
		_flag = flags.Flag;
		_ship.AddChild(_flag);
		flags.OverviewFlag.Free();

		var depth = -camera.ToLocal(playerPosition).Z;
		var screen = camera.GetViewport().GetVisibleRect();
		var player = camera.UnprojectPosition(playerPosition);
		var side = player.X < screen.GetCenter().X ? 1f : -1f;
		var stop = player + Vector2.Right * (side * screen.Size.X * 0.18f);
		var edge = new Vector2(screen.GetCenter().X + side * screen.Size.X * 0.6f, stop.Y);
		var destination = camera.ProjectPosition(stop, depth);
		_ship.GlobalPosition = camera.ProjectPosition(edge, depth);
		_velocity = _ship.GlobalPosition - destination;
		_ship.LookAt(destination, Vector3.Up, useModelFront: true);
		_ship.Scale = Vector3.One * Mathf.Clamp(depth / 6f, 1f, 2f);
		var approach = CreateTween();
		approach.TweenProperty(_ship, "global_position", destination, 1)
			.SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
		approach.TweenCallback(Callable.From(Greet));
	}

	private void Greet() =>
		Say(DealerId, PilotBarkCatalog.DealerGreeting(_lead.Nickname), () =>
			Say(_lead.Id, PilotBarkCatalog.PilotExcuse, () =>
				PlayDealerReply(0)));

	private void PlayDealerReply(int index)
	{
		if (index == PilotBarkCatalog.DealerReply.Count)
		{
			Collect();
			return;
		}
		Say(DealerId, PilotBarkCatalog.DealerReply[index], () => PlayDealerReply(index + 1));
	}

	private void Say(string id, string text, Action next)
	{
		if (!_speech.Say(id, text))
		{
			Abort($"No speech anchor for {id}.");
			return;
		}
		_speech.WhenIdle(() => Callable.From(() =>
		{
			if (!_stopped && IsInstanceValid(this) && IsInsideTree() && !IsQueuedForDeletion())
				next();
		}).CallDeferred());
	}

	private void Collect()
	{
		// The committed transaction drives the HUD balance and debit animation.
		_run.TryCollectDealerPayment();
		var pause = CreateTween();
		pause.TweenInterval(0.8);
		pause.TweenCallback(Callable.From(Depart));
	}

	private void Depart()
	{
		var turn = CreateTween();
		turn.TweenProperty(_hull, "rotation",
			_hull.Rotation + Vector3.Up * Mathf.Pi, 0.35);
		turn.TweenCallback(Callable.From(() =>
		{
			_departing = true;
			SetProcess(true);
		}));
	}

	public override void _Process(double delta)
	{
		if (!_departing)
			return;
		_ship.GlobalPosition += _velocity * (float)delta;
		if (_camera.GetViewport().GetVisibleRect().Intersects(ScreenBounds(), true))
			return;

		SetProcess(false);
		_ship.QueueFree();
		_cameraReleased = true;
		DealerGone?.Invoke();
		Say(_lead.Id, PilotBarkCatalog.PilotReaction, () =>
			Say(_lead.Id, PilotBarkCatalog.PilotNeedsWork, Finish));
	}

	private PilotSpeechHost.Anchor? DealerAnchor() =>
		_departing || _stopped ? null : new PilotSpeechHost.Anchor(ScreenBounds(), true, _portrait);

	private Rect2 ScreenBounds()
	{
		var bounds = new Rect2(_camera.UnprojectPosition(_ship.GlobalPosition), Vector2.Zero);
		var hull = _hull.GetAabb();
		var flag = _flag.GetAabb();
		// The flag faces the camera, not the hull's heading.
		var billboard = _camera.GlobalBasis.Orthonormalized().Scaled(_flag.GlobalBasis.Scale.Abs());
		for (var i = 0; i < 8; i++)
		{
			bounds = bounds.Expand(_camera.UnprojectPosition(_hull.ToGlobal(hull.GetEndpoint(i))));
			bounds = bounds.Expand(_camera.UnprojectPosition(_flag.GlobalPosition + billboard * flag.GetEndpoint(i)));
		}
		return bounds;
	}

	private void Abort(string reason)
	{
		GD.PushWarning($"Skipping dealer opening: {reason}");
		_run.TryCollectDealerPayment();
		Finish();
	}

	private void Finish()
	{
		_stopped = true;
		QueueFree();
		Finished?.Invoke();
	}

	public override void _ExitTree()
	{
		_stopped = true;
		_graphics.Dispose();
	}
}
