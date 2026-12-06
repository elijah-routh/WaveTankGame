@tool
@icon("res://addons/trenchdot/icons/icon_overlay3d.svg")
class_name TrenchDotTerrain3D extends Node3D
## Holds the [code]Terrain3D[/code] node of a map that links a Terrain3D data folder, and survives every rebuild.
##
## When the map has a Terrain3D node, its build adds one as the first child of the [TrenchDotMap], with a
## [code]Terrain3D[/code] child whose Data Directory is the linked folder. To use a Terrain3D you already have, add a
## TrenchDotTerrain3D under the map yourself and move your Terrain3D into it, the build then keeps yours. Building the
## map, Clear Map, live edits from TrenchDot, hot reload and the chunk streamer leave it alone, like an overlay.
##
## In the Godot editor it keeps the cache TrenchDot reads in [code]<data folder>/.trenchdot/[/code] current: after a
## build, half a second after the last Terrain3D stroke, when the scene opens and when it is saved. It applies the
## edits TrenchDot left pending when the scene opens, and reloads the regions whose files changed on disk, unless they
## hold unsaved edits. When the scene opens or the map is built it also takes the vertex spacing TrenchDot changed
## with Godot closed. In a running game a hot reload of the map reloads the changed regions too.
##
## The Inspector shows read-only lines under TrenchDot: the linked map node, the data folder, how many TrenchDot edits
## wait to be applied, what the last apply did, including the regions it refused, and what the cache holds. Edit the
## child Terrain3D as usual, TrenchDot follows its strokes and saves.
##
## Terrain3D is an optional GDExtension, so this script never names its classes and the map builds without it.

const NODE_NAME := &"TrenchDotTerrain3D"
## Id of the terrain3d map node the slot was last built for, scatter sets that target only that id follow it.
const LINK_META := &"td_terrain3d_link"
## The GDExtension class [method build] creates. Tests point it at a missing class to build like a project without
## Terrain3D.
static var terrain_class := &"Terrain3D"
## Exports run in the editor only, where the data folder is writable and TrenchDot reads the cache. Tests turn this
## on to check them headless.
static var export_outside_editor := false
const EXPORT_DELAY := 0.5
## Seconds between two looks at the region files in the editor.
const WATCH_INTERVAL := 1.0
## Refused regions the last apply line names before it counts the rest.
const REFUSED_SHOWN := 3
const LINE_LINKED := &"trenchdot_linked_node"
const LINE_FOLDER := &"trenchdot_data_folder"
const LINE_PENDING := &"trenchdot_pending_edits"
const LINE_APPLY := &"trenchdot_last_apply"
const LINE_CACHE := &"trenchdot_cache"

## After every cache export, with what [method TrenchDotTerrain3DCache.export] returned.
signal cache_exported(result: Dictionary)
## After regions were reloaded from their files, with their locations.
signal regions_reloaded(locs: Array)

var _edited := {}
var _export_generation := 0
var _watched: WeakRef
## Modified time of every region file of the data folder at the last look, by file name.
var _seen := {}
var _seen_folder := ""
var _since_watch := 0.0
## What the Inspector lines show, read from disk by [method refresh_status] only, since the Inspector asks for every
## line several times a second. Empty until the Inspector first asks, so a game never reads it and a script reload,
## which runs no _ready, reads it again.
var _status := {}
## The vertex spacing [method adopt_scene_spacing] gave the Terrain3D child, which exports name until the scene is
## saved, NAN when there is none.
var _scene_spacing := NAN
var _unsaved_pending := false

func _init() -> void:
	add_to_group(TrenchDotOverlay.KEEP_GROUP, true)

func _ready() -> void:
	set_process(exports())
	_remember_files.call_deferred()
	if exports():
		adopt_scene_spacing()
		_watch.call_deferred()
		apply_pending.call_deferred()
		_export_stale.call_deferred()

func _process(delta: float) -> void:
	if _unsaved_pending:
		_mark_scene_unsaved()
	_since_watch += delta
	if _since_watch >= WATCH_INTERVAL:
		_since_watch = 0.0
		reload_changed()
		_count_pending()

func _notification(what: int) -> void:
	if not exports():
		return
	match what:
		NOTIFICATION_EDITOR_PRE_SAVE:
			export_cache(_stale_regions(), true)
		# Terrain3D saves its regions with the scene, which clears what the manifest lists as dirty.
		NOTIFICATION_EDITOR_POST_SAVE:
			_scene_spacing = NAN
			_remember_files()
			export_cache([], false)

## Applies the edits TrenchDot left pending for the data folder, see [method TrenchDotTerrain3DCache.apply] for
## [param options]. Empty when there is no Terrain3D with data.
func apply_pending(options := {}) -> Dictionary:
	var terrain := get_terrain()
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	if folder.is_empty() or not terrain.get(&"data"):
		return {}
	# Regions changed on disk load first, so the base hash check compares against what the files hold.
	reload_changed()
	var result := TrenchDotTerrain3DCache.apply(terrain, folder, _export_options(false).merged(options, true))
	for problem in result.problems:
		push_warning("TrenchDot Terrain3D apply: %s" % problem)
	_remember_files()
	refresh_status()
	return result

## Reloads the regions whose files were added, changed or removed on disk since the last look, except those with
## unsaved Terrain3D edits, and exports them when this slot exports. The first look only remembers the files.
## Returns the reloaded locations.
func reload_changed() -> Array:
	var terrain := get_terrain()
	var data: Object = terrain.get(&"data") if terrain else null
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	if folder.is_empty() or not data or not data.has_method(&"load_region"):
		return []
	if folder != _seen_folder:
		_remember_files()
		return []
	var now := _region_files(folder)
	var reloaded: Array = []
	var files := now.merged(_seen)
	for file in files:
		if now.get(file) == _seen.get(file):
			continue
		var loc: Vector2i = TrenchDotTerrain3DCache.parse_region_file(file)
		var region := TrenchDotTerrain3DCache.region_at(data, loc)
		if region and region.get(&"modified"):
			continue
		if now.has(file):
			data.load_region(loc, folder, false)
		elif region:
			data.remove_region(region, false)
		reloaded.append(loc)
	_seen = now
	if reloaded.is_empty():
		return reloaded
	data.update_maps(TrenchDotTerrain3DCache.TYPE_MAX, true, false)
	if exports():
		export_cache(reloaded, false)
	regions_reloaded.emit(reloaded)
	return reloaded

## The regions at [param locs] as [method TrenchDotTerrain3DCache.snapshot_region] copies, by location, for
## [method restore].
func snapshot(locs: Array) -> Dictionary:
	var data: Object = get_terrain().get(&"data") if get_terrain() else null
	var out := {}
	if data:
		for loc: Vector2i in locs:
			out[loc] = TrenchDotTerrain3DCache.snapshot_region(data, loc)
	return out

## Puts back the regions of a [method snapshot] as unsaved Terrain3D edits and exports them, which is how an undo or
## redo of a TrenchDot edit lands.
func restore(regions: Dictionary) -> void:
	var terrain := get_terrain()
	if not terrain or not terrain.get(&"data"):
		return
	var skipped := TrenchDotTerrain3DCache.restore_regions(terrain, regions)
	if not skipped.is_empty():
		push_warning("TrenchDot Terrain3D: regions %s were saved at another region size and stay as they are" % [skipped])
	export_cache(regions.keys(), false)

## Gives the Terrain3D child [param region_size] and [param vertex_spacing] and exports every region. Terrain3D
## rewrites each region for a new size, the regions are saved with the scene, and until then the manifest names the
## size and spacing the terrain had before. A [method snapshot] in [param regions]
## then replaces every region, since a size changed back keeps the blank regions the bigger size padded with.
## Returns why the terrain was left as it was, see [method region_size_refusal], or an empty string.
func change_settings(region_size: int, vertex_spacing: float, regions := {}) -> String:
	var terrain := get_terrain()
	if not terrain or not terrain.get(&"data"):
		return ""
	var refusal := region_size_refusal(region_size)
	if not refusal.is_empty():
		return refusal
	var before := { "region_size": int(terrain.get(&"region_size")), "vertex_spacing": float(terrain.get(&"vertex_spacing")) }
	if int(terrain.get(&"region_size")) != region_size:
		terrain.call(&"change_region_size", region_size)
	terrain.set(&"vertex_spacing", vertex_spacing)
	if not regions.is_empty():
		var exact := regions.duplicate()
		for loc in terrain.get(&"data").get_region_locations():
			if not exact.has(loc):
				exact[loc] = null
		TrenchDotTerrain3DCache.restore_regions(terrain, exact)
	export_cache(null, false, { "unsaved_settings": before })
	return ""

## Gives the Terrain3D child [param material] and [param assets], null for a blank one, switches its ocean when
## [param ocean] is a bool, and exports the manifest and textures again.
func change_look(material: Resource, assets: Resource, ocean: Variant) -> void:
	var terrain := get_terrain()
	if not terrain:
		return
	terrain.set(&"material", material)
	terrain.set(&"assets", assets)
	if ocean is bool:
		terrain.set(&"ocean_enabled", ocean)
	request_export([], true)

## Gives the Terrain3D child the vertex spacing a change made with Godot closed left for the scene, see
## [method TrenchDotTerrain3DCache.rewrite_settings], and marks the scene unsaved in the editor. Exports name the
## spacing until the scene is saved, so a scene closed without saving takes it again. Returns whether it changed.
func adopt_scene_spacing() -> bool:
	var terrain := get_terrain()
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	var spacing: Variant = TrenchDotTerrain3DCache.read_manifest(folder).get("scene_vertex_spacing") if not folder.is_empty() else null
	if not (spacing is float) or is_equal_approx(spacing, float(terrain.get(&"vertex_spacing"))):
		return false
	terrain.set(&"vertex_spacing", spacing)
	_scene_spacing = spacing
	_unsaved_pending = Engine.is_editor_hint()
	return true

## Note: Godot counts a scene that is opening as saved once it is loaded and marks only the edited scene unsaved, so
## this waits for a frame in which the slot is in the edited scene.
func _mark_scene_unsaved() -> void:
	var editor := Engine.get_singleton(&"EditorInterface")
	var root: Node = editor.get_edited_scene_root()
	if root and (root == self or root.is_ancestor_of(self)):
		editor.mark_scene_as_unsaved()
		_unsaved_pending = false

## Why the Terrain3D child cannot take [param region_size], see [method TrenchDotTerrain3DCache.region_size_refusal].
func region_size_refusal(region_size: int) -> String:
	return TrenchDotTerrain3DCache.region_size_refusal(get_terrain(), region_size)

func _remember_files() -> void:
	var terrain := get_terrain()
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	_seen_folder = folder
	_seen = _region_files(folder) if not folder.is_empty() else {}

static func _region_files(folder: String) -> Dictionary:
	var out := {}
	for file in DirAccess.get_files_at(folder):
		if TrenchDotTerrain3DCache.parse_region_file(file) != null:
			# Note: modified times have a resolution of one second, the size catches more of the changes within one.
			var path := folder.path_join(file)
			out[file] = [FileAccess.get_modified_time(path), FileAccess.get_size(path)]
	return out

func _export_options(textures: bool) -> Dictionary:
	var map := get_parent() as Node3D
	var identity := not map or not map.is_inside_tree() or map.global_transform.is_equal_approx(Transform3D.IDENTITY)
	var out := { "editor_open": Engine.is_editor_hint(), "map_transform_identity": identity, "textures": textures }
	if not is_nan(_scene_spacing):
		out["scene_vertex_spacing"] = _scene_spacing
	return out

func exports() -> bool:
	return Engine.is_editor_hint() or export_outside_editor

## Exports the Terrain3D child to its folder's cache now, see [method TrenchDotTerrain3DCache.export] for
## [param regions] and [param options]. Empty when there is nothing to export.
func export_cache(regions: Variant = null, textures := true, options := {}) -> Dictionary:
	var terrain := get_terrain()
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	if folder.is_empty() or not terrain.get(&"data"):
		return {}
	_watch()
	var result := TrenchDotTerrain3DCache.export(terrain, folder, regions, _export_options(textures).merged(options, true))
	for problem in result.problems:
		push_warning("TrenchDot Terrain3D cache: %s" % problem)
	refresh_status()
	cache_exported.emit(result)
	return result

## Exports [param regions] (added to those already waiting, null for every stale region) once
## [constant EXPORT_DELAY] seconds pass without another request, so a brush stroke exports once.
func request_export(regions: Variant = null, textures := false) -> void:
	if not is_inside_tree():
		return
	if regions == null:
		_edited[&"all"] = true
	else:
		for loc in regions:
			_edited[loc] = true
	if textures:
		_edited[&"textures"] = true
	_export_generation += 1
	var generation := _export_generation
	await get_tree().create_timer(EXPORT_DELAY).timeout
	if generation != _export_generation or not is_inside_tree():
		return
	var all := _edited.has(&"all")
	var with_textures := _edited.has(&"textures")
	var locs := _edited.keys().filter(func(k): return k is Vector2i)
	_edited.clear()
	export_cache(_stale_regions() if all else locs, with_textures)

## Exports the regions whose files changed while no editor had the scene open, which the watch never saw change.
func _export_stale() -> void:
	var stale: Variant = _stale_regions()
	var folder := _folder(get_terrain().get(&"data_directory")) if get_terrain() else ""
	# Note: a cache from an addon that did not export the look has no resources, one export upgrades it.
	if stale is Array and not TrenchDotTerrain3DCache.read_manifest(folder).has("resources"):
		export_cache(stale, true)
	elif stale is Array and not stale.is_empty():
		export_cache(stale, false)

## The regions Terrain3D has unsaved edits in, the cache lacks or holds another hash for, null when there is no cache
## yet. Every region when the cache names another region size or vertex spacing than the node has.
func _stale_regions() -> Variant:
	var terrain := get_terrain()
	var data: Object = terrain.get(&"data") if terrain else null
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	var cached := {}
	var manifest := TrenchDotTerrain3DCache.read_manifest(folder)
	for entry in manifest.get("regions", []):
		cached[Vector2i(int(entry["loc"][0]), int(entry["loc"][1]))] = str(entry.get("hash", ""))
	if not data or cached.is_empty():
		return null
	var out: Array = []
	var moved := TrenchDotTerrain3DCache.settings_differ(terrain, manifest)
	for loc in data.get_region_locations():
		var region: Object = data.get_region(loc)
		if region and (moved or region.get(&"modified") or not cached.has(loc) or not FileAccess.file_exists(TrenchDotTerrain3DCache.region_path(folder, loc)) or TrenchDotTerrain3DCache.region_hash(region, loc) != cached[loc]):
			out.append(loc)
	return out

## Follows the Terrain3D strokes of the data the Terrain3D child holds now, which changes with its data folder.
func _watch() -> void:
	var terrain := get_terrain()
	var data: Object = terrain.get(&"data") if terrain else null
	var old: Object = _watched.get_ref() if _watched else null
	if data == old:
		return
	if old and old.is_connected(&"maps_edited", _on_maps_edited):
		old.disconnect(&"maps_edited", _on_maps_edited)
	_watched = weakref(data) if data else null
	if data and data.has_signal(&"maps_edited"):
		data.connect(&"maps_edited", _on_maps_edited)

func _on_maps_edited(area: AABB) -> void:
	var terrain := get_terrain()
	if not terrain:
		return
	if area == AABB():
		request_export()
		return
	var width := float(terrain.get(&"region_size")) * float(terrain.get(&"vertex_spacing"))
	var locs: Array = []
	for x in range(floori(area.position.x / width), floori(area.end.x / width) + 1):
		for z in range(floori(area.position.z / width), floori(area.end.z / width) + 1):
			locs.append(Vector2i(x, z))
	request_export(locs)

## Reads the pending files and the cache manifest again for the lines in the Inspector.
func refresh_status() -> void:
	_count_pending()
	var terrain := get_terrain()
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	var manifest := TrenchDotTerrain3DCache.read_manifest(folder) if not folder.is_empty() else {}
	var applied: Array = manifest.get("applied", [])
	_status[LINE_APPLY] = _describe_apply(applied[-1]) if not applied.is_empty() and applied[-1] is Dictionary else "none yet"
	var regions: Array = manifest.get("regions", [])
	var dirty: Array = manifest.get("dirty", [])
	_status[LINE_CACHE] = "%d %s exported, %d with unsaved edits in Godot" % [regions.size(), "region" if regions.size() == 1 else "regions", dirty.size()] if not regions.is_empty() else "not exported yet"

func _count_pending() -> void:
	var terrain := get_terrain()
	var folder := _folder(terrain.get(&"data_directory")) if terrain else ""
	_status[LINE_PENDING] = TrenchDotTerrain3DCache.pending_files(folder).size() if not folder.is_empty() else 0

static func _describe_apply(report: Dictionary) -> String:
	var refused: Array = report.get("refused", [])
	var out := "#%d: %d applied, %d refused" % [int(report.get("seq", 0)), report.get("accepted", []).size(), refused.size()]
	if refused.is_empty():
		return out
	var shown: Array[String] = []
	for entry: Dictionary in refused.slice(0, REFUSED_SHOWN):
		shown.append("%s at %d, %d" % [entry.get("reason", "?"), int(entry.get("loc", [0, 0])[0]), int(entry.get("loc", [0, 0])[1])])
	if refused.size() > REFUSED_SHOWN:
		shown.append("%d more" % (refused.size() - REFUSED_SHOWN))
	return "%s (%s)" % [out, "; ".join(shown)]

func _get_property_list() -> Array[Dictionary]:
	var out: Array[Dictionary] = [{ "name": "TrenchDot", "type": TYPE_NIL, "usage": PROPERTY_USAGE_GROUP, "hint_string": "trenchdot_" }]
	for line in [LINE_LINKED, LINE_FOLDER, LINE_PENDING, LINE_APPLY, LINE_CACHE]:
		out.append({ "name": line, "type": TYPE_INT if line == LINE_PENDING else TYPE_STRING, "usage": PROPERTY_USAGE_EDITOR | PROPERTY_USAGE_READ_ONLY })
	return out

func _get(property: StringName) -> Variant:
	match property:
		LINE_LINKED:
			return "node %d" % get_meta(LINK_META) if has_meta(LINK_META) else "none"
		LINE_FOLDER:
			var terrain := get_terrain()
			return _folder(terrain.get(&"data_directory")) if terrain else "none, there is no Terrain3D child"
		LINE_PENDING, LINE_APPLY, LINE_CACHE:
			if not _status.has(LINE_CACHE):
				refresh_status()
			return _status[property]
	return null

func _get_configuration_warnings() -> PackedStringArray:
	var out := PackedStringArray()
	if not get_parent() is TrenchDotMap:
		out.append("Add TrenchDotTerrain3D as a direct child of a TrenchDotMap, elsewhere the map build does not find it.")
	if not ClassDB.class_exists(terrain_class):
		out.append("Terrain3D is not installed. Install and enable Terrain3D 1.1 to see the linked terrain.")
	return out

## The Terrain3D child, null when there is none or Terrain3D is not installed.
func get_terrain() -> Node3D:
	for child in get_children():
		if child.is_class(terrain_class):
			return child
	return null

## Height of the Terrain3D surface at the world position [param x], [param z] in meters, NAN on a hole, outside every
## region, without a Terrain3D or before it is ready, see [method surface_ready].
func height_at(x: float, z: float) -> float:
	if not surface_ready():
		return NAN
	return get_terrain().get(&"data").get_surface_height(Vector3(x, 0.0, z))

## Whether the Terrain3D child can be asked for heights. Note: asking one that has not been ready in the tree yet
## crashes Godot with a division by zero inside Terrain3D.
func surface_ready() -> bool:
	var terrain := get_terrain()
	if not terrain or not terrain.is_node_ready() or int(terrain.get(&"region_size")) <= 0:
		return false
	var data: Object = terrain.get(&"data")
	return data != null and data.has_method(&"get_surface_height") and data.get_region_count() > 0

## The slot directly under [param map], null without one.
static func find(map: Node) -> TrenchDotTerrain3D:
	for child in map.get_children():
		if child is TrenchDotTerrain3D:
			return child
	return null

## Gives [param map] a slot for the first of [param links], the map's terrain3d nodes, and the slot a Terrain3D on the
## linked folder unless it holds one. Does nothing without links. What does not match goes to [param report].
static func build(map: Node3D, links: Array[Dictionary], report: TrenchDotBuildReport) -> TrenchDotTerrain3D:
	if links.is_empty():
		if find(map):
			find(map).remove_meta(LINK_META)
		return null
	var folder := _folder(links[0]["data"].get("data_directory", ""))
	if links.size() > 1:
		report.terrain3d_problems.append("the map has %d Terrain3D nodes, only the first one, linking %s, is built" % [links.size(), folder])
	var slot := find(map)
	if not slot:
		slot = TrenchDotTerrain3D.new()
		slot.name = NODE_NAME
		map.add_child(slot)
		slot.owner = map.owner if map.owner else map
	if slot.get_index() >= TrenchDotOverlay.leading_kept(map):
		map.move_child(slot, 0)
	slot.set_meta(LINK_META, int(links[0].get("id", -1)))
	if map.is_inside_tree() and not map.global_transform.is_equal_approx(Transform3D.IDENTITY):
		report.terrain3d_problems.append("Terrain3D ignores the transform of its parents, move the map node %s back to the origin so the terrain lines up with the map" % map.name)
	if folder.is_empty():
		report.terrain3d_problems.append("the map's Terrain3D node names no data folder, pick one in TrenchDot")
		return slot
	var terrain := slot.get_terrain()
	if terrain:
		# Note: setting data_directory on a Terrain3D throws away its unsaved regions, so a build never changes it.
		var used := _folder(terrain.get(&"data_directory"))
		if used != folder:
			report.terrain3d_problems.append("the Terrain3D node under %s uses %s, but the map links %s. Point its Data Directory at %s, or link %s in TrenchDot." % [NODE_NAME, used if used != "" else "no data folder", folder, folder, used if used != "" else "its folder"])
			return slot
		report.terrain3d_problems.append_array(TrenchDotTerrain3DCache.adopt_folder_resources(terrain, folder, false))
		slot.adopt_scene_spacing()
		if slot.exports():
			slot.request_export(null, true)
		else:
			slot.reload_changed()
		return slot
	if not ClassDB.class_exists(terrain_class):
		report.terrain3d_problems.append("the map links the Terrain3D data in %s, but Terrain3D is not installed in this project. Install and enable Terrain3D 1.1 to build it." % folder)
		return slot
	terrain = ClassDB.instantiate(terrain_class) as Node3D
	if not terrain or not &"data_directory" in terrain:
		report.terrain3d_problems.append("Terrain3D %s lacks data_directory, update Terrain3D to 1.1" % (terrain.call(&"get_version") if terrain and terrain.has_method(&"get_version") else "here"))
		if terrain:
			terrain.free()
		return slot
	terrain.name = terrain_class
	# Note: Terrain3D takes the region size from the region files but draws them at the node's spacing.
	var spacing := TrenchDotTerrain3DCache.region_spacing(folder)
	if spacing > 0.0:
		terrain.set(&"vertex_spacing", spacing)
	terrain.set(&"data_directory", folder)
	slot.add_child(terrain)
	terrain.owner = slot.owner
	TrenchDotTerrain3DCache.preset_new_folder(terrain, folder)
	if &"ocean_enabled" in terrain and TrenchDotTerrain3DCache.read_manifest(folder).get("ocean", {}).get("enabled", false) == true:
		terrain.set(&"ocean_enabled", true)
	report.terrain3d_problems.append_array(TrenchDotTerrain3DCache.adopt_folder_resources(terrain, folder, true))
	if slot.exports():
		slot.request_export(null, true)
	return slot

## [param path] without a trailing slash, so res://terrain and res://terrain/ name the same folder.
static func _folder(path: Variant) -> String:
	var out := str(path).strip_edges().simplify_path() if path != null else ""
	while out.ends_with("/") and not out.ends_with("://"):
		out = out.left(-1)
	return out
