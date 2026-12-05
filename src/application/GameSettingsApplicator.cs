using Godot;

namespace GrimSpace.Application;

/// <summary>
/// Applies settings to the running game and persists them when the user commits.
/// </summary>
public static class GameSettingsApplicator
{
	public enum Host
	{
		MainMenu,
		InRun,
	}

	public static GameSettingsSessionSnapshot CapturePersisted() =>
		new(
			GameSettings.ReadVideoConfig(),
			GameSettings.ReadAudioConfig(),
			GameSettings.ReadShowTutorials(),
			GameSettings.ReadShowHints(),
			GameSettings.ReadBattleMouseCameraPan(),
			GameSettings.ReadStarMapMouseCameraPan(),
			GameSettings.ReadInvertHorizontalCameraMovement(),
			GameSettings.ReadInvertVerticalCameraMovement(),
			GameSettings.ReadBattleCameraSensitivity(),
			GameSettings.ReadShowActionLog(),
			GameSettings.ReadBattleCameraRecenterAfterMovement(),
			GameSettings.ReadAutoUnpauseOnMove(),
			GameSettings.ReadKeyBindings());

	public static void Preview(GameSettingsSessionSnapshot snapshot)
	{
		GameSettings.ApplyVideoConfig(snapshot.Video);
		GameSettings.ApplyAudioConfig(snapshot.Audio);
		GameSettings.ApplyBattleMouseCameraPan(snapshot.BattleMouseCameraPan);
		GameSettings.ApplyStarMapMouseCameraPan(snapshot.StarMapMouseCameraPan);
		GameSettings.ApplyCameraMovementInversion(
			snapshot.InvertHorizontalCameraMovement,
			snapshot.InvertVerticalCameraMovement);
		GameSettings.ApplyBattleCameraSensitivity(snapshot.BattleCameraSensitivity);
		GameSettings.ApplyShowActionLog(snapshot.ShowActionLog);
		GameSettings.ApplyBattleCameraRecenterAfterMovement(snapshot.BattleCameraRecenterAfterMovement);
		GameSettings.ApplyAutoUnpauseOnMove(snapshot.AutoUnpauseOnMove);
		GameInputBindings.Apply(snapshot.KeyBindings);
	}

	public static bool TryCommit(
		GameSettingsSessionSnapshot snapshot,
		Host host,
		out string? error)
	{
		if (!GameInputBindings.TryValidateCommitted(snapshot.KeyBindings, out error))
			return false;

		var tutorialsChanged = snapshot.ShowTutorials != GameSettings.ReadShowTutorials();
		if (GameSettings.SaveAll(
				snapshot.Video,
				snapshot.Audio,
				snapshot.ShowTutorials,
				snapshot.ShowHints,
				snapshot.BattleMouseCameraPan,
				snapshot.StarMapMouseCameraPan,
				snapshot.InvertHorizontalCameraMovement,
				snapshot.InvertVerticalCameraMovement,
				snapshot.BattleCameraSensitivity,
				snapshot.ShowActionLog,
				snapshot.BattleCameraRecenterAfterMovement,
				snapshot.AutoUnpauseOnMove,
				snapshot.KeyBindings) != Error.Ok)
		{
			error = "Could not save settings to disk.";
			return false;
		}

		Preview(snapshot);
		if (!snapshot.ShowHints)
			Session.Instance.HintDialogHost.CloseHint();
		if (tutorialsChanged && host == Host.MainMenu)
		{
			Session.Instance.DiscardPreparedRun();
			Session.Instance.PrepareFirstScene();
		}

		error = null;
		return true;
	}

	public static void CommitVideo(GameSettings.VideoConfig video)
	{
		GameSettings.SaveVideoConfig(video);
		GameSettings.ApplyVideoConfig(video);
	}

	public static void CommitAudio(GameSettings.AudioConfig audio)
	{
		GameSettings.SaveAudioConfig(audio);
		GameSettings.ApplyAudioConfig(audio);
	}

	public static void CommitGameplayPreferences(
		bool showTutorials,
		bool battleMouseCameraPan,
		bool starMapMouseCameraPan,
		bool invertHorizontalCameraMovement,
		bool invertVerticalCameraMovement,
		float battleCameraSensitivity,
		bool showActionLog,
		bool autoUnpauseOnMove,
		Host host)
	{
		var tutorialsChanged = showTutorials != GameSettings.ReadShowTutorials();
		if (GameSettings.SaveGameplayPreferences(
				showTutorials,
				battleMouseCameraPan,
				starMapMouseCameraPan,
				invertHorizontalCameraMovement,
				invertVerticalCameraMovement,
				battleCameraSensitivity,
				showActionLog,
				autoUnpauseOnMove) != Error.Ok)
			return;

		GameSettings.ApplyBattleMouseCameraPan(battleMouseCameraPan);
		GameSettings.ApplyStarMapMouseCameraPan(starMapMouseCameraPan);
		GameSettings.ApplyCameraMovementInversion(
			invertHorizontalCameraMovement,
			invertVerticalCameraMovement);
		GameSettings.ApplyBattleCameraSensitivity(battleCameraSensitivity);
		GameSettings.ApplyShowActionLog(showActionLog);
		GameSettings.ApplyAutoUnpauseOnMove(autoUnpauseOnMove);
		if (tutorialsChanged && host == Host.MainMenu)
		{
			Session.Instance.DiscardPreparedRun();
			Session.Instance.PrepareFirstScene();
		}
	}

	public static bool TryCommitKeyBindings(
		IReadOnlyDictionary<StringName, BindingPair> bindings,
		out string? error)
	{
		if (!GameInputBindings.TryValidateCommitted(bindings, out error))
			return false;

		GameInputBindings.Apply(bindings);
		var config = GameSettings.LoadOrCreateConfig();
		GameInputBindings.WriteBindingsSection(config, bindings);
		if (config.Save(GameSettings.SettingsFilePath) != Error.Ok)
		{
			error = "Could not save key bindings to disk.";
			return false;
		}

		error = null;
		return true;
	}
}
