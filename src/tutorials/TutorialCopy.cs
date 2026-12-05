using GrimSpace.Application;

namespace GrimSpace.Tutorials;

/// <summary>Player-visible tutorial strings. Hotkeys use <see cref="GameInputBindings.RichLabel"/>.</summary>
internal static class TutorialCopy
{
	public static string ShieldApproach =>
		$"You are in combat simulation mode, here you can plan out your actions and undo anything.\n\n" +
		$"Move to the marked location {GameInputBindings.RichLabel("battle_primary_click")} and match its heading to face the enemy, an icon should appear.";

	public const string PickMoveHeading =
		"Navigating in 3d space needs 2 movement inputs. You now need to choose your heading and roll direction.";

	public const string FixMoveHeading = "Choose the highlighted heading, then click it to confirm.";

	public static string FixMoveRoll =>
		$"Your ship is rolled. Use {GameInputBindings.RichLabel("battle_roll_clockwise")} to make it upright (gold part of ship on top), then click the highlighted heading.";

	public const string ConfirmMoveHeading = "Click the highlighted heading to confirm your move.";

	public static string CameraControls =>
		$"3 Dimensional space is hard to navigate, make full use of the camera controls:\n- HOLD {GameInputBindings.RichLabel("battle_camera_orbit")} and drag to orbit.\n" +
		$"- Move camera with {GameInputBindings.RichLabel("battle_pan_up")} {GameInputBindings.RichLabel("battle_pan_left")} " +
		$"{GameInputBindings.RichLabel("battle_pan_down")} {GameInputBindings.RichLabel("battle_pan_right")}, " +
		$"{GameInputBindings.RichLabel("battle_pan_vertical_up")} / {GameInputBindings.RichLabel("battle_pan_vertical_down")} for height, " +
		$"- Press {GameInputBindings.RichLabel("battle_focus")} to refocus on your ship.";

	public static string QueueShieldShot =>
		$"Select the highlighted ability in the ability bar or use hotkey {GameInputBindings.RichLabel("battle_ability_1")} to queue a shot at the enemy ship.";

	public static string WeaponsAndMovement => "All actions generate Heat.\nWeapons cost nothing but have a cooldown.\nMovement costs Action Points.\nChanging direction and rolling costs Maneuver Points.";

	public static string UndoShieldShot =>
		"You can break shields, but it's less efficient than finding an exposed side.\n\n" +
		$"Press Undo {GameInputBindings.RichLabel("battle_undo")}.";

	public static string FindKillShot =>
		$"Go around the shields and queue a killing shot with the Lightning Cannon.\nYou can Undo {GameInputBindings.RichLabel("battle_undo")} until you find the correct side.\nCamera controls are pinned to the top of screen.";

	public static string ExecuteKillShot =>
		$"The preview predicts a kill. Press Execute {GameInputBindings.RichLabel("battle_end_turn")} to commit your plan.";

	public const string MoveToMarkedGhostAssistance = "Move to the marked location.";

	public const string QueueShieldShotAssistance =
		"Match the marked pose and queue the lightining cannon to hit the enemy ship's front shield.";

	public const string QueueKillShotAssistance =
		"Queue a killing shot against the nearby ship, any unshielded side will do.";

	public static string UndoAndRetryAssistance =>
		$"Press {GameInputBindings.RichLabel("battle_undo")} to undo and try again.";

	public const string TryAgainAction = "Try again";

	public const string EndBattleDialog =
		"Target destroyed. These are the basics of combat, use them to your advantage. " +
		"Look for unshielded directions, preview your attacks, and Execute when you're ready.";

	public const string TutorialGraduationMessage =
		"Tutorial completed — explore the world, earn resources, and don't forget to upgrade your ship and heal! " +
		"You can redo tutorial by reactivating it in settings and starting a new game.";
}
