using Godot;
using GrimSpace.Application;
using GrimSpace.Battle.Objectives;
using GrimSpace.Components;
using GrimSpace.Ui.Components;
using GrimSpace.World.StarSystem.Resources;

namespace GrimSpace.Battle.Presentation.Ui;

public sealed partial class BattleVictoryOverlay : CanvasLayer
{
	public event Action? ContinueRequested;
	public event Action<string>? ScrapRequested;

	private const string DoorLatchSfxPath = "res://assets/sfx/ui/fire_door_closing.wav";

	private ModalShell _shell = null!;
	private BattleVictoryLootPanel _lootPanel = null!;
	private SystemErrorBanner _errorBanner = null!;
	private AudioStreamPlayer _doorLatchPlayer = null!;
	private Tween? _revealTween;
	private string? _presentationKey;
	private string? _lootKey;
	private IReadOnlyList<HudAction> _pendingFooterActions = [];
	private Control[]? _pendingRevealRows;
	private Control[]? _activeRevealRows;

	public BattleVictoryOverlay()
	{
		Layer = 20;
		Build();
		Visible = false;
	}

	public void Sync(
		BattleVictorySummary summary,
		bool strategicBattle,
		EBattleResult result = EBattleResult.Win)
	{
		var loot = result == EBattleResult.Win ? summary.Loot : null;
		var lootKey = loot is null ? string.Empty : summary.LootPresentationKey();
		if (_lootKey != lootKey)
		{
			_lootKey = lootKey;
			_lootPanel.SetLoot(
				loot?.Cores ?? [],
				loot?.Resources ?? ResourceBundle.Empty,
				loot is not null && (summary.HasDropRewards || !loot.Resources.IsEmpty));
		}

		var key = summary.PresentationKey(strategicBattle, result);
		if (Visible && _presentationKey == key)
			return;

		CancelReveal();
		_presentationKey = key;
		_shell.Open(BattleHudCopy.ScorecardTitle(result), string.Empty);
		_shell.SetRequiresDecision(true);
		_shell.SetDismissVisible(false);
		_shell.SetHeaderVisible(true);
		_shell.SetBackHandler(null);

		var body = HudWidgets.CreateCardList();
		body.AddThemeConstantOverride("separation", 10);
		var revealRows = new List<Control>();
		foreach (var row in summary.Pilots)
		{
			var item = new BattleVictoryPilotRowView(row);
			body.AddChild(item);
			revealRows.Add(item);
		}

		_shell.SetBody(body);
		_pendingFooterActions =
		[
			new HudAction(
				strategicBattle ? BattleHudCopy.ReturnToStarMap : BattleHudCopy.Reset,
				HudActionKind.Primary,
				() => ContinueRequested?.Invoke()),
		];
		_shell.SetFooter([]);
		Visible = true;
		_pendingRevealRows = revealRows.ToArray();
		CallDeferred(MethodName.StartPendingReveal);
	}

	public void ShowScrapError(string details)
	{
		GD.PushError(details);
		_errorBanner.ShowError("Could not scrap selected core.", details);
	}

	public void HideOverlay()
	{
		CancelReveal();
		_presentationKey = null;
		_lootKey = null;
		_pendingRevealRows = null;
		_activeRevealRows = null;
		_errorBanner.Dismiss();
		Visible = false;
	}

	private void StartPendingReveal()
	{
		if (_pendingRevealRows is null)
			return;

		var rows = _pendingRevealRows;
		_pendingRevealRows = null;
		_activeRevealRows = rows;
		_revealTween = BattleVictoryScorecardReveal.Begin(
			this,
			_doorLatchPlayer,
			rows,
			() =>
			{
				_revealTween = null;
				_activeRevealRows = null;
				_shell.SetFooter(_pendingFooterActions);
			});
	}

	private void CancelReveal()
	{
		if (_revealTween is not null)
		{
			_revealTween.Kill();
			_revealTween = null;
		}

		CancelExperienceFillOnRows(_pendingRevealRows);
		CancelExperienceFillOnRows(_activeRevealRows);
		_activeRevealRows = null;
	}

	private static void CancelExperienceFillOnRows(IReadOnlyList<Control>? rows)
	{
		if (rows is null)
			return;

		foreach (var row in rows)
		{
			if (row is BattleVictoryPilotRowView pilotRow)
				pilotRow.CancelExperienceFill();
		}
	}

	private void Build()
	{
		var root = new Control
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			GrowHorizontal = Control.GrowDirection.Both,
			GrowVertical = Control.GrowDirection.Both,
			MouseFilter = Control.MouseFilterEnum.Stop,
		};
		AddChild(root);
		root.AddChild(new ColorRect
		{
			AnchorRight = 1f,
			AnchorBottom = 1f,
			Color = HudStyles.ModalBackdrop,
		});
		HudThemes.Apply(root, HudThemeFamily.Informative);
		var center = new CenterContainer { AnchorRight = 1f, AnchorBottom = 1f };
		root.AddChild(center);
		var layout = new HBoxContainer();
		layout.AddThemeConstantOverride("separation", 16);
		center.AddChild(layout);
		_lootPanel = new BattleVictoryLootPanel { Visible = false };
		_lootPanel.ScrapRequested += coreId =>
			(ScrapRequested ?? throw new InvalidOperationException("Outcome has no scrap intent handler."))(coreId);
		layout.AddChild(_lootPanel);
		var scorecardHost = new Control { CustomMinimumSize = new Vector2(920f, 720f) };
		layout.AddChild(scorecardHost);
		_shell = new ModalShell(
			UiContainerVisual.Technical,
			HudThemeFamily.Informative,
			HudPalettes.BlueCyan);
		_shell.SetPanelMinimumSize(new Vector2(880f, 680f));
		scorecardHost.AddChild(_shell);
		_errorBanner = new SystemErrorBanner();
		root.AddChild(_errorBanner);
		_doorLatchPlayer = new AudioStreamPlayer
		{
			Stream = GD.Load<AudioStream>(DoorLatchSfxPath)
				?? throw new InvalidOperationException($"Could not load SFX '{DoorLatchSfxPath}'."),
			Bus = AudioBuses.Sfx,
		};
		AddChild(_doorLatchPlayer);
	}
}
