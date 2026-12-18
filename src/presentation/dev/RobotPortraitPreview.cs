using Godot;
using GrimSpace.Ui.Portraits;

namespace GrimSpace.Presentation.Dev;

public sealed partial class RobotPortraitPreview : Control
{
	/// <summary>Exports a transparent portrait, optionally with the pilot's seeded surface wear.</summary>
	public async System.Threading.Tasks.Task<Error> ExportPngAsync(int seed, string path, bool withWear = false)
	{
		if (!IsInsideTree() || DisplayServer.GetName() == "headless")
			return Error.Unavailable;
		if (string.IsNullOrWhiteSpace(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
			return Error.InvalidParameter;

		var avatar = RobotPortraitGenerator.Generate(seed);
		var viewport = new SubViewport
		{
			Size = new(640, 640), TransparentBg = true, Disable3D = true,
			RenderTargetUpdateMode = SubViewport.UpdateMode.Once,
		};
		AddChild(viewport);
		try
		{
			var portrait = new RobotPortrait
			{
				Size = viewport.Size, Parts = avatar.Parts, Body = avatar.Body,
				Palette = RobotPortraitPalette.FromColors(avatar.Colors),
			};
			viewport.AddChild(portrait);
			if (withWear)
				portrait.ApplySurfaceWear(RobotPortraitGenerator.GenerateSurfaceWear(seed));
			foreach (var layer in portrait.GetChildren().OfType<TextureRect>())
				if (layer.Texture?.ResourcePath.Contains("/backdrops/") == true)
					layer.Hide();

			await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
			using var image = viewport.GetTexture().GetImage();
			return image == null || image.GetUsedRect().HasArea() == false ? Error.Failed : image.SavePng(path);
		}
		finally
		{
			viewport.QueueFree();
		}
	}

	public override async void _Ready()
	{
		var args = OS.GetCmdlineUserArgs();
		if (args is ["--export-portrait", ..])
		{
			var withWear = args is [_, _, _, "--wear"];
			if ((!withWear && args.Length != 3) || !int.TryParse(args[1], out var seed))
			{
				GD.PushError("Usage: -- --export-portrait <seed> <output.png> [--wear]");
				GetTree().Quit(2);
				return;
			}
			var result = await ExportPngAsync(seed, args[2], withWear);
			if (result != Error.Ok)
				GD.PushError($"Could not export portrait {seed} to {args[2]}: {result}");
			GetTree().Quit(result == Error.Ok ? 0 : 1);
			return;
		}

		AddChild(new ColorRect
		{
			AnchorRight = 1f, AnchorBottom = 1f, Color = new("#111819"),
			MouseFilter = MouseFilterEnum.Ignore,
		});
		var scroll = new ScrollContainer { AnchorRight = 1f, AnchorBottom = 1f };
		AddChild(scroll);
		var margin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		foreach (var side in new[] { "left", "right", "top", "bottom" })
			margin.AddThemeConstantOverride($"margin_{side}", 24);
		scroll.AddChild(margin);
		var page = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
		page.AddThemeConstantOverride("separation", 14);
		margin.AddChild(page);
		page.AddChild(Label("ROBOT AVATAR GENERATOR", 26));
		page.AddChild(Label("SVG parts / independent eyes and mouths / muted metals / bright LED faces", 15));

		var generated = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		page.AddChild(generated);
		RobotPortrait Comparison(string title)
		{
			var column = new VBoxContainer();
			generated.AddChild(column);
			column.AddChild(Label(title, 16));
			var portrait = new RobotPortrait { CustomMinimumSize = new Vector2(400, 400) };
			column.AddChild(portrait);
			return portrait;
		}
		var clean = Comparison("ORIGINAL");
		var hero = Comparison("WORN");
		var wear = default(RobotSurfaceWear);
		var actions = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0) };
		generated.AddChild(actions);
		var randomize = new Button { Text = "Randomize", CustomMinimumSize = new Vector2(220, 48) };
		actions.AddChild(randomize);
		var summary = Label("", 15);
		actions.AddChild(summary);
		var samples = new List<RobotPortrait>();
		(CheckBox Toggle, HSlider Slider) AddEffect(string title, int initial)
		{
			var toggle = new CheckBox { ButtonPressed = true, Text = $"{title}  {initial}%" };
			var slider = new HSlider { MaxValue = 100, Step = 1, Value = initial };
			actions.AddChild(toggle);
			actions.AddChild(slider);
			slider.ValueChanged += value => toggle.Text = $"{title}  {value:0}%";
			return (toggle, slider);
		}
		var cut = AddEffect("Cut edges", 42);
		var chips = AddEffect("Chipped edges", 93);
		var scratches = AddEffect("Tool scratches", 78);
		static int Amount((CheckBox Toggle, HSlider Slider) effect) =>
			effect.Toggle.ButtonPressed ? (int)effect.Slider.Value : 0;
		void ApplyControls()
		{
			hero.ApplySurfaceWear(wear with
			{
				Cut = Amount(cut),
				Chips = Amount(chips),
				Scratches = Amount(scratches),
			});
		}
		foreach (var (toggle, slider) in new[] { cut, chips, scratches })
		{
			toggle.Toggled += enabled =>
			{
				slider.Editable = enabled;
				ApplyControls();
			};
			slider.ValueChanged += _ => ApplyControls();
		}
		void ShowSeed(int seed, bool randomizeWear = false)
		{
			var avatar = RobotPortraitGenerator.Generate(seed);
			clean.Parts = hero.Parts = avatar.Parts;
			clean.Palette = hero.Palette = RobotPortraitPalette.FromColors(avatar.Colors);
			clean.Body = hero.Body = avatar.Body;
			wear = RobotPortraitGenerator.GenerateSurfaceWear(seed);
			if (randomizeWear)
			{
				cut.Slider.Value = wear.Cut;
				chips.Slider.Value = wear.Chips;
				scratches.Slider.Value = wear.Scratches;
			}
			ApplyControls();
			summary.Text = $"Seed: {seed}\n{avatar.Parts.Eyes} eyes / {avatar.Parts.Mouth} mouth\n{avatar.Parts.Screen} screen\nCracks: {avatar.Parts.Cracks} / Tape: {avatar.Parts.Tape}\nRust: {avatar.Parts.Rust}";
			foreach (var sample in samples)
			{
				var next = RobotPortraitGenerator.Generate(Random.Shared.Next());
				sample.Parts = next.Parts;
				sample.Palette = RobotPortraitPalette.FromColors(next.Colors);
				sample.Body = next.Body;
			}
		}
		randomize.Pressed += () => ShowSeed(Random.Shared.Next(), randomizeWear: true);
		var gallery = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		page.AddChild(gallery);
		for (var i = 0; i < 6; i++)
		{
			var sample = new RobotPortrait
			{
				CustomMinimumSize = new Vector2(180, 180),
				SizeFlagsHorizontal = SizeFlags.ExpandFill,
			};
			samples.Add(sample);
			gallery.AddChild(sample);
		}
		ShowSeed(149651);
		page.AddChild(Label("BODY PROPORTIONS", 19));
		var bodies = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
		page.AddChild(bodies);
		var bodyParts = new RobotPortraitParts(
			Eyes: RobotEyes.Friendly, Mouth: RobotMouth.Friendly,
			Cracks: RobotCracks.Hairline, Tape: RobotTape.Shoulder, Rust: RobotRust.Seams,
			CrackPlacement: new(RobotWearLocation.Screen, 160, 98, 0, 1),
			TapePlacement: new(RobotWearLocation.RightShoulder, 224, 288, 0, .65f));
		foreach (var (name, body) in new (string, RobotPortraitBody)[]
		{
			("Fat", new(RobotPortraitBody.WideWidth, 1f)),
			("Thin", new(RobotPortraitBody.ThinWidth, 1f)),
			("Short", new(1f, RobotPortraitBody.ShortHeight)),
			("Tall", new(1f, RobotPortraitBody.TallHeight)),
		})
		{
			var tile = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
			bodies.AddChild(tile);
			var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
			tile.AddChild(row);
			row.AddChild(new RobotPortrait { Body = body, Parts = bodyParts, CustomMinimumSize = new Vector2(210, 210) });
			tile.AddChild(new Label { Text = name, HorizontalAlignment = HorizontalAlignment.Center });
		}
	}

	private static Label Label(string text, int size)
	{
		var label = new Label { Text = text };
		label.AddThemeFontSizeOverride("font_size", size);
		label.AddThemeColorOverride("font_color", new Color("#cbd0bb"));
		return label;
	}
}
