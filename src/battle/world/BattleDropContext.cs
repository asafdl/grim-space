namespace GrimSpace.Battle.World;

public sealed record BattleDropContext
{
	public int Seed { get; }
	public double CoreProgressionMultiplier { get; }
	public bool IsScriptedFirstTutorialBattle { get; }

	public BattleDropContext(
		int Seed,
		double CoreProgressionMultiplier,
		bool IsScriptedFirstTutorialBattle)
	{
		if (!double.IsFinite(CoreProgressionMultiplier)
			|| CoreProgressionMultiplier < 1
			|| CoreProgressionMultiplier > 3.5)
			throw new ArgumentOutOfRangeException(nameof(CoreProgressionMultiplier));

		this.Seed = Seed;
		this.CoreProgressionMultiplier = CoreProgressionMultiplier;
		this.IsScriptedFirstTutorialBattle = IsScriptedFirstTutorialBattle;
	}

	public static BattleDropContext Default(int seed) => new(seed, 1, false);
}
