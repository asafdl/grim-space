using Godot;
using GrimSpace.Components;
using GrimSpace.Ui.Components;
using GrimSpace.World.StarSystem;
using GrimSpace.World.StarSystem.Contracts;
using GrimSpace.World.StarSystem.Merchants;
using GrimSpace.World.StarSystem.Presentation.Facilities;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class ContractLeadPreview : Control
{
	private ModalShell _shell = null!;
	private StarMap _map = null!;
	private Contract[] _contracts = [];
	private Texture2D _leadIcon = null!;

	public override void _Ready()
	{
		UiHudPreviewChrome.Attach(
			this,
			"Contract lead preview",
			"F6 scene · select a contract to inspect its description");

		var dev = UiHudDevContext.Create();
		_map = dev.Map;
		var sample = dev.SampleHuntContract()
			?? throw new InvalidOperationException("Contract lead preview requires a pending hunt.");
		var payment = ResourceBundle.Of(ResourceId.Credits, 120);
		var baseTerms = new ContractTerms(payment);
		_contracts =
		[
			sample with
			{
				Id = "preview-standard",
				Narrative = sample.Narrative with { Title = "Patrol Sweep" },
				Terms = baseTerms,
			},
			sample with
			{
				Id = "preview-pilot-lead",
				Narrative = sample.Narrative with { Title = "Lost Patrol" },
				Terms = ContractRewardCalculator.WithLeadReward(baseTerms, EMerchantSubtype.BlackMarket),
			},
			sample with
			{
				Id = "preview-item-lead",
				Narrative = sample.Narrative with { Title = "Dangerous Cargo" },
				Terms = ContractRewardCalculator.WithLeadReward(baseTerms, EMerchantSubtype.Cores),
			},
		];
		_leadIcon = SvgIconLoader.Load(
			ContractHudOverlay.LeadRewardIconPath,
			HudPalettes.BlueCyan.Primary,
			ContractHudOverlay.LeadRewardIconSize);
		_shell = new ModalShell(UiContainerVisual.Modal, HudThemeFamily.Informative);
		_shell.SetDismissVisible(true);
		UiHudPreviewChrome.MountOverlay(this, _shell);
		_shell.Open("Contracts");
		ShowList();
	}

	private void ShowList()
	{
		_shell.SetTitle("Contracts");
		_shell.SetSubtitle("");
		_shell.SetHeader(HudHeaderMode.Close);
		_shell.SetBackHandler(null);
		_shell.SetFooter([]);
		var list = HudWidgets.CreateCardList();
		foreach (var contract in _contracts)
		{
			var item = new UiListItem(
				ContractDisplay.ListTitle(contract),
				"",
				ContractDisplay.DifficultyStars(contract))
			{
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
			};
			item.SetVisual(UiListItemVisual.Technical);
			item.SetTrailingColor(HudPalettes.Gold.Primary);
			item.SetDetailContent(ContractHudOverlay.CreateRewardDisplay(contract, _leadIcon));
			item.Pressed += () => ShowDetails(contract);
			list.AddChild(item);
		}
		_shell.SetBody(list);
	}

	private void ShowDetails(Contract contract)
	{
		_shell.SetTitle(ContractDisplay.TypeDisplayName(contract));
		_shell.SetSubtitle($"Issued by {ContractDisplay.Issuer(contract)}");
		_shell.SetHeader(HudHeaderMode.Back, ShowList, "Back");
		_shell.SetBackHandler(ShowList);
		var details = new UiCard(
			ContractDisplay.Title(contract),
			$"{ContractDisplay.KindDisplayName(ContractDisplay.Kind(contract))} · Issued by {ContractDisplay.Issuer(contract)}",
			ContractDisplay.DetailsBody(contract, _map, includeThreatAssessment: false),
			"")
		{
			SizeFlagsHorizontal = SizeFlags.ExpandFill,
			SizeFlagsVertical = SizeFlags.ExpandFill,
		};
		details.SetVisual(UiCardVisual.Technical);
		details.SetInteractive(false);
		details.SetTrailingAlignment(HorizontalAlignment.Left);
		details.SetTrailingColor(HudPalettes.Gold.Primary);
		details.SetTrailingContent(ContractHudOverlay.CreateRewardDisplay(contract, _leadIcon));
		_shell.SetBody(details);
		_shell.SetFooter(
		[
			new HudAction("Decline", HudActionKind.Destructive, ShowList),
			new HudAction("Accept", HudActionKind.Primary, ShowList),
		]);
	}

}
