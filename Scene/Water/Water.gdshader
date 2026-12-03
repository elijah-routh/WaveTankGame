shader_type spatial;
render_mode depth_draw_always, cull_disabled;

uniform vec3 albedo : source_color;
uniform vec3 albedo2 : source_color;
uniform float metallic : hint_range(0.0, 1.0) = 0;
uniform float roughness : hint_range(0.0, 1.0) = 0.02;
uniform sampler2D wave : repeat_enable, filter_linear;
uniform sampler2D texture_normal : hint_normal, repeat_enable, filter_linear_mipmap;
uniform sampler2D texture_normal2 : hint_normal, repeat_enable, filter_linear_mipmap;
uniform sampler2D DEPTH_TEXTURE : hint_depth_texture, repeat_disable, filter_nearest;
uniform sampler2D SCREEN_TEXTURE : hint_screen_texture, repeat_disable, filter_linear;
uniform vec2 wave_direction = vec2(2.0,0.0); // Direction of wave 1
uniform vec2 wave_direction2 = vec2(0.0,1.0); // Direction of wave 2
uniform float time_scale : hint_range(0.0, 0.2, 0.005) = 0.025; // Rate of movement multiplied by TIME
uniform float noise_scale = 10.0;
uniform float height_scale = 0.15;

uniform float wave_time = 0.0;
// Index 0 is the main swell. Indexes 1-3 are the shorter directional chop.
// extra_* holds swell B and swell C. A zero amplitude skips that crest walk.
uniform vec4 wave_dir_x = vec4(0.989, 0.196, -0.600, 0.707);
uniform vec4 wave_dir_z = vec4(0.148, 0.981, 0.800, -0.707);
uniform vec4 wave_length = vec4(32.0, 11.0, 7.0, 5.0);
uniform vec4 wave_speed = vec4(6.0, 3.5, 2.5, 2.0);
uniform vec4 wave_amplitude = vec4(1.4, 0.35, 0.22, 0.12);
uniform vec2 extra_dir_x = vec2(0.833, 0.980);
uniform vec2 extra_dir_z = vec2(0.553, -0.199);
uniform vec2 extra_length = vec2(48.0, 22.0);
uniform vec2 extra_speed = vec2(7.3, 5.0);
uniform vec2 extra_amplitude = vec2(0.0, 0.0);
uniform float swell_height_var = 0.35;
uniform float chop_height_var = 0.15;
uniform float swell_spacing_var = 0.6;
uniform float chop_spacing_var = 0.3;
uniform float crest_variation_distance = 80.0;
uniform float broad_variation_distance = 130.0;
uniform float spacing_frequency = 0.15;
uniform float crest_variation_speed = 0.35;
uniform float broad_variation_speed = 0.15;
uniform float spacing_drift = 0.2;
uniform float stagger_min = 15.0;
uniform float stagger_max = 70.0;
uniform float height_min = 0.55;
uniform float height_max = 1.45;
uniform float height_spacing = 1.0;
uniform float spacing_min = -0.45;
uniform float spacing_max = 0.45;
// Sideways pull toward each crest. 0 leaves a sine. Tall crests are clamped before the mesh loops.
uniform float gerstner_steepness : hint_range(0.0, 2.0, 0.01) = 0.75;
// 1 is the second-order Stokes harmonic. The harmonic is capped at a fraction of the local height.
uniform float stokes_scale : hint_range(0.0, 1.5, 0.01) = 1.0;
const float STOKES_HEIGHT_CAP = 0.35;
const float GERSTNER_LOOP_LIMIT = 0.85;
// Meters added to the swell's along-track distance. Chop and spawned waves do not use this.
uniform float macro_offset_strength : hint_range(0.0, 30.0, 0.1) = 8.0;
uniform float macro_region_size : hint_range(1.0, 300.0, 1.0) = 90.0;
uniform float regional_offset_strength : hint_range(0.0, 30.0, 0.1) = 6.0;
uniform float regional_region_size : hint_range(1.0, 300.0, 1.0) = 35.0;
uniform float local_offset_strength : hint_range(0.0, 30.0, 0.1) = 2.0;
uniform float local_region_size : hint_range(1.0, 300.0, 1.0) = 16.0;
uniform float domain_warp_strength : hint_range(0.0, 60.0, 0.1) = 20.0;
uniform float domain_warp_size : hint_range(1.0, 300.0, 1.0) = 70.0;
uniform float displacement_drift_speed : hint_range(0.0, 1.0, 0.01) = 0.05;

// xy is the world center, z is the faded height, w is age in seconds.
// ripple_line: xy travel direction, z crest half-length, w is 1 for a straight swell and 0 for a ring.
// ripple_shape: x wavelength, y speed, z thickness.
uniform int ripple_count = 0;
uniform vec4 ripple_state[8];
uniform vec4 ripple_line[8];
uniform vec4 ripple_shape[8];

uniform vec4 color_deep : source_color; // Deep depth color
uniform vec4 color_shallow : source_color; // Shallow depth color
uniform float beers_law = 2.0; // Beer's law application
uniform float depth_offset = -0.75; // Offset

uniform float edge_scale = 0.1;
uniform float near = 1.0;
uniform float far = 100.0;
uniform vec3 edge_color : source_color;

// Varying variables
varying float height;
varying vec3 world_pos;
// Horizontal area ratio: 1 = neutral, < 1 = compression.
varying float wave_area_ratio;

// Wave appearance
uniform vec3 trough_color : source_color = vec3(0.02, 0.12, 0.25);
uniform vec3 middle_color : source_color = vec3(0.03, 0.38, 0.55);
uniform vec3 crest_color : source_color = vec3(0.35, 0.80, 0.90);

uniform float height_color_strength : hint_range(0.0, 1.0) = 0.85;
uniform float normal_strength : hint_range(0.0, 1.0) = 0.3;

// Surface appearance only. No effect on wave displacement or physics.
uniform float height_tint_influence : hint_range(0.0, 1.0) = 0.4;
uniform vec3 horizon_tint : source_color = vec3(0.22, 0.38, 0.48);
uniform float fresnel_strength : hint_range(0.0, 1.0) = 0.25;
uniform float water_roughness : hint_range(0.0, 1.0) = 0.12;
uniform float normal_tiling : hint_range(0.01, 4.0) = 0.65;

// Screen-space transmission, independent of wave height tint and foam.
group_uniforms DepthTransparency;
uniform bool depth_transparency_enabled = true;
uniform float depth_transmission : hint_range(0.0, 1.0, 0.01) = 0.85;
uniform float depth_absorption : hint_range(0.01, 3.0, 0.01) = 0.45;
uniform float depth_color_influence : hint_range(0.0, 1.0, 0.01) = 0.25;
uniform vec3 depth_shallow_tint : source_color = vec3(0.55, 0.85, 0.9);
uniform vec3 depth_deep_tint : source_color = vec3(0.02, 0.15, 0.24);
uniform float depth_grazing_power : hint_range(0.5, 8.0, 0.1) = 3.0;
group_uniforms;

// Compression-driven whitecaps. All controls are visual only.
group_uniforms Foam;
uniform vec3 foam_color : source_color = vec3(0.85, 0.95, 1.0);
uniform float foam_strength : hint_range(0.0, 1.0) = 0.65;
// Higher threshold = more foam. Softness is the width of the transition below it.
uniform float foam_compression_threshold : hint_range(0.0, 1.0, 0.01) = 0.65;
uniform float foam_compression_softness : hint_range(0.01, 0.6, 0.01) = 0.25;
uniform float foam_height_influence : hint_range(0.0, 0.4, 0.01) = 0.1;
uniform float foam_regional_size : hint_range(1.0, 60.0, 0.1) = 12.0;
uniform float foam_regional_variation : hint_range(0.0, 1.0, 0.01) = 0.4;
uniform float foam_detail_size : hint_range(0.05, 3.0, 0.01) = 0.35;
uniform float foam_detail_strength : hint_range(0.0, 1.0, 0.01) = 0.6;
uniform float foam_drift_speed : hint_range(0.0, 2.0, 0.01) = 0.2;
uniform float foam_roughness : hint_range(0.0, 1.0) = 0.75;
uniform float foam_specular : hint_range(0.0, 1.0) = 0.25;
uniform float foam_normal_influence : hint_range(0.0, 1.0) = 0.4;
uniform bool foam_debug_mask = false;
group_uniforms;

float fresnel(float amount, vec3 normal, vec3 view)
{
	return pow((1.0 - clamp(dot(normalize(normal), normalize(view)), 0.0, 1.0 )), amount);
}
float edge(float depth){
	depth = 2.0 * depth - 1.0;
	return near * far / (far + depth * (near - far));
}

// Height along the crest, then a slower pulse on another axis so the tall spots do not form a stripe.
// Phase wobble stretches and bunches the distance between crests.
// Height is a sine plus a Stokes harmonic, and the crest is pinched by a Gerstner shift.
// Keep this matched with WaterSurface.SampleWave.
// Same integer hash as WaterSurface.Hash01.
float hash01(int n) {
	uint x = uint(n);
	x = x ^ (x >> 16u);
	x = x * 0x7feb352du;
	x = x ^ (x >> 15u);
	x = x * 0x846ca68bu;
	x = x ^ (x >> 16u);
	return float(x & 0x00ffffffu) / 16777216.0;
}

float crest_height_at(int crest_index) {
	return mix(height_min, height_max, hash01(crest_index + 4099));
}

float crest_stretch(int crest_index) {
	return max(0.25, 1.0 + (crest_height_at(crest_index) - 1.0) * height_spacing);
}

// x = spatial phase, y = crest height, z = stretch of the crest under this point.
vec3 walk_crest(float along, float crest_span) {
	float span = max(crest_span, 0.01);
	if (along >= 0.0) {
		float accum = 0.0;
		for (int i = 0; i < 256; i++) {
			float segment = span * crest_stretch(i);
			if (along <= accum + segment) {
				float spatial_phase = TAU * float(i) + TAU * (along - accum) / segment;
				return vec3(spatial_phase, crest_height_at(i), crest_stretch(i));
			}
			accum += segment;
		}
	} else {
		float accum = 0.0;
		for (int step = 0; step < 256; step++) {
			int crest_index = -step - 1;
			float segment = span * crest_stretch(crest_index);
			if (along >= accum - segment) {
				float local_along = along - (accum - segment);
				float spatial_phase = -TAU * float(step + 1) + TAU * local_along / segment;
				return vec3(spatial_phase, crest_height_at(crest_index), crest_stretch(crest_index));
			}
			accum -= segment;
		}
	}

	return vec3(along / span * TAU, 1.0, 1.0);
}

// Lattice hash. Keep the mix matched with WaterSurface.HashCell.
float hash_cell(ivec2 c) {
	uint x = uint(c.x) * 374761393u ^ uint(c.y) * 668265263u;
	x = x ^ (x >> 16u);
	x = x * 0x7feb352du;
	x = x ^ (x >> 15u);
	x = x * 0x846ca68bu;
	x = x ^ (x >> 16u);
	return float(x & 0x00ffffffu) / 16777216.0;
}

// Signed value noise in -1..1. grad is the derivative with respect to p.
void value_noise(vec2 p, out float value, out vec2 grad) {
	vec2 cell = floor(p);
	vec2 f = p - cell;
	ivec2 i = ivec2(cell);
	float a = hash_cell(i);
	float b = hash_cell(i + ivec2(1, 0));
	float c = hash_cell(i + ivec2(0, 1));
	float d = hash_cell(i + ivec2(1, 1));
	vec2 u = f * f * (3.0 - 2.0 * f);
	vec2 du = 6.0 * f * (1.0 - f);
	float n0 = mix(a, b, u.x);
	float n1 = mix(c, d, u.x);
	value = mix(n0, n1, u.y) * 2.0 - 1.0;
	grad = vec2(du.x * mix(b - a, d - c, u.y), du.y * (n1 - n0)) * 2.0;
}

// d_warped_x is d(warped.x)/d(pos). d_warped_y is d(warped.y)/d(pos). Seeds match WaterSurface.SwellOffset.
void add_displacement_layer(
	vec2 warped,
	float size,
	float strength,
	vec2 seed,
	vec2 drift,
	vec2 d_warped_x,
	vec2 d_warped_y,
	inout float offset,
	inout vec2 grad
) {
	float s = max(size, 0.01);
	float n;
	vec2 g;
	value_noise(warped / s + seed + drift, n, g);
	offset += n * strength;
	vec2 dp_dx = vec2(d_warped_x.x, d_warped_y.x) / s;
	vec2 dp_dz = vec2(d_warped_x.y, d_warped_y.y) / s;
	grad += vec2(dot(g, dp_dx), dot(g, dp_dz)) * strength;
}

// Meters to add to the swell's along-track distance, and the gradient of that offset.
void swell_displacement(vec2 pos, out float offset, out vec2 grad) {
	float t = wave_time * displacement_drift_speed;
	float warp_size = max(domain_warp_size, 0.01);
	vec2 warp_drift = vec2(t * 0.15, -t * 0.11);
	float n1;
	float n2;
	vec2 g1;
	vec2 g2;
	value_noise(pos / warp_size + warp_drift, n1, g1);
	value_noise(pos / warp_size + warp_drift + vec2(42.7, 89.3), n2, g2);
	vec2 g1w = g1 / warp_size;
	vec2 g2w = g2 / warp_size;
	float bend = domain_warp_strength;
	vec2 d_warped_x = vec2(1.0 + bend * g1w.x, bend * g1w.y);
	vec2 d_warped_y = vec2(bend * g2w.x, 1.0 + bend * g2w.y);
	vec2 warped = pos + vec2(n1, n2) * bend;
	offset = 0.0;
	grad = vec2(0.0);
	add_displacement_layer(warped, macro_region_size, macro_offset_strength, vec2(0.0), vec2(t, t * 0.37), d_warped_x, d_warped_y, offset, grad);
	add_displacement_layer(warped, regional_region_size, regional_offset_strength, vec2(37.2, 81.6), vec2(-t * 0.6, t * 0.8), d_warped_x, d_warped_y, offset, grad);
	add_displacement_layer(warped, local_region_size, local_offset_strength, vec2(91.4, 23.7), vec2(t * 0.2, -t * 1.1), d_warped_x, d_warped_y, offset, grad);
}

void wave_sample(
	vec2 xz,
	float dir_x,
	float dir_z,
	float crest_length,
	float speed,
	float amplitude,
	float height_var,
	float phase_wobble,
	float along_offset,
	vec2 along_grad,
	out float out_height,
	out vec2 out_slope,
	out vec2 out_horizontal,
	out vec4 out_jacobian
) {
	if (amplitude <= 0.0001) {
		out_height = 0.0;
		out_slope = vec2(0.0);
		out_horizontal = vec2(0.0);
		out_jacobian = vec4(0.0);
		return;
	}

	vec2 direction = vec2(dir_x, dir_z);
	vec2 side = vec2(-direction.y, direction.x);
	vec2 broad_dir = vec2(0.6, 0.8);
	float k = TAU / max(crest_length, 0.01);
	vec2 d_along = direction + along_grad;
	float along = dot(xz, direction) + along_offset;
	vec3 walked = walk_crest(along, crest_length);
	float spatial_phase = walked.x;
	float crest_height = walked.y;
	float stretch = max(walked.z, 0.25);
	float carrier = spatial_phase - wave_time * speed * k;
	float wobble_phase = spatial_phase * spacing_frequency - wave_time * spacing_drift;
	float phase = carrier + phase_wobble * sin(wobble_phase);

	float walked_pos = spatial_phase / TAU;
	float walked_index = floor(walked_pos);
	float walked_fract = walked_pos - walked_index;
	float walked_blend = walked_fract * walked_fract * (3.0 - 2.0 * walked_fract);
	float spacing_pick = mix(hash01(int(walked_index) + 8191), hash01(int(walked_index) + 8192), walked_blend);
	phase += mix(spacing_min, spacing_max, spacing_pick);

	float crest_scale = TAU / max(crest_variation_distance, 0.01);
	float crest_pos = along / max(crest_length, 0.01);
	float crest_index = floor(crest_pos);
	float crest_fract = crest_pos - crest_index;
	float blend = crest_fract * crest_fract * (3.0 - 2.0 * crest_fract);
	float dblend = 6.0 * crest_fract * (1.0 - crest_fract) / max(crest_length, 0.01);
	float pick = mix(hash01(int(crest_index)), hash01(int(crest_index) + 1), blend);
	float shift = mix(stagger_min, stagger_max, pick);
	float crest_phase = dot(xz, side) * crest_scale + shift * crest_scale - wave_time * crest_variation_speed;
	float broad_phase = dot(xz, broad_dir) * TAU / max(broad_variation_distance, 0.01) - wave_time * broad_variation_speed;
	float envelope = 1.0 + height_var * sin(crest_phase) + height_var * 0.5 * sin(broad_phase);

	float s = sin(phase);
	float c = cos(phase);
	float local_a = amplitude * envelope * crest_height;
	float local_k = k / stretch;
	// sin peaks at pi/2, where cos(2*phase) is -1. The minus sign raises that crest and lifts the trough.
	float raw_harmonic = 0.5 * max(stokes_scale, 0.0) * local_k * local_a * local_a;
	float harmonic_cap = abs(local_a) * STOKES_HEIGHT_CAP;
	float harmonic = min(raw_harmonic, harmonic_cap);
	float c2 = cos(2.0 * phase);
	float s2 = sin(2.0 * phase);
	out_height = local_a * s - harmonic * c2;

	float dphase_scale = (k / stretch) * (1.0 + phase_wobble * spacing_frequency * cos(wobble_phase));
	float dwalked = 6.0 * walked_fract * (1.0 - walked_fract) * (k / stretch) / TAU;
	dphase_scale += (spacing_max - spacing_min) * (hash01(int(walked_index) + 8192) - hash01(int(walked_index) + 8191)) * dwalked;
	vec2 dphase = d_along * dphase_scale;
	float dshift = (stagger_max - stagger_min) * (hash01(int(crest_index) + 1) - hash01(int(crest_index))) * dblend;
	vec2 dcrest = side * crest_scale + d_along * dshift * crest_scale;
	vec2 denvelope = height_var * cos(crest_phase) * dcrest;
	denvelope += height_var * 0.5 * cos(broad_phase) * broad_dir * (TAU / max(broad_variation_distance, 0.01));
	vec2 d_amplitude = amplitude * denvelope * crest_height;
	vec2 d_harmonic = raw_harmonic <= harmonic_cap
		? max(stokes_scale, 0.0) * local_k * local_a * d_amplitude
		: STOKES_HEIGHT_CAP * sign(local_a) * d_amplitude;
	out_slope = d_amplitude * s + local_a * c * dphase - (d_harmonic * c2 - harmonic * s2 * 2.0 * dphase);

	float loop = local_k * abs(local_a);
	float q = max(gerstner_steepness, 0.0);
	if (loop > 0.0001)
		q = min(q, GERSTNER_LOOP_LIMIT / loop);
	out_horizontal = direction * (q * local_a * c);
	vec2 dg = q * (d_amplitude * c - local_a * s * dphase);
	out_jacobian = vec4(direction.x * dg.x, direction.x * dg.y, direction.y * dg.x, direction.y * dg.y);
}

// Graph normal of a surface that also slides in xz. Jacobian columns are d(offset)/dx and d(offset)/dz.
vec3 displaced_normal(vec2 gradient, vec4 jacobian) {
	float jxx = jacobian.x;
	float jxz = jacobian.y;
	float jzx = jacobian.z;
	float jzz = jacobian.w;
	return vec3(
		gradient.y * jzx - gradient.x * (1.0 + jzz),
		(1.0 + jxx) * (1.0 + jzz) - jzx * jxz,
		gradient.x * jxz - (1.0 + jxx) * gradient.y
	);
}

// One crest moving through a gaussian packet. Height is already faded by the remaining lifetime.
vec3 ripple_packet(float signed_distance, float travel, float amplitude, vec2 slope_direction, float end_fade, float wavelength, float thickness) {
	float width = max(thickness, 0.5);
	float along = (signed_distance - travel) / width;
	float bell = exp(-along * along) * end_fade;
	float k = TAU / max(wavelength, 0.5);
	float phase = (signed_distance - travel) * k;
	float crest = cos(phase);
	float flank = sin(phase);
	float displaced = amplitude * bell * crest;
	float dbell = exp(-along * along) * end_fade * (-2.0 * along) / width;
	float slope_along = amplitude * (dbell * crest - bell * flank * k);
	return vec3(displaced, slope_direction * slope_along);
}

vec3 ripple_sample(vec2 xz, vec4 state, vec4 line, vec4 shape) {
	float travel = state.w * shape.y;
	vec2 delta = xz - state.xy;
	if (line.w < 0.5) {
		float radius = length(delta);
		vec2 direction = delta / max(radius, 0.001);
		return ripple_packet(radius, travel, state.z, direction, 1.0, shape.x, shape.z);
	}

	float across = abs(delta.x * -line.y + delta.y * line.x);
	float half_length = max(line.z, 0.5);
	float end_fade = 1.0 - smoothstep(half_length * 0.8, half_length, across);
	float along = dot(delta, line.xy);
	return ripple_packet(along, travel, state.z, line.xy, end_fade, shape.x, shape.z);
}

void vertex() {
    world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;

    // Swell varies more than the chop. Same values as WaterSurface.SampleWave.
    float swell_h;
    float chop_a_h;
    float chop_b_h;
    float chop_c_h;
    vec2 swell_g;
    vec2 chop_a_g;
    vec2 chop_b_g;
    vec2 chop_c_g;
    vec2 swell_xz;
    vec2 chop_a_xz;
    vec2 chop_b_xz;
    vec2 chop_c_xz;
    vec4 swell_j;
    vec4 chop_a_j;
    vec4 chop_b_j;
    vec4 chop_c_j;
    float swell_offset;
    vec2 swell_grad;
    swell_displacement(world_pos.xz, swell_offset, swell_grad);
    wave_sample(world_pos.xz, wave_dir_x.x, wave_dir_z.x, wave_length.x, wave_speed.x, wave_amplitude.x, swell_height_var, swell_spacing_var, swell_offset, swell_grad, swell_h, swell_g, swell_xz, swell_j);
    wave_sample(world_pos.xz, wave_dir_x.y, wave_dir_z.y, wave_length.y, wave_speed.y, wave_amplitude.y, chop_height_var, chop_spacing_var, 0.0, vec2(0.0), chop_a_h, chop_a_g, chop_a_xz, chop_a_j);
    wave_sample(world_pos.xz, wave_dir_x.z, wave_dir_z.z, wave_length.z, wave_speed.z, wave_amplitude.z, chop_height_var, chop_spacing_var, 0.0, vec2(0.0), chop_b_h, chop_b_g, chop_b_xz, chop_b_j);
    wave_sample(world_pos.xz, wave_dir_x.w, wave_dir_z.w, wave_length.w, wave_speed.w, wave_amplitude.w, chop_height_var, chop_spacing_var, 0.0, vec2(0.0), chop_c_h, chop_c_g, chop_c_xz, chop_c_j);
    float swell_b_h;
    float swell_c_h;
    vec2 swell_b_g;
    vec2 swell_c_g;
    vec2 swell_b_xz;
    vec2 swell_c_xz;
    vec4 swell_b_j;
    vec4 swell_c_j;
    wave_sample(world_pos.xz, extra_dir_x.x, extra_dir_z.x, extra_length.x, extra_speed.x, extra_amplitude.x, swell_height_var, swell_spacing_var, swell_offset, swell_grad, swell_b_h, swell_b_g, swell_b_xz, swell_b_j);
    wave_sample(world_pos.xz, extra_dir_x.y, extra_dir_z.y, extra_length.y, extra_speed.y, extra_amplitude.y, swell_height_var, swell_spacing_var, swell_offset, swell_grad, swell_c_h, swell_c_g, swell_c_xz, swell_c_j);

    height = swell_h + chop_a_h + chop_b_h + chop_c_h + swell_b_h + swell_c_h;
    vec2 gradient = swell_g + chop_a_g + chop_b_g + chop_c_g + swell_b_g + swell_c_g;
    vec2 horizontal = swell_xz + chop_a_xz + chop_b_xz + chop_c_xz + swell_b_xz + swell_c_xz;
    vec4 jacobian = swell_j + chop_a_j + chop_b_j + chop_c_j + swell_b_j + swell_c_j;

    // Read the existing displacement Jacobian; do not modify the wave geometry.
    wave_area_ratio = (1.0 + jacobian.x) * (1.0 + jacobian.w)
        - jacobian.y * jacobian.z;

    for (int i = 0; i < 8; i++) {
        if (i >= ripple_count)
            break;
        vec3 ripple = ripple_sample(world_pos.xz, ripple_state[i], ripple_line[i], ripple_shape[i]);
        height += ripple.x;
        gradient += ripple.yz;
    }

    vec3 displaced_world = world_pos;
    displaced_world.x += horizontal.x;
    displaced_world.y += height;
    displaced_world.z += horizontal.y;
    VERTEX = (inverse(MODEL_MATRIX) * vec4(displaced_world, 1.0)).xyz;

    vec3 world_normal = normalize(displaced_normal(gradient, jacobian));
    NORMAL = normalize(transpose(mat3(MODEL_MATRIX)) * world_normal);
    TANGENT = normalize(inverse(mat3(MODEL_MATRIX)) * vec3(1.0 + jacobian.x, gradient.x, jacobian.z));
    BINORMAL = normalize(cross(NORMAL, TANGENT));
}

//void fragment() {
	//// Depth variables and calc
	//float depth_texture = texture(DEPTH_TEXTURE, SCREEN_UV).r * 2.0 - 1.0;
	//float depth = PROJECTION_MATRIX[3][2] / (depth_texture + PROJECTION_MATRIX[2][2]);
	//float depth_blend = exp((depth+VERTEX.z + depth_offset) * -beers_law);
	//depth_blend = clamp(1.0 - depth_blend, 0.0, 1.0);	
	//float depth_blend_power = clamp(pow(depth_blend, 2.5), 0.0, 1.0);
//
	//// Retrieving depth color and applying the deep and shallow colors
	//vec3 screen_color = textureLod(SCREEN_TEXTURE, SCREEN_UV, depth_blend_power * 2.5).rgb;
	//vec3 depth_color = mix(color_shallow.rgb, color_deep.rgb, depth_blend_power);
	//vec3 color = mix(screen_color * depth_color, depth_color * 0.25, depth_blend_power * 0.5);
	//
	//// Getting edge depth calc
	//float z_depth = edge(texture(DEPTH_TEXTURE, SCREEN_UV).x);
	//float z_pos = edge(FRAGCOORD.z);
	//float z_dif = z_depth - z_pos;
	//
	//// Time calculations for wave (normal map) movement
	//
	//vec2 time = (wave_time * wave_direction) * time_scale; // Movement rate of first wave
	//vec2 time2 = (wave_time * wave_direction2) * time_scale; // Movement rate of second wave
	//
	//// Blend normal maps into one
	//vec3 normal_blend = mix(texture(texture_normal,world_pos.xz + time).rgb, texture(texture_normal2,world_pos.xz + time2).rgb, 0.5);
	//
	//// Calculate Fresnel
	//float fresnel = fresnel(5.0, NORMAL, VIEW);
	//vec3 surface_color = mix(albedo, albedo2, fresnel); // Interpolate albedo values by frensel
	//
	//vec3 depth_color_adj = mix(edge_color, color, step(edge_scale, z_dif));
	//
	//// Original water appearance.
	//vec3 original_color = clamp(
	    //surface_color + depth_color_adj,
	    //vec3(0.0),
	    //vec3(1.0)
	//);
//
	//// Maximum possible combined wave amplitude.
	//float peak = max(
	    //dot(wave_amplitude, vec4(1.0)),
	    //0.001
	//);
//
	//// Convert wave height into a 0-1 range.
	//float normalized_height = clamp(
	    //0.5 + height / (2.0 * peak),
	    //0.0,
	    //1.0
	//);
//
	//// Dark troughs to medium blue.
	//vec3 wave_color = mix(
	    //trough_color,
	    //middle_color,
	    //smoothstep(0.0, 0.5, normalized_height)
	//);
//
	//// Medium blue to bright crests.
	//wave_color = mix(
	    //wave_color,
	    //crest_color,
	    //smoothstep(0.5, 1.0, normalized_height)
	//);
//
	//// Blend height coloring with existing water appearance.
	//vec3 final_color = mix(
	    //original_color,
	    //wave_color,
	    //height_color_strength
	//);
//
	//// Highlight wave crests with foam.
	//float foam = smoothstep(
	    //foam_threshold,
	    //foam_threshold + foam_softness,
	    //normalized_height
	//);
//
	//final_color = mix(
	    //final_color,
	    //foam_color,
	    //foam * foam_strength
	//);
//
	//ALBEDO = final_color;
	//METALLIC = metallic;
	//ROUGHNESS = mix(roughness, 0.65, foam * foam_strength);
	//NORMAL_MAP = normal_blend;
	//NORMAL_MAP_DEPTH = normal_strength;
//}

// Reuse the same smooth signed noise already present in the wave shader.
// These calls are appearance-only and are never used by the CPU wave sampler.
float foam_noise(vec2 p) {
    float n;
    vec2 unused_gradient;
    value_noise(p, n, unused_gradient);
    return n;
}

float whitecap_mask(vec2 pos, float area_ratio, float normalized_height) {
    float t = wave_time * foam_drift_speed;
    vec2 regional_uv = (pos + vec2(0.8, -0.35) * t) / max(foam_regional_size, 0.01);
    // Independent, irregular regions raise or lower the local formation threshold.
    float region = foam_noise(regional_uv + vec2(127.3, 49.7));
    float threshold = foam_compression_threshold + region * foam_regional_variation * 0.5;
    // Height is only a small bias, and cannot create foam in uncompressed water.
    threshold += (normalized_height - 0.5) * foam_height_influence;
    threshold = clamp(threshold, 0.01, 0.98);

    vec2 detail_uv = (pos + vec2(-0.31, 0.67) * t) / max(foam_detail_size, 0.01);
    float detail_a = foam_noise(detail_uv + vec2(19.2, 73.1));
    float detail_b = foam_noise(detail_uv * 2.17 + vec2(61.4, 11.8));
    // Fade fine texture when its cells are smaller than the screen footprint.
    float footprint = max(length(dFdx(detail_uv)), length(dFdy(detail_uv)));
    float detail_visibility = 1.0 - smoothstep(0.35, 1.2, footprint);
    float texture_strength = foam_detail_strength * detail_visibility;
    float detail = (detail_a * 0.7 + detail_b * 0.3) * texture_strength;

    // Detail perturbs the boundary. Dense cores stay white; edges develop holes.
    float local_threshold = clamp(threshold + detail * 0.16, 0.01, 0.98);
    float softness = max(foam_compression_softness, 0.001);
    float mask = 1.0 - smoothstep(local_threshold - softness, local_threshold, area_ratio);
    float edge_weight = 4.0 * mask * (1.0 - mask);
    float holes = smoothstep(0.05, 0.55, -detail_a);
    mask *= 1.0 - holes * edge_weight * texture_strength * 0.85;
    return clamp(mask, 0.0, 1.0);
}

void fragment() {
    // The back face is the same surface. Keep the top shading and flip the light normal.
    if (!FRONT_FACING)
        NORMAL = -NORMAL;

    // Keep height normalization for color and optional foam bias.
    float peak = max(
        dot(wave_amplitude, vec4(1.0)) + extra_amplitude.x + extra_amplitude.y,
        0.001
    );
    float normalized_height = clamp(0.5 + height / (2.0 * peak), 0.0, 1.0);

    // Elevation is now a tint, not the entire water color.
    vec3 wave_color = mix(trough_color, middle_color,
        smoothstep(0.0, 0.5, normalized_height));
    wave_color = mix(wave_color, crest_color,
        smoothstep(0.5, 1.0, normalized_height));
    vec3 water_color = mix(middle_color, wave_color,
        height_color_strength * height_tint_influence);

    // Two moving, differently scaled normal maps in world-space coordinates.
    vec2 uv_a = world_pos.xz * normal_tiling + wave_time * wave_direction * time_scale;
    vec2 uv_b = world_pos.xz * normal_tiling * 1.73 + wave_time * wave_direction2 * time_scale;
    vec2 detail_a = texture(texture_normal, uv_a).rg * 2.0 - 1.0;
    vec2 detail_b = texture(texture_normal2, uv_b).rg * 2.0 - 1.0;
    vec2 detail = (detail_a + detail_b) * 0.5;
    vec3 detail_normal = normalize(vec3(detail, sqrt(max(1.0 - dot(detail, detail), 0.0))));
    NORMAL_MAP = detail_normal * 0.5 + 0.5;

    // Subtle grazing-angle tint; actual sky reflections come from Godot's environment.
    float grazing = fresnel(5.0, NORMAL, VIEW);
    water_color = mix(water_color, horizon_tint, grazing * fresnel_strength);

    // Foam is determined by compression, not elevation. Color stays independent.
    float mask = whitecap_mask(world_pos.xz, wave_area_ratio, normalized_height);
    float foam = mask * foam_strength;
    // Reconstruct the opaque scene position in view space. Using inverse
    // projection handles reverse-Z without hardcoded camera near/far values.
    float transmission = 0.0;
    vec3 transmitted_color = vec3(0.0);
    // Refraction only while looking down on the top. From below the top stays opaque.
    if (depth_transparency_enabled && FRONT_FACING) {
        float raw_depth = textureLod(DEPTH_TEXTURE, SCREEN_UV, 0.0).r;
        #if CURRENT_RENDERER == RENDERER_COMPATIBILITY
            vec3 ndc = vec3(SCREEN_UV, raw_depth) * 2.0 - 1.0;
        #else
            vec3 ndc = vec3(SCREEN_UV * 2.0 - 1.0, raw_depth);
        #endif
        vec4 scene_view = INV_PROJECTION_MATRIX * vec4(ndc, 1.0);
        if (abs(scene_view.w) > 0.000001) {
            vec3 scene_pos = scene_view.xyz / scene_view.w;
            float depth_gap = VERTEX.z - scene_pos.z;
            if (depth_gap >= 0.0) {
                float thickness = length(scene_pos - VERTEX);
                float clarity = exp(-depth_absorption * thickness);
                float angle_factor = 1.0 - fresnel(depth_grazing_power, NORMAL, VIEW);
                transmission = depth_transmission * clarity * angle_factor;
                vec3 scene_color = textureLod(SCREEN_TEXTURE, SCREEN_UV, 0.0).rgb;
                transmitted_color = scene_color * depth_shallow_tint;
                // Preserve the existing height tint while adding deep-water color.
                water_color = mix(water_color, depth_deep_tint,
                    (1.0 - clarity) * depth_color_influence);
            }
        }
    }
    // Foam stays on top and blocks transmission. Keep specular reflections.
    ALBEDO = mix(water_color * (1.0 - transmission), foam_color, foam);
    EMISSION = transmitted_color * transmission * (1.0 - foam);
    METALLIC = 0.0;
    ROUGHNESS = mix(water_roughness, foam_roughness, foam);
    SPECULAR = mix(0.5, foam_specular, foam);
    NORMAL_MAP_DEPTH = normal_strength * mix(1.0, foam_normal_influence, foam);

    // White = potential whitecap; black = no whitecap. Ignores foam strength.
    if (foam_debug_mask) {
        ALBEDO = vec3(0.0);
        EMISSION = vec3(mask);
        ROUGHNESS = 1.0;
        SPECULAR = 0.0;
        NORMAL_MAP_DEPTH = 0.0;
    }
}
