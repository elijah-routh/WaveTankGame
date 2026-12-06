@tool
class_name TrenchDotTerrain3DCache extends RefCounted
## Exports what a Terrain3D node holds in memory to the cache TrenchDot reads, in [code]<data folder>/.trenchdot/[/code].
##
## Godot is the only reader and writer of Terrain3D's own files. TrenchDot reads [code]manifest.json[/code] and one
## [code]regions/terrain3d_XX_YY.td3r[/code] per region from here, the layout crates/td_formats/src/terrain3d_cache.rs
## documents. Every file is written to [code].tdpart[/code] first and renamed, so TrenchDot never reads half of one.

const DIR_NAME := ".trenchdot"
const FORMAT := "trenchdot-terrain3d"
const VERSION := 1
const MANIFEST := "manifest.json"
const REGION_EXT := ".td3r"
const PART_SUFFIX := ".tdpart"
## The newest Terrain3D data version this exporter was checked against. Newer data still exports, with a problem.
const TESTED_DATA_VERSION := 1.1
const THUMBNAIL_SIZE := 64
const ALBEDO_SIZE := 512
## Albedos keep Terrain3D's height in alpha. The format is hashed, so a cache an older addon wrote in RGB is written again.
const ALBEDO_FORMAT := Image.FORMAT_RGBA8
## How many apply reports the manifest keeps, newest last.
const APPLIED_KEPT := 16
## How many backups [method rewrite_settings] keeps, the oldest go first.
const BACKUPS_KEPT := 3
## The region sizes Terrain3D takes, and the vertex spacing it keeps to.
const REGION_SIZES := [64, 128, 256, 512, 1024, 2048]
const MIN_SPACING := 0.25
const MAX_SPACING := 100.0
## Terrain3D keeps region locations from minus this to this minus one on each axis.
const REGION_LIMIT := 16

const _MAGIC := "TD3R"
const _FLAG_COLOR := 1
const _HEADER_SIZE := 60
const _BASE_MAGIC := "BASE"
const _TRAILER_SIZE := 40
const _PENDING_FORCE := 1
const _PENDING_REMOVE := 2
const _NO_BASE := "0000000000000000000000000000000000000000000000000000000000000000"
## Terrain3DRegion.MapType, by value because no addon script may name a Terrain3D class.
const _TYPE_HEIGHT := 0
const _TYPE_CONTROL := 1
const _TYPE_COLOR := 2
const TYPE_MAX := 3
## The color and roughness of a region nobody painted, Terrain3D's COLOR_ROUGHNESS.
const _BLANK_COLOR := Color(1.0, 1.0, 1.0, 0.5)
const _NEEDED := [&"get_region_locations", &"get_region"]
const _NEEDED_TO_APPLY := [&"get_regions_all", &"add_region_blank", &"remove_region", &"update_maps", &"save_region"]

static func cache_dir(data_directory: String) -> String:
	return data_directory.path_join(DIR_NAME)

## Terrain3D's file name for the region at [param loc] without its extension, terrain3d-01_02 for (-1, 2).
static func region_stem(loc: Vector2i) -> String:
	var part := func(v: int) -> String: return "-%02d" % -v if v < 0 else "_%02d" % v
	return "terrain3d%s%s" % [part.call(loc.x), part.call(loc.y)]

## The vertex spacing of the region file in [param data_directory] that was saved last, 0 without one. A save writes
## only the regions it changed, each with the spacing the node has then, so older files may hold another spacing.
static func region_spacing(data_directory: String) -> float:
	var files := Array(DirAccess.get_files_at(data_directory)).filter(func(file: String): return parse_region_file(file) != null)
	if files.is_empty():
		return 0.0
	files.sort()
	var newest: String = files[0]
	for file: String in files:
		if FileAccess.get_modified_time(data_directory.path_join(file)) > FileAccess.get_modified_time(data_directory.path_join(newest)):
			newest = file
	var region := ResourceLoader.load(data_directory.path_join(newest), "", ResourceLoader.CACHE_MODE_IGNORE)
	return float(region.get(&"vertex_spacing")) if region and &"vertex_spacing" in region else 0.0

## The location of the Terrain3D region file named [param file], terrain3d-01_02.res for (-1, 2), null for any other
## file.
static func parse_region_file(file: String) -> Variant:
	var found := RegEx.create_from_string("^terrain3d([-_])(\\d{2})([-_])(\\d{2})\\.res$").search(file)
	if not found:
		return null
	var x := int(found.get_string(2)) * (-1 if found.get_string(1) == "-" else 1)
	var y := int(found.get_string(4)) * (-1 if found.get_string(3) == "-" else 1)
	return Vector2i(x, y)

static func region_path(data_directory: String, loc: Vector2i) -> String:
	return cache_dir(data_directory).path_join("regions").path_join(region_stem(loc) + REGION_EXT)

## Exports [param terrain] to the cache of [param data_directory]. [param regions] limits the region files written to
## those locations and regions the cache lacks, null writes every region whose hash changed, an empty array only
## rewrites the manifest. The files of regions that are gone are always removed. [param options]:
## [code]editor_open[/code] and [code]map_transform_identity[/code] go into the manifest as they are,
## [code]textures[/code] rewrites the texture list and images (by default only when [param regions] is null),
## [code]scene_values_from_cache[/code] keeps the material, ocean and resources of the last manifest, and its textures
## when the node has none, for the CLI that has no scene to read them from. A manifest that names no ocean or resources keeps
## naming none, so a later export with the scene still upgrades it. [code]unsaved_settings[/code] holds the
## region size and vertex spacing a settings change replaced, the manifest keeps the first one it got until no region
## is unsaved, which tells the CLI the region files may hold settings the manifest lost. A [param regions] list is
## widened to every region when the manifest names another region size or vertex spacing than the node has.
## [code]scene_vertex_spacing[/code] names the spacing the scene's node has to take after [method rewrite_settings],
## exports with [code]scene_values_from_cache[/code] keep it and exports from the scene drop it unless their
## [param options] name it too. Returns
## [code]ok[/code], [code]written[/code] and [code]removed[/code] region locations and [code]problems[/code].
static func export(terrain: Object, data_directory: String, regions: Variant = null, options := {}) -> Dictionary:
	var result := { "ok": false, "written": [], "removed": [], "problems": [] }
	var data: Object = terrain.get(&"data") if terrain else null
	if not data:
		result.problems.append("the Terrain3D node has no data yet")
		return result
	for method in _NEEDED:
		if not data.has_method(method):
			result.problems.append("Terrain3D %s lacks %s" % [_version(terrain), method])
			return result
	var cache := cache_dir(data_directory)
	var previous := read_manifest(data_directory)
	var known := {}
	for entry in previous.get("regions", []):
		known[Vector2i(int(entry["loc"][0]), int(entry["loc"][1]))] = entry
	var spacing := float(terrain.get(&"vertex_spacing"))
	var keep_scene: bool = options.get("scene_values_from_cache", false) and previous.has("vertex_spacing")
	# Note: a manifest from an addon that did not export the look names no resources, and its material is a bare node's.
	var keep_look := keep_scene and previous.has("resources")
	# Note: a manifest written for another region size or spacing, like one that kept a settings change Godot never saved,
	# has region files and hashes of that size, so every region is exported again.
	if regions != null and settings_differ(terrain, previous):
		regions = null
	var listed := {}
	if regions is Array:
		for loc in regions:
			listed[loc] = true
	var entries: Array = []
	var dirty: Array = []
	var data_version := 0.0
	# Note: Terrain3D hands out its own region list, sorting it in place would reorder its regions.
	var locs: Array = Array(data.get_region_locations()).duplicate()
	locs.sort_custom(func(a: Vector2i, b: Vector2i) -> bool: return a.y < b.y or (a.y == b.y and a.x < b.x))
	for loc: Vector2i in locs:
		var region: Object = data.get_region(loc)
		if not region or region.get(&"deleted"):
			continue
		data_version = maxf(data_version, float(region.get(&"version")))
		if region.get(&"modified"):
			dirty.append([loc.x, loc.y])
		var old: Dictionary = known.get(loc, {})
		var path := region_path(data_directory, loc)
		var carried := regions != null and not listed.has(loc) and old.has("hash") and FileAccess.file_exists(path)
		# Note: Terrain3DData.set_height leaves the height range as it was, so it is recalculated before each export.
		if not carried and region.has_method(&"calc_height_range"):
			region.call(&"calc_height_range")
		var range_: Vector2 = region.get(&"height_range")
		var entry := { "loc": [loc.x, loc.y], "hash": "", "height_range": [range_.x, range_.y] }
		if carried:
			entry["hash"] = old["hash"]
			entry["height_range"] = old.get("height_range", entry["height_range"])
			entries.append(entry)
			continue
		var encoded := encode_region(region, loc, spacing)
		if encoded.has("problem"):
			result.problems.append(encoded["problem"])
			continue
		entry["hash"] = encoded["hash"]
		entries.append(entry)
		if _header(path) == encoded["bytes"].slice(0, _HEADER_SIZE):
			continue
		var err := write_file(path, encoded["bytes"])
		if err != OK:
			result.problems.append("could not write %s: %s" % [path, error_string(err)])
			continue
		result.written.append(loc)
	var present := {}
	for entry in entries:
		present[region_stem(Vector2i(entry["loc"][0], entry["loc"][1])) + REGION_EXT] = true
	var folder := cache.path_join("regions")
	for file in DirAccess.get_files_at(folder):
		if file.begins_with("terrain3d") and file.ends_with(REGION_EXT) and not present.has(file):
			DirAccess.remove_absolute(folder.path_join(file))
			result.removed.append(file)
	var textures: Array = previous.get("textures", [])
	# Note: an apply asks for no textures, so a manifest first written before the assets had any would stay without them
	# until a build in the editor.
	if options.get("textures", regions == null) or textures.is_empty() or (keep_scene and not keep_look):
		var fresh := _textures(terrain, cache, textures)
		if not (keep_scene and fresh.is_empty()):
			textures = fresh
	if data_version > TESTED_DATA_VERSION + 0.0001:
		result.problems.append("Terrain3D data version %.2f is newer than %.2f, the newest TrenchDot was tested with" % [data_version, TESTED_DATA_VERSION])
	var manifest := {
		"format": FORMAT,
		"version": VERSION,
		"terrain3d": _version(terrain),
		"godot": "%d.%d.%d" % [Engine.get_version_info().major, Engine.get_version_info().minor, Engine.get_version_info().patch],
		"data_version": snappedf(data_version, 0.0001),
		"region_size": int(terrain.get(&"region_size")),
		"vertex_spacing": spacing,
		"material": previous.get("material", {}) if keep_look else _material(terrain),
		"map_transform_identity": bool(options.get("map_transform_identity", previous.get("map_transform_identity", true))),
		"editor_open": bool(options.get("editor_open", false)),
		"regions": entries,
		"dirty": dirty,
		"save": previous.get("save", {}) if keep_scene else _save_settings(terrain),
		"textures": textures,
		"applied": options.get("applied", previous.get("applied", [])),
	}
	# Note: an old manifest names no ocean or resources, which a bare node cannot know either. Leaving them out keeps the
	# cache old, so the next export that has the scene reads them and replaces the look.
	var ocean: Variant = previous.get("ocean") if keep_scene else _ocean(terrain)
	if ocean != null:
		manifest["ocean"] = ocean
	var resources: Variant = previous.get("resources") if keep_scene else resource_paths(terrain)
	if resources != null:
		manifest["resources"] = resources
	var scene_spacing: Variant = options.get("scene_vertex_spacing", previous.get("scene_vertex_spacing") if keep_scene else null)
	if scene_spacing != null:
		manifest["scene_vertex_spacing"] = scene_spacing
	var unsaved: Variant = previous.get("unsaved_settings", options.get("unsaved_settings"))
	if unsaved != null and not dirty.is_empty():
		manifest["unsaved_settings"] = unsaved
	var err := write_file(cache.path_join(MANIFEST), JSON.stringify(manifest, "  ", false).to_utf8_buffer())
	if err != OK:
		result.problems.append("could not write the Terrain3D cache manifest in %s: %s" % [cache, error_string(err)])
		return result
	result.ok = true
	return result

## Whether the region size or vertex spacing of [param terrain] differs from what [param manifest] names, false for a
## manifest that names none.
static func settings_differ(terrain: Object, manifest: Dictionary) -> bool:
	if manifest.has("region_size") and int(manifest["region_size"]) != int(terrain.get(&"region_size")):
		return true
	return manifest.has("vertex_spacing") and not is_equal_approx(float(manifest["vertex_spacing"]), float(terrain.get(&"vertex_spacing")))

## Why Terrain3D cannot take [param region_size] or [param vertex_spacing] at all, empty when it can.
static func invalid_settings(region_size: int, vertex_spacing: float) -> String:
	if not region_size in REGION_SIZES:
		return "Terrain3D has no region size %d, use 64, 128, 256, 512, 1024 or 2048" % region_size
	if not (vertex_spacing >= MIN_SPACING and vertex_spacing <= MAX_SPACING):
		return "Terrain3D takes a vertex spacing from 0.25 to 100, not %s" % vertex_spacing
	return ""

## Why [param terrain] cannot take [param region_size], empty when it can. A smaller size splits every region into more
## locations, and Terrain3D crops the world to [constant REGION_LIMIT] on each axis.
static func region_size_refusal(terrain: Object, region_size: int) -> String:
	var data: Object = terrain.get(&"data") if terrain else null
	var old := int(terrain.get(&"region_size")) if terrain else 0
	if not data or region_size <= 0 or region_size >= old:
		return ""
	var ratio := old / region_size
	var low := Vector2i(REGION_LIMIT, REGION_LIMIT)
	var high := Vector2i(-REGION_LIMIT, -REGION_LIMIT)
	for loc: Vector2i in data.get_region_locations():
		low = low.min(loc * ratio)
		high = high.max(loc * ratio + Vector2i(ratio - 1, ratio - 1))
	if low.x >= -REGION_LIMIT and low.y >= -REGION_LIMIT and high.x < REGION_LIMIT and high.y < REGION_LIMIT:
		return ""
	return "region size %d would spread the regions from %s to %s, past the -%d to %d Terrain3D keeps on each axis. Keep a bigger size, or remove the outer regions first." % [region_size, low, high, REGION_LIMIT, REGION_LIMIT - 1]

## The locations of the regions of [param data] that hold Terrain3D instances.
static func regions_with_instances(data: Object) -> Array:
	var held: Array = []
	for loc: Vector2i in data.get_region_locations():
		var instances: Variant = data.get_region(loc).get(&"instances")
		for cells: Dictionary in (instances.values() if instances is Dictionary else []):
			if cells.values().any(func(cell: Array) -> bool: return not cell[0].is_empty()):
				held.append(loc)
				break
	return held

## Gives [param terrain], a Terrain3D on [param data_directory] outside any scene, [param region_size] and
## [param vertex_spacing] for good: the region files and the manifest are backed up first, see [method backup], every
## region is saved, the files of loaded locations that are gone are deleted and the cache is exported with
## [code]scene_vertex_spacing[/code]. When a region fails to save, the region files are put back from the backup and
## the cache is left as it was. Nothing is written when the folder has pending edits, which were made at the old
## settings, when a region holds instances, which a node without the scene's meshes cannot move, or when
## [method region_size_refusal] refuses the size. Returns [code]ok[/code], [code]error[/code] for a refusal, the
## [code]backup[/code] folder, the [code]written[/code] cache locations, the [code]removed[/code] cache and region
## files and [code]problems[/code].
static func rewrite_settings(terrain: Object, data_directory: String, region_size: int, vertex_spacing: float) -> Dictionary:
	var result := { "ok": false, "error": "", "backup": "", "written": [], "removed": [], "problems": [] }
	var data: Object = terrain.get(&"data") if terrain else null
	if not data or not terrain.has_method(&"change_region_size") or not data.has_method(&"save_region"):
		result.error = "Terrain3D %s cannot change the region size here" % _version(terrain)
		return result
	var pending := pending_files(data_directory)
	var held := regions_with_instances(data)
	if not pending.is_empty():
		result.error = "%s holds TrenchDot edits Godot has not applied yet, apply them before changing the region size or vertex spacing" % cache_dir(data_directory).path_join("pending")
	elif not held.is_empty():
		result.error = "the regions at %s hold Terrain3D instances, which only their scene can move. Open it in the Godot editor to change the region size or vertex spacing." % ", ".join(held.map(func(l: Vector2i) -> String: return str(l)))
	else:
		result.error = region_size_refusal(terrain, region_size)
	if not result.error.is_empty():
		return result
	result.backup = backup(data_directory, result.problems)
	if result.backup.is_empty():
		result.error = "could not back up the Terrain3D data in %s, so it was left as it was" % data_directory
		return result
	# Note: get_region_locations hands out Terrain3D's own array, which change_region_size refills.
	var loaded: Array = Array(data.get_region_locations()).duplicate()
	if int(terrain.get(&"region_size")) != region_size:
		terrain.call(&"change_region_size", region_size)
	terrain.set(&"vertex_spacing", vertex_spacing)
	var save: Dictionary = read_manifest(data_directory).get("save", {})
	var locs: Array = Array(data.get_region_locations())
	var unsaved: Array = []
	for loc: Vector2i in locs:
		data.save_region(loc, data_directory, bool(save.get("save_16_bit", false)), int(save.get("color_compress_mode", 0)))
		# Note: save_region returns nothing, a region that failed to save stays modified.
		if data.get_region(loc).get(&"modified") or not FileAccess.file_exists(data_directory.path_join(region_stem(loc) + ".res")):
			unsaved.append(str(loc))
	if not unsaved.is_empty():
		var err := _restore_regions(result.backup, data_directory)
		if err == OK:
			result.error = "could not save the regions at %s, so the region files were put back from %s" % [", ".join(unsaved), result.backup]
		else:
			result.error = "could not save the regions at %s nor put the region files back (%s), copy them from %s by hand" % [", ".join(unsaved), error_string(err), result.backup]
		return result
	for file in DirAccess.get_files_at(data_directory):
		var loc: Variant = parse_region_file(file)
		if loc == null or locs.has(loc):
			continue
		if loaded.has(loc):
			DirAccess.remove_absolute(data_directory.path_join(file))
			result.removed.append(file)
		else:
			result.problems.append("%s did not load into Terrain3D, so it was left as it was" % data_directory.path_join(file))
	var exported := export(terrain, data_directory, null, { "scene_values_from_cache": true, "scene_vertex_spacing": vertex_spacing })
	result.written = exported.written
	result.removed.append_array(exported.removed)
	result.problems.append_array(exported.problems)
	result.ok = exported.ok
	return result

## Copies the region files and the manifest of [param data_directory] to a new folder in
## [code].trenchdot/backups/[/code] named by the UTC time, and deletes the oldest past [constant BACKUPS_KEPT]. Godot
## skips dot folders, so the copies never import. Returns the new folder, or an empty string with a problem added to
## [param problems].
static func backup(data_directory: String, problems: Array) -> String:
	var backups := cache_dir(data_directory).path_join("backups")
	var now := Time.get_datetime_dict_from_system(true)
	var stamp := "%04d%02d%02d-%02d%02d%02d" % [now.year, now.month, now.day, now.hour, now.minute, now.second]
	var folder := backups.path_join(stamp)
	var n := 1
	while DirAccess.dir_exists_absolute(folder):
		n += 1
		folder = backups.path_join("%s-%d" % [stamp, n])
	var copies := { cache_dir(data_directory).path_join(MANIFEST): folder.path_join(MANIFEST) }
	for file in DirAccess.get_files_at(data_directory):
		if parse_region_file(file) != null:
			copies[data_directory.path_join(file)] = folder.path_join(file)
	var err := DirAccess.make_dir_recursive_absolute(folder)
	for from: String in copies:
		if err == OK and FileAccess.file_exists(from):
			err = DirAccess.copy_absolute(from, copies[from])
	if err != OK:
		problems.append("could not back up the Terrain3D data in %s to %s: %s" % [data_directory, folder, error_string(err)])
		_remove_folder(folder)
		return ""
	var kept := Array(DirAccess.get_directories_at(backups))
	kept.sort()
	for old: String in kept.slice(0, maxi(0, kept.size() - BACKUPS_KEPT)):
		_remove_folder(backups.path_join(old))
	return folder

## Copies the region files of [param backup_folder] over those of [param data_directory] and deletes the ones it has no
## copy of.
static func _restore_regions(backup_folder: String, data_directory: String) -> Error:
	var saved := Array(DirAccess.get_files_at(backup_folder)).filter(func(file: String) -> bool: return parse_region_file(file) != null)
	var err := OK
	for file: String in saved:
		if err == OK:
			err = DirAccess.copy_absolute(backup_folder.path_join(file), data_directory.path_join(file))
	if err == OK:
		for file in DirAccess.get_files_at(data_directory):
			if parse_region_file(file) != null and not saved.has(file):
				DirAccess.remove_absolute(data_directory.path_join(file))
	return err

static func _remove_folder(folder: String) -> void:
	for file in DirAccess.get_files_at(folder):
		DirAccess.remove_absolute(folder.path_join(file))
	DirAccess.remove_absolute(folder)

## The last manifest written for [param data_directory], empty when there is none or it is not one.
static func read_manifest(data_directory: String) -> Dictionary:
	var path := cache_dir(data_directory).path_join(MANIFEST)
	if not FileAccess.file_exists(path):
		return {}
	var parsed: Variant = JSON.parse_string(FileAccess.get_file_as_string(path))
	if not parsed is Dictionary or parsed.get("format") != FORMAT:
		return {}
	return parsed

## Gives a Terrain3D that is in the tree on a data folder without region files the region size and vertex spacing the
## manifest of that folder names, which is how a folder TrenchDot just created gets its settings. A folder with regions
## keeps what its files say. Terrain3D ignores a region size set before its data exists.
static func preset_new_folder(terrain: Node3D, data_directory: String) -> void:
	for file in DirAccess.get_files_at(data_directory):
		if parse_region_file(file) != null:
			return
	var manifest := read_manifest(data_directory)
	if manifest.has("vertex_spacing"):
		terrain.set(&"vertex_spacing", float(manifest["vertex_spacing"]))
	if manifest.has("region_size") and int(terrain.get(&"region_size")) != int(manifest["region_size"]):
		terrain.set(&"region_size", int(manifest["region_size"]))

## Gives [param terrain] the Terrain3DMaterial and Terrain3DAssets saved in [param data_directory], found by type in
## file name order. A [param fresh] node gets both. Otherwise the assets replace only missing or empty ones (no textures,
## no meshes of their own), and the material follows them only when the node's material is not saved as its own file, so a choice
## the user made is never overwritten. The ocean is left alone, a build turns it on for a node it creates when the folder's manifest has one. Returns a
## problem for each type the folder holds more than one file of.
static func adopt_folder_resources(terrain: Node3D, data_directory: String, fresh: bool) -> Array[String]:
	var found := { &"Terrain3DMaterial": [], &"Terrain3DAssets": [] }
	var files := Array(DirAccess.get_files_at(data_directory))
	files.sort()
	var header := RegEx.create_from_string("^\\[gd_resource type=\"(\\w+)\"")
	for file: String in files:
		var path := data_directory.path_join(file)
		var type := ""
		if file.get_extension() == "tres":
			var head := FileAccess.open(path, FileAccess.READ)
			var line := header.search(head.get_line() if head else "")
			type = line.get_string(1) if line else ""
		elif file.get_extension() == "res" and parse_region_file(file) == null:
			var loaded := ResourceLoader.load(path)
			for name: StringName in found:
				if loaded and loaded.is_class(name):
					type = name
		if found.has(StringName(type)):
			found[StringName(type)].append(file)
	var problems: Array[String] = []
	for type: StringName in found:
		if found[type].size() > 1:
			problems.append("the Terrain3D data in %s holds %d %s files, %s is used and %s is not" % [data_directory, found[type].size(), type, found[type][0], ", ".join(found[type].slice(1))])
	var assets: Resource = terrain.get(&"assets")
	var adopted := false
	if not found[&"Terrain3DAssets"].is_empty() and (fresh or _empty_assets(assets)):
		var path := data_directory.path_join(found[&"Terrain3DAssets"][0])
		if not assets or assets.resource_path != path:
			terrain.set(&"assets", load(path))
			adopted = true
	var material: Resource = terrain.get(&"material")
	if not found[&"Terrain3DMaterial"].is_empty() and (fresh or (adopted and (not material or saved_path(material).is_empty()))):
		terrain.set(&"material", load(data_directory.path_join(found[&"Terrain3DMaterial"][0])))
	return problems

## Note: Terrain3D puts a texture card into every empty mesh list, so one mesh made from no scene still counts as empty.
static func _empty_assets(assets: Resource) -> bool:
	if not assets:
		return true
	var meshes: Array = assets.call(&"get_mesh_list")
	return int(assets.call(&"get_texture_count")) == 0 and (meshes.is_empty() or (meshes.size() == 1 and meshes[0] and meshes[0].get(&"scene_file") == null))

## Applies the edits TrenchDot left in [code]pending/[/code] to [param terrain] through Terrain3D's API, saves the
## regions it changed, re-exports them and reports each region in the manifest's [code]applied[/code] list. A region
## is refused as [code]changed[/code] when it no longer has the hash the edit started from, and as [code]dirty[/code]
## when it has unsaved edits and [code]check_dirty[/code] is on in [param options] (the default), unless the edit is
## forced by its file or by [code]force[/code] in [param options]. Every pending file is removed, applied or not. With
## [code]snapshot[/code] in [param options] the result also holds [code]before[/code], the accepted regions as they
## were, see [method snapshot_region]. [code]settle_instances[/code] false leaves the Terrain3D instances where they
## are, for a Terrain3D without the meshes they use, which crashes moving them. The other [param options] go to
## [method export]. Returns [code]ok[/code],
## [code]accepted[/code] locations, [code]refused[/code] entries and [code]problems[/code].
static func apply(terrain: Object, data_directory: String, options := {}) -> Dictionary:
	var result := { "ok": false, "accepted": [], "refused": [], "problems": [] }
	var data: Object = terrain.get(&"data") if terrain else null
	if not data:
		result.problems.append("the Terrain3D node has no data yet")
		return result
	for method in _NEEDED + _NEEDED_TO_APPLY:
		if not data.has_method(method):
			result.problems.append("Terrain3D %s lacks %s" % [_version(terrain), method])
			return result
	var folder := cache_dir(data_directory).path_join("pending")
	var files := pending_files(data_directory)
	result.ok = true
	if files.is_empty():
		return result
	var size := int(terrain.get(&"region_size"))
	var check_dirty: bool = options.get("check_dirty", true)
	var force_all: bool = options.get("force", false)
	if options.get("snapshot", false):
		result["before"] = {}
	var changed: Array = []
	var removed: Array = []
	for file: String in files:
		var path := folder.path_join(file)
		var edit := decode_pending(FileAccess.get_file_as_bytes(path))
		DirAccess.remove_absolute(path)
		if edit.has("problem"):
			result.problems.append("%s: %s" % [file, edit["problem"]])
			continue
		var loc: Vector2i = edit["loc"]
		var region := region_at(data, loc)
		var reason := ""
		if edit["size"] != size:
			reason = "size"
		elif not (edit["force"] or force_all) and region and check_dirty and region.get(&"modified"):
			reason = "dirty"
		elif not (edit["force"] or force_all) and (region_hash(region, loc) if region else _NO_BASE) != edit["base"]:
			reason = "changed"
		if not reason.is_empty():
			result.refused.append({ "loc": [loc.x, loc.y], "reason": reason })
			continue
		result.accepted.append([loc.x, loc.y])
		if result.has("before"):
			result.before[loc] = snapshot_region(data, loc)
		if edit["remove"]:
			if region:
				data.remove_region(region, false)
				removed.append(loc)
			continue
		if not region:
			data.add_region_blank(loc, false)
			region = data.get_region(loc)
		region.set_map(_TYPE_HEIGHT, Image.create_from_data(size, size, false, Image.FORMAT_RF, edit["heights"]))
		region.set_map(_TYPE_CONTROL, Image.create_from_data(size, size, false, Image.FORMAT_RF, edit["control"]))
		if not edit["color"].is_empty():
			region.set_map(_TYPE_COLOR, Image.create_from_data(size, size, false, Image.FORMAT_RGBA8, edit["color"]))
		region.set(&"modified", true)
		region.set(&"edited", true)
		if region.has_method(&"calc_height_range"):
			region.call(&"calc_height_range")
		changed.append(loc)
	if not result.accepted.is_empty():
		_settle(terrain, changed, options.get("settle_instances", true))
		var save: Dictionary = read_manifest(data_directory).get("save", {}) if options.get("scene_values_from_cache", false) else _save_settings(terrain)
		for loc: Vector2i in changed + removed:
			data.save_region(loc, data_directory, bool(save.get("save_16_bit", false)), int(save.get("color_compress_mode", 0)))
	var previous: Array = read_manifest(data_directory).get("applied", [])
	var seq := 1
	if not previous.is_empty() and previous[-1] is Dictionary:
		seq = int(previous[-1].get("seq", 0)) + 1
	var applied := previous.slice(maxi(0, previous.size() - APPLIED_KEPT + 1))
	applied.append({ "seq": seq, "accepted": result.accepted, "refused": result.refused })
	var touched: Array = changed + result.refused.map(func(r: Dictionary) -> Vector2i: return Vector2i(r["loc"][0], r["loc"][1]))
	var exported := export(terrain, data_directory, touched, options.merged({ "applied": applied, "textures": false }, true))
	result.problems.append_array(exported.problems)
	result.ok = exported.ok
	return result

## The names of the pending region files TrenchDot left for [param data_directory], sorted.
static func pending_files(data_directory: String) -> Array:
	var folder := cache_dir(data_directory).path_join("pending")
	var files := Array(DirAccess.get_files_at(folder) if DirAccess.dir_exists_absolute(folder) else PackedStringArray()).filter(func(f: String) -> bool: return f.begins_with("terrain3d") and f.ends_with(REGION_EXT))
	files.sort()
	return files

## The region at [param loc], null when there is none. Unlike has_region this stays right after a region was removed
## without updating the maps, which renumbers the regions after it.
static func region_at(data: Object, loc: Vector2i) -> Object:
	var region: Object = data.get_regions_all().get(loc)
	return region if region and not region.get(&"deleted") else null

## Copies of the height, control and color maps of the region at [param loc], null when there is none.
static func snapshot_region(data: Object, loc: Vector2i) -> Variant:
	var region := region_at(data, loc)
	if not region:
		return null
	return [_TYPE_HEIGHT, _TYPE_CONTROL, _TYPE_COLOR].map(func(type: int) -> Image: return region.get_map(type).duplicate())

## Puts back the regions of [param regions] (location to a [method snapshot_region] copy) in [param terrain] as unsaved
## edits, removing those whose copy is null. Copies of another region size are left out and returned.
static func restore_regions(terrain: Object, regions: Dictionary) -> Array:
	var data: Object = terrain.get(&"data")
	var size := int(terrain.get(&"region_size"))
	var changed: Array = []
	var skipped: Array = []
	for loc: Vector2i in regions:
		var maps: Variant = regions[loc]
		var region := region_at(data, loc)
		if maps == null:
			if region:
				data.remove_region(region, false)
			continue
		if maps[0].get_width() != size:
			skipped.append(loc)
			continue
		if not region:
			data.add_region_blank(loc, false)
			region = data.get_region(loc)
		for type in [_TYPE_HEIGHT, _TYPE_CONTROL, _TYPE_COLOR]:
			region.set_map(type, maps[type].duplicate())
		region.set(&"modified", true)
		region.set(&"edited", true)
		if region.has_method(&"calc_height_range"):
			region.call(&"calc_height_range")
		changed.append(loc)
	_settle(terrain, changed)
	return skipped

## Uploads the maps after regions changed and, with [param instances], moves the Terrain3D instances of
## [param changed] onto the new heights.
static func _settle(terrain: Object, changed: Array, instances := true) -> void:
	var data: Object = terrain.get(&"data")
	data.update_maps(TYPE_MAX, true, false)
	var instancer: Object = terrain.get(&"instancer")
	var width := int(terrain.get(&"region_size")) * float(terrain.get(&"vertex_spacing"))
	var saved: Array = []
	for loc: Vector2i in data.get_region_locations():
		if not changed.has(loc) and not data.get_region(loc).get(&"modified"):
			saved.append(loc)
	for loc: Vector2i in changed:
		data.get_region(loc).set(&"edited", false)
		if instances and instancer and instancer.has_method(&"update_transforms"):
			instancer.update_transforms(AABB(Vector3(loc.x * width, 0.0, loc.y * width), Vector3(width, 0.0, width)))
	# Note: update_transforms looks 1 m past the area it is given and flags the regions to the west and north as modified,
	# though it only moves instances inside the area. They stay unsaved otherwise, which refuses later sends to them.
	# During a held brush stroke it adds them to the stroke instead, which flags a region only on its first touch, so
	# those keep the flag or the rest of the stroke in them is not saved.
	for loc: Vector2i in saved:
		var region: Object = data.get_region(loc)
		if not region.get(&"edited"):
			region.set(&"modified", false)

## A pending file as [code]loc[/code], [code]size[/code], [code]heights[/code], [code]control[/code] and
## [code]color[/code] bytes (color empty when the file has none), the hex [code]base[/code] hash and the
## [code]force[/code] and [code]remove[/code] flags, or a [code]problem[/code].
static func decode_pending(bytes: PackedByteArray) -> Dictionary:
	if bytes.size() < _HEADER_SIZE + _TRAILER_SIZE or bytes.slice(0, 4).get_string_from_ascii() != _MAGIC:
		return { "problem": "not a TrenchDot pending region" }
	var version := bytes.decode_u32(4)
	if version > VERSION:
		return { "problem": "pending region version %d is newer than %d, update the TrenchDot addon" % [version, VERSION] }
	var trailer := bytes.slice(bytes.size() - _TRAILER_SIZE)
	if trailer.slice(0, 4).get_string_from_ascii() != _BASE_MAGIC:
		return { "problem": "the pending region has no BASE trailer" }
	var size := bytes.decode_u32(16)
	var n := size * size
	var expected := n * (12 if bytes.decode_u32(24) & _FLAG_COLOR else 8)
	var raw := PackedByteArray()
	if size <= 2048:
		raw = bytes.slice(_HEADER_SIZE, bytes.size() - _TRAILER_SIZE).decompress(expected, FileAccess.COMPRESSION_ZSTD)
	if raw.size() != expected:
		return { "problem": "the pending maps do not fit a region of size %d" % size }
	var flags := trailer.decode_u32(36)
	return {
		"loc": Vector2i(bytes.decode_s32(8), bytes.decode_s32(12)),
		"size": size,
		"heights": raw.slice(0, n * 4),
		"control": raw.slice(n * 4, n * 8),
		"color": raw.slice(n * 8),
		"base": trailer.slice(4, 36).hex_encode(),
		"force": flags & _PENDING_FORCE != 0,
		"remove": flags & _PENDING_REMOVE != 0,
	}

## One region as a [code].td3r[/code] file: [code]bytes[/code] and the hex [code]hash[/code], or a [code]problem[/code].
static func encode_region(region: Object, loc: Vector2i, spacing: float) -> Dictionary:
	var maps := _maps(region, loc)
	if maps.has("problem"):
		return maps
	var head := PackedByteArray()
	head.resize(_HEADER_SIZE - 32)
	head.encode_u32(0, _MAGIC.to_ascii_buffer().decode_u32(0))
	head.encode_u32(4, VERSION)
	head.encode_s32(8, loc.x)
	head.encode_s32(12, loc.y)
	head.encode_u32(16, maps["size"])
	head.encode_float(20, spacing)
	head.encode_u32(24, _FLAG_COLOR if maps["color"] else 0)
	return { "bytes": head + maps["digest"] + maps["payload"].compress(FileAccess.COMPRESSION_ZSTD), "hash": maps["digest"].hex_encode() }

## The hex hash of what [param region] holds, the one its cache file carries, empty when its maps are unusable.
static func region_hash(region: Object, loc: Vector2i) -> String:
	var maps := _maps(region, loc)
	return "" if maps.has("problem") else maps["digest"].hex_encode()

## The raw maps of [param region] as the [code]payload[/code] of its file, with their sha256 [code]digest[/code],
## its [code]size[/code] and whether it holds [code]color[/code], or a [code]problem[/code].
static func _maps(region: Object, loc: Vector2i) -> Dictionary:
	var size := int(region.get(&"region_size"))
	var heights := _base_level(region.call(&"get_map", _TYPE_HEIGHT), size, Image.FORMAT_RF)
	# Note: converting a control map would turn its bit fields into float values, so a control map in another format
	# is refused instead.
	var control := _base_level(region.call(&"get_map", _TYPE_CONTROL), size, Image.FORMAT_RF, false)
	if heights.is_empty() or control.is_empty():
		return { "problem": "region %s has no %s map of %d x %d" % [loc, "height" if heights.is_empty() else "control", size, size] }
	var color := PackedByteArray()
	var color_map: Image = region.call(&"get_map", _TYPE_COLOR)
	if not color_map and region.has_method(&"get_active_color_map"):
		color_map = region.call(&"get_active_color_map")
	if color_map:
		color = _base_level(color_map, size, Image.FORMAT_RGBA8)
		var blank := Image.create_empty(size, size, false, Image.FORMAT_RGBA8)
		blank.fill(_BLANK_COLOR)
		if color == blank.get_data():
			color.clear()
	var payload := heights + control + color
	var hashing := HashingContext.new()
	hashing.start(HashingContext.HASH_SHA256)
	hashing.update(payload)
	return { "payload": payload, "digest": hashing.finish(), "size": size, "color": not color.is_empty() }

## The header of the region file at [param path], which holds its hash, empty without one.
static func _header(path: String) -> PackedByteArray:
	var file := FileAccess.open(path, FileAccess.READ)
	return file.get_buffer(_HEADER_SIZE) if file else PackedByteArray()

## Writes [param bytes] to [param path] through a [code].tdpart[/code] file, creating the folder.
static func write_file(path: String, bytes: PackedByteArray) -> Error:
	var err := DirAccess.make_dir_recursive_absolute(path.get_base_dir())
	if err != OK:
		return err
	var part := path + PART_SUFFIX
	var file := FileAccess.open(part, FileAccess.WRITE)
	if not file:
		return FileAccess.get_open_error()
	file.store_buffer(bytes)
	file.close()
	if FileAccess.file_exists(path):
		DirAccess.remove_absolute(path)
	err = DirAccess.rename_absolute(part, path)
	if err != OK:
		DirAccess.remove_absolute(part)
	return err

## The first mip level of [param image] in [param format] as raw bytes, empty when it is missing, the wrong size, or
## in another format and [param convert] is off.
static func _base_level(image: Image, size: int, format: Image.Format, convert := true) -> PackedByteArray:
	if not image or image.get_width() != size or image.get_height() != size:
		return PackedByteArray()
	if image.get_format() == format and not image.has_mipmaps():
		return image.get_data()
	if image.get_format() != format and not convert:
		return PackedByteArray()
	var copy := image.duplicate() as Image
	if copy.is_compressed() and copy.decompress() != OK:
		return PackedByteArray()
	copy.clear_mipmaps()
	if copy.get_format() != format:
		copy.convert(format)
	return copy.get_data()

## The node settings save_region needs, kept in the manifest for the CLI, which has no scene to read them from.
static func _save_settings(terrain: Object) -> Dictionary:
	return { "save_16_bit": bool(terrain.get(&"save_16_bit")), "color_compress_mode": int(terrain.get(&"color_compress_mode")) }

static func _version(terrain: Object) -> String:
	return str(terrain.call(&"get_version")) if terrain and terrain.has_method(&"get_version") else ""

static func _material(terrain: Object) -> Dictionary:
	var material: Object = terrain.get(&"material")
	if not material:
		return {}
	var offset: Vector3 = _shader_param(material, &"world_noise_offset", Vector3.ZERO)
	var out := {
		"world_background": int(material.get(&"world_background")),
		"auto_shader": bool(material.get(&"auto_shader_enabled")),
		"world_noise": {
			"scale": _shader_param(material, &"world_noise_scale", 5.0),
			"height": _shader_param(material, &"world_noise_height", 32.0),
			"offset": [offset.x, offset.y, offset.z],
			"lod_distance": _shader_param(material, &"world_noise_lod_distance", 7500.0),
			"max_octaves": _shader_param(material, &"world_noise_max_octaves", 4),
			"min_octaves": _shader_param(material, &"world_noise_min_octaves", 2),
			"fragment_normals": _shader_param(material, &"world_noise_fragment_normals", false),
		},
		"auto": {
			"slope": _shader_param(material, &"auto_slope", 1.0),
			"height_reduction": _shader_param(material, &"auto_height_reduction", 0.1),
			"base_texture": _shader_param(material, &"auto_base_texture", 0),
			"overlay_texture": _shader_param(material, &"auto_overlay_texture", 1),
		},
		"blend_sharpness": _shader_param(material, &"blend_sharpness", 0.5),
		"dual_scaling": bool(material.get(&"dual_scaling_enabled")),
		"dual_scale": {
			"texture": _shader_param(material, &"dual_scale_texture", 0),
			"reduction": _shader_param(material, &"dual_scale_reduction", 0.3),
			"near": _shader_param(material, &"dual_scale_near", 100.0),
			"far": _shader_param(material, &"dual_scale_far", 170.0),
		},
		"macro_variation": bool(material.get(&"macro_variation_enabled")),
		"projection": bool(material.get(&"projection_enabled")),
	}
	for param in [&"ground_level", &"region_blend"]:
		var value: Variant = _raw_shader_param(material, param)
		if value is float or value is int:
			out[param] = float(value)
	return out

## The shader parameter [param name] of a Terrain3DMaterial as the type of [param fallback], which stands in when the
## material does not know it, like the noise ones without a noise background that were never set.
static func _shader_param(material: Object, name: StringName, fallback: Variant) -> Variant:
	var value: Variant = _raw_shader_param(material, name)
	if (value is float or value is int) and (fallback is float or fallback is int):
		return type_convert(value, typeof(fallback))
	return value if typeof(value) == typeof(fallback) else fallback

## Terrain3D answers a parameter its shader has but the material never set with the shader's default.
static func _raw_shader_param(material: Object, name: StringName) -> Variant:
	var value: Variant = material.call(&"get_shader_param", name) if material.has_method(&"get_shader_param") else null
	if value == null:
		# Note: without a renderer, as in headless Godot, Terrain3D answers null, then only the values the material
		# stores are known.
		var stored: Variant = material.get(&"_shader_parameters")
		value = stored.get(name) if stored is Dictionary else null
	return value

## The texture list, with a thumbnail per texture in textures/<id>.png and its albedo in textures/<id>_albedo.png at
## [constant ALBEDO_SIZE] pixels in [constant ALBEDO_FORMAT], written when the texture has an albedo image. The hash covers the image and the uv
## values, and the images of an entry in [param previous] with the same id and hash are kept when their files are there.
static func _textures(terrain: Object, cache: String, previous: Array) -> Array:
	var assets: Object = terrain.get(&"assets")
	if not assets or not assets.has_method(&"get_texture_list"):
		return []
	var known := {}
	for entry in previous:
		if entry is Dictionary and entry.has("id"):
			known[int(entry["id"])] = entry
	var out: Array = []
	for asset: Resource in assets.call(&"get_texture_list"):
		if not asset:
			continue
		var id := int(asset.get(&"id"))
		var color: Color = asset.get(&"albedo_color")
		var entry := {
			"id": id, "name": str(asset.get(&"name")), "albedo_color": [color.r, color.g, color.b, color.a], "thumbnail": "",
			"uv_scale": _number(asset, &"uv_scale", 0.1), "detiling_rotation": _number(asset, &"detiling_rotation", 0.0),
			"detiling_shift": _number(asset, &"detiling_shift", 0.0), "albedo": "",
		}
		var texture: Texture2D = asset.get(&"albedo_texture")
		var image := texture.get_image() if texture else null
		var has_image := image != null and not image.is_empty()
		var hashing := HashingContext.new()
		hashing.start(HashingContext.HASH_SHA256)
		hashing.update(var_to_bytes([entry["uv_scale"], entry["detiling_rotation"], entry["detiling_shift"], THUMBNAIL_SIZE, ALBEDO_SIZE, ALBEDO_FORMAT]))
		if has_image:
			hashing.update(var_to_bytes([image.get_size(), image.get_format(), image.has_mipmaps()]))
			hashing.update(image.get_data())
		entry["hash"] = hashing.finish().hex_encode()
		var old: Dictionary = known.get(id, {})
		var files := ["textures/%d.png" % id, "textures/%d_albedo.png" % id]
		var kept: bool = old.get("hash") == entry["hash"] and [old.get("thumbnail"), old.get("albedo")] == files
		if has_image and kept and files.all(func(f: String) -> bool: return FileAccess.file_exists(cache.path_join(f))):
			entry["thumbnail"] = files[0]
			entry["albedo"] = files[1]
		elif has_image:
			image = image.duplicate() as Image
			if image.is_compressed():
				image.decompress()
			image.convert(ALBEDO_FORMAT)
			image.resize(ALBEDO_SIZE, ALBEDO_SIZE, Image.INTERPOLATE_TRILINEAR)
			image.clear_mipmaps()
			if write_file(cache.path_join(files[1]), image.save_png_to_buffer()) == OK:
				entry["albedo"] = files[1]
			image.resize(THUMBNAIL_SIZE, THUMBNAIL_SIZE, Image.INTERPOLATE_TRILINEAR)
			image.clear_mipmaps()
			if write_file(cache.path_join(files[0]), image.save_png_to_buffer()) == OK:
				entry["thumbnail"] = files[0]
		out.append(entry)
	return out

static func _number(object: Object, property: StringName, fallback: float) -> float:
	var value: Variant = object.get(property)
	return float(value) if value is float or value is int else fallback

## The ocean of the Terrain3D node, null for a Terrain3D without one. A ShaderMaterial gives its [code]sea_level[/code]
## and [code]water_color[/code] or its shader's defaults for them, a BaseMaterial3D its albedo color at sea level 0.
static func _ocean(terrain: Object) -> Variant:
	if not &"ocean_enabled" in terrain:
		return null
	var out := { "enabled": bool(terrain.get(&"ocean_enabled")), "sea_level": 0.0, "water_color": [0.1058, 0.1568, 0.2117, 1.0], "source": "" }
	var material: Material = terrain.get(&"ocean_material")
	if not material:
		return out
	out["source"] = saved_path(material)
	var color: Variant = null
	if material is ShaderMaterial:
		var level: Variant = _uniform(material, &"sea_level")
		if level is float or level is int:
			out["sea_level"] = float(level)
		color = _uniform(material, &"water_color")
	elif material is BaseMaterial3D:
		color = material.albedo_color
	if color is Vector3:
		color = Color(color.x, color.y, color.z)
	if color is Color:
		out["water_color"] = [color.r, color.g, color.b, color.a]
	return out

## Note: a ShaderMaterial gives null for a uniform it never set, only its shader knows the default.
static func _uniform(material: ShaderMaterial, name: StringName) -> Variant:
	var value: Variant = material.get_shader_parameter(name)
	if value == null and material.shader:
		value = RenderingServer.shader_get_parameter_default(material.shader.get_rid(), name)
	return value

## The res paths of the node's material, assets and ocean material, empty for none or one built into a scene.
static func resource_paths(terrain: Object) -> Dictionary:
	var out := {}
	for property: StringName in [&"material", &"assets", &"ocean_material"]:
		var resource: Resource = terrain.get(property) if property in terrain else null
		out[String(property)] = saved_path(resource) if resource else ""
	return out

static func saved_path(resource: Resource) -> String:
	return "" if resource.resource_path.contains("::") else resource.resource_path
