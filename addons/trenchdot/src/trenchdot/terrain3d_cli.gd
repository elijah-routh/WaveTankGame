extends SceneTree
## Exports the TrenchDot cache of a Terrain3D data folder, applies the edits TrenchDot left pending in it, or changes
## its region size and vertex spacing, without opening the editor:
## godot --headless --path <project> --script res://addons/trenchdot/src/trenchdot/terrain3d_cli.gd -- export|apply <dir>
## godot --headless --path <project> --script res://addons/trenchdot/src/trenchdot/terrain3d_cli.gd -- settings <dir> <region size> <vertex spacing>
##
## The last line printed is a JSON result, the exit code is 0 on success. Without a scene to read them from, the vertex
## spacing, material and save settings stay those of the last manifest, or for a new cache those of the material in the
## folder and Terrain3D's defaults, with the vertex spacing of the region file saved last. That spacing also wins over a
## manifest that holds a region size or spacing change Godot had not saved yet. The textures are those of
## the assets in the folder, or the last manifest's when it has none. No region counts as dirty here, nobody can have
## unsaved edits in it. Instances keep their heights, the meshes they use live in the scene, which is also why
## settings refuses a folder with instances, see [method TrenchDotTerrain3DCache.rewrite_settings].

const TERRAIN_CLASS := &"Terrain3D"
const USAGE := "usage: -- export|apply <data folder>, or -- settings <data folder> <region size> <vertex spacing>"
## How many arguments each command takes, the command included.
const ARGUMENTS := { "export": 2, "apply": 2, "settings": 4 }

func _initialize() -> void:
	_run.call_deferred(OS.get_cmdline_user_args())

## Returns why the CLI cannot run with these arguments, or an empty string when it can.
static func refusal(args: PackedStringArray, terrain_class := TERRAIN_CLASS) -> String:
	if args.is_empty() or args.size() != ARGUMENTS.get(args[0], -1):
		return USAGE
	if args[0] == "settings":
		if not args[2].is_valid_int() or not args[3].is_valid_float():
			return USAGE
		var invalid := TrenchDotTerrain3DCache.invalid_settings(int(args[2]), float(args[3]))
		if not invalid.is_empty():
			return invalid
	var folder := TrenchDotTerrain3D._folder(args[1])
	if not DirAccess.dir_exists_absolute(folder):
		return "no Terrain3D data folder at %s" % folder
	if not ClassDB.class_exists(terrain_class):
		return "Terrain3D is not installed in this project, or the project was never opened in Godot. Open the project in Godot once."
	return ""

func _run(args: PackedStringArray) -> void:
	var error := refusal(args)
	if not error.is_empty():
		_finish({ "ok": false, "error": error })
		return
	var folder := TrenchDotTerrain3D._folder(args[1])
	var terrain := ClassDB.instantiate(TERRAIN_CLASS) as Node3D
	var previous := TrenchDotTerrain3DCache.read_manifest(folder)
	# Note: Terrain3D draws with the scene's spacing and ignores the one in the region files. Only a manifest that holds
	# a settings change the scene may never have saved lets the files stand in for the scene.
	var spacing := float(previous.get("vertex_spacing", 0.0))
	if spacing <= 0.0 or previous.has("unsaved_settings"):
		var saved := TrenchDotTerrain3DCache.region_spacing(folder)
		spacing = saved if saved > 0.0 else spacing
	if spacing > 0.0:
		terrain.set(&"vertex_spacing", spacing)
	terrain.set(&"data_directory", folder)
	root.add_child(terrain)
	await process_frame
	TrenchDotTerrain3DCache.preset_new_folder(terrain, folder)
	var adopted := TrenchDotTerrain3DCache.adopt_folder_resources(terrain, folder, true)
	if args[0] == "settings":
		var changed := TrenchDotTerrain3DCache.rewrite_settings(terrain, folder, int(args[2]), float(args[3]))
		terrain.free()
		changed.written = changed.written.map(func(l: Vector2i): return [l.x, l.y])
		changed.problems.append_array(adopted)
		_finish(changed)
		return
	var options := { "editor_open": false, "scene_values_from_cache": true }
	if args[0] == "apply":
		options["check_dirty"] = false
		options["settle_instances"] = false
		var applied := TrenchDotTerrain3DCache.apply(terrain, folder, options)
		applied.problems.append_array(adopted)
		terrain.free()
		_finish(applied)
		return
	var result := TrenchDotTerrain3DCache.export(terrain, folder, null, options)
	terrain.free()
	_finish({
		"ok": result.ok,
		"written": result.written.map(func(l: Vector2i): return [l.x, l.y]),
		"removed": result.removed,
		"problems": result.problems + adopted,
	})

func _finish(result: Dictionary) -> void:
	print(JSON.stringify(result))
	quit(0 if result.get("ok") else 1)
