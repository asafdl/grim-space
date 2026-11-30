using GrimSpace.Pilots;
using GrimSpace.Run;
using GrimSpace.Run.Items;
using GrimSpace.World.StarSystem.Presentation.Scene;

namespace GrimSpace.World.StarSystem.Presentation.Ui;

internal sealed class CoreInventoryCommands(
    State run, UserIntentTranslator intents, Action sync, Action<string, string> presentError)
{
    public bool TryInstall(string coreId, string shipId, CoreSlot slot, string? expectedCoreId) =>
        Finish(intents.TryInstallCore(coreId, shipId, slot, expectedCoreId),
            "Core installation rejected.", $"Unable to install '{coreId}' on '{shipId}'; inventory or slot changed.");

    public bool TryScrap(IReadOnlyList<string> coreIds) =>
        Finish(intents.TryScrapCores(coreIds),
            "Could not scrap selected cores.", "Core scrap request was rejected; selection may have changed.");

    public bool TryScrapBattleLoot(string battleId, string coreId)
    {
        var settlement = run.BattleDropSettlementFor(battleId);
        var belongsToBattle = settlement is not null
            && settlement.AwardedCores.Any(award => award.Core.Id == coreId);
        return Finish(belongsToBattle && intents.TryScrapCores([coreId], battleId),
            "Could not scrap selected core.", $"Battle loot scrap request was rejected for '{coreId}'.");
    }

    public void LearnSkill(string pilotId, EPilotSkillId skill) =>
        Finish(run.TryLearnPilotSkill(pilotId, skill), "Could not learn skill.", $"Pilot '{pilotId}' cannot learn '{skill}'.");

    public void EditIdentity(string pilotId, string name, string nickname) =>
        Finish(run.TryUpdatePilotIdentity(pilotId, name: name, nickname: nickname),
            "Could not update pilot.", $"Identity update rejected for '{pilotId}'.");

    public void RandomizePalette(string pilotId) =>
        Finish(run.TryRandomizePilotPortraitPalette(pilotId),
            "Could not update portrait.", $"Palette update rejected for '{pilotId}'.");

    public void DismissPilot(string pilotId) =>
        Finish(run.TryDismissPilot(pilotId), "Could not dismiss pilot.", $"Dismissal rejected for '{pilotId}'.");

    private bool Finish(bool accepted, string summary, string details)
    {
        if (!accepted)
            presentError(summary, details);
        sync();
        return accepted;
    }
}
