using GrimSpace.Math;
using GrimSpace.World.StarSystem.Contracts.Objectives;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Poi;

namespace GrimSpace.World.StarSystem.Contracts;

public static class LeadContractActivation
{
	public const int DefaultSaleDurationTicks = 300;

	public static bool TryBuildActiveState(
		StarMap world,
		Contract contract,
		string holderUnitId,
		int acceptedAtTick,
		out LeadContractState state)
	{
		ArgumentNullException.ThrowIfNull(world);
		ArgumentNullException.ThrowIfNull(contract);
		ArgumentException.ThrowIfNullOrEmpty(holderUnitId);
		ArgumentOutOfRangeException.ThrowIfNegative(acceptedAtTick);

		state = null!;
		if (contract.Category != EContractCategory.Lead
			|| contract.Objective is not BlackMarketSaleObjective sale)
			return false;

		var deadlineTick = acceptedAtTick + sale.DurationTicks;
		switch (sale.Destination)
		{
			case BlackMarketFacilityDestination facility:
				if (!TrySelectFacilityOperator(
						world,
						contract.Id,
						facility,
						out var operatorName))
					return false;

				state = new LeadContractState(
					contract.Id,
					EContractStatus.Active,
					acceptedAtTick,
					holderUnitId,
					operatorName,
					deadlineTick);
				return true;
			case BlackMarketSpaceMeetingDestination meeting:
				if (!ValidateSpaceMeeting(meeting))
					return false;

				state = new LeadContractState(
					contract.Id,
					EContractStatus.Active,
					acceptedAtTick,
					holderUnitId,
					DestinationOperatorName: null,
					deadlineTick);
				return true;
			default:
				return false;
		}
	}

	public static bool TryBuildRewardLead(
		StarMap world,
		Contract source,
		string holderUnitId,
		int currentTick,
		out Contract lead,
		out LeadContractState state)
	{
		ArgumentNullException.ThrowIfNull(world);
		ArgumentNullException.ThrowIfNull(source);
		if (source.Terms.LeadReward is not (EMerchantSubtype.BlackMarket or EMerchantSubtype.Cores))
			throw new ArgumentException("Contract has no supported black-market lead reward.", nameof(source));

		var id = $"{source.Id}.lead-reward";
		if (world.ContractRegistry.Contains(id))
			throw new InvalidOperationException($"Lead reward '{id}' already exists.");
		var args = new LeadCreateArgs(
			ELeadKind.BlackMarketSale,
			new ContractNarrative("Black-market lead", "Contract operator came through."),
			DefaultSaleDurationTicks,
			MerchantSubtype: source.Terms.LeadReward);
		if (TryBuildActiveReward(world, id, args, holderUnitId, currentTick, out lead, out state))
			return true;

		foreach (var poi in world.PointsOfInterest.OrderBy(poi => poi.Id, StringComparer.Ordinal))
		{
			foreach (var facility in poi.Facilities.OrderBy(facility => facility.Id, StringComparer.Ordinal))
			{
				if (!facility.Operators.Any(candidate =>
						candidate.Role == EFacilityOperatorRole.Dialog
						&& !poi.OperatorTemporaryRoles.HasAssignment(facility.Id, candidate.Name)))
					continue;

				var alternate = args with { Destination = new BlackMarketFacilityDestination(poi.Id, facility.Id) };
				if (TryBuildActiveReward(world, id, alternate, holderUnitId, currentTick, out lead, out state))
					return true;
			}
		}

		return TryBuildActiveReward(
			world, id, args with { SpaceMeetingChance = 1.0 },
			holderUnitId, currentTick, out lead, out state);
	}

	private static bool TryBuildActiveReward(
		StarMap world,
		string id,
		LeadCreateArgs args,
		string holderUnitId,
		int currentTick,
		out Contract lead,
		out LeadContractState state)
	{
		state = null!;
		return ContractFactory.TryBuildLead(world, id, args, out lead)
			&& TryBuildActiveState(
				world, lead, holderUnitId, currentTick, out state);
	}

	private static bool ValidateSpaceMeeting(BlackMarketSpaceMeetingDestination meeting)
	{
		if (string.IsNullOrEmpty(meeting.MeetingId)
			|| string.IsNullOrEmpty(meeting.ContactName)
			|| meeting.SearchArea.SpawnPoints.Count == 0)
			return false;

		return true;
	}

	private static bool TrySelectFacilityOperator(
		StarMap world,
		string contractId,
		BlackMarketFacilityDestination destination,
		out string operatorName)
	{
		operatorName = "";
		if (!world.TryGetPointOfInterest(destination.PoiId, out var poi))
			return false;

		Facility facility;
		try
		{
			facility = poi.GetFacility(destination.FacilityId);
		}
		catch (InvalidOperationException)
		{
			return false;
		}

		var candidates = facility.Operators
			.Where(facilityOperator => facilityOperator.Role == EFacilityOperatorRole.Dialog)
			.Where(facilityOperator =>
				!poi.OperatorTemporaryRoles.HasAssignment(facility.Id, facilityOperator.Name))
			.OrderBy(facilityOperator => facilityOperator.Name, StringComparer.Ordinal)
			.ToArray();
		if (candidates.Length == 0)
			return false;

		var random = new StableRandom(
			StableSeedMixer.From(world.Seed)
				.Add(contractId)
				.Add("lead-sale-operator")
				.Value);
		operatorName = candidates[(int)(random.NextDouble() * candidates.Length)].Name;
		return true;
	}

}
