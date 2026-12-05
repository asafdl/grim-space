using System.Text;
using GrimSpace.Battle;
using GrimSpace.Battle.ActivationRound;
using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Statuses;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Maneuvering;

namespace GrimSpace.Battle.Presentation;

public static class ActionLog
{
	public sealed record Entry(
		string Title,
		IReadOnlyList<string> Metadata,
		bool IsTurnHeader = false);

	public static Entry TurnHeader(int turnNumber) =>
		new($"TURN {turnNumber}", [], IsTurnHeader: true);

	public static IReadOnlyList<Entry> Format(
		IReadOnlyList<ITimelineEntry> history,
		Func<string, string> displayName)
	{
		var entries = new List<Entry>();
		var i = 0;

		void Emit(string title, params string[] metadata) =>
			entries.Add(new Entry(title, metadata));

		while (i < history.Count)
		{
			var entry = history[i];
			if (ManeuverToken(entry) is not null)
			{
				var actorId = ((IAction)entry).ActorId;
				var steps = 0;
				var route = new List<(string Token, int Count)>();
				while (i < history.Count)
				{
					if (history[i] is IAction next && next.ActorId == actorId
						&& ManeuverToken(next) is { } token)
					{
						if (next is MoveStepAction or VoidBombMoveStepAction)
							steps++;
						if (route.Count > 0 && route[^1].Token == token)
							route[^1] = (token, route[^1].Count + 1);
						else
							route.Add((token, 1));
					}
					else if (!IsOwnMoveRecord(history[i], actorId))
						break;
					i++;
				}

				Emit(
					steps > 0
						? $"Move · {steps} {(steps == 1 ? "step" : "steps")}"
						: "Maneuver",
					displayName(actorId),
					string.Join(" → ", route.Select(part =>
						part.Count == 1 ? part.Token : $"{part.Token} {part.Count}")));
				continue;
			}

			if (TryWeapon(entry, out var actorIdWeapon, out var weapon, out var mount))
			{
				i++;
				var killCredits = new List<ITimelineEntry>();
				var impacts = TakeFollowingImpacts(history, ref i, actorIdWeapon, killCredits);
				var heals = TakeFollowingHeals(history, ref i, actorIdWeapon);
				if (impacts.Count == 0 && heals.Count == 0)
				{
					Emit(
						$"{weapon} · Miss",
						[.. ActorMetadata(displayName(actorIdWeapon), mount)]);
					continue;
				}

				foreach (var impact in impacts)
				{
					Emit(
						$"{weapon} · Hit",
						[.. ActorMetadata(
							$"{displayName(actorIdWeapon)} → {displayName(impact.TargetId)}",
							mount),
							FormatImpactDetail(impact)]);
				}

				foreach (var heal in heals)
				{
					Emit(
						$"{weapon} · Heal",
						[.. ActorMetadata(
							$"{displayName(actorIdWeapon)} → {displayName(heal.TargetId)}",
							mount),
							FormatHealDetail(heal)]);
				}

				foreach (var credit in killCredits)
				{
					if (FormatOne(credit, displayName) is { } formattedCredit)
						entries.Add(formattedCredit);
				}
				continue;
			}

			if (entry is SpawnRepurposedMinerAction deploy)
			{
				var repurposedMinerId = ResolveSpawnedRepurposedMinerId(deploy, history, i);
				Emit(
					"Deploy Repurposed Miner",
					$"{displayName(deploy.ActorId)} → {displayName(repurposedMinerId)}");
				i++;
				continue;
			}

			var formatted = FormatOne(entry, displayName);
			if (formatted is not null)
				entries.Add(formatted);
			i++;
		}

		return entries;
	}

	public static string DisplayName(UnitRegistry units, string id)
	{
		if (!units.TryGet(id, out var unit))
			return id;

		return $"{TeamWord(unit.Team)} {id}";
	}

	private static string TeamWord(ETeam team) =>
		team switch
		{
			ETeam.Player => "player",
			ETeam.Enemy => "enemy",
			_ => team.ToString().ToLowerInvariant(),
		};

	private static bool IsOwnMoveRecord(ITimelineEntry entry, string actorId) =>
		entry is Record<MovedFacts> { Value.ActorId: var moved } && moved == actorId
		|| entry is Record<HeatChangedFacts> { Value.ActorId: var heated } && heated == actorId;

	private static string? ManeuverToken(ITimelineEntry entry) =>
		entry switch
		{
			MoveStepAction a => StepToken(a.Direction),
			VoidBombMoveStepAction a => StepToken(a.Direction),
			HeadingTurnAction a => a.Turn switch
			{
				EHeadingTurn.YawLeft => "yaw L",
				EHeadingTurn.YawRight => "yaw R",
				EHeadingTurn.Yaw180 => "yaw 180",
				EHeadingTurn.PitchUp => "pitch up",
				_ => "pitch down",
			},
			RollAction a => a.Direction == ERollDirection.Clockwise ? "roll CW" : "roll CCW",
			_ => null,
		};

	private static string StepToken(ESpatialOrientation direction) =>
		direction switch
		{
			ESpatialOrientation.Forward => "fwd",
			ESpatialOrientation.Retro => "back",
			ESpatialOrientation.Dorsal => "up",
			ESpatialOrientation.Ventral => "down",
			ESpatialOrientation.Port => "left",
			_ => "right",
		};

	private static bool TryWeapon(
		ITimelineEntry entry,
		out string actorId,
		out string weapon,
		out string? mount)
	{
		switch (entry)
		{
			case StingAction a:
				actorId = a.ActorId;
				weapon = "Sting";
				mount = $"{FormatEnum(a.MountedOn)} mount";
				return true;
			case HighVelocityRodAction a:
				actorId = a.ActorId;
				weapon = "High Velocity Rod";
				mount = $"{FormatEnum(a.MountedOn)} mount";
				return true;
			case ScrapDroneSwarmAction a:
				actorId = a.ActorId;
				weapon = "Scrap Drone Swarm";
				mount = $"{FormatEnum(a.MountedOn)} mount";
				return true;
			case LightningCannonAction a:
				actorId = a.ActorId;
				weapon = "Lightning Cannon";
				mount = null;
				return true;
			case DetonateAction a:
				actorId = a.ActorId;
				weapon = "Detonate";
				mount = null;
				return true;
			default:
				actorId = "";
				weapon = "";
				mount = null;
				return false;
		}
	}

	private static IEnumerable<string> ActorMetadata(string actor, string? mount)
	{
		yield return actor;
		if (mount is not null)
			yield return mount;
	}

	private static List<ImpactFacts> TakeFollowingImpacts(
		IReadOnlyList<ITimelineEntry> history,
		ref int i,
		string sourceId,
		List<ITimelineEntry> killCredits)
	{
		var impacts = new List<ImpactFacts>();
		while (i < history.Count
			&& history[i] is Record<HeatChangedFacts> { Value.ActorId: var heatedActor }
			&& heatedActor == sourceId)
			i++;
		if (i < history.Count
			&& history[i] is Record<AreaDamageFacts> { Value.SourceId: var areaSourceId }
			&& areaSourceId == sourceId)
		{
			i++;
		}

		while (i < history.Count)
		{
			if (history[i] is Record<ImpactFacts> { Value: var impact } && impact.SourceId == sourceId)
				impacts.Add(impact);
			else if (history[i] is Record<ThirstForScrapChangedFacts>
				or Record<HeatChangedFacts> { Value.Reason: EHeatChangeReason.KillRefund })
				killCredits.Add(history[i]);
			else if (history[i] is Record<HeatChangedFacts> { Value.ActorId: var heated }
				&& heated == sourceId)
			{
				// Spend/generation records may interleave with multi-hit impacts; keep scanning.
			}
			else
				break;
			i++;
		}

		return impacts;
	}

	private static List<HealFacts> TakeFollowingHeals(
		IReadOnlyList<ITimelineEntry> history,
		ref int i,
		string sourceId)
	{
		var heals = new List<HealFacts>();
		while (i < history.Count
			&& history[i] is Record<HealFacts> { Value: var heal }
			&& heal.SourceId == sourceId)
		{
			heals.Add(heal);
			i++;
		}

		return heals;
	}

	private static string ResolveSpawnedRepurposedMinerId(
		SpawnRepurposedMinerAction deploy,
		IReadOnlyList<ITimelineEntry> history,
		int index)
	{
		if (deploy.SpawnedUnitId is { } id)
			return id;

		if (index + 1 < history.Count
			&& history[index + 1] is Record<SpawnFacts> { Value: var spawn }
			&& spawn.SourceId == deploy.ActorId
			&& spawn.EntityType == EType.RepurposedMiner)
			return spawn.TargetId;

		return "repurposed-miner";
	}

	private static Entry? FormatOne(ITimelineEntry entry, Func<string, string> displayName) =>
		entry switch
		{
			RoadsWeDontNeedRoadsAction a => new Entry(
				"Roads? We Don't Need Roads",
				[displayName(a.ActorId), $"Jump to {a.Destination}"]),
			Record<HeatChangedFacts> { Value: var refund } when refund.Reason == EHeatChangeReason.KillRefund => new Entry(
				"Heat refund",
				[
					displayName(refund.ActorId),
					$"{FormatEnum(refund.Mount!.Value.Kind)} · +{refund.Delta} heat",
				]),
			VoidBombAction a => new Entry(
				"Launch void bomb",
				[displayName(a.ActorId), $"{FormatEnum(a.MountedOn)} mount"]),
			GoopGunAction a => new Entry(
				"Goop Gun",
				[displayName(a.ActorId), $"{FormatEnum(a.MountedOn)} mount"]),
			HeadingTurnAction a => new Entry(
				$"Turn · {FormatEnum(a.Turn)}",
				[displayName(a.ActorId)]),
			RollAction a => new Entry(
				$"Roll · {FormatEnum(a.Direction)}",
				[displayName(a.ActorId)]),
			Record<ImpactFacts> { Value: var impact } =>
				new Entry(
					$"Impact · {ImpactCauseLabel(impact.Cause)}",
					[
						$"{displayName(impact.SourceId)} → {displayName(impact.TargetId)}",
						FormatImpactDetail(impact),
					]),
			Record<HealFacts> { Value: var heal } =>
				new Entry(
					$"Heal · {ImpactCauseLabel(heal.Cause)}",
					[
						$"{displayName(heal.SourceId)} → {displayName(heal.TargetId)}",
						FormatHealDetail(heal),
					]),
			ProcessActivationRoundAction => null,
			SyncDefensiveManeuversMpUsedAction => null,
			ExpireShieldDynamoGrantsAction => null,
			ClearMarkWeakspotAction => null,
			Record<UnitActivationRoundPhase> => null,
			TurnUpkeepAction => null,
			ExpireTemporaryShieldGrantAction => null,
			ApDeltaAction => null,
			ResetShieldsUpUsedThisTurnAction => null,
			ResetHeatVentsUsedThisTurnAction => null,
			ReleaseShieldBraceAction => null,
			ResetShieldBraceUsedThisTurnAction => null,
			EnterOverheatAction => null,
			ClearOverheatAction => null,
			FuelBurnAction => null,
			Record<SpawnFacts> => null,
			_ => null,
		};

	private static string FormatImpactDetail(ImpactFacts impact)
	{
		var parts = new List<string>(4) { FormatEnum(impact.Face) };
		if (impact.ShieldDamage > 0)
			parts.Add($"{impact.ShieldDamage} shield");
		if (impact.HullDamage > 0)
			parts.Add($"{impact.HullDamage} hull");
		return string.Join(" · ", parts);
	}

	private static string FormatHealDetail(HealFacts heal)
	{
		var parts = new List<string>(4) { FormatEnum(heal.ShieldFace) };
		if (heal.ShieldRestored > 0)
			parts.Add($"{heal.ShieldRestored} shield");
		if (heal.HullRestored > 0)
			parts.Add($"{heal.HullRestored} hull");
		return string.Join(" · ", parts);
	}

	private static string ImpactCauseLabel(EImpactCause cause) =>
		cause switch
		{
			EImpactCause.ScrapDroneSwarmBurst => "Scrap Drone Swarm",
			EImpactCause.RamImpact => "Ram",
			_ => FormatEnum(cause),
		};

	private static string FormatEnum<T>(T value) where T : struct, Enum
	{
		var text = value.ToString();
		var result = new StringBuilder(text.Length + 4);
		for (var i = 0; i < text.Length; i++)
		{
			var current = text[i];
			if (i > 0 && char.IsUpper(current) && char.IsLower(text[i - 1]))
				result.Append(' ');
			result.Append(char.ToLowerInvariant(current));
		}

		return result.ToString();
	}
}
