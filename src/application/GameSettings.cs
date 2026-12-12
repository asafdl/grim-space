using Godot;
using GrimSpace.Math.Camera;

namespace GrimSpace.Application;

public static class GameSettings
{
	internal const string SettingsFilePath = "user://settings.cfg";
	private const string SettingsPath = SettingsFilePath;
	private const string BorderlessFullscreenMode = "borderless_fullscreen";
	private const string WindowedMode = "windowed";

	public const float DefaultBattleCameraSensitivity = OrbitControls.FreeLookSensitivity;
	public const float MinBattleCameraSensitivity = 0.001f;
	public const float MaxBattleCameraSensitivity = 0.01f;

	public static readonly Vector2I DesignCanvasSize = new(1920, 1080);
	public static bool BattleMouseCameraPanEnabled { get; private set; }
	public static bool StarMapMouseCameraPanEnabled { get; private set; } = true;
	public static bool AutoUnpauseOnMove { get; private set; } = true;
	public static bool InvertHorizontalCameraMovement { get; private set; }
	public static bool InvertVerticalCameraMovement { get; private set; }
	public static float BattleCameraSensitivity { get; private set; } = DefaultBattleCameraSensitivity;
	public static bool ShowActionLog { get; private set; } = false;
	public static bool BattleCameraRecenterAfterMovement { get; private set; } = true;

	public static readonly Vector2I[] SupportedResolutions =
	[
		new(3840, 2160),
		new(2560, 1440),
		new(1920, 1080),
		new(1600, 900),
		new(1280, 720),
	];

	public static readonly float[] SupportedUiScales = [0.8f, 1f, 1.25f, 1.5f];

	public enum DisplayMode
	{
		BorderlessFullscreen,
		Windowed,
	}

	public readonly record struct VideoConfig(
		DisplayMode Mode,
		Vector2I Resolution,
		float UiScale);

	public static VideoConfig ReadVideoConfig()
	{
		if (!TryLoad(out var config))
			return new VideoConfig(DisplayMode.BorderlessFullscreen, DefaultResolution(), 1f);

		var mode = config!.GetValue("video", "mode", BorderlessFullscreenMode).AsString();
		var width = config.GetValue("video", "width", 0).AsInt32();
		var height = config.GetValue("video", "height", 0).AsInt32();
		var resolution = TryFindResolution(width, height, out var saved)
			? saved
			: DefaultResolution();
		var uiScale = NormalizeUiScale(config.GetValue("video", "ui_scale", 1f).AsSingle());

		return new VideoConfig(
			mode == WindowedMode ? DisplayMode.Windowed : DisplayMode.BorderlessFullscreen,
			resolution,
			uiScale);
	}

	public static void SaveVideoConfig(VideoConfig video)
	{
		var config = LoadOrCreate();
		WriteVideoConfig(config, video);
		config.Save(SettingsPath);
	}

	internal static void WriteVideoConfig(ConfigFile config, VideoConfig video)
	{
		ArgumentNullException.ThrowIfNull(config);
		config.SetValue(
			"video",
			"mode",
			video.Mode == DisplayMode.Windowed ? WindowedMode : BorderlessFullscreenMode);
		config.SetValue("video", "width", video.Resolution.X);
		config.SetValue("video", "height", video.Resolution.Y);
		config.SetValue("video", "ui_scale", NormalizeUiScale(video.UiScale));
	}

	public static void ApplySavedVideoConfig()
	{
		ApplyVideoConfig(ReadVideoConfig());
	}

	public readonly record struct AudioConfig(
		float MasterVolume,
		float MusicVolume,
		float SfxVolume);

	public static AudioConfig DefaultAudioConfig => new(1f, 0.5f, 0.5f);

	public static AudioConfig ReadAudioConfig()
	{
		if (!TryLoad(out var config))
			return DefaultAudioConfig;

		var defaults = DefaultAudioConfig;
		return new(
			ReadVolume(config!, "master_volume", defaults.MasterVolume),
			ReadVolume(config!, "music_volume", defaults.MusicVolume),
			ReadVolume(config!, "sfx_volume", defaults.SfxVolume));
	}

	public static void SaveAudioConfig(AudioConfig audio)
	{
		var config = LoadOrCreate();
		WriteAudioConfig(config, audio);
		config.Save(SettingsPath);
	}

	internal static void WriteAudioConfig(ConfigFile config, AudioConfig audio)
	{
		ArgumentNullException.ThrowIfNull(config);
		WriteVolume(config, "master_volume", audio.MasterVolume);
		WriteVolume(config, "music_volume", audio.MusicVolume);
		WriteVolume(config, "sfx_volume", audio.SfxVolume);
	}

	public static IReadOnlyDictionary<StringName, BindingPair> ReadKeyBindings()
	{
		if (!TryLoad(out var config))
			return GameInputBindings.DefaultBindings();

		return GameInputBindings.OverlaySavedBindings(config!);
	}

	public static Error SaveAll(
		VideoConfig video,
		AudioConfig audio,
		bool showTutorials,
		bool showHints,
		bool battleMouseCameraPanEnabled,
		bool starMapMouseCameraPanEnabled,
		bool invertHorizontalCameraMovement,
		bool invertVerticalCameraMovement,
		float battleCameraSensitivity,
		bool showActionLog,
		bool battleCameraRecenterAfterMovement,
		bool autoUnpauseOnMove,
		IReadOnlyDictionary<StringName, BindingPair> bindings)
	{
		var config = LoadOrCreate();
		WriteVideoConfig(config, video);
		WriteAudioConfig(config, audio);
		config.SetValue("gameplay", "show_tutorials", showTutorials);
		config.SetValue("gameplay", "show_hints", showHints);
		config.SetValue("gameplay", "battle_mouse_camera_pan", battleMouseCameraPanEnabled);
		config.SetValue("gameplay", "starmap_mouse_camera_pan", starMapMouseCameraPanEnabled);
		config.SetValue("gameplay", "invert_horizontal_camera_movement", invertHorizontalCameraMovement);
		config.SetValue("gameplay", "invert_vertical_camera_movement", invertVerticalCameraMovement);
		config.SetValue("gameplay", "battle_camera_sensitivity", NormalizeBattleCameraSensitivity(battleCameraSensitivity));
		config.SetValue("gameplay", "show_action_log", showActionLog);
		config.SetValue("gameplay", "battle_camera_recenter_after_movement", battleCameraRecenterAfterMovement);
		config.SetValue("gameplay", "auto_unpause_on_move", autoUnpauseOnMove);
		GameInputBindings.WriteBindingsSection(config, bindings);
		return config.Save(SettingsPath);
	}

	public static void ApplySavedAudioConfig() =>
		ApplyAudioConfig(ReadAudioConfig());

	public static void ApplyAudioConfig(AudioConfig audio)
	{
		ApplyBusVolume(AudioBuses.Master, audio.MasterVolume);
		ApplyBusVolume(AudioBuses.Music, audio.MusicVolume);
		ApplyBusVolume(AudioBuses.Sfx, audio.SfxVolume);
	}

	public static bool ReadShowTutorials()
	{
		if (!TryLoad(out var config))
			return true;

		return config!.GetValue("gameplay", "show_tutorials", true).AsBool();
	}

	public static bool ReadShowHints()
	{
		if (!TryLoad(out var config))
			return true;

		return config!.GetValue("gameplay", "show_hints", true).AsBool();
	}

	public static bool ReadBattleMouseCameraPan()
	{
		if (!TryLoad(out var config))
			return false;

		return config!.GetValue("gameplay", "battle_mouse_camera_pan", false).AsBool();
	}

	public static bool ReadStarMapMouseCameraPan()
	{
		if (!TryLoad(out var config))
			return true;

		return config!.GetValue("gameplay", "starmap_mouse_camera_pan", true).AsBool();
	}

	public static bool ReadInvertHorizontalCameraMovement()
	{
		if (!TryLoad(out var config))
			return false;

		return config!.GetValue("gameplay", "invert_horizontal_camera_movement", false).AsBool();
	}

	public static bool ReadInvertVerticalCameraMovement()
	{
		if (!TryLoad(out var config))
			return false;

		return config!.GetValue("gameplay", "invert_vertical_camera_movement", false).AsBool();
	}

	public static bool ReadShowActionLog()
	{
		if (!TryLoad(out var config))
			return false;

		return config!.GetValue("gameplay", "show_action_log", false).AsBool();
	}

	public static bool ReadBattleReplayFastForward()
	{
		var config = new ConfigFile();
		var error = config.Load(SettingsPath);
		if (error == Error.FileNotFound)
			return false;
		if (error != Error.Ok)
		{
			GD.PushError($"Could not load battle replay speed: {error}");
			return false;
		}
		return config.GetValue("gameplay", "battle_replay_fast_forward", false).AsBool();
	}

	public static Error SaveBattleReplayFastForward(bool enabled)
	{
		var config = new ConfigFile();
		var error = config.Load(SettingsPath);
		if (error != Error.Ok && error != Error.FileNotFound)
			return error;
		config.SetValue("gameplay", "battle_replay_fast_forward", enabled);
		return config.Save(SettingsPath);
	}

	public static bool ReadBattleCameraRecenterAfterMovement()
	{
		if (!TryLoad(out var config))
			return true;

		return config!.GetValue("gameplay", "battle_camera_recenter_after_movement", true).AsBool();
	}

	public static bool ReadAutoUnpauseOnMove()
	{
		if (!TryLoad(out var config))
			return true;

		return config!.GetValue("gameplay", "auto_unpause_on_move", true).AsBool();
	}

	public static float ReadBattleCameraSensitivity()
	{
		if (!TryLoad(out var config))
			return DefaultBattleCameraSensitivity;

		return NormalizeBattleCameraSensitivity(
			config!.GetValue("gameplay", "battle_camera_sensitivity", DefaultBattleCameraSensitivity).AsSingle());
	}

	public static float NormalizeBattleCameraSensitivity(float value)
	{
		if (!float.IsFinite(value))
			throw new ArgumentOutOfRangeException(nameof(value), value, "Camera sensitivity must be finite.");

		return System.Math.Clamp(value, MinBattleCameraSensitivity, MaxBattleCameraSensitivity);
	}

	public static void ApplyBattleCameraSensitivity(float value) =>
		BattleCameraSensitivity = NormalizeBattleCameraSensitivity(value);

	public static void ApplyBattleMouseCameraPan(bool enabled) =>
		BattleMouseCameraPanEnabled = enabled;

	public static void ApplyStarMapMouseCameraPan(bool enabled) =>
		StarMapMouseCameraPanEnabled = enabled;

	public static void ApplyCameraMovementInversion(bool invertHorizontal, bool invertVertical)
	{
		InvertHorizontalCameraMovement = invertHorizontal;
		InvertVerticalCameraMovement = invertVertical;
	}

	public static void ApplyShowActionLog(bool show) =>
		ShowActionLog = show;

	public static void ApplyBattleCameraRecenterAfterMovement(bool enabled) =>
		BattleCameraRecenterAfterMovement = enabled;

	public static void ApplyAutoUnpauseOnMove(bool enabled) =>
		AutoUnpauseOnMove = enabled;

	public static Error SaveShowTutorials(bool enabled)
	{
		var config = new ConfigFile();
		var error = config.Load(SettingsPath);
		if (error != Error.Ok && error != Error.FileNotFound)
			return error;
		config.SetValue("gameplay", "show_tutorials", enabled);
		return config.Save(SettingsPath);
	}

	public static Error SaveShowHints(bool enabled)
	{
		var config = LoadOrCreate();
		config.SetValue("gameplay", "show_hints", enabled);
		return config.Save(SettingsPath);
	}

	public static Error SaveGameplayPreferences(
		bool showTutorials,
		bool battleMouseCameraPan,
		bool starMapMouseCameraPan,
		bool invertHorizontalCameraMovement,
		bool invertVerticalCameraMovement,
		float battleCameraSensitivity,
		bool showActionLog,
		bool autoUnpauseOnMove)
	{
		var config = LoadOrCreate();
		config.SetValue("gameplay", "show_tutorials", showTutorials);
		config.SetValue("gameplay", "battle_mouse_camera_pan", battleMouseCameraPan);
		config.SetValue("gameplay", "starmap_mouse_camera_pan", starMapMouseCameraPan);
		config.SetValue("gameplay", "invert_horizontal_camera_movement", invertHorizontalCameraMovement);
		config.SetValue("gameplay", "invert_vertical_camera_movement", invertVerticalCameraMovement);
		config.SetValue("gameplay", "battle_camera_sensitivity", NormalizeBattleCameraSensitivity(battleCameraSensitivity));
		config.SetValue("gameplay", "show_action_log", showActionLog);
		config.SetValue("gameplay", "auto_unpause_on_move", autoUnpauseOnMove);
		return config.Save(SettingsPath);
	}

	internal static ConfigFile LoadOrCreateConfig() => LoadOrCreate();

	private static float ReadVolume(ConfigFile config, string key, float defaultValue) =>
		Mathf.Clamp(config.GetValue("audio", key, defaultValue).AsSingle(), 0f, 1f);

	private static void WriteVolume(ConfigFile config, string key, float linear) =>
		config.SetValue("audio", key, Mathf.Clamp(linear, 0f, 1f));

	private static void ApplyBusVolume(string busName, float linear)
	{
		var bus = AudioServer.GetBusIndex(busName);
		if (bus < 0)
			throw new InvalidOperationException($"Missing audio bus '{busName}'.");

		AudioServer.SetBusVolumeDb(bus, linear <= 0f ? -80f : Mathf.LinearToDb(linear));
	}

	public static void ApplyVideoConfig(VideoConfig video)
	{
		var window = (Window)((SceneTree)Godot.Engine.GetMainLoop()).Root;
		var resolution = NormalizeResolution(video.Resolution.X, video.Resolution.Y);
		window.ContentScaleMode = Window.ContentScaleModeEnum.Viewport;
		window.ContentScaleAspect = Window.ContentScaleAspectEnum.Keep;
		window.ContentScaleSize = DesignCanvasSize;
		window.ContentScaleFactor = NormalizeUiScale(video.UiScale);
		window.Scaling3DScale = 1f;

		if (video.Mode == DisplayMode.Windowed)
		{
			window.Mode = Window.ModeEnum.Windowed;
			window.Size = resolution;
			window.MoveToCenter();
			return;
		}

		window.Mode = Window.ModeEnum.Fullscreen;
	}

	public static Vector2I NormalizeResolution(int width, int height)
	{
		if (TryFindResolution(width, height, out var resolution))
			return resolution;

		return DesignCanvasSize;
	}

	public static Vector2I FitResolutionToScreen(Vector2I screenSize, float screenScale)
	{
		var scale = screenScale > 0f ? screenScale : 1f;
		var effectiveSize = new Vector2I(
			Mathf.RoundToInt(screenSize.X / scale),
			Mathf.RoundToInt(screenSize.Y / scale));

		foreach (var resolution in SupportedResolutions)
		{
			if (resolution.X <= effectiveSize.X && resolution.Y <= effectiveSize.Y)
				return resolution;
		}

		return SupportedResolutions[^1];
	}

	public static float NormalizeUiScale(float uiScale)
	{
		var closest = SupportedUiScales[0];
		var closestDistance = Mathf.Abs(uiScale - closest);
		foreach (var candidate in SupportedUiScales)
		{
			var distance = Mathf.Abs(uiScale - candidate);
			if (distance < closestDistance)
			{
				closest = candidate;
				closestDistance = distance;
			}
		}

		return closest;
	}

	public static bool TryFindResolutionIndex(int width, int height, out int index)
	{
		for (var i = 0; i < SupportedResolutions.Length; i++)
		{
			if (SupportedResolutions[i].X == width && SupportedResolutions[i].Y == height)
			{
				index = i;
				return true;
			}
		}

		index = 0;
		return false;
	}

	private static Vector2I DefaultResolution() =>
		FitResolutionToScreen(DisplayServer.ScreenGetSize(), DisplayServer.ScreenGetScale());

	private static bool TryFindResolution(int width, int height, out Vector2I resolution)
	{
		foreach (var candidate in SupportedResolutions)
		{
			if (candidate.X == width && candidate.Y == height)
			{
				resolution = candidate;
				return true;
			}
		}

		resolution = default;
		return false;
	}

	private static bool TryLoad(out ConfigFile? config)
	{
		config = new ConfigFile();
		return config.Load(SettingsPath) == Error.Ok;
	}

	private static ConfigFile LoadOrCreate()
	{
		var config = new ConfigFile();
		config.Load(SettingsPath);
		return config;
	}
}
