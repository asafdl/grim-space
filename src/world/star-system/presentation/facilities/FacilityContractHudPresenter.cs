using Godot;
using GrimSpace.Components;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Poi;
using GrimSpace.World.StarSystem.Presentation.Scene;
using GrimSpace.World.StarSystem.Presentation.Ui;

namespace GrimSpace.World.StarSystem.Presentation.Facilities;

public sealed class FacilityContractHudPresenter
{
	private readonly FacilitySceneBinding _binding;
	private readonly ContractHudOverlay _contractHud;
	private readonly Action _stateChanged;

	public FacilityContractHudPresenter(
		Control owner,
		FacilitySceneBinding binding,
		Action stateChanged)
	{
		ArgumentNullException.ThrowIfNull(owner);
		ArgumentNullException.ThrowIfNull(binding);
		ArgumentNullException.ThrowIfNull(stateChanged);

		_binding = binding;
		_stateChanged = stateChanged;
		var layer = new CanvasLayer { Layer = 20 };
		owner.AddChild(layer);
		_contractHud = new ContractHudOverlay();
		_contractHud.AcceptRequested += OnAcceptRequested;
		_contractHud.DeclineRequested += OnDeclineRequested;
		_contractHud.Closed += OnClosed;
		layer.AddChild(_contractHud);

	}

	public bool IsOpen => _contractHud.IsOpen;

	public void Open(FacilityOperator facilityOperator)
	{
		if (!_binding.TryVisitContractOperator(facilityOperator.Name))
		{
			_binding.PresentSystemError(
				"Could not open contracts.",
				$"Unable to pause contract placement for operator '{facilityOperator.Name}' "
				+ $"at POI '{_binding.PoiId}'.");
			return;
		}

		_contractHud.Open(
			_binding.Map,
			_binding.PoiId,
			_binding.FacilityId,
			facilityOperator.Name);
		_stateChanged();
	}

	public void SyncMap() => _contractHud.SyncMap(_binding.Map);

	private void OnAcceptRequested(string contractId)
	{
		if (!_binding.Intents.TryAcceptContract(contractId))
		{
			_contractHud.Close();
			_binding.PresentSystemError(
				"Contract action failed.",
				$"Unable to accept contract '{contractId}'.");
			_stateChanged();
			return;
		}

		if (!_contractHud.RefreshList(_binding.Map))
			_contractHud.Close();
		_stateChanged();
	}

	private void OnDeclineRequested(string contractId)
	{
		if (!_binding.Intents.TryDeclineContract(contractId))
		{
			_contractHud.Close();
			_binding.PresentSystemError(
				"Contract action failed.",
				$"Unable to decline contract '{contractId}'.");
			_stateChanged();
			return;
		}

		if (!_contractHud.RefreshList(_binding.Map))
			_contractHud.Close();
		_stateChanged();
	}

	private void OnClosed()
	{
		MapNavigationContext.ClearActiveOperator();
		_stateChanged();
	}
}
