shader_type spatial;
render_mode cull_front, blend_mix, depth_draw_never;

#include "res://Scene/Water/WaterWave.gdshaderinc"

group_uniforms Underside;
uniform vec3 underside_color : source_color = vec3(0.035, 0.24, 0.32);
// 1 is solid. 0 shows only the top through this face.
uniform float underside_alpha : hint_range(0.0, 1.0, 0.01) = 0.35;
uniform float underside_roughness : hint_range(0.0, 1.0, 0.01) = 0.24;
group_uniforms;

void fragment() {
	if (!FRONT_FACING)
		NORMAL = -NORMAL;

	ALBEDO = underside_color;
	ALPHA = underside_alpha;
	ROUGHNESS = underside_roughness;
	SPECULAR = 0.2;
}
