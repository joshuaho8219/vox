// Shared voxel terrain shading. Variants define CUTOUT (alpha-tested) and/or WIND (foliage sway).
// Vertex data: UV = texture coordinates in block units (tiled with fract), UV2.x = texture-array layer,
// UV2.y = baked ambient occlusion, COLOR.rgb = tint, COLOR.a = sway weight (plants only).

uniform sampler2DArray block_textures : source_color, filter_nearest_mipmap_anisotropic, repeat_enable;
uniform float variation_strength = 0.09;
uniform float ao_direct_strength = 0.65;
uniform float wind_strength = 1.0;
uniform vec2 wind_direction = vec2(0.8, 0.6);

varying vec3 v_world;
varying vec3 v_world_normal;
varying flat float v_layer;
varying float v_shade;

float pf_hash13(vec3 p) {
	p = fract(p * 0.1031);
	p += dot(p, p.zyx + 31.32);
	return fract((p.x + p.y) * p.z);
}

void vertex() {
	v_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	v_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
	v_layer = UV2.x;
	v_shade = UV2.y;
#ifdef WIND
	float sway = COLOR.a * wind_strength;
	float phase = TIME * 1.9 + v_world.x * 0.37 + v_world.z * 0.29;
	float gust = sin(TIME * 0.45 + v_world.x * 0.05) * 0.5 + 0.5;
	vec2 offset = wind_direction * (sin(phase) * 0.06 + sin(phase * 2.3) * 0.025) * (0.5 + gust) * sway;
	VERTEX.xz += offset;
#endif
}

void fragment() {
	vec2 uv = UV;
	vec4 tex = textureGrad(block_textures, vec3(fract(uv), v_layer), dFdx(uv), dFdy(uv));
#ifdef CUTOUT
	if (tex.a < 0.5) {
		discard;
	}
#endif
	// Subtle per-block brightness variation keeps large greedy-meshed areas from looking flat.
	vec3 cell = floor(v_world - v_world_normal * 0.02);
	float h = pf_hash13(cell);
	vec3 col = tex.rgb * COLOR.rgb * (1.0 - variation_strength + 2.0 * variation_strength * h);
	ALBEDO = col * mix(1.0, v_shade, ao_direct_strength);
	AO = v_shade;
	AO_LIGHT_AFFECT = 0.0;
	ROUGHNESS = 0.93;
	SPECULAR = 0.18;
#ifdef WIND
	// Foliage: light passing through thin leaves.
	BACKLIGHT = vec3(0.25, 0.3, 0.12);
#endif
}
