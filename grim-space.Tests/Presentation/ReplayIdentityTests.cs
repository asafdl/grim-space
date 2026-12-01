using GrimSpace.Battle.Actions;
using GrimSpace.Battle.Ids;
using GrimSpace.Battle.Effects;
using GrimSpace.Battle.Presentation;
using GrimSpace.Battle.Presentation.Graphics;
using GrimSpace.Battle.Presentation.Replay;
using GrimSpace.Battle.Spatial;
using GrimSpace.Battle.Units;
using GrimSpace.Battle.World;
using GrimSpace.Core.Actions;
using GrimSpace.Math.Grid;
using GrimSpace.Units;
using GrimSpace.Units.Enums;
using GrimSpace.Units.Loadouts.Abilities;
using System.Numerics;

namespace GrimSpace.Tests.Presentation;

[BattleTestSuite]
public sealed class ReplayIdentityTests
{
	[Theory]
	[InlineData(0.5, 1.9)]
	[InlineData(1.0, 0.95)]
	public void RamPlaybackDurationTracksItsAnimationSpeed(double speed, double expected)
	{
		const double ramDurationSeconds = 0.6 + 0.25 + 0.1;
		Assert.Equal(expected, ReplayTiming.AtSpeed(ramDurationSeconds, speed), 6);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-1)]
	public void ReplaySpeedMustBePositive(double speed)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => ReplayTiming.AtSpeed(1, speed));
	}

	[Theory]
	[InlineData(ESpatialOrientation.Forward)]
	[InlineData(ESpatialOrientation.Retro)]
	[InlineData(ESpatialOrientation.Port)]
	[InlineData(ESpatialOrientation.Starboard)]
	[InlineData(ESpatialOrientation.Dorsal)]
	[InlineData(ESpatialOrientation.Ventral)]
	public void InstantShotRecoilUsesTheInstalledMount(ESpatialOrientation mount)
	{
		IAction[] shots =
		[
			new StingAction("source", mount),
			new HighVelocityRodAction("source", mount),
			new LightningCannonAction("source", mount),
		];
		foreach (var shot in shots)
			Assert.Equal(mount, ReplayClipContext.ShotRecoilMount(shot));
	}

	[Fact]
	public void RecoilExcludesGoopAndLaunchedUnits()
	{
		IAction[] actions =
		[
			new GoopGunAction("source", ESpatialOrientation.Forward, "goop"),
			new ScrapDroneSwarmAction("source", ESpatialOrientation.Starboard),
			new VoidBombAction("source", ESpatialOrientation.Retro, "bomb"),
		];
		foreach (var action in actions)
			Assert.Null(ReplayClipContext.ShotRecoilMount(action));
	}

	[Theory]
	[InlineData(ESpatialOrientation.Forward)]
	[InlineData(ESpatialOrientation.Retro)]
	[InlineData(ESpatialOrientation.Port)]
	[InlineData(ESpatialOrientation.Starboard)]
	[InlineData(ESpatialOrientation.Dorsal)]
	[InlineData(ESpatialOrientation.Ventral)]
	public void BrakingFramePointsRetroIntoRecoilEvenForARolledShip(ESpatialOrientation mount)
	{
		var original = new BodyFrame(Coord.Zero, new Coord(1, 0, 0),
			new Coord(0, 0, -1), Coord.Zero - Coord.Up);
		var braking = UnitFaceLocalGeometry.BrakingFrame(mount);
		Coord ToWorld(Coord local) =>
			original.Starboard * local.X + original.Dorsal * local.Y + original.Fore * local.Z;

		Assert.Equal(Coord.Zero - original.Step(mount), ToWorld(Coord.Zero - braking.Fore));
		Assert.Equal(1, Coord.Dot(braking.Fore, braking.Fore));
		Assert.Equal(1, Coord.Dot(braking.Dorsal, braking.Dorsal));
		Assert.Equal(1, Coord.Dot(braking.Starboard, braking.Starboard));
		Assert.Equal(0, Coord.Dot(braking.Fore, braking.Dorsal));
		Assert.Equal(Coord.Cross(braking.Dorsal, braking.Fore), braking.Starboard);
		if (mount is ESpatialOrientation.Dorsal or ESpatialOrientation.Ventral)
			Assert.Equal(mount == ESpatialOrientation.Dorsal ? Coord.Zero - original.Fore : original.Fore,
				ToWorld(braking.Dorsal));
		else
			Assert.Equal(original.Dorsal, ToWorld(braking.Dorsal));
	}

	[Theory]
	[InlineData(0.05, 1, 0.25)]
	[InlineData(0.05, 1.6, 0.25)]
	[InlineData(0.30, 1, 0)]
	[InlineData(0.80, 1.6, 0)]
	public void ShotRecoveryCompletesOneFiringBeatWithoutAddingToLongWeaponAnimations(
		double elapsed, double pace, double expected)
	{
		var shot = new StingAction("source", ESpatialOrientation.Forward);
		var impact = new ImpactFacts("source", "target", EImpactCause.Sting,
			ESpatialOrientation.Forward, 1, 0, 10, 10);

		Assert.Equal(expected, ReplayTiming.ImpactPause(impact, shot, elapsed, pace), 6);
		Assert.Equal(expected, ReplayTiming.RemainingFiringBeat(elapsed), 6);
	}

	[Fact]
	public void FiringRecoveryPreservesLethalAndUnrelatedImpactPauses()
	{
		var shot = new StingAction("source", ESpatialOrientation.Forward);
		var impact = new ImpactFacts("source", "target", EImpactCause.Sting,
			ESpatialOrientation.Forward, 0, 10, 0, 10);
		const double pace = 1.6;

		Assert.Equal((ReplayTiming.ImpactPauseSeconds + ReplayTiming.DeathExplosionSeconds) * pace,
			ReplayTiming.ImpactPause(impact, shot, 0.05, pace), 6);
		var hazard = impact with { Cause = EImpactCause.RamImpact, HullDamage = 1 };
		Assert.Equal(ReplayTiming.ImpactPauseSeconds * pace,
			ReplayTiming.ImpactPause(hazard, shot, 0.05, pace), 6);
		var otherSource = hazard with { Cause = EImpactCause.Sting, SourceId = "other" };
		Assert.Equal(ReplayTiming.ImpactPauseSeconds * pace,
			ReplayTiming.ImpactPause(otherSource, shot, 0.05, pace), 6);
	}

	[Theory]
	[InlineData(0, false, 0, false)]
	[InlineData(0, true, 0, false)]
	[InlineData(1, false, 0, false)]
	[InlineData(1, true, 0, true)]
	[InlineData(2, false, 0, true)]
	[InlineData(2, false, 1, true)]
	[InlineData(2, true, 2, false)]
	[InlineData(3, false, 2, false)]
	public void FullReplayTransitionRequiresEnemySequenceAndAvailableRoundBudget(
		int enemyCount,
		bool completesRound,
		int fullTransitionsUsed,
		bool expected)
	{
		var participants = new Dictionary<string, ETeam> { ["player"] = ETeam.Player };
		var activations = new List<string> { "player", BattleActorIds.Rules };
		for (var index = 0; index < enemyCount; index++)
		{
			var id = $"enemy-{index}";
			participants.Add(id, ETeam.Enemy);
			activations.Add(id);
		}

		Assert.Equal(expected, ReplayActorPhase.ShouldUseFullTransition(
			activations, participants, completesRound, fullTransitionsUsed));
	}

	[Theory]
	[InlineData(50, 0, false)]
	[InlineData(50, 49, false)]
	[InlineData(50, 50, true)]
	[InlineData(50, 100, true)]
	[InlineData(0, 0, false)]
	[InlineData(0, 100, false)]
	public void ImpactLethalityRequiresPositiveHullToBeDepleted(int hullBefore, int hullDamage, bool lethal)
	{
		var impact = new ImpactFacts(
			"source", "target", default, default, 0, hullDamage, 0, hullBefore);

		Assert.Equal(lethal, impact.IsLethal);
	}

	[Fact]
	public void Classify_PlayerActor_ReturnsPlayerPhase()
	{
		var participants = new Dictionary<string, ETeam> { ["fighter-a"] = ETeam.Player };

		Assert.Equal(EReplayPlaybackPhase.Player, ReplayActorPhase.Classify("fighter-a", participants));
	}

	[Fact]
	public void Classify_EnemyActors_ReturnsEnemyPhase()
	{
		var participants = new Dictionary<string, ETeam>
		{
			["carrier-a"] = ETeam.Enemy,
			["repurposed-miner-b"] = ETeam.Enemy,
		};

		Assert.Equal(EReplayPlaybackPhase.Enemy, ReplayActorPhase.Classify("carrier-a", participants));
		Assert.Equal(EReplayPlaybackPhase.Enemy, ReplayActorPhase.Classify("repurposed-miner-b", participants));
	}

	[Fact]
	public void Classify_RulesActor_ReturnsSystemPhase()
	{
		Assert.Equal(
			EReplayPlaybackPhase.System,
			ReplayActorPhase.Classify(BattleActorIds.Rules, new Dictionary<string, ETeam>()));
	}

	[Fact]
	public void Classify_TerrainActor_ReturnsSystemPhase()
	{
		Assert.Equal(
			EReplayPlaybackPhase.System,
			ReplayActorPhase.Classify(BattleActorIds.Terrain, new Dictionary<string, ETeam>()));
	}

	[Fact]
	public void Classify_UnknownActor_Throws()
	{
		Assert.Throws<KeyNotFoundException>(
			() => ReplayActorPhase.Classify("missing", new Dictionary<string, ETeam>()));
	}

	[Fact]
	public void EnemyOverviewActors_IncludePlayersAndOnlyTheUpcomingEnemySequence()
	{
		var participants = new Dictionary<string, ETeam>
		{
			["player-a"] = ETeam.Player,
			["player-b"] = ETeam.Player,
			["enemy-a"] = ETeam.Enemy,
			["enemy-b"] = ETeam.Enemy,
			["enemy-later"] = ETeam.Enemy,
		};
		string[] order = ["player-a", "player-b", "enemy-a", "enemy-b", "player-a", "enemy-later"];

		var actors = ReplayActorPhase.EnemyOverviewActors(order, 2, "enemy-a", participants);

		Assert.Equal(["player-a", "player-b", "enemy-a", "enemy-b"], actors);
	}

	[Fact]
	public void EnemyOverviewActorsForReplay_SkipsOverviewForPlayerOnlyReplay()
	{
		var participants = new Dictionary<string, ETeam>
		{
			["player"] = ETeam.Player,
			["enemy"] = ETeam.Enemy,
		};

		Assert.Empty(ReplayActorPhase.EnemyOverviewActorsForReplay(["player"], participants));
	}

	[Fact]
	public void EnemyOverviewActorsForReplay_FramesTheFirstEnemySequence()
	{
		var participants = new Dictionary<string, ETeam>
		{
			["player"] = ETeam.Player,
			["enemy-a"] = ETeam.Enemy,
			["enemy-b"] = ETeam.Enemy,
			["enemy-later"] = ETeam.Enemy,
		};

		var actors = ReplayActorPhase.EnemyOverviewActorsForReplay(
			["player", "enemy-a", "enemy-b", "player", "enemy-later"], participants);

		Assert.Equal(["player", "enemy-a", "enemy-b"], actors);
	}

	[Fact]
	public void ImpactInterestUsesTargetWhenSourceIsNotAUnit()
	{
		var target = State.FromShipInstance(
			ShipInstance.FromCatalog("fighter-a", EType.Fighter),
			new Coord(2, 3, 4));
		var replayState = new ReplayState(new Dictionary<string, State>
		{
			[target.Id] = target,
		});
		var impact = new ImpactFacts(
			SourceId: "terrain",
			TargetId: target.Id,
			Cause: EImpactCause.ScrapDroneSwarmBurst,
			Face: ESpatialOrientation.Forward,
			ShieldDamage: 1,
			HullDamage: 0,
			ShieldBefore: target.CurrentShieldPoints[ESpatialOrientation.Forward],
			HullBefore: target.CurrentHullPoints);

		var points = TurnReplayPlayer.UnitInterestPoints(replayState, impact.SourceId, impact.TargetId);

		Assert.Equal([WorldMapping.ToWorld(target.Position)], points);
	}

	[Fact]
	public void HealingInterestIncludesHealerAndAlly()
	{
		var healer = State.FromShipInstance(
			ShipInstance.FromCatalog("healer", EType.Fighter),
			new Coord(2, 3, 4));
		var ally = State.FromShipInstance(
			ShipInstance.FromCatalog("ally", EType.Fighter),
			new Coord(3, 3, 4));
		var replayState = new ReplayState(new Dictionary<string, State>
		{
			[healer.Id] = healer,
			[ally.Id] = ally,
		});
		var heal = new HealFacts(
			healer.Id, ally.Id, EImpactCause.ScrapDroneSwarmBurst,
			ESpatialOrientation.Forward, 100, 0);

		var points = TurnReplayPlayer.UnitInterestPoints(replayState, heal.SourceId, heal.TargetId);

		Assert.Equal(
			[WorldMapping.ToWorld(healer.Position), WorldMapping.ToWorld(ally.Position)],
			points);
	}

	[Fact]
	public void ApplyHealRestoresRecordedShieldAndHullWithoutChangingSourceState()
	{
		var ally = State.FromShipInstance(
			ShipInstance.FromCatalog("ally", EType.Fighter),
			Coord.Zero);
		ally.CurrentShieldPoints[ESpatialOrientation.Forward] -= 100;
		ally.CurrentHullPoints -= 100;
		var replayState = new ReplayState(new Dictionary<string, State>
		{
			[ally.Id] = ally,
		});
		var heal = new HealFacts(
			"healer", ally.Id, EImpactCause.ScrapDroneSwarmBurst,
			ESpatialOrientation.Forward, 100, 100);

		replayState.ApplyHeal(heal);

		var restored = replayState.StateOf(ally.Id);
		Assert.Equal(ally.CurrentShieldPoints[ESpatialOrientation.Forward] + 100,
			restored.CurrentShieldPoints[ESpatialOrientation.Forward]);
		Assert.Equal(ally.CurrentHullPoints + 100, restored.CurrentHullPoints);
	}

	[Fact]
	public void ImpactTotalDamageIncludesShieldAndHull()
	{
		var impact = new ImpactFacts(
			SourceId: "enemy",
			TargetId: "fighter-a",
			Cause: EImpactCause.LightningCannonBurst,
			Face: ESpatialOrientation.Forward,
			ShieldDamage: 2,
			HullDamage: 1,
			ShieldBefore: 2,
			HullBefore: 10);

		Assert.Equal(3, impact.TotalDamage);
	}

	[Fact]
	public void ApplyMoveUsesQueuedBodyRelativeDirection()
	{
		var state = State.FromShipInstance(
			ShipInstance.FromCatalog("fighter-a", EType.Fighter),
			new Coord(2, 3, 4));
		var replayState = new ReplayState(new Dictionary<string, State>
		{
			[state.Id] = state,
		});

		replayState.ApplyMove(new MoveStepAction(state.Id, ESpatialOrientation.Port));

		Assert.Equal(new Coord(1, 3, 4), replayState.StateOf(state.Id).Position);
	}

	[Fact]
	public void MovementLookaheadCrossesOwnMoveAndHeatRecordsButStopsAtImpact()
	{
		const string actor = "fighter";
		var up = new MoveStepAction(actor, ESpatialOrientation.Dorsal);
		var down = new MoveStepAction(actor, ESpatialOrientation.Ventral);
		ITimelineEntry[] entries =
		[
			new Record<HeatChangedFacts>(new(actor, 10, false, false)),
			new Record<MovedFacts>(new(actor, Coord.Zero, Coord.Forward)),
			up,
			new Record<MovedFacts>(new(actor, Coord.Forward, Coord.Forward + Coord.Up)),
			down,
			new Record<ImpactFacts>(new(actor, "target", default, default, 0, 1, 0, 10)),
			new MoveStepAction(actor),
		];

		Assert.Equal([up, down], ReplayClipContext.FollowingMovementActions(entries, actor));
		Assert.Empty(ReplayClipContext.FollowingMovementActions(
			[new Record<MovedFacts>(new("other", Coord.Zero, Coord.Forward)), up], actor));
		Assert.Empty(ReplayClipContext.FollowingMovementActions(
			[new MoveStepAction("other"), up], actor));
	}

	[Fact]
	public void SelfCastAbilitiesKeepMovementFlowingButAttacksDoNot()
	{
		var state = State.FromShipInstance(ShipInstance.FromCatalog("fighter", EType.Fighter), Coord.Zero);
		var context = new ReplayClipContext(
			new ReplayState(new Dictionary<string, State> { [state.Id] = state }),
			new Dictionary<string, UnitView>(), null!, _ => default,
			new Dictionary<string, State>(), (_, _) => { }, _ => { });
		var next = new MoveStepAction(state.Id);

		context.FollowingActions = ReplayClipContext.FollowingMovementActions(
		[
			new HeatVentsAction(state.Id),
			new Record<ShieldsChangedFacts>(ShieldsChangedFacts.Capture(state)),
			new Record<HeatChangedFacts>(new(state.Id, 0, false, false)),
			new OverchargeEnginesAction(state.Id),
			next,
		], state.Id);
		Assert.True(context.ContinuesMoving(state.Id));
		Assert.Equal(state.Position + state.Fore, context.NextMoveState(state.Id)?.Position);

		context.FollowingActions = [new StingAction(state.Id, ESpatialOrientation.Retro), next];
		Assert.False(context.ContinuesMoving(state.Id));
		Assert.Null(context.NextMoveState(state.Id));
	}

	[Theory]
	[InlineData(ESpatialOrientation.Dorsal, ESpatialOrientation.Ventral, true)]
	[InlineData(ESpatialOrientation.Ventral, ESpatialOrientation.Dorsal, true)]
	[InlineData(ESpatialOrientation.Dorsal, ESpatialOrientation.Dorsal, false)]
	[InlineData(ESpatialOrientation.Port, ESpatialOrientation.Starboard, false)]
	public void ReversalArchRequiresOppositeVerticalMovesBetweenForwardMoves(
		ESpatialOrientation first, ESpatialOrientation second, bool expected)
	{
		var state = State.FromShipInstance(
			ShipInstance.FromCatalog("fighter", EType.Fighter), new Coord(2, 3, 4));
		var move = new MoveStepAction(state.Id);
		IAction[] following =
		[
			new MoveStepAction(state.Id, first),
			new MoveStepAction(state.Id, second),
			new MoveStepAction(state.Id),
		];

		var peak = ReplayClipContext.ReversalPeak(state, move, following);

		Assert.Equal(expected, peak.HasValue);
		if (expected)
			Assert.Equal(state.Position + (first == ESpatialOrientation.Dorsal ? state.Dorsal : -state.Dorsal), peak);
		Assert.Null(ReplayClipContext.ReversalPeak(state, move, following[..2]));
		Assert.Null(ReplayClipContext.ReversalPeak(state,
			new MoveStepAction(state.Id, ESpatialOrientation.Port), following));
	}

	[Fact]
	public void RoundedReplayArchKeepsEndpointsAndRoundsThePeak()
	{
		Vector3[] points = [new(0, 0, 0), new(1, 0, 0), new(2, 2, 0), new(3, 0, 0), new(4, 0, 0)];

		Assert.Equal(points[0], ReplayPathSampling.SampleRoundedPath(points, 0f, 0.25f));
		Assert.Equal(points[^1], ReplayPathSampling.SampleRoundedPath(points, 4f, 0.25f));
		Assert.Equal(new Vector3(2f, 1.75f, 0f), ReplayPathSampling.SampleRoundedPath(points, 2f, 0.25f));
		foreach (var bend in new[] { 0.75f, 1.25f, 1.75f, 2.25f, 2.75f, 3.25f })
		{
			var before = ReplayPathSampling.SampleRoundedPath(points, bend - 0.0001f, 0.25f);
			var after = ReplayPathSampling.SampleRoundedPath(points, bend + 0.0001f, 0.25f);
			Assert.InRange(Vector3.Distance(before, after), 0f, 0.001f);
		}
	}

	[Fact]
	public void StingReplayConsumesMountUseWithoutChangingSourceState()
	{
		var state = State.FromShipInstance(ShipInstance.FromCatalog("buzz", EType.Buzz), Coord.Zero);
		var replay = new ReplayState(new Dictionary<string, State> { [state.Id] = state });
		var context = new ReplayClipContext(
			replay, new Dictionary<string, UnitView>(),
			null!, _ => default, new Dictionary<string, State>(), (_, _) => { }, _ => { })
		{
			FollowingRecords =
			[
				new Record<AreaDamageFacts>(new AreaDamageFacts(
					state.Id, EImpactCause.Sting, state.Position, new HashSet<Coord>())),
			],
		};
		var mount = new AbilityMount(EAbilityKind.Sting, ESpatialOrientation.Retro);

		Assert.True(ReplayClipRegistry.Default.TryPlay(new StingAction(state.Id, ESpatialOrientation.Retro), context, out var playback));
		Assert.Equal(ClipPlayback.Instant, playback);
		Assert.Equal(0, replay.StateOf(state.Id).UsesRemaining(mount));
		Assert.Equal(1, state.UsesRemaining(mount));
	}
}
