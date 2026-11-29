using Godot;
using GrimSpace.Components;
using GrimSpace.Run;
using GrimSpace.Ui.Components;
using GrimSpace.World.StarSystem.Merchants;

namespace GrimSpace.World.StarSystem.Presentation.Facilities;

/// <summary>Black-market pilot hiring.</summary>
public sealed partial class BlackMarketSaleHudOverlay : Control
{
	private static readonly Vector2 PanelSize = new(1240f, 760f);

	private readonly ModalShell _shell;
	private State _run = null!;
	private string _facilityTitle = "";
	private string _pilotContractId = "";

	public event Action<int>? HireRequested;
	public event Action? Closed;

	public BlackMarketSaleHudOverlay()
	{
		AnchorsPreset = (int)LayoutPreset.FullRect;
		AnchorRight = 1f;
		AnchorBottom = 1f;
		GrowHorizontal = GrowDirection.Both;
		GrowVertical = GrowDirection.Both;
		MouseFilter = MouseFilterEnum.Ignore;

		_shell = new ModalShell(UiContainerVisual.Modal, HudThemeFamily.Informative);
		AddChild(_shell);
		_shell.SetPanelMinimumSize(PanelSize);
		_shell.SetDismissVisible(true);
		_shell.Closed += () => Closed?.Invoke();
	}

	public bool IsOpen => _shell.IsOpen;

	public bool TryHandleInput(InputEvent @event) => _shell.TryHandleInput(@event);

	public void Open(State run, string facilityTitle, string pilotContractId)
	{
		_facilityTitle = facilityTitle;
		_shell.Open("Black market", facilityTitle);
		Sync(run, pilotContractId);
	}

	public void Sync(State run, string pilotContractId)
	{
		ArgumentException.ThrowIfNullOrEmpty(pilotContractId);
		_run = run;
		_pilotContractId = pilotContractId;
		if (IsOpen)
			ShowMain();
	}

	private void ShowMain()
	{
		_shell.SetTitle("Black market");
		_shell.SetSubtitle(_facilityTitle);
		_shell.SetHeader(HudHeaderMode.Close);
		_shell.SetBackHandler(null);
		_shell.SetFooter([]);

		_shell.SetBody(PilotHireCardList.Build(
			_run, _pilotContractId, slot => HireRequested?.Invoke(slot)));
	}
}
