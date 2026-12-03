shader_type spatial;
render_mode depth_draw_always, cull_disabled;

#include "res://Scene/Water/WaterWave.gdshaderinc"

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

// Camera state is supplied by UnderwaterController, not by wave geometry.
uniform bool camera_underwater = false;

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
