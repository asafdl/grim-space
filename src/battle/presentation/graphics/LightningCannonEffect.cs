using Godot;

namespace GrimSpace.Battle.Presentation.Graphics;

public partial class LightningCannonEffect : Node3D
{
	internal const string ScenePath = "res://assets/vfx/lightning_cannon.tscn";
	private const float GrowthSeconds = 0.2f;
	private const float HoldSeconds = 0.3f;
	private const float BoltFadeSeconds = 0.2f;
	private const float TextAppearSeconds = 0.16f;
	private const float TextFadeSeconds = 0.2f;
	internal const float StrikeSeconds = GrowthSeconds;
	internal const float ChainHopStrikeSeconds = GrowthSeconds * 0.65f;
	private const float ChainHopCadenceSeconds = 0.05f;
	private const float BeamToFirstChainStrikeFraction = 0.42f;
	private const float LifetimeSeconds = 0.8f;

	internal static float ChainSegmentStartDelay(int segmentIndex)
	{
		if (segmentIndex <= 0)
			return 0f;

		return StrikeSeconds * BeamToFirstChainStrikeFraction
			+ (segmentIndex - 1) * ChainHopCadenceSeconds;
	}

	internal static float ChainSequencePauseSeconds(int segmentCount)
	{
		if (segmentCount <= 0)
			return StrikeSeconds;

		var lastSegment = segmentCount - 1;
		var lastStrike = lastSegment == 0
			? StrikeSeconds
			: ChainHopStrikeSeconds;
		return ChainSegmentStartDelay(lastSegment) + lastStrike;
	}
	[Export]
	public Aabb BoltBounds { get; set; }

	private static PackedScene? _scene;
	private MeshInstance3D _bolts = null!;
	private MeshInstance3D _text = null!;
	private float _elapsed;
	private float _startDelay;
	private float _strikeSeconds = StrikeSeconds;
	private float _lifetimeSeconds = LifetimeSeconds;
	private float _speed = 1f;
	private Vector3 _chargeSoundPosition;
	private Node3D _soundParent = null!;

	public static LightningCannonEffect Fire(
		Node3D parent,
		Vector3 origin,
		Vector3 forward,
		Vector3 dorsal,
		float cellSize,
		float lineLength,
		int pyramidRange,
		float strikeSeconds = StrikeSeconds,
		float lifetimeSeconds = LifetimeSeconds)
	{
		if (cellSize <= 0 || lineLength <= 0f || pyramidRange < 0)
			throw new ArgumentOutOfRangeException(nameof(cellSize), "Cell size and line length must be positive; pyramid range cannot be negative.");

		var fore = forward.Normalized();
		if (fore.LengthSquared() < 0.9f)
			throw new ArgumentException("Forward must be a non-zero direction.", nameof(forward));

		var reach = (lineLength + pyramidRange) * cellSize;
		return SpawnBolt(
			parent,
			origin + fore * (cellSize * 0.25f),
			fore,
			OrthogonalUp(fore, dorsal),
			reach,
			strikeSeconds,
			lifetimeSeconds);
	}

	public static LightningCannonEffect FireAlongPath(
		Node3D parent,
		IReadOnlyList<Vector3> points,
		Vector3 dorsal,
		float cellSize,
		float strikeSeconds = StrikeSeconds,
		float lifetimeSeconds = LifetimeSeconds,
		float startDelay = 0f,
		float speed = 1f)
	{
		ArgumentNullException.ThrowIfNull(points);
		if (points.Count < 2)
			throw new ArgumentException("Lightning path requires at least two points.", nameof(points));
		if (cellSize <= 0)
			throw new ArgumentOutOfRangeException(nameof(cellSize), "Cell size must be positive.");

		var start = points[0];
		var end = points[^1];
		var fore = (end - start).Normalized();
		if (fore.LengthSquared() < 0.9f)
			throw new ArgumentException("Lightning path start and end must differ.", nameof(points));

		var reach = start.DistanceTo(end);
		return SpawnBolt(
			parent,
			start,
			fore,
			OrthogonalUp(fore, dorsal),
			reach,
			strikeSeconds,
			lifetimeSeconds,
			startDelay,
			speed);
	}

	/// <summary>
	/// Prefer ship dorsal as bolt "up"; when a chain hop runs parallel to dorsal, fall back to a world axis.
	/// </summary>
	private static Vector3 OrthogonalUp(Vector3 fore, Vector3 preferredUp)
	{
		var projected = preferredUp - fore * preferredUp.Dot(fore);
		if (projected.LengthSquared() > 1e-6f)
			return projected.Normalized();

		var fallback = Mathf.Abs(fore.Dot(Vector3.Up)) < 0.9f
			? Vector3.Up
			: Vector3.Right;
		return (fallback - fore * fallback.Dot(fore)).Normalized();
	}

	private static LightningCannonEffect SpawnBolt(
		Node3D parent,
		Vector3 origin,
		Vector3 fore,
		Vector3 up,
		float reach,
		float strikeSeconds,
		float lifetimeSeconds,
		float startDelay = 0f,
		float speed = 1f)
	{
		_scene ??= GD.Load<PackedScene>(ScenePath)
			?? throw new InvalidOperationException(
				$"Could not load lightning scene '{ScenePath}'.");
		var effect = _scene.Instantiate<LightningCannonEffect>();
		effect._startDelay = Mathf.Max(0f, startDelay);
		effect._strikeSeconds = strikeSeconds;
		effect._lifetimeSeconds = lifetimeSeconds + effect._startDelay;
		effect._speed = speed;
		effect._chargeSoundPosition = origin;
		effect._soundParent = parent;

		effect.PositionModel(origin, fore, up, reach);
		parent.AddChild(effect);
		return effect;
	}

	private void PositionModel(
		Vector3 origin,
		Vector3 forward,
		Vector3 dorsal,
		float reach)
	{
		if (BoltBounds.Size.X <= 0f)
			throw new InvalidOperationException($"Lightning scene '{ScenePath}' has no bolt bounds.");

		var scale = reach / BoltBounds.Size.X;
		var localForward = -forward;
		var lateral = localForward.Cross(dorsal).Normalized();
		var orientation = new Basis(localForward, dorsal, lateral);
		var anchor = new Vector3(
			BoltBounds.End.X,
			BoltBounds.GetCenter().Y,
			BoltBounds.GetCenter().Z);
		GetNode<Node3D>("Model").Transform = new Transform3D(
			orientation.Scaled(Vector3.One * scale),
			origin - orientation * (anchor * scale));
	}

	public override void _Ready()
	{
		_bolts = GetNode<MeshInstance3D>("Model/LightningBolts");
		_text = GetNode<MeshInstance3D>("Model/ZapText");
		if (_startDelay <= 0f)
			PlayChargeSound();
		else
			GetTree().CreateTimer(_startDelay / _speed).Timeout += PlayChargeSound;
	}

	private void PlayChargeSound() =>
		PresentationSfx.PlayWorldOneShot(
			_soundParent,
			_chargeSoundPosition,
			PresentationSfx.LightningCannonFirePath);

	public override void _Process(double delta)
	{
		_elapsed += (float)delta * _speed;
		if (_elapsed >= _lifetimeSeconds)
		{
			QueueFree();
			return;
		}

		if (_elapsed < _startDelay)
			return;

		var animElapsed = _elapsed - _startDelay;
		var growth = Mathf.Clamp(animElapsed / _strikeSeconds, 0f, 1f);
		var easedGrowth = growth * growth * (3f - 2f * growth);
		var revealCutoff = Mathf.Lerp(
			BoltBounds.End.X,
			BoltBounds.Position.X,
			easedGrowth);
		_bolts.SetInstanceShaderParameter("reveal_cutoff", revealCutoff);

		var boltFadeStart = _startDelay + GrowthSeconds + HoldSeconds;
		var boltAlpha = _elapsed < boltFadeStart
			? 1f
			: 1f - Mathf.Clamp(
				(_elapsed - boltFadeStart) / BoltFadeSeconds,
				0f,
				1f);
		_bolts.Transparency = 1f - boltAlpha;

		var textFadeStart = _lifetimeSeconds - TextFadeSeconds;
		var textAlpha = animElapsed < TextAppearSeconds
			? 0f
			: animElapsed < GrowthSeconds
				? (animElapsed - TextAppearSeconds)
					/ (GrowthSeconds - TextAppearSeconds)
				: _elapsed < textFadeStart
					? 1f
					: 1f - (_elapsed - textFadeStart)
						/ TextFadeSeconds;
		_text.Transparency = 1f - textAlpha;
	}
}
