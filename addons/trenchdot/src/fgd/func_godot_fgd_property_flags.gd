@tool
@icon("res://addons/trenchdot/icons/icon_godot_ranger.svg")
class_name TrenchDotFGDPropertyFlags extends TrenchDotFGDProperty
## FGD Entity class property definition for Bitflag property types.
##
## FGD Entity class property definition used to generate a set of bitflag properties
## for the level editor and [TrenchDotMapParser] retrieval.[br][br]
## Bitflags are set up through the use of [TrenchDotFGDPropertyFlagDescriptor] resources placed within
## the [member flags] [Array].[br][br]
## These resources can be saved to disk for reuse like other resources.
##
## @tutorial(Valve Developer Wiki Flags Article) : https://developer.valvesoftware.com/wiki/Flag
## @tutorial(Valve Developer Wiki FGD Article Flags Section) : https://developer.valvesoftware.com/wiki/FGD#Flags
## @tutorial(Wikipedia Bitwise Operation Article) : https://en.wikipedia.org/wiki/Bitwise_operation

## Array of [TrenchDotFGDPropertyFlagDescriptor] resources. This property's default value is generated using the sum of the enabled flags' values.
@export var flags: Array[TrenchDotFGDPropertyFlagDescriptor] = []

func get_default_value() -> Variant:
	var sum: int = 0
	for flag in flags:
		if flag and flag.enabled:
			sum += 1 << flag.index
	return sum
