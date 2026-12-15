shader_type spatial;
render_mode blend_mix, depth_draw_always, cull_disabled, diffuse_burley, specular_schlick_ggx;

uniform vec3 shallow_color : source_color = vec3(0.16, 0.42, 0.52);
uniform vec3 deep_color : source_color = vec3(0.03, 0.13, 0.24);
uniform float clarity_depth = 7.0;
uniform float min_alpha = 0.42;
uniform float max_alpha = 0.93;
uniform float wave_strength = 1.0;
uniform sampler2D depth_texture : hint_depth_texture, filter_nearest;

varying vec3 v_world;
varying float v_is_top;

vec2 wave_gradient(vec2 p, float t) {
	// Sum of a few directional sine waves; returns the height gradient.
	vec2 g = vec2(0.0);
	vec2 d1 = normalize(vec2(1.0, 0.35)); float k1 = 0.9;
	vec2 d2 = normalize(vec2(-0.4, 1.0)); float k2 = 1.7;
	vec2 d3 = normalize(vec2(0.7, -0.8)); float k3 = 3.1;
	g += d1 * k1 * cos(dot(p, d1) * k1 + t * 1.2) * 0.05;
	g += d2 * k2 * cos(dot(p, d2) * k2 + t * 1.7) * 0.025;
	g += d3 * k3 * cos(dot(p, d3) * k3 + t * 2.3) * 0.012;
	return g * wave_strength;
}

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_is_top = NORMAL.y > 0.5 ? 1.0 : 0.0;
	// Waves are normal-mapped only: displacing vertices would open cracks at greedy-mesh T-junctions.
}

void fragment() {
	vec3 world_n = vec3(0.0, 1.0, 0.0);
	if (v_is_top > 0.5) {
		vec2 g = wave_gradient(v_world.xz, TIME);
		world_n = normalize(vec3(-g.x, 1.0, -g.y));
		NORMAL = normalize((VIEW_MATRIX * vec4(world_n, 0.0)).xyz);
	}

	// Water thickness from the depth buffer: shallow water is clear, deep water is dark.
	float depth = textureLod(depth_texture, SCREEN_UV, 0.0).r;
	vec4 view = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, depth, 1.0);
	view.xyz /= view.w;
	float thickness = max(0.0, -view.z - (-VERTEX.z));
	float fade = clamp(thickness / clarity_depth, 0.0, 1.0);
	fade = 1.0 - pow(1.0 - fade, 2.0);

	float fresnel = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 4.0);
	ALBEDO = mix(shallow_color, deep_color, fade);
	ALPHA = clamp(mix(min_alpha, max_alpha, fade) + fresnel * 0.3, 0.0, 1.0);
	ROUGHNESS = 0.06;
	METALLIC = 0.0;
	SPECULAR = 0.6;
	// Foam line where water meets the shore.
	float foam = (1.0 - smoothstep(0.0, 0.35, thickness)) * v_is_top;
	ALBEDO = mix(ALBEDO, vec3(0.85, 0.92, 0.95), foam * 0.55);
	ALPHA = max(ALPHA, foam * 0.8);
}
