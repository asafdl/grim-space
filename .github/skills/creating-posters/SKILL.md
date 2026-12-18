---
name: creating-posters
description: Use when creating or revising Grim Space in-world posters, robot advertisements, 2D billboards or shop signs, or when a Godot PosterDisplay has dark corners, misplaced handles or stale artwork.
---

# Creating Grim Space posters

Posters have two goals: reveal lore through everyday signs, ads and propaganda, and make the game's robot avatars feel familiar in the world. Keep the generated avatar style recognizable. Players can read the robots as mascots or portraits of actual machines; either works.

## Learnings

- **Vary the tone.** Let the speaker and purpose guide the wording. Sincere recruitment appeals and mundane service notices belong alongside dark humor. Not every poster needs a punchline.
- **Vary the layout.** Treat Memory Wipe as a readability reference, not a text / avatar / text template. Try a group portrait for recruitment or a small avatar beside a large timetable for a transit notice. Keep faction branding consistent where applicable.
- **Keep batches simple.** A concept, short copy and a rough layout are enough to start.

## Design the graphic

Keep the artwork reusable: GIMP owns the graphic; Godot owns perspective, display finish and glow.

1. Inspect the destination artwork and [Memory Wipe](../../../assets/posters/memory-wipe.png). Pick the sign's proportions, a short pitch, a limited palette and one focal point. Judge readability at placement size.
2. For a mascot, choose a generated expression and palette that sell the pitch. Record the seed and inspect the transparent render. Use `--wear` for the game's textured casing; omit for clean art.
3. **Use `using-gimp-mcp`** for GIMP work. Keep background, frame, decorations, mascot and editable text separate. Check installed fonts before choosing. Candidates: Audiowide, Russo One, Zen Dots, Bruno Ace, Bungee Inline and Tourney.

**Example:** `FRESH START / MEMORY / WIPE` pairs a pleased Naval robot with ice-blue and amber Audiowide lettering on navy. To reproduce the mascot, run from the project root with a fresh absolute output path:

```bash
source scripts/godot-export-env.sh
godot_export_env
"$GODOT" --path "$PWD" --scene res://scenes/dev/robot_portrait_preview.tscn \
  -- --export-portrait 30235281 /absolute/path/mascot.png --wear
```

## Export and preview

- Save the layered XCF outside runtime assets. Export a straight-on RGBA PNG with `flatten=false`. For rounded signs, mask the background just inside the frame stroke, then trim fully transparent rows and columns on the export copy. Keep antialiased corners. The alpha bounding box must span the entire PNG.
- **Stop for user validation.** Show the straight-on PNG and link the layered XCF. Wait for explicit approval before launching Godot. If the user requests changes, show the revised proof and pause again.
- Use **`godot-scene-debug`** to render a temporary copy of [the comparison scene](../../../scenes/dev/poster_display_preview.tscn) referencing the new texture. Check lettering, facial details and edges at game scale. Show the result and wait for separate approval before changing production artwork or placements.
- Once approved, import `assets/posters/<slug>.png`. For placement, instance [PosterDisplay](../../../scenes/poster_display.tscn), assign **Texture**, then use **Edit Polygon** to drag the four existing corners. Keep the quad convex. For replacements, preserve the existing polygon and transform.
- Under **Inspector > Instance Shader Parameters**, choose **Finish** (Neon, Screen or LED) and **Glow Strength** (0 off, 1 default, 3 maximum). Verify the actual placement with the node deselected.

## Common mistakes

| Symptom | Check |
|---|---|
| Dark square corners | Check exported alpha, not just the XCF mask. |
| Handles outside the frame | Trim transparent padding rather than compensating with polygon edits. |
| Preview updated but editor still shows old art | Confirm the instance texture path, then select the PNG in FileSystem and choose **Import > Reimport**. |
