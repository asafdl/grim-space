extends SceneTree

const EDGE_COLOR := Color("#75ddf0")
const HULL_COLOR := Color("#102b3a")
const CREASE_COSINE := 0.94

var viewport: SubViewport
var output_path: String
var frames := 0

func _initialize() -> void:
	_setup.call_deferred()

func _setup() -> void:
	if DisplayServer.get_name() == "headless":
		_fail("A graphical display is required to render the wireframe.")
		return
	var args := OS.get_cmdline_user_args()
	if args.size() != 6:
		_fail("Expected model resource path, output PNG path, size, and X/Y/Z rotations in degrees.")
		return
	var source := args[0]
	output_path = args[1]
	var size := args[2].to_int()
	if size <= 0 or not args[2].is_valid_int():
		_fail("Image size must be a positive integer.")
		return
	for index in range(3, 6):
		if not args[index].is_valid_float():
			_fail("Model rotations must be numbers.")
			return
	var packed := load(source) as PackedScene
	if packed == null:
		_fail("Could not load model: " + source)
		return
	var model := packed.instantiate() as Node3D
	if model == null:
		_fail("Model root is not a Node3D: " + source)
		return

	viewport = SubViewport.new()
	viewport.size = Vector2i(size, size)
	viewport.transparent_bg = true
	viewport.render_target_update_mode = SubViewport.UPDATE_ALWAYS
	root.add_child(viewport)
	var world := Node3D.new()
	viewport.add_child(world)
	world.add_child(model)
	model.rotation_degrees = Vector3(args[3].to_float(), args[4].to_float(), args[5].to_float())

	var meshes: Array[Node] = model.find_children("*", "MeshInstance3D", true, false)
	if model is MeshInstance3D:
		meshes.push_front(model)
	if meshes.is_empty():
		_fail("Model has no mesh instances: " + source)
		return
	var bounds := AABB()
	var first := true
	var hull := StandardMaterial3D.new()
	hull.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	hull.albedo_color = HULL_COLOR
	for node in meshes:
		var part := node as MeshInstance3D
		if part.mesh == null:
			_fail("Model contains a mesh instance without a mesh: " + str(part.name))
			return
		var part_bounds: AABB = part.global_transform * part.mesh.get_aabb()
		bounds = part_bounds if first else bounds.merge(part_bounds)
		first = false
		part.material_override = hull

	var extent := maxf(bounds.size.x, bounds.size.z)
	if extent <= 0.0:
		_fail("Model has no visible horizontal extent.")
		return
	var camera := Camera3D.new()
	world.add_child(camera)
	camera.projection = Camera3D.PROJECTION_ORTHOGONAL
	camera.size = extent * 1.18
	camera.position = bounds.get_center() + Vector3.UP * maxf(extent, bounds.size.y) * 3.0
	camera.far = maxf(extent, bounds.size.y) * 10.0
	camera.look_at(bounds.get_center(), Vector3.BACK)
	camera.current = true

	var edges := {}
	var precision := extent * 0.00001
	for node in meshes:
		var part := node as MeshInstance3D
		var transform := part.global_transform
		for surface in part.mesh.get_surface_count():
			if part.mesh.surface_get_primitive_type(surface) != Mesh.PRIMITIVE_TRIANGLES:
				_fail("Model contains a non-triangle mesh surface.")
				return
			var arrays := part.mesh.surface_get_arrays(surface)
			var vertices: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
			var indices: PackedInt32Array = arrays[Mesh.ARRAY_INDEX]
			if indices.is_empty():
				for index in vertices.size():
					indices.append(index)
			if indices.size() % 3 != 0:
				_fail("Model contains an invalid triangle index array.")
				return
			for index in range(0, indices.size(), 3):
				var a: Vector3 = transform * vertices[indices[index]]
				var b: Vector3 = transform * vertices[indices[index + 1]]
				var c: Vector3 = transform * vertices[indices[index + 2]]
				var normal := (b - a).cross(c - a).normalized()
				if normal.is_zero_approx():
					continue
				for pair in [[a, b], [b, c], [c, a]]:
					var p: Vector3 = pair[0]
					var q: Vector3 = pair[1]
					var pk := str(p.snapped(Vector3.ONE * precision))
					var qk := str(q.snapped(Vector3.ONE * precision))
					var key := pk + "|" + qk if pk < qk else qk + "|" + pk
					if edges.has(key):
						edges[key].append(normal)
					else:
						edges[key] = [p, q, normal]
	var lines := ImmediateMesh.new()
	var line_material := StandardMaterial3D.new()
	line_material.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	line_material.albedo_color = EDGE_COLOR
	lines.surface_begin(Mesh.PRIMITIVE_LINES, line_material)
	var offset := Vector3.UP * extent * 0.001
	var line_count := 0
	for edge in edges.values():
		var crease: bool = edge.size() == 3
		for index in range(3, edge.size()):
			if edge[2].dot(edge[index]) < CREASE_COSINE:
				crease = true
				break
		if crease:
			lines.surface_add_vertex(edge[0] + offset)
			lines.surface_add_vertex(edge[1] + offset)
			line_count += 1
	if line_count == 0:
		_fail("Model has no visible wireframe edges.")
		return
	lines.surface_end()
	var line_node := MeshInstance3D.new()
	line_node.mesh = lines
	world.add_child(line_node)

func _process(_delta: float) -> bool:
	if viewport == null:
		return false
	frames += 1
	if frames == 20:
		var error := viewport.get_texture().get_image().save_png(output_path)
		if error != OK:
			_fail("Could not save PNG: %s (error %s)" % [output_path, error])
		else:
			quit()
	return false

func _fail(message: String) -> void:
	printerr("error: " + message)
	quit(1)
