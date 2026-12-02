---
name: using-gimp-mcp
description: Use when working with GIMP through MCP, editing or separating artwork, removing objects from flattened images, inspecting layer masks, or troubleshooting images that are loaded but have no visible canvas.
---

# Using GIMP MCP

Use native GIMP operations and verify the user's intended visual result, not just successful tool responses. A cutout, a reconstructed background, and a finished composition are three different deliverables.

## Establish Scope and Capability

- Identify the source image, requested changes, and output location. Inspect actual dimensions, layers, transparency, and visible artwork before editing.
- Determine whether the source is layered or flattened. Moving an object in a flattened image exposes pixels that were never recorded.
- If the user needs a finished composition, assess background reconstruction before extracting objects. Transparent holes are not a substitute for object removal.
- GIMP's Clone and Heal tools can reconstruct from existing pixels. Content-aware or generative inpainting requires an available implementation; do not assume an installed plugin or MCP capability.
- Treat sparse space behind small ships differently from scenery hidden behind large robots. Demonstrate one representative repair before promising the complete edit.
- The setup used when authoring this guide was GIMP MCP 0.7.0 with GIMP 3.2.8. Discover current capabilities rather than assuming version compatibility.

## Connection and Tool Discovery

1. Discover the GIMP tools through tool search before calling deferred tools.
2. Use `check_server` / `get_gimp_info` when connection or version is uncertain, then `list_images` and `list_layers`.
3. Use `get_image_bitmap` or `get_state_snapshot` to inspect the actual composite. A successful connection does not establish that an image is displayed or an edit is usable.
4. Prefer dedicated GIMP MCP tools for supported operations. Use `call_api` only for missing native operations such as polygon selections, masks, and Clone/Heal.
5. If the user requests GIMP-only editing, do not switch to Pillow, OpenCV, external pixel-processing scripts, or generated patches imported as layers. Explain that `call_api` uses Python syntax to invoke native GIMP operations. If Python itself is prohibited, use dedicated tools and report unsupported operations.

### Common Tools

| Need | Tools / native operations |
| --- | --- |
| Inspect connection and documents | `check_server`, `get_gimp_info`, `list_images`, `list_layers` |
| Inspect artwork | `get_image_bitmap`, `get_state_snapshot`, `get_selection_bounds` |
| Open a visible document | `open_image` |
| Add external artwork to a document | `open_image_as_layer` |
| Select pixels | `select_rectangle`, `select_by_color`, `modify_selection`, native `select_polygon` |
| Isolate and organize | `duplicate_layer`, `set_layer_properties`, native layer masks |
| Reconstruct missing background | Native `Gimp.clone` / `Gimp.heal`, or a verified installed plugin |
| Preserve editable work | `save_xcf` |
| Export a viewing copy | `export_image` |

Tool names and parameters must come from the current tool definitions, not this table alone.

## Safe Working Document

- Preserve the source and user changes. Open the source as a separate document and save to a distinct XCF path.
- `open_image` creates a display window; check `display_opened`. A native image duplicate can exist without a canvas window.
- Image indices are positions, not stable identities. Opening another image changes the order. Re-list images after opens and resolve by image ID and path before mutations.
- Layer names can acquire suffixes. Use returned IDs or native object references; do not assume a copied or pasted layer is `image.get_layers()[0]`.
- Keep any source-reference layer hidden. A visible flattened reference beneath cutouts makes visibility toggles misleading.
- GIMP 3.x MCP undo is unsupported. Do not design a workflow around `undo`; work on disposable copies and retain a known-good checkpoint.

## Native API Protocol

`call_api` runs in a persistent PyGObject context. Send the arguments directly, not inside another tool-call envelope:

```json
{
  "api_path": "exec",
  "args": [
    "pyGObject-console",
    [
      "print([(image.get_id(), image.get_name()) for image in Gimp.get_images()])"
    ]
  ]
}
```

- Each code string must be syntactically complete. Put an entire loop, conditional, or `try/finally` in one string.
- Variables persist and can become stale. Re-resolve the intended image and layer before a new editing phase.
- If a later string raises, earlier strings may already have mutated the document, and their printed output can be lost. Inspect current state before retrying.
- Check native operation return values. GIMP can return `False` or `None` without raising; inspect `Gimp.get_pdb().get_last_error()`.
- Inspect unfamiliar methods with `__doc__` / `dir` before use. Do not guess signatures repeatedly.
- Use `Gimp.RunMode.NONINTERACTIVE` for file/PDB procedures that support it; otherwise they can block on dialogs.
- Scope context changes with `Gimp.context_push()` and `Gimp.context_pop()`, preferably in `try/finally`.
- After native edits call `Gimp.displays_flush()`, then inspect a fresh bitmap.

### API Details Verified in This Setup

| Operation | Detail |
| --- | --- |
| Enumerate | `Gimp.get_images()` and `image.get_layers()` |
| Duplicate a document | `image.duplicate()`; does not itself establish a visible display |
| Copy a layer | `layer.copy()` followed by checked `image.insert_layer(...)` |
| Convert pasted content | Keep the object returned by `Gimp.edit_paste(...)[0]`; pass it to `Gimp.floating_sel_to_layer(...)` |
| Polygon | `image.select_polygon(operation, [x1, y1, x2, y2, ...])` |
| Save selection | `Gimp.Selection.save(image)` returns a channel |
| Selection mask | `layer.create_mask(Gimp.AddMaskType.SELECTION)`, then checked `layer.add_mask(mask)` |
| Pixel inspection | `drawable.get_pixel(x, y).get_rgba()` |
| Mask inspection | Inspect grayscale values: black hides, white shows. A mask sample can have alpha 1 even where it hides the layer |
| Native Clone | `Gimp.clone(drawable, src_drawable, Gimp.CloneType.IMAGE, src_x, src_y, strokes)` |
| Native Heal | `Gimp.heal(drawable, src_drawable, src_x, src_y, strokes)` |
| Procedure lookup | `Gimp.get_pdb().lookup_procedure(name)`; inspect `get_arguments()` |
| Procedure search | `query_procedures(name, blurb, help, help_id, authors, copyright, date, proc_type)` takes eight string arguments |

There is no `Gimp.Image.set_name()` in the tested setup; save to the intended filename. Dynamics use `Gimp.context_enable_dynamics(False)`, not `context_set_dynamics_enabled`.

## Selections and Coordinates

- Preview dimensions may differ from source dimensions. Derive coordinates from actual image size and bounded source-resolution crops, not an eyeballed scaled preview.
- `get_image_bitmap` regions use `origin_x`, `origin_y`, `width`, `height`. `get_state_snapshot` regions use `x`, `y`, `width`, `height`.
- Account for layer offsets when inspecting drawable-local pixels or moving cropped layers. Keep image-space and layer-local coordinates distinct.
- A color selection with `REPLACE` discards an earlier rectangle. Select by color first, then intersect with the target rectangle or polygon.
- Match the entire object, including distressed lettering, shadows, engine glow, and trails. Bright-color selection alone can omit dark hulls and pick up similarly colored nebulae.
- Inspect selected interiors as well as bounds. Bounds can be correct while the mask contains only outlines.
- In the tested setup, a `Gimp.Selection.sharpen(...)` call changed a known selected interior sample from white to black. This is an observed environment-specific failure, not a confirmed general GIMP bug. Avoid relying on it; inspect before/after samples and use verified selection operations.
- Hidden channels, selected channels, mask-edit state, feathering, antialiasing, and sample-merged settings can affect subsequent operations. Inspect them when results are surprising.

## Genuine Layer Separation

1. Create a selection that includes one complete object and inspect it against the source.
2. Copy the source layer and use the selection as its layer mask. Retain the returned layer object.
3. Exclude the same selected pixels from the background, using an inverse mask or an equivalent checked operation.
4. Repeat for other objects; exclude the union of their masks from the background.
5. Keep the unmodified reference hidden. Show each cutout alone, then hide it with the background visible.
6. With all intended layers visible, compare the composite against the original. Check seams and partially transparent edges; complementary soft masks can change the composite's opacity.

**Correct cutout-only result:** hiding the title removes its pixels and exposes transparency.
**Incorrect claim:** duplicating lettering above an unchanged visible background and calling it independent.
**Finished object removal:** hiding the object exposes plausible reconstructed scenery, not transparency or a recognizable silhouette.

If only cutouts were requested, label background holes explicitly. If a finished edit was requested, cutouts alone are incomplete; obtain agreement before changing the deliverable.

## Background Reconstruction

- Preserve an untouched sampling source. Repair on a separate working layer so failed attempts can be discarded without losing selections.
- Test one small area with native Clone/Heal. Choose samples with matching lighting, texture, and perspective.
- Verify brush, size, hardness, opacity, dynamics, selection, and source/destination coordinates.
- Provide sufficiently dense stroke coordinates and inspect coverage. Sparse endpoints did not establish reliable continuous coverage in the attempted repairs.
- Expand the repair beyond highlights to cover hulls, glow, trails, and cast shadows. Filling just bright title pixels leaves a readable title silhouette.
- Reject repeated tiles, rectangular patches, stretched trails, cloned neighboring objects, and seams at native resolution.
- A successful Clone/Heal return value only proves the operation ran. It does not prove that the reconstruction looks acceptable.
- If the representative repair fails, stop and explain the limitation. Do not scale up an unproven technique or hide a bad repair beneath the original object.
- Verify plugin availability through the current PDB before offering content-aware fill. Resynthesizer/inpainting procedures were not found in the tested setup; this is not a permanent capability guarantee.

## Save, Verify, and Hand Off

1. Save a distinctly named XCF with editable layers and masks.
2. Before raster export, read the current `flatten` behavior. `export_image` defaults to `flatten=True`; preserve the working document and use a disposable copy if needed. Avoid `flatten_image` on the editable deliverable.
3. Recheck the layer stack and visibility, not just file-save success. Inspect an isolated object, background without that object, and the final composite.
4. Give the user the XCF for editing and an optional PNG for ordinary viewing. Clearly label incomplete cutouts versus finished artwork.
5. Verify the canvas is displayed. A Layers list and an image entry are not proof that the canvas exists; double-clicking the entry did not fix the display-less document in the tested setup.
6. If needed, use `open_image` on the saved XCF and check `display_opened`. Do not guess repeatedly at UI remedies. Computer Use, if chosen, requires its own permissions and must not be bypassed.
7. Leave useful layers visible, reference layers hidden, and no discarded repair layers in the deliverable. Clean only known temporary files created for the task.

## Acceptance Checks

- **Isolation:** each extracted object appears alone with the rest of the artwork transparent.
- **Independence:** hiding the object actually removes it; no visible reference layer restores it underneath.
- **Reconstruction:** if required, the revealed background is plausible and free of obvious holes, residual objects, and clone artifacts.
- **Persistence:** the saved XCF preserves the intended layers and masks.
- **Presentation:** the image has a visible canvas, the user knows which file to open, and the reported outcome matches the visual evidence.

These are checks to perform, not claims that a usable background-reconstruction workflow was established. The cutout experiment demonstrated native mask operations but did not deliver the requested finished composition.
