using Godot;
using GrimSpace.Battle.Presentation.Graphics;

namespace GrimSpace.Battle.Presentation.Replay;

internal static class ReinforcementArrivalPlayback
{
	private const double StaggerSeconds = 0.16;

	public static void Queue<T>(
		Tween sequence, IEnumerable<T> arrivals, Action<T, double> materialize, double speed = 1)
	{
		var order = arrivals.ToArray();
		Random.Shared.Shuffle(order);
		for (var i = 0; i < order.Length; i++)
		{
			if (i > 0)
				sequence.TweenInterval(ReplayTiming.AtSpeed(StaggerSeconds, speed));
			var arrival = order[i];
			sequence.TweenCallback(Callable.From(() => materialize(arrival, speed)));
		}
		sequence.TweenInterval(ReplayTiming.AtSpeed(PixelTeleportEffect.FadeSeconds, speed));
	}
}
