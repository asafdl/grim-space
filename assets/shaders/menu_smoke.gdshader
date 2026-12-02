shader_type canvas_item;

uniform vec2 lane;
uniform vec3 sun;
uniform float aspect;
uniform float patchiness = 1.2;
uniform vec3 smoke_color = vec3(0.16, 0.13, 0.17);
uniform vec3 haze_dark = vec3(0.05, 0.04, 0.065);
uniform vec3 haze_light = vec3(0.29, 0.23, 0.33);

// sin-based hashes go blocky/flat on many Windows GPUs (NVIDIA sin precision).
float hash(vec2 p) {
	vec3 p3 = fract(vec3(p.xyx) * 0.1031);
	p3 += dot(p3, p3.yzx + 33.33);
	return fract((p3.x + p3.y) * p3.z);
}

float noise(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	return mix(mix(hash(i), hash(i + vec2(1.0, 0.0)), u.x),
		mix(hash(i + vec2(0.0, 1.0)), hash(i + vec2(1.0, 1.0)), u.x), u.y);
}

float fbm(vec2 p) {
	float value = 0.0;
	float amplitude = 0.5;
	for (int i = 0; i < 5; i++) {
		value += amplitude * noise(p);
		p = p * 2.03 + vec2(17.3, 9.1);
		amplitude *= 0.5;
	}
	return value;
}

void fragment() {
	vec2 p = UV * vec2(aspect, 1.0) * 1.8;
	vec2 drift = vec2(TIME * 0.02, -TIME * 0.012);
	// Broad slow lobes swing the haze edge far in and out; fine warp keeps it ragged.
	vec2 lobes = vec2(fbm(p * 0.4 + drift * 0.5), fbm(p * 0.4 + vec2(3.7, 8.1) - drift * 0.5)) - 0.5;
	vec2 warp = vec2(fbm(p + drift), fbm(p + vec2(5.2, 1.3) - drift)) - 0.5;
	vec2 uv = UV + warp * vec2(0.08, 0.1) + lobes * vec2(0.3, 0.2);
	// Lean the edge so the haze spills further into the battle along the bottom than the top.
	uv.x -= (UV.y - 0.5) * 0.36;

	float sun_distance = length((UV - sun.xy) * vec2(aspect, 1.0));
	float sun_clear = smoothstep(sun.z, sun.z * 1.8, sun_distance);
	// Haze only behind the menu: battle space runs off the top, bottom and right screen edges.
	float raw = (1.0 - smoothstep(lane.x, lane.y, uv.x)) * sun_clear;
	float smoke = fbm(p * 1.6 + drift + fbm(p * 0.7 - TIME * 0.01));
	float fade = clamp(raw * (1.0 + patchiness) - smoke * patchiness, 0.0, 1.0);
	fade = fade * fade * (3.0 - 2.0 * fade);
	float wisp = clamp(smoothstep(0.45, 0.8, fbm(p * 2.4 - vec2(TIME * 0.03, 0.0))) * raw * (1.0 - fade) * 4.0, 0.0, 1.0);
	float edge_band = smoothstep(0.04, 0.22, raw * (1.0 - raw));
	float edge_curls = smoothstep(
		0.48,
		0.78,
		fbm(p * vec2(2.7, 1.2) + lobes * 2.0 + drift * 1.4));
	float curled_wisp = edge_band * edge_curls * (1.0 - fade) * sun_clear;

	// A thin nebula veil over all of space ties the open battle to the haze instead of a black cut-out.
	float veil_noise = fbm(p * 0.8 + lobes * 2.5 + vec2(TIME * 0.015, 0.0));
	float veil = smoothstep(0.35, 0.9, veil_noise) * 0.4 * mix(0.4, 1.0, sun_clear);
	float tendril = smoothstep(0.6, 0.85, fbm(p * vec2(0.8, 2.4) + vec2(TIME * 0.025, 0.0) + lobes * 2.0)) * 0.3 * sun_clear;

	float cloud = smoothstep(0.3, 0.85, fbm(p * 1.1 + drift * 1.5 + warp * 3.0));
	vec3 haze = mix(haze_dark, haze_light, cloud) + smoke_color * wisp
		+ vec3(0.32, 0.24, 0.4) * curled_wisp * 0.6;
	float space_alpha = max(veil, tendril) * (1.0 - fade);
	float alpha = max(max(max(fade, wisp * 0.55), space_alpha), curled_wisp * 0.28);
	// Over open space the veil uses the lit haze tone; dark haze at low alpha would vanish against black.
	vec3 color = mix(haze, haze_light, space_alpha / max(alpha, 0.001) * (1.0 - fade));
	COLOR = vec4(color, alpha);
}
