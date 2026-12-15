shader_type canvas_item;

// Animated title-screen backdrop: dusk sky, layered ridgelines and drifting mist.
uniform vec3 sky_top : source_color = vec3(0.07, 0.11, 0.17);
uniform vec3 sky_bottom : source_color = vec3(0.62, 0.42, 0.30);
uniform vec3 ridge_far : source_color = vec3(0.21, 0.24, 0.28);
uniform vec3 ridge_mid : source_color = vec3(0.12, 0.16, 0.16);
uniform vec3 ridge_near : source_color = vec3(0.05, 0.08, 0.07);

float hash(float n) { return fract(sin(n) * 43758.5453); }
float noise1(float x) {
	float i = floor(x);
	float f = fract(x);
	f = f * f * (3.0 - 2.0 * f);
	return mix(hash(i), hash(i + 1.0), f);
}

float ridge(float x, float seed, float scale) {
	float h = 0.0;
	float a = 0.5;
	for (int i = 0; i < 5; i++) {
		h += noise1(x * scale + seed) * a;
		scale *= 2.1;
		a *= 0.5;
	}
	// Quantise into blocky voxel steps.
	return floor(h * 48.0) / 48.0;
}

void fragment() {
	vec2 uv = UV;
	float y = 1.0 - uv.y;
	vec3 col = mix(sky_bottom, sky_top, smoothstep(0.15, 1.0, y));
	// Low sun glow.
	float sun = exp(-length((uv - vec2(0.72, 0.62)) * vec2(1.6, 2.6)) * 3.0);
	col += vec3(1.0, 0.6, 0.3) * sun * 0.55;
	float t = TIME * 0.006;
	float px = floor(uv.x * 320.0) / 320.0; // pixelated silhouettes
	float r1 = 0.30 + ridge(px + t, 3.0, 3.0) * 0.32;
	float r2 = 0.18 + ridge(px + t * 2.0, 11.0, 4.0) * 0.26;
	float r3 = 0.02 + ridge(px + t * 4.0, 23.0, 5.0) * 0.22;
	if (y < r1) col = mix(ridge_far, col, 0.35);
	if (y < r2) col = ridge_mid;
	if (y < r3) col = ridge_near;
	float mist = smoothstep(0.35, 0.0, y) * (0.6 + 0.4 * noise1(uv.x * 6.0 + TIME * 0.05));
	col = mix(col, vec3(0.55, 0.45, 0.42), mist * 0.25);
	// Vignette.
	vec2 c = uv - 0.5;
	col *= 1.0 - dot(c, c) * 0.9;
	COLOR = vec4(col, 1.0);
}
