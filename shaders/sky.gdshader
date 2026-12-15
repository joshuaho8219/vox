shader_type sky;
render_mode use_debanding;

// Driven every frame by EnvironmentController.
uniform vec3 zenith_color : source_color = vec3(0.22, 0.43, 0.78);
uniform vec3 horizon_color : source_color = vec3(0.66, 0.79, 0.92);
uniform vec3 ground_color : source_color = vec3(0.32, 0.36, 0.40);
uniform vec3 sunset_color : source_color = vec3(1.0, 0.52, 0.22);
uniform float sunset_amount = 0.0;
uniform vec3 sun_dir = vec3(0.0, 1.0, 0.0);
uniform vec3 moon_dir = vec3(0.0, -1.0, 0.0);
uniform float night_amount = 0.0;
uniform float moon_phase = 0.5;
uniform vec2 cloud_offset = vec2(0.0);
uniform float cloud_coverage = 0.5;
uniform vec3 cloud_color : source_color = vec3(1.0);
uniform float star_rotation = 0.0;

float hash12(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

float vnoise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash12(i);
	float b = hash12(i + vec2(1.0, 0.0));
	float c = hash12(i + vec2(0.0, 1.0));
	float d = hash12(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

float fbm(vec2 p) {
	float s = 0.0;
	float a = 0.5;
	for (int i = 0; i < 5; i++) {
		s += vnoise(p) * a;
		p = p * 2.03 + vec2(1.7, 9.2);
		a *= 0.5;
	}
	return s;
}

vec3 rotate_y(vec3 v, float a) {
	float c = cos(a), s = sin(a);
	return vec3(c * v.x + s * v.z, v.y, -s * v.x + c * v.z);
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	float h = dir.y;
	vec3 col;
	if (h >= 0.0) {
		col = mix(horizon_color, zenith_color, pow(h, 0.45));
	} else {
		col = mix(horizon_color, ground_color, clamp(pow(-h, 0.5) * 1.5, 0.0, 1.0));
	}

	// Sunset/sunrise glow around the sun, concentrated near the horizon.
	float sd = max(dot(dir, sun_dir), 0.0);
	float horizon_band = 1.0 - smoothstep(0.0, 0.45, abs(h));
	col = mix(col, sunset_color, sunset_amount * horizon_band * (0.35 + 0.65 * pow(sd, 3.0)));
	col += sunset_color * sunset_amount * pow(sd, 32.0) * 0.6;

	if (!AT_CUBEMAP_PASS) {
		// Stars.
		if (night_amount > 0.01 && h > -0.05) {
			vec3 sdir = rotate_y(dir, star_rotation);
			vec2 sp = vec2(atan(sdir.x, sdir.z), asin(clamp(sdir.y, -1.0, 1.0))) * 180.0;
			vec2 cell = floor(sp);
			float r = hash12(cell);
			if (r > 0.985) {
				vec2 center = cell + vec2(hash12(cell + 3.1), hash12(cell + 7.7));
				float d = length(sp - center);
				float twinkle = 0.7 + 0.3 * sin(TIME * (1.0 + r * 3.0) + r * 40.0);
				float star = smoothstep(0.55, 0.0, d) * twinkle * (r - 0.985) / 0.015;
				col += vec3(0.9, 0.93, 1.0) * star * night_amount * smoothstep(-0.05, 0.15, h);
			}
		}

		// Sun disc with soft halo.
		float sun_cos = dot(dir, sun_dir);
		float disc = smoothstep(0.99955, 0.99975, sun_cos);
		float halo = pow(max(sun_cos, 0.0), 220.0) * 0.6 + pow(max(sun_cos, 0.0), 12.0) * 0.12;
		vec3 sun_tint = mix(vec3(1.0, 0.96, 0.86), vec3(1.0, 0.62, 0.32), sunset_amount);
		col += sun_tint * (disc * 6.0 + halo) * (1.0 - night_amount * 0.95);

		// Moon disc with phase shading.
		float moon_cos = dot(dir, moon_dir);
		if (moon_cos > 0.9990) {
			vec3 right = normalize(cross(moon_dir, vec3(0.0, 1.0, 0.0001)));
			vec3 up = cross(right, moon_dir);
			vec2 local = vec2(dot(dir, right), dot(dir, up)) / 0.0447;
			float lit = smoothstep(-0.1, 0.1, local.x + (moon_phase * 2.0 - 1.0) * 1.2);
			float crater = vnoise(local * 4.0 + 5.0) * 0.25;
			float edge = smoothstep(1.0, 0.92, length(local));
			col = mix(col, vec3(0.92, 0.93, 0.98) * (0.75 + crater) * max(lit, 0.08), edge);
		}
		col += vec3(0.6, 0.7, 0.9) * pow(max(moon_cos, 0.0), 300.0) * 0.25 * night_amount;

		// Clouds: a flat layer projected onto the sky dome.
		if (h > 0.0) {
			vec2 uv = dir.xz / (h + 0.12) * 1.6 + cloud_offset;
			float n = fbm(uv);
			float c = smoothstep(1.0 - cloud_coverage, 1.0 - cloud_coverage + 0.32, n);
			float shade = fbm(uv + vec2(0.18, 0.11));
			vec3 cc = cloud_color * (0.82 + 0.25 * (n - shade) * 3.0);
			cc = mix(cc, sunset_color * 1.1, sunset_amount * 0.45 * pow(sd, 2.0));
			float fade = smoothstep(0.0, 0.25, h);
			col = mix(col, cc, c * fade * 0.92);
		}
	}
	COLOR = col;
}
