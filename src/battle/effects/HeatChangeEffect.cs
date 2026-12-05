using GrimSpace.Battle.Actions;
using GrimSpace.Units;
using GrimSpace.Units.Heat;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.Battle.Runtime;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;

namespace GrimSpace.Battle.Effects;

public sealed class HeatChangeEffect : IEffect<BattleWorld, ActorRuntime>
{
	public const int PerApSpent = HeatSpec.DefaultActionPointHeat;
	public const int PerMpSpent = HeatSpec.DefaultManeuverPointHeat;
	public const int PerAbilityUse = HeatSpec.DefaultAbilityHeat;
	public const int OverheatDelayTicks = 1;
	public const int OverdriveDamageBonusPercent = ShipLoadout.BaselineOverdriveDamageBonusPercent;

	private int _previousHeat;
	private bool _previousOverdrive;
	private int _previousPendingRefund;
	private bool _applied;
	private bool _wrotePendingRefund;
	private int _scheduledTick;
	private EnterOverheatAction? _scheduledOverheat;
	private List<(int Tick, EnterOverheatAction Action)>? _cancelledOverheats;
	private readonly decimal _delta;
	private readonly bool _forceToCapacity;
	private readonly EHeatChangeReason _reason;
	private readonly AbilityMount? _mount;
	private readonly int? _pendingHeatRefund;

	public HeatChangeEffect(decimal delta)
		: this(delta, forceToCapacity: false, EHeatChangeReason.None, mount: null, pendingHeatRefund: null) { }

	public HeatChangeEffect(
		decimal delta,
		EHeatChangeReason reason,
		AbilityMount mount,
		int? pendingHeatRefund)
		: this(delta, forceToCapacity: false, reason, mount, pendingHeatRefund) { }

	private HeatChangeEffect(
		decimal delta,
		bool forceToCapacity,
		EHeatChangeReason reason,
		AbilityMount? mount,
		int? pendingHeatRefund)
	{
		if (delta < 0 && delta != decimal.Truncate(delta))
			throw new ArgumentOutOfRangeException(nameof(delta), "Heat reductions must be whole numbers.");
		if (pendingHeatRefund is not null && mount is null)
			throw new ArgumentException("Mount is required when updating pending heat refund.", nameof(mount));
		_delta = delta;
		_forceToCapacity = forceToCapacity;
		_reason = reason;
		_mount = mount;
		_pendingHeatRefund = pendingHeatRefund;
	}

	public static HeatChangeEffect FillToCapacity() =>
		new(0, forceToCapacity: true, EHeatChangeReason.None, mount: null, pendingHeatRefund: null);

	public decimal Delta => _delta;

	public static int RoundAmount(decimal amount) =>
		(int)System.Math.Round(amount, MidpointRounding.AwayFromZero);

	public IReadOnlyList<IRecord> Apply(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		var actor = world.StateOf(actorId);
		_previousHeat = actor.Heat;
		_previousOverdrive = actor.Overdrive;
		_applied = false;
		_wrotePendingRefund = false;
		_scheduledOverheat = null;
		_cancelledOverheats = null;

		if (!actor.HeatProfile.Participates || actor.Overheat || (!_forceToCapacity && _delta == 0))
			return [];

		var appliedDelta = RoundAmount(_delta);
		if (!_forceToCapacity && appliedDelta == 0)
			return [];

		var capacity = actor.HeatProfile.EffectiveCapacity;
		var next = _forceToCapacity ? capacity : actor.Heat + appliedDelta;
		if (next < 0)
			next = 0;
		else if (next > capacity)
			next = capacity;

		actor.Heat = next;
		if (_previousOverdrive && next < capacity)
		{
			actor.Overdrive = false;
			CancelPendingEnterOverheat(world, actorId);
		}
		else if (!_previousOverdrive
			&& (_forceToCapacity || appliedDelta > 0 && _previousHeat < capacity && next >= capacity))
		{
			actor.Overdrive = true;
			_scheduledOverheat = new EnterOverheatAction(actorId);
			_scheduledTick = world.Timeline.Clock.Current + OverheatDelayTicks;
			world.Timeline.Schedule(OverheatDelayTicks, _scheduledOverheat);
		}

		int? pendingAfter = null;
		if (_pendingHeatRefund is { } pending && _mount is { } mount)
		{
			var counters = actor.MountRuntimeFor(mount);
			_previousPendingRefund = counters.PendingHeatRefund;
			counters.PendingHeatRefund = pending;
			pendingAfter = pending;
			_wrotePendingRefund = true;
		}

		_applied = true;
		return
		[
			new Record<HeatChangedFacts>(new HeatChangedFacts(
				actorId,
				actor.Heat,
				actor.Overdrive,
				actor.Overheat,
				_reason,
				_mount,
				actor.Heat - _previousHeat,
				pendingAfter)),
		];
	}

	public void Undo(BattleWorld world, ActorRuntime runtime, string actorId)
	{
		if (!_applied)
			return;

		if (_scheduledOverheat is not null)
		{
			world.Timeline.CancelPending(_scheduledTick, _scheduledOverheat);
			_scheduledOverheat = null;
		}

		if (_cancelledOverheats is not null)
		{
			foreach (var (tick, action) in _cancelledOverheats)
			{
				var delay = tick - world.Timeline.Clock.Current;
				if (delay >= 0)
					world.Timeline.Schedule(delay, action);
			}

			_cancelledOverheats = null;
		}

		var actor = world.StateOf(actorId);
		if (_wrotePendingRefund && _mount is { } mount)
			actor.MountRuntimeFor(mount).PendingHeatRefund = _previousPendingRefund;

		actor.Heat = _previousHeat;
		actor.Overdrive = _previousOverdrive;
		_applied = false;
		_wrotePendingRefund = false;
	}

	private void CancelPendingEnterOverheat(BattleWorld world, string actorId)
	{
		foreach (var (tick, actions) in world.Timeline.ToSnapshot().Pending)
		{
			foreach (var pending in actions)
			{
				if (pending is not EnterOverheatAction enter || enter.ActorId != actorId)
					continue;
				if (!world.Timeline.CancelPending(tick, pending))
					continue;

				_cancelledOverheats ??= [];
				_cancelledOverheats.Add((tick, enter));
			}
		}
	}
}
