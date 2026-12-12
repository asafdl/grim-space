using GrimSpace.Core.Actions;
using GrimSpace.Core.Ids;
using GrimSpace.Math;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Areas;
using GrimSpace.World.StarSystem.Contracts.Encounter;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Effects;
using GrimSpace.World.StarSystem.Encounter;
using GrimSpace.World.StarSystem.Resources;
using GrimSpace.World.StarSystem.Landmarks;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;
using FleetType = GrimSpace.World.StarSystem.Units.EType;

namespace GrimSpace.World.StarSystem.Contracts;

public static class ContractFactory
{
	private const int HuntPatrolRadius = 24;

	public static Contract Create(StarMap map, EContractKind kind, ContractCreateArgs args)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(args);

		var contract = Build(map, TypedIdGenerator.NextId("contract"), kind, args);
		if (!map.ContractRegistry.TryAdd(contract))
			throw new InvalidOperationException($"Failed to add contract '{contract.Id}'.");
		return contract;
	}

	public static Contract Build(StarMap map, string contractId, EContractKind kind, ContractCreateArgs args)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentException.ThrowIfNullOrEmpty(contractId);
		ArgumentNullException.ThrowIfNull(args);

		return kind switch
		{
			EContractKind.Hunt => args switch
			{
				HuntCreateArgs huntArgs => BuildHunt(map, contractId, huntArgs),
				_ => throw Mismatch(kind, args),
			},
			EContractKind.Delivery => args switch
			{
				DeliveryCreateArgs deliveryArgs => BuildDelivery(map, contractId, deliveryArgs),
				_ => throw Mismatch(kind, args),
			},
			EContractKind.Wreckage => args switch
			{
				WreckageCreateArgs wreckageArgs => BuildWreckage(map, contractId, wreckageArgs),
				_ => throw Mismatch(kind, args),
			},
			EContractKind.Lead => args switch
			{
				LeadCreateArgs leadArgs => BuildLead(map, contractId, leadArgs),
				_ => throw Mismatch(kind, args),
			},
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
		};
	}

	private static ArgumentException Mismatch(EContractKind kind, ContractCreateArgs args) =>
		new($"Contract kind '{kind}' requires matching create args, but received '{args.GetType().Name}'.", nameof(args));

	private static Contract BuildHunt(StarMap map, string contractId, HuntCreateArgs args)
	{
		if (TryBuildHunt(map, contractId, args, out var contract))
			return contract;

		throw new InvalidOperationException(
			$"Could not pick a hunt search area for map seed {map.Seed}.");
	}

	public static bool TryBuildHunt(
		StarMap map,
		string contractId,
		HuntCreateArgs args,
		out Contract contract)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentException.ThrowIfNullOrEmpty(contractId);
		ArgumentNullException.ThrowIfNull(args);
		ArgumentNullException.ThrowIfNull(args.SearchAreaPicker);

		var faction = ResolveOppositionFaction(map, contractId);
		var fleetType = ResolveFleetType(faction);
		if (!TryCreateHuntObjective(
			map,
			contractId,
			args.SearchAreaPicker,
			args.Danger,
			fleetType,
			faction,
			out var objective))
		{
			contract = null!;
			return false;
		}

		contract = new Contract(
			contractId,
			objective,
			args.Danger,
			map.ControllingFaction,
			ResolvePayment(map.Seed, contractId, EContractKind.Hunt, args.Danger),
			args.Narrative,
			args.IsStoryObjective);
		return true;
	}

	internal static HuntObjective CreateHuntObjective(
		StarMap map,
		string contractId,
		AreaPickerArgs searchAreaPicker,
		EDangerLevel danger,
		FleetType fleetType,
		EFaction faction,
		IReadOnlyList<(GrimSpace.Units.Enums.EType Chassis, GrimSpace.Units.Enums.EShipGearTier GearTier)>? members = null)
	{
		if (TryCreateHuntObjective(
			map,
			contractId,
			searchAreaPicker,
			danger,
			fleetType,
			faction,
			out var objective,
			members))
			return objective;

		throw new InvalidOperationException(
			$"Could not pick a hunt search area for map seed {map.Seed}.");
	}

	private static bool TryCreateHuntObjective(
		StarMap map,
		string contractId,
		AreaPickerArgs searchAreaPicker,
		EDangerLevel danger,
		FleetType fleetType,
		EFaction faction,
		out HuntObjective objective,
		IReadOnlyList<(GrimSpace.Units.Enums.EType Chassis, GrimSpace.Units.Enums.EShipGearTier GearTier)>? members = null)
	{
		var groupId = SpawnGroupIdFor(contractId);
		var spawnSeeds = CreateSpawnSeeds(map.Seed, contractId, groupId, 1);
		if (!AreaPicker.TryPickWithFallback(map, searchAreaPicker, spawnSeeds, out var searchArea))
		{
			objective = null!;
			return false;
		}

		var spawnSeed = unchecked((int)StableSeedMixer.From(map.Seed).Add(contractId).Add(groupId).Value);
		members ??= EncounterBudgetRoller.Roll(
			map.Seed, contractId, "hunt-encounter", danger, map.DifficultyMultiplier);
		var spawnSpec = new FleetSpawnSpec(
			fleetType,
			faction,
			spawnSeed,
			members,
			HuntPatrolRadius);
		objective = new HuntObjective(
		[
			new SpawnEncounterGroup(groupId, searchArea, 1, spawnSpec),
		]);
		return true;
	}

	private static Contract BuildDelivery(StarMap map, string contractId, DeliveryCreateArgs args)
	{
		var config = args.Generation ?? DeliveryGenerationConfig.Default;
		var (pickupPoiId, route) = ResolveDelivery(map, args, contractId);
		var objective = new DeliveryObjective(pickupPoiId, route, config);

		return new Contract(
			contractId,
			objective,
			args.Danger,
			map.ControllingFaction,
			ResolvePayment(
				map.Seed,
				contractId,
				EContractKind.Delivery,
				args.Danger),
			args.Narrative,
			args.IsStoryObjective);
	}

	private static (string PickupPoiId, DeliveryRoute Route) ResolveDelivery(
		StarMap map,
		DeliveryCreateArgs args,
		string contractId)
	{
		var hasOverride = args.DropoffPoiId is not null
			|| args.DropoffFacilityId is not null
			|| args.DropoffOperatorName is not null;
		if (!hasOverride)
		{
			var legCount = args.Generation?.FacilityLegCount ?? 1;
			var legs = new List<DeliveryLeg>(legCount);
			var excludedPoiIds = new HashSet<string>(StringComparer.Ordinal);
			if (!string.IsNullOrEmpty(args.PickupPoiId))
				excludedPoiIds.Add(args.PickupPoiId);

			for (var legIndex = 0; legIndex < legCount; legIndex++)
			{
				if (legIndex < legCount - 1
					&& ShouldGenerateSpaceMeeting(
						map,
						contractId,
						legIndex,
						args.Generation?.SpaceMeetingChance ?? DeliveryGenerationConfig.DefaultSpaceMeetingChance)
					&& TryPickSpaceMeeting(map, contractId, legIndex, out var meeting))
				{
					legs.Add(meeting);
					continue;
				}

				var dropoff = DeliveryDropoffPicker.Pick(
					map,
					contractId,
					$"delivery-route-leg-{legIndex}",
					excludedPoiIds);
				legs.Add(new FacilityDeliveryLeg(
					dropoff.PoiId,
					dropoff.FacilityId,
					dropoff.OperatorName));
				excludedPoiIds.Add(dropoff.PoiId);
			}

			var route = new DeliveryRoute(legs);
			var pickupPoiId = !string.IsNullOrEmpty(args.PickupPoiId)
				? args.PickupPoiId
				: PickDeliveryPickupPoiId(map, contractId, excludedPoiIds);
			return (pickupPoiId, route);
		}

		if (args.Generation?.FacilityLegCount > 1)
			throw new ArgumentException(
				"Delivery dropoff overrides support only a single facility leg.",
				nameof(args));

		if (string.IsNullOrEmpty(args.DropoffPoiId)
			|| string.IsNullOrEmpty(args.DropoffFacilityId)
			|| string.IsNullOrEmpty(args.DropoffOperatorName))
			throw new ArgumentException(
				"Delivery dropoff override requires PoiId, FacilityId, and OperatorName.",
				nameof(args));

		var overrideRoute = new DeliveryRoute(
			[new FacilityDeliveryLeg(
				args.DropoffPoiId,
				args.DropoffFacilityId,
				args.DropoffOperatorName)]);
		return (args.PickupPoiId!, overrideRoute);
	}

	private static string PickDeliveryPickupPoiId(
		StarMap map,
		string contractId,
		IReadOnlySet<string> excludedPoiIds)
	{
		var candidates = map.PointsOfInterest
			.Where(poi => poi.HasDock && poi.Facilities.Count > 0)
			.Where(poi => !excludedPoiIds.Contains(poi.Id))
			.Select(poi => poi.Id)
			.Order(StringComparer.Ordinal)
			.ToArray();
		if (candidates.Length == 0)
			throw new InvalidOperationException(
				$"No delivery pickup candidates for map seed {map.Seed} with {excludedPoiIds.Count} excluded POI(s).");

		var random = new StableRandom(
			StableSeedMixer.From(map.Seed).Add("delivery-pickup").Add(contractId).Value);
		return candidates[(int)(random.NextDouble() * candidates.Length)];
	}

	private static bool ShouldGenerateSpaceMeeting(
		StarMap map,
		string contractId,
		int legIndex,
		double chance)
	{
		var random = new StableRandom(
			StableSeedMixer.From(map.Seed)
				.Add(contractId)
				.Add("delivery-space-meeting-roll")
				.Add(legIndex)
				.Value);
		return random.NextDouble() < chance;
	}

	private static bool TryPickSpaceMeeting(
		StarMap map,
		string contractId,
		int legIndex,
		out SpaceMeetingDeliveryLeg meeting)
	{
		var meetingId = $"{contractId}.meeting.{legIndex}";
		var pickerArgs = new AreaPickerArgs(
			MapLandmarkQueries.AllIds(map),
			DeterministicPickMix: (long)StableSeedMixer.From(map.Seed)
				.Add(meetingId)
				.Add("area")
				.Value);
		var seeds = CreateSpawnSeeds(map.Seed, contractId, meetingId, 1);
		if (!AreaPicker.TryPickWithFallback(map, pickerArgs, seeds, out var area))
		{
			meeting = null!;
			return false;
		}

		meeting = new SpaceMeetingDeliveryLeg(
			meetingId,
			"Delivery contact",
			area);
		return true;
	}

	public static bool TryBuildWreckage(
		StarMap map,
		string contractId,
		WreckageCreateArgs args,
		out Contract contract)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentException.ThrowIfNullOrEmpty(contractId);
		ArgumentNullException.ThrowIfNull(args);
		contract = null!;

		ArgumentNullException.ThrowIfNull(args.SearchAreaPicker);
		var wreckageId = WreckageIdFor(contractId);
		var spawnSeeds = CreateSpawnSeeds(map.Seed, contractId, wreckageId, 1);
		if (args.SearchAreaPicker.LandmarkCandidateIds.Count < 1
			|| !AreaPicker.TryPickWithFallback(map, args.SearchAreaPicker, spawnSeeds, out var searchArea))
			return false;

		var outcome = RollWreckageOutcome(map, contractId, args);
		var objective = new WreckageObjective(wreckageId, searchArea, outcome);
		contract = new Contract(
			contractId,
			objective,
			args.Danger,
			map.ControllingFaction,
			ResolvePayment(map.Seed, contractId, EContractKind.Wreckage, args.Danger),
			args.Narrative,
			args.IsStoryObjective);
		return true;
	}

	private static Contract BuildWreckage(StarMap map, string contractId, WreckageCreateArgs args)
	{
		if (!TryBuildWreckage(map, contractId, args, out var contract))
		{
			throw new InvalidOperationException(
				$"Could not build wreckage contract for map seed {map.Seed}.");
		}

		return contract;
	}

	private static Contract BuildLead(StarMap map, string contractId, LeadCreateArgs args)
	{
		if (TryBuildLead(map, contractId, args, out var contract))
			return contract;

		throw new InvalidOperationException(
			$"Could not find an eligible lead destination for map seed {map.Seed}.");
	}

	public static bool TryBuildLead(
		StarMap map,
		string contractId,
		LeadCreateArgs args,
		out Contract contract)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentException.ThrowIfNullOrEmpty(contractId);
		ArgumentNullException.ThrowIfNull(args);
		contract = null!;

		if (!Enum.IsDefined(args.Kind))
			throw new ArgumentOutOfRangeException(nameof(args), args.Kind, null);

		return args.Kind switch
		{
			ELeadKind.BlackMarketSale =>
				TryBuildBlackMarketSale(map, contractId, args, out contract),
			_ => throw new ArgumentOutOfRangeException(nameof(args), args.Kind, null),
		};
	}

	private static bool TryBuildBlackMarketSale(
		StarMap map,
		string contractId,
		LeadCreateArgs args,
		out Contract contract)
	{
		contract = null!;
		if (!double.IsFinite(args.SpaceMeetingChance)
			|| args.SpaceMeetingChance is < 0 or > 1)
			throw new ArgumentOutOfRangeException(
				nameof(args),
				args.SpaceMeetingChance,
				"Space meeting chance must be between zero and one.");

		if (!TryResolveBlackMarketDestination(map, contractId, args, out var destination))
			return false;

		if (!TryPickMerchantSubtype(map, contractId, args.MerchantSubtype, out var subtype))
			return false;
		var objective = new BlackMarketSaleObjective(
			destination,
			subtype,
			args.DurationTicks,
			subtype == EMerchantSubtype.Cores ? CoreMerchantStock.Roll(map, contractId) : null);
		contract = new Contract(
			contractId,
			objective,
			EDangerLevel.VeryLow,
			map.ControllingFaction,
			new ContractTerms(ResourceBundle.Empty),
			args.Narrative,
			Category: EContractCategory.Lead);
		return true;
	}

	private static bool TryResolveBlackMarketDestination(
		StarMap map,
		string contractId,
		LeadCreateArgs args,
		out BlackMarketSaleDestination destination)
	{
		if (args.Destination is { } destinationOverride)
		{
			ValidateBlackMarketDestination(map, destinationOverride, args);
			destination = destinationOverride;
			return true;
		}

		if (RollBlackMarketSpaceMeeting(map.Seed, contractId, args.SpaceMeetingChance))
		{
			if (TryCreateBlackMarketSpaceMeeting(map, contractId, out var meeting))
			{
				destination = meeting;
				return true;
			}

			// Chance 1.0 means "always a space meeting" — do not silently transmute into a facility lead.
			if (args.SpaceMeetingChance >= 1.0)
			{
				destination = default!;
				return false;
			}
		}

		var candidates = map.PointsOfInterest
			.OrderBy(poi => poi.Id, StringComparer.Ordinal)
			.SelectMany(poi => poi.Facilities
				.OrderBy(facility => facility.Id, StringComparer.Ordinal)
				.Where(HasEligibleLeadOperator)
				.Select(facility => new BlackMarketFacilityDestination(poi.Id, facility.Id)))
			.ToArray();
		if (candidates.Length == 0)
		{
			destination = default!;
			return false;
		}

		var random = new StableRandom(
			StableSeedMixer.From(map.Seed)
				.Add(contractId)
				.Add("lead-destination")
				.Value);
		destination = candidates[(int)(random.NextDouble() * candidates.Length)];
		return true;
	}

	private static void ValidateBlackMarketDestination(
		StarMap map,
		BlackMarketSaleDestination destination,
		LeadCreateArgs args)
	{
		switch (destination)
		{
			case BlackMarketFacilityDestination facilityDestination:
				if (!map.TryGetPointOfInterest(facilityDestination.PoiId, out var poi))
					throw new ArgumentException(
						$"Lead destination POI '{facilityDestination.PoiId}' does not exist.",
						nameof(args));

				var facility = poi.Facilities.FirstOrDefault(candidate =>
					string.Equals(
						candidate.Id,
						facilityDestination.FacilityId,
						StringComparison.Ordinal));
				if (facility is null || !HasEligibleLeadOperator(facility))
					throw new ArgumentException(
						$"Lead destination facility '{facilityDestination.FacilityId}' must contain a dialog operator.",
						nameof(args));
				break;
			case BlackMarketSpaceMeetingDestination meeting:
				ArgumentException.ThrowIfNullOrEmpty(meeting.MeetingId);
				ArgumentException.ThrowIfNullOrEmpty(meeting.ContactName);
				ArgumentNullException.ThrowIfNull(meeting.SearchArea);
				break;
			default:
				throw new ArgumentOutOfRangeException(
					nameof(destination),
					destination,
					$"Unsupported black-market destination '{destination.GetType().Name}'.");
		}
	}

	private static bool RollBlackMarketSpaceMeeting(
		int mapSeed,
		string contractId,
		double chance)
	{
		if (chance <= 0)
			return false;

		var random = new StableRandom(
			StableSeedMixer.From(mapSeed)
				.Add(contractId)
				.Add("black-market-space-meeting-roll")
				.Value);
		return random.NextDouble() < chance;
	}

	private static bool TryCreateBlackMarketSpaceMeeting(
		StarMap map,
		string contractId,
		out BlackMarketSpaceMeetingDestination meeting)
	{
		const int PlacementAttempts = 8;
		var meetingId = $"{contractId}.meeting";
		var landmarkIds = MapLandmarkQueries.AllIds(map);
		for (var attempt = 0; attempt < PlacementAttempts; attempt++)
		{
			var pickMix = StableSeedMixer.From(map.Seed).Add(meetingId).Add("area");
			if (attempt > 0)
				pickMix = pickMix.Add(attempt);

			var pickerArgs = new AreaPickerArgs(
				landmarkIds,
				DeterministicPickMix: (long)pickMix.Value);
			var seeds = attempt == 0
				? CreateSpawnSeeds(map.Seed, contractId, meetingId, 1)
				: [StableSeedMixer.From(map.Seed)
					.Add(contractId)
					.Add(meetingId)
					.Add(0)
					.Add(attempt)
					.Value];
			if (!AreaPicker.TryPickWithFallback(map, pickerArgs, seeds, out var searchArea))
				continue;

			meeting = new BlackMarketSpaceMeetingDestination(
				meetingId,
				"Black-market dealer",
				searchArea);
			return true;
		}

		meeting = null!;
		return false;
	}

	private static bool HasEligibleLeadOperator(Facility facility) =>
		facility.Operators.Any(facilityOperator =>
			facilityOperator.Role == EFacilityOperatorRole.Dialog);

	private static bool TryPickMerchantSubtype(
		StarMap map,
		string contractId,
		EMerchantSubtype? requested,
		out EMerchantSubtype subtype)
	{
		var random = new StableRandom(StableSeedMixer.From(map.Seed).Add(contractId).Add("lead-merchandise").Value);
		subtype = requested ?? (random.NextDouble() < 0.5 ? EMerchantSubtype.Cores : EMerchantSubtype.BlackMarket);
		return MerchantSubtypeStock.HasOffers(map, subtype);
	}

	private static WreckageOutcome RollWreckageOutcome(StarMap map, string contractId, WreckageCreateArgs args)
	{
		if (WreckageSalvageRoller.RollSalvageOutcome(map.Seed, contractId))
			return new WreckageOutcome.Salvage(
				WreckageSalvageRoller.RollSalvageLoot(map.Seed, contractId, args.Danger));

		var faction = ResolveOppositionFaction(map, contractId);
		var fleetType = ResolveFleetType(faction);
		var ambushSeed = unchecked((int)StableSeedMixer.From(map.Seed)
			.Add(contractId)
			.Add("wreckage-ambush")
			.Value);
		var members = EncounterBudgetRoller.Roll(
			map.Seed, contractId, "wreckage-ambush", args.Danger, map.DifficultyMultiplier);
		return new WreckageOutcome.Ambush(
			new FleetSpawnSpec(fleetType, faction, ambushSeed, members));
	}

	private static EFaction ResolveOppositionFaction(StarMap map, string contractId)
	{
		_ = map;
		_ = contractId;
		return EFaction.Pirates;
	}

	private static FleetType ResolveFleetType(EFaction faction) =>
		faction switch
		{
			EFaction.Pirates => FleetType.PirateFleet,
			_ => throw new ArgumentOutOfRangeException(nameof(faction), faction, "Unsupported opposition faction."),
		};

	private static ContractTerms ResolvePayment(
		int mapSeed,
		string contractId,
		EContractKind kind,
		EDangerLevel danger) =>
		ContractRewardCalculator.Roll(mapSeed, contractId, kind, danger);

	internal static ulong[] CreateSpawnSeeds(int mapSeed, string contractId, string scopeId, int count)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(count, 0);
		var seeds = new ulong[count];
		for (var index = 0; index < count; index++)
		{
			seeds[index] = StableSeedMixer.From(mapSeed)
				.Add(contractId)
				.Add(scopeId)
				.Add(index)
				.Value;
		}

		return seeds;
	}

	internal static string SpawnGroupIdFor(string contractId) => $"{contractId}.spawns";

	internal static string WreckageIdFor(string contractId) => $"{contractId}.wreckage";

	internal static bool IsHuntObjectiveMet(string contractId, StarMap map, string actorId)
	{
		_ = actorId;
		return map.ContractRegistry.TryGetState(contractId, out var state)
			&& state is HuntContractState hunt
			&& hunt.IsObjectiveMet();
	}

	internal static bool IsDeliveryObjectiveMet(string contractId, StarMap map, string actorId)
	{
		_ = actorId;
		return map.ContractRegistry.TryGetState(contractId, out var state)
			&& state is DeliveryContractState delivery
			&& delivery.IsObjectiveMet();
	}

	internal static bool IsWreckageObjectiveMet(string contractId, StarMap map, string actorId)
	{
		_ = actorId;
		return map.ContractRegistry.TryGetState(contractId, out var state)
			&& state is WreckageContractState wreckage
			&& wreckage.IsObjectiveMet();
	}

}
