using Godot;

namespace GrimSpace.Presentation;

internal static class FleetFlagAssets
{
	internal readonly record struct Flag(string Id, string Name)
	{
		internal Texture2D LoadTexture() =>
			GD.Load<Texture2D>($"res://assets/ui/map/flags/{Id}.svg")
			?? throw new InvalidOperationException($"Could not load fleet flag '{Id}'.");
	}

	internal static readonly IReadOnlyList<Flag> All =
	[
		new("01-copper-crossing", "Copper Crossing"),
		new("02-red-horizon", "Red Horizon"),
		new("03-violet-wedge", "Violet Wedge"),
		new("04-gold-pennant", "Gold Pennant"),
		new("05-green-chevron", "Green Chevron"),
		new("06-cyan-split", "Cyan Split"),
	];

	internal static Flag Get(string id)
	{
		foreach (var flag in All)
		{
			if (flag.Id == id)
				return flag;
		}

		throw new InvalidDataException($"Unknown fleet flag '{id}'.");
	}
}
