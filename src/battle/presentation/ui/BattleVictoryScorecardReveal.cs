using Godot;
using System.Linq;

namespace GrimSpace.Battle.Presentation.Ui;

internal static class BattleVictoryScorecardReveal
{
	private const float InitialDelaySeconds = 0.4f;
	private const float RowBeatSeconds = 3.5f;
	private const float ExperienceFillSeconds = 2.8f;

	public static Tween Begin(
		Node host,
		AudioStreamPlayer doorLatchPlayer,
		IReadOnlyList<Control> rows,
		Action onComplete,
		Control? revealWithFirstRow = null)
	{
		foreach (var row in rows)
			row.Visible = false;
		if (revealWithFirstRow is not null)
			revealWithFirstRow.Visible = false;

		var tween = host.CreateTween();
		if (rows.Count == 0 && revealWithFirstRow is null)
		{
			tween.TweenCallback(Callable.From(onComplete));
			return tween;
		}

		tween.TweenInterval(InitialDelaySeconds);
		if (rows.Count > 0)
			tween.TweenCallback(Callable.From(() => RevealRow(rows[0], doorLatchPlayer)));
		if (revealWithFirstRow is not null)
			tween.TweenCallback(Callable.From(() => revealWithFirstRow.Visible = true));
		for (var index = 1; index < rows.Count; index++)
		{
			var row = rows[index];
			tween.TweenInterval(RowBeatSeconds);
			tween.TweenCallback(Callable.From(() => RevealRow(row, doorLatchPlayer)));
		}

		tween.TweenCallback(Callable.From(() => WaitForExperienceFills(host, rows, onComplete)));
		return tween;
	}

	private static void WaitForExperienceFills(
		Node host,
		IReadOnlyList<Control> rows,
		Action onComplete)
	{
		var pilotRows = rows.OfType<BattleVictoryPilotRowView>().ToArray();
		if (pilotRows.Length == 0)
		{
			onComplete();
			return;
		}

		var pending = pilotRows.Length;
		void OnRowFillFinished()
		{
			pending--;
			if (pending > 0)
				return;

			foreach (var row in pilotRows)
				row.ExperienceFillFinished -= OnRowFillFinished;
			onComplete();
		}

		foreach (var row in pilotRows)
		{
			if (row.IsExperienceFillIdle)
			{
				pending--;
				continue;
			}

			row.ExperienceFillFinished += OnRowFillFinished;
		}

		if (pending <= 0)
			onComplete();
	}

	private static void RevealRow(Control row, AudioStreamPlayer doorLatchPlayer)
	{
		row.Visible = true;
		doorLatchPlayer.Stop();
		doorLatchPlayer.Play();

		if (row is BattleVictoryPilotRowView pilotRow)
			pilotRow.BeginRowReveal(ExperienceFillSeconds);
	}
}
