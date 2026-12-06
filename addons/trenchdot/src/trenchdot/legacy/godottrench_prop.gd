@tool
class_name GodotTrenchProp extends TrenchDotProp
## Old name of [TrenchDotProp], for entity scripts of a pack installed before the rename.
##
## @deprecated: Use [TrenchDotProp] instead, GodotTrenchProp will be removed in a later release.

func _get_configuration_warnings() -> PackedStringArray:
	return ["GodotTrenchProp is deprecated, use TrenchDotProp instead."]
