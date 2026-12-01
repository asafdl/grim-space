using Godot;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Presentation;
using GrimSpace.Run.Items;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;

namespace GrimSpace.Dev;

public partial class ItemDropPreview : Node3D
{
	private const double IntactSeconds = 1.2;
	private const double DropDelaySeconds = 0.6;
	private const double RestSeconds = 1.0;
	private static readonly CoreSlot[] PreviewCoreSlots =
	[
		new(ECoreKind.Generator),
		new(ECoreKind.Weapon, EAbilityKind.LightningCannon),
		new(ECoreKind.Shield),
	];

	private Camera3D _camera = null!;
	private Label _status = null!;
	private CoreItem[] _cores = [];
	private Node3D _stage = null!;
	private Node3D _ship = null!;
	private CoreDropEffect _dropEffect = null!;
	private double _elapsed;
	private int _iconIndex;
	private bool _destroyed;
	private bool _dropStarted;
	private bool _paused;

	public override void _Ready()
	{
		ProcessMode = ProcessModeEnum.Always;
		_camera = GetNode<Camera3D>("Camera3D");
		_camera.LookAt(Vector3.Zero, Vector3.Up);
		_status = GetNode<Label>("CanvasLayer/StatusLabel");
		_cores = PreviewCoreSlots.Select((slot, index) => CoreItemRoller.RollAtTier(
			$"item-drop-preview-{index}",
			slot.Kind,
			slot.AbilityKind,
			1,
			(ulong)index)).ToArray();
		Restart();
	}

	public override void _UnhandledKeyInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;
		switch (key.Keycode)
		{
			case Key.Space:
				Restart();
				break;
			case Key.Left:
			case Key.Right:
				_iconIndex = (_iconIndex + (key.Keycode == Key.Right ? 1 : _cores.Length - 1)) % _cores.Length;
				Restart();
				break;
			case Key.P:
				_paused = !_paused;
				GetTree().Paused = _paused;
				break;
			default:
				return;
		}
		UpdateStatus();
		GetViewport().SetInputAsHandled();
	}

	public override void _ExitTree()
	{
		if (_paused)
			GetTree().Paused = false;
	}

	public override void _Process(double delta)
	{
		if (_paused)
			return;
		_elapsed += delta;
		var dropStart = IntactSeconds + DropDelaySeconds;
		if (_elapsed >= dropStart + CoreDropEffect.BubbleSeconds
			+ CoreDropEffect.LabelDelaySeconds + CoreDropEffect.LabelSeconds + RestSeconds)
		{
			Restart();
			return;
		}
		if (!_destroyed && _elapsed >= IntactSeconds)
		{
			_destroyed = true;
			_ship.Visible = false;
			OneShotParticles.PlayShipDestruction(
				_stage, Vector3.Zero, 1.1f, boomScale: OneShotParticles.BoomScale / 3f);
		}
		if (!_destroyed)
			_ship.RotateY((float)delta * 0.2f);
		if (!_dropStarted && _elapsed >= dropStart)
		{
			_dropStarted = true;
			_dropEffect.Play(_cores[_iconIndex], _camera);
		}
		UpdateStatus();
	}

	private void Restart()
	{
		if (_stage is not null)
		{
			_stage.Visible = false;
			_stage.QueueFree();
		}
		_elapsed = 0;
		_destroyed = false;
		_dropStarted = false;
		_stage = new Node3D { Name = "PreviewCycle", ProcessMode = ProcessModeEnum.Pausable };
		AddChild(_stage);
		_ship = new Node3D();
		_ship.AddChild(ShipMesh.CreateHull(EType.Fighter));
		_stage.AddChild(_ship);

		_dropEffect = new CoreDropEffect { Name = "ItemDropEffect" };
		_stage.AddChild(_dropEffect);
		UpdateStatus();
	}

	private void UpdateStatus()
	{
		var dropStart = IntactSeconds + DropDelaySeconds;
		var phase = _elapsed < IntactSeconds ? "Enemy alive"
			: _elapsed < dropStart ? "Death animation"
			: _elapsed < dropStart + CoreDropEffect.BubbleSeconds ? "Item bubble"
			: _elapsed < dropStart + CoreDropEffect.BubbleSeconds + CoreDropEffect.PopSeconds ? "Pop + ITEM +1"
			: _elapsed < dropStart + CoreDropEffect.BubbleSeconds
				+ CoreDropEffect.LabelDelaySeconds + CoreDropEffect.LabelSeconds ? "ITEM +1"
			: "Replay shortly";
		_status.Text = $"Item drop VFX prototype - no inventory changes\n"
			+ $"Space: replay  |  Left / Right: item icon  |  P: pause\n"
			+ $"{phase}{(_paused ? " (paused)" : "")}  |  Icon {_iconIndex + 1}/{_cores.Length}";
	}
}
