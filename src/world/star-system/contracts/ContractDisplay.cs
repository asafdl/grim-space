using GrimSpace.Math.Grid;
using GrimSpace.Math.Routes;
using GrimSpace.World.Factions;
using GrimSpace.World.StarSystem.Areas;
using GrimSpace.World.StarSystem.Economy;
using GrimSpace.World.StarSystem.Landmarks;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Encounter;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.World.StarSystem.Contracts;

public static class ContractDisplay
{
	public static string Title(Contract contract) => contract.Narrative.Title;

	public static string ListTitle(Contract contract) => $"{Title(contract)} - {KindDisplayName(Kind(contract))}";

	public static string Narrative(Contract contract) => contract.Narrative.Briefing;

	public static string Issuer(Contract contract) =>
		FactionCatalog.DisplayName(contract.IssuerFaction);

	public static string DetailsBody(
		Contract contract,
		StarMap map,
		bool includeThreatAssessment = true,
		string? offerPoiId = null,
		string? offerFacilityId = null)
	{
		var parts = new List<string>();
		var briefing = Narrative(contract);
		if (!string.IsNullOrWhiteSpace(briefing))
			parts.Add(briefing.Trim());

		var searchArea = SearchArea(contract, map, offerPoiId, offerFacilityId);
		if (searchArea != "—")
			parts.Add(searchArea.Trim());

		var leadDescription = contract.Terms.LeadReward switch
		{
			EMerchantSubtype.BlackMarket =>
				"On completion, the customer will send us coordinates for a black-market pilot merchant.",
			EMerchantSubtype.Cores =>
				"On completion, the customer will send us coordinates for a black-market item merchant.",
			null => null,
			_ => throw new InvalidOperationException("Unsupported contract lead reward type."),
		};
		if (leadDescription is not null)
			parts.Add(leadDescription);

		if (includeThreatAssessment && contract.Category == EContractCategory.Standard)
		{
			var danger = Danger(contract);
			if (danger != "—")
				parts.Add($"Threat assessment: {danger}.");
		}

		return parts.Count == 0 ? "—" : string.Join("\n\n", parts);
	}

	internal static string ObjectivePreview(Contract contract, StarMap map) =>
		contract.Objective switch
		{
			HuntObjective hunt => FormatHuntObjective(hunt),
			DeliveryObjective delivery => FormatDeliveryObjective(delivery, map),
			WreckageObjective => "Locate the derelict and investigate it.",
			BlackMarketSaleObjective sale => FormatBlackMarketDestination(sale.Destination, map),
			_ => "—",
		};

	public static string SearchArea(
		Contract contract,
		StarMap map,
		string? offerPoiId = null,
		string? offerFacilityId = null) =>
		contract.Objective switch
		{
			HuntObjective hunt when hunt.SpawnGroups.Count > 0 =>
				FormatSearchAreaIntel(hunt.SpawnGroups[0].SearchArea.Intel, map),
			WreckageObjective wreckage =>
				FormatSearchAreaIntel(wreckage.SearchArea.Intel, map),
			DeliveryObjective delivery => FormatDeliveryRoute(
				delivery,
				map,
				offerPoiId,
				offerFacilityId),
			BlackMarketSaleObjective sale => FormatBlackMarketDestination(sale.Destination, map),
			_ => "—",
		};

	internal static string FormatSearchAreaIntel(AreaIntel intel, StarMap map) =>
		AreaIntelDisplay.FormatPlain(
			intel,
			id => AreaBorderAnchor.TryGetDisplayName(id) ?? MapLandmarkQueries.GetDisplayName(map, id));

	public static bool TryEstimateFuelDistance(
		Contract contract,
		StarMap map,
		string originPoiId,
		out int fuel)
	{
		ArgumentNullException.ThrowIfNull(contract);
		ArgumentNullException.ThrowIfNull(map);
		fuel = 0;
		if (string.IsNullOrEmpty(originPoiId)
			|| !map.TryGetPointOfInterest(originPoiId, out var origin)
			|| !TryEstimateDistance(contract, map, origin.PlacedCenter, out var distance))
			return false;

		fuel = TravelFuelAccounting.FuelUnitsForDistance(distance);
		return true;
	}

	private static bool TryEstimateDistance(
		Contract contract,
		StarMap map,
		Coord origin,
		out double distance)
	{
		switch (contract.Objective)
		{
			case HuntObjective hunt:
			{
				var points = hunt.SpawnGroups
					.SelectMany(group => group.SearchArea.SpawnPoints)
					.ToArray();
				if (points.Length == 0)
					break;

				distance = points.Min(point => RouteGeometry.Distance(origin, point));
				return true;
			}
			case WreckageObjective wreckage when wreckage.SearchArea.SpawnPoints.Count > 0:
				distance = RouteGeometry.Distance(origin, wreckage.Position);
				return true;
			case DeliveryObjective delivery:
				distance = DeliveryDistance(map, origin, delivery);
				return true;
			case BlackMarketSaleObjective sale
				when TryBlackMarketDistance(map, origin, sale.Destination, out distance):
				return true;
		}

		distance = 0;
		return false;
	}

	private static bool TryBlackMarketDistance(
		StarMap map,
		Coord origin,
		BlackMarketSaleDestination destination,
		out double distance)
	{
		switch (destination)
		{
			case BlackMarketFacilityDestination facility:
				distance = RouteGeometry.Distance(
					origin,
					map.GetPointOfInterest(facility.PoiId).PlacedCenter);
				return true;
			case BlackMarketSpaceMeetingDestination meeting
				when meeting.SearchArea.SpawnPoints.Count > 0:
				distance = RouteGeometry.Distance(origin, meeting.Position);
				return true;
			default:
				distance = 0;
				return false;
		}
	}

	private static double DeliveryDistance(StarMap map, Coord origin, DeliveryObjective delivery)
	{
		var total = 0d;
		var cursor = origin;
		var pickup = map.GetPointOfInterest(delivery.PickupPoiId).PlacedCenter;
		total += RouteGeometry.Distance(cursor, pickup);
		cursor = pickup;
		foreach (var leg in delivery.Route.Legs)
		{
			var next = LegCoordinate(map, leg);
			total += RouteGeometry.Distance(cursor, next);
			cursor = next;
		}

		return total;
	}

	private static Coord LegCoordinate(StarMap map, DeliveryLeg leg) =>
		leg switch
		{
			FacilityDeliveryLeg facility => map.GetPointOfInterest(facility.PoiId).PlacedCenter,
			SpaceMeetingDeliveryLeg meeting => meeting.Position,
			_ => throw new ArgumentOutOfRangeException(nameof(leg), leg, null),
		};

	public static string Reward(Contract contract) =>
		contract.Terms.Payment.IsEmpty
			? "—"
			: string.Join(", ", contract.Terms.Payment.Select(FormatResource));

	private static string FormatResource(KeyValuePair<ResourceId, int> entry) =>
		entry.Key switch
		{
			ResourceId.Credits => $"{entry.Value} {Pluralize(entry.Value, "credit", "credits")}",
			ResourceId.ScrapAlloy => $"{entry.Value} scrap alloy",
			ResourceId.IndustrialCore =>
				$"{entry.Value} {Pluralize(entry.Value, "industrial core", "industrial cores")}",
			ResourceId.Fuel => $"{entry.Value} {Pluralize(entry.Value, "fuel", "fuel")}",
			_ => throw new ArgumentOutOfRangeException(nameof(entry), entry.Key, null),
		};

	public static string Danger(Contract contract) =>
		DangerDisplayName(contract.Danger);

	public static int Difficulty(Contract contract) =>
		Difficulty(contract.Danger);

	public static string DifficultyStars(Contract contract)
	{
		const int maxDifficulty = 5;
		var difficulty = Difficulty(contract);
		return new string('★', difficulty) + new string('☆', maxDifficulty - difficulty);
	}

	public static bool TryGetDangerLevel(Contract contract, out EDangerLevel danger)
	{
		danger = contract.Danger;
		return true;
	}

	private static string FormatDeliveryObjective(DeliveryObjective delivery, StarMap map)
	{
		var pickupName = ResolvePoiDisplayName(map, delivery.PickupPoiId);
		return $"Pick up cargo at {pickupName}, then deliver it to {DeliveryDestination(map, delivery.Route.Legs[0])}.";
	}

	private static string FormatDeliveryRoute(
		DeliveryObjective delivery,
		StarMap map,
		string? offerPoiId,
		string? offerFacilityId)
	{
		var origin = string.IsNullOrEmpty(offerPoiId) || string.IsNullOrEmpty(offerFacilityId)
			? ResolvePoiDisplayName(map, delivery.PickupPoiId)
			: FacilityDestination(map, offerPoiId, offerFacilityId);
		return $"From {origin} to {DeliveryDestination(map, delivery.Route.Legs[0])}.";
	}

	private static string DeliveryDestination(StarMap map, DeliveryLeg leg) =>
		leg switch
		{
			FacilityDeliveryLeg facility => FacilityDestination(map, facility),
			SpaceMeetingDeliveryLeg meeting => $"contact {meeting.ContactName}",
			_ => throw new ArgumentOutOfRangeException(nameof(leg), leg, null),
		};

	private static string FacilityDestination(StarMap map, FacilityDeliveryLeg facility)
		=> FacilityDestination(map, facility.PoiId, facility.FacilityId);

	private static string FacilityDestination(
		StarMap map,
		string poiId,
		string facilityId)
	{
		var poi = map.PointsOfInterest.FirstOrDefault(candidate => candidate.Id == poiId);
		return poi is null
			? poiId
			: $"{poi.GetFacility(facilityId).DisplayName} at {poi.DisplayName}";
	}

	private static string FormatBlackMarketDestination(
		BlackMarketSaleDestination destination,
		StarMap map) =>
		destination switch
		{
			BlackMarketFacilityDestination facility =>
				$"Meet the seller at {FacilityDestination(
					map,
					facility.PoiId,
					facility.FacilityId)}.",
			BlackMarketSpaceMeetingDestination meeting =>
				$"Meet {meeting.ContactName}. {FormatSearchAreaIntel(meeting.SearchArea.Intel, map)}",
			_ => throw new ArgumentOutOfRangeException(
				nameof(destination),
				destination,
				null),
		};

	internal static string ResolvePoiDisplayName(StarMap map, string poiId) =>
		map.PointsOfInterest.FirstOrDefault(poi => poi.Id == poiId)?.DisplayName ?? poiId;

	private static string FormatHuntObjective(HuntObjective hunt)
	{
		if (hunt.SpawnGroups.Count == 0)
			return "No target information available.";

		var targets = hunt.SpawnGroups
			.GroupBy(group => group.Spawn.Faction)
			.Select(group =>
			{
				var count = group.Sum(spawn => spawn.RequiredCount);
				return $"{FormatCount(count)} {TargetName(group.Key, count)}";
			});
		return $"Locate and eliminate {string.Join(" and ", targets)}.";
	}

	private static string DangerDisplayName(EDangerLevel danger) =>
		danger switch
		{
			EDangerLevel.VeryLow => "minimal",
			EDangerLevel.Low => "low",
			EDangerLevel.Moderate => "moderate",
			EDangerLevel.High => "high",
			EDangerLevel.VeryHigh => "severe",
			_ => throw new ArgumentOutOfRangeException(nameof(danger), danger, null),
		};

	private static int Difficulty(EDangerLevel danger) =>
		danger switch
		{
			EDangerLevel.VeryLow => 1,
			EDangerLevel.Low => 2,
			EDangerLevel.Moderate => 3,
			EDangerLevel.High => 4,
			EDangerLevel.VeryHigh => 5,
			_ => throw new ArgumentOutOfRangeException(nameof(danger), danger, null),
		};

	private static string TargetName(EFaction faction, int count) =>
		faction switch
		{
			EFaction.Pirates => Pluralize(count, "pirate fleet", "pirate fleets"),
			EFaction.TheOptimality => Pluralize(count, "Optimality fleet", "Optimality fleets"),
			_ => throw new ArgumentOutOfRangeException(nameof(faction), faction, null),
		};

	private static string FormatCount(int count) => count == 1 ? "one" : count.ToString();

	private static string Pluralize(int count, string singular, string plural) =>
		count == 1 ? singular : plural;

	public static EContractKind Kind(Contract contract) =>
		contract.Objective switch
		{
			HuntObjective => EContractKind.Hunt,
			DeliveryObjective => EContractKind.Delivery,
			WreckageObjective => EContractKind.Wreckage,
			ILeadObjective => EContractKind.Lead,
			_ => throw new ArgumentOutOfRangeException(nameof(contract), contract.Objective, null),
		};

	public static string KindDisplayName(EContractKind kind) =>
		kind switch
		{
			EContractKind.Hunt => "Hunt",
			EContractKind.Delivery => "Delivery",
			EContractKind.Wreckage => "Wreckage",
			EContractKind.Lead => "Lead",
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
		};

	public static string TypeDisplayName(Contract contract) =>
		Kind(contract) switch
		{
			EContractKind.Hunt => "Target Elimination",
			EContractKind.Delivery => "Cargo Delivery",
			EContractKind.Wreckage => "Wreckage Investigation",
			EContractKind.Lead => "Lead Investigation",
			_ => throw new ArgumentOutOfRangeException(nameof(contract), contract.Objective, null),
		};
}
