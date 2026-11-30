using Godot;
using GrimSpace.Application;
using GrimSpace.Battle.Objectives;
using GrimSpace.Battle.Presentation.Ui;
using GrimSpace.Components;
using GrimSpace.Run.Items;
using GrimSpace.Ui.Components;
using GrimSpace.Units.Loadouts.Abilities;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Presentation.Dev.Hud;

public sealed partial class BattleVictoryHudPreview : Control
{
	private const string PreviewBattleId = "battle-victory-preview";

	private static readonly CoreItem TierOneShield = CoreItemRoller.RollAtTier(
		"preview-shield-t1", ECoreKind.Shield, null, 1, 1);
	private static readonly CoreItem TierTwoGenerator = CoreItemRoller.RollAtTier(
		"preview-generator-t2", ECoreKind.Generator, null, 2, 2);
	private static readonly CoreItem TierThreeWeapon = CoreItemRoller.RollAtTier(
		"preview-lightning-t3", ECoreKind.Weapon, EAbilityKind.LightningCannon, 3, 3);
	private static readonly CoreItem TierFourShield = CoreItemRoller.RollAtTier(
		"preview-shield-t4", ECoreKind.Shield, null, 4, 4);

	[Export]
	public bool StrategicBattle { get; set; }

	private ModalShell _scorecard = null!;
	private BattleVictoryLootPanel _lootPanel = null!;
	private AudioStreamPlayer _doorLatchPlayer = null!;
	private Tween? _reveal;
	private readonly List<BattleVictoryPilotRowView> _pilotRows = [];
	private readonly List<CoreItem?> _lootCores = [];
	private ResourceBundle _lootResources = ResourceBundle.Empty;
	private bool _showLoot;
	private int _loadedFixtureIndex = -1;
	private int _fixtureIndex;

	public override void _Ready()
	{
		UiHudPreviewChrome.Attach(
			this,
			"Battle victory scorecard preview · illustrative rewards only",
			"F6 to run · R replay · 1 mixed tiers · 2 overflow · 3 mixed · 4 empty · 5 defeat");

		BuildLayout();
		ShowOverlay();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		if (@event is not InputEventKey { Pressed: true, Echo: false } key)
			return;

		if (key.Keycode == Key.R)
			ShowOverlay();
		else if (key.Keycode is >= Key.Key1 and <= Key.Key5)
		{
			_fixtureIndex = (int)key.Keycode - (int)Key.Key1;
			ShowOverlay();
		}
		else
			return;

		GetViewport().SetInputAsHandled();
	}

	private void ShowOverlay()
	{
		_reveal?.Kill();
		foreach (var row in _pilotRows)
			row.CancelExperienceFill();
		_pilotRows.Clear();

		var fixture = SampleFixture(_fixtureIndex);
		if (_loadedFixtureIndex != _fixtureIndex)
		{
			_loadedFixtureIndex = _fixtureIndex;
			_lootCores.Clear();
			if (fixture.Summary.DropSettlement is { } settlement)
				_lootCores.AddRange(settlement.AwardedCores.Select(award => award.Core));
			_lootResources = fixture.Resources;
			_showLoot = fixture.Result == EBattleResult.Win
				&& (fixture.Summary.HasDropRewards || !fixture.Resources.IsEmpty);
		}
		_scorecard.Open(BattleHudCopy.ScorecardTitle(fixture.Result));
		_scorecard.SetRequiresDecision(true);
		_scorecard.SetFooter([]);
		var pilots = HudWidgets.CreateCardList();
		foreach (var pilot in fixture.Summary.Pilots)
		{
			var row = new BattleVictoryPilotRowView(pilot);
			pilots.AddChild(row);
			_pilotRows.Add(row);
		}
		_scorecard.SetBody(pilots);
		_lootPanel.SetLoot(_lootCores, _lootResources, _showLoot);
		CallDeferred(MethodName.StartReveal);
	}

	private void StartReveal()
	{
		_reveal = BattleVictoryScorecardReveal.Begin(
			this,
			_doorLatchPlayer,
			_pilotRows.Cast<Control>().ToArray(),
			() =>
			{
				_reveal = null;
				_scorecard.SetFooter(
				[
					new HudAction(
						StrategicBattle ? BattleHudCopy.ReturnToStarMap : BattleHudCopy.Reset,
						HudActionKind.Primary,
						ShowOverlay),
				]);
			});
	}

	private void BuildLayout()
	{
		HudThemes.Apply(this, HudThemeFamily.Informative);
		var center = new CenterContainer
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
		};
		AddChild(center);
		var layout = new HBoxContainer();
		layout.AddThemeConstantOverride("separation", 16);
		center.AddChild(layout);

		_lootPanel = new BattleVictoryLootPanel();
		_lootPanel.ScrapRequested += Scrap;
		layout.AddChild(_lootPanel);

		var scorecardHost = new Control
		{
			CustomMinimumSize = new Vector2(920f, 720f),
		};
		layout.AddChild(scorecardHost);
		_scorecard = new ModalShell(
			UiContainerVisual.Technical,
			HudThemeFamily.Informative,
			HudPalettes.BlueCyan);
		_scorecard.SetPanelMinimumSize(new Vector2(880f, 680f));
		scorecardHost.AddChild(_scorecard);

		_doorLatchPlayer = new AudioStreamPlayer
		{
			Stream = GD.Load<AudioStream>("res://assets/sfx/ui/fire_door_closing.wav")
				?? throw new InvalidOperationException("Could not load scorecard door SFX."),
			Bus = AudioBuses.Sfx,
		};
		AddChild(_doorLatchPlayer);
	}

	private void Scrap(string coreId)
	{
		var index = _lootCores.FindIndex(core => core?.Id == coreId);
		if (index < 0)
			throw new InvalidOperationException("The dragged core is no longer available to scrap.");

		var core = _lootCores[index]!;
		var resources = _lootResources.ToDictionary(entry => entry.Key, entry => entry.Value);
		foreach (var (id, amount) in Inventory.ScrapYieldFor(core))
			resources[id] = checked(resources.GetValueOrDefault(id) + amount);
		_lootResources = ResourceBundle.Create(resources);
		_lootCores[index] = null;
		_lootPanel.SetLoot(_lootCores, _lootResources, _showLoot);
	}

	public override void _ExitTree()
	{
		_reveal?.Kill();
		foreach (var row in _pilotRows)
			row.CancelExperienceFill();
	}

	private static (BattleVictorySummary Summary, EBattleResult Result, ResourceBundle Resources) SampleFixture(int index)
	{
		var empty = Settlement([], []);
		var mixed = Settlement(
			[
				Award("enemy-awarded-shield", TierOneShield),
				Award("enemy-awarded-generator", TierTwoGenerator),
				Award("enemy-awarded-weapon", TierThreeWeapon),
				Award("enemy-awarded-tier4", TierFourShield),
			],
			[]);
		var overflow = Settlement(
			[],
			[
				Convert("enemy-overflow-shield", TierOneShield, 6),
				Convert("enemy-overflow-tier4", TierFourShield, 25),
			]);
		var mixedRewards = Settlement(
			[Award("enemy-mixed-generator", TierTwoGenerator)],
			[Convert("enemy-mixed-overflow", TierThreeWeapon, 18)]);

		return index switch
		{
			0 => (SampleSummary(mixed), EBattleResult.Win,
				ResourceBundle.Create((ResourceId.ScrapAlloy, 42), (ResourceId.IndustrialCore, 3))),
			1 => (SampleSummary(overflow), EBattleResult.Win,
				ResourceBundle.Of(ResourceId.ScrapAlloy, 31)),
			2 => (SampleSummary(mixedRewards), EBattleResult.Win,
				ResourceBundle.Create((ResourceId.ScrapAlloy, 34), (ResourceId.IndustrialCore, 2))),
			3 => (SampleSummary(empty), EBattleResult.Win, ResourceBundle.Empty),
			4 => (SampleSummary(mixedRewards), EBattleResult.Lose, ResourceBundle.Empty),
			_ => throw new ArgumentOutOfRangeException(nameof(index), index, null),
		};
	}

	private static BattleVictorySummary SampleSummary(BattleDropSettlementResult settlement) =>
		new([
			new BattleVictoryPilotRow(
				"Syndi Krauss",
				"robot_v1:1",
				"Fighter · T1",
				142,
				18,
				0,
				85,
				15,
				100,
				'A'),
			new BattleVictoryPilotRow(
				"Rust Bucket",
				"robot_v1:5",
				"Repurposed Miner · T0",
				67,
				44,
				12,
				42,
				40,
				82,
				'B'),
			new BattleVictoryPilotRow(
				"Vacuum Kid",
				"robot_v1:9",
				"Interceptor · T2",
				23,
				91,
				0,
				0,
				210,
				210,
				'D',
				IsScrapped: true),
		], settlement);

	private static BattleDropSettlementResult Settlement(
		IReadOnlyList<BattleDropAwardedCore> awarded,
		IReadOnlyList<BattleDropConvertedToScrap> converted) =>
		new(PreviewBattleId, awarded, converted);

	private static BattleDropAwardedCore Award(string targetId, CoreItem item) =>
		new(PreviewBattleId, targetId, item);

	private static BattleDropConvertedToScrap Convert(string targetId, CoreItem item, int scrap) =>
		new(PreviewBattleId, targetId, item, scrap);
}
