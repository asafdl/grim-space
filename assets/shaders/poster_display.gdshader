shader_type canvas_item;
render_mode unshaded;

// CanvasItem > Instance Shader Parameters. The same material can serve many signs.
instance uniform int finish : hint_enum("Neon", "Screen", "LED") = 1;
// Zero disables bloom; one uses the selected finish's normal intensity.
instance uniform float glow_strength : hint_range(0.0, 3.0, 0.05) = 1.0;
instance uniform float wear_strength : hint_range(0.0, 4.0, 0.05) = 0.0;
uniform sampler2D grain_map : filter_linear_mipmap, repeat_disable;
uniform sampler2D falloff : filter_linear, repeat_disable;

instance uniform vec3 poster_u = vec3(0.0);
instance uniform vec3 poster_v = vec3(0.0);
instance uniform vec3 poster_q = vec3(0.0);

varying vec4 tint;
varying vec3 projected_uv;

void vertex() {
	tint = COLOR;
	vec3 point = vec3(VERTEX, 1.0);
	projected_uv = poster_q == vec3(0.0) ? vec3(UV, 1.0)
		: vec3(dot(poster_u, point), dot(poster_v, point), dot(poster_q, point));
}

vec3 light_at(sampler2D art, vec2 uv) {
	vec4 texel = texture(art, clamp(uv, vec2(0.0), vec2(1.0)));
	return texel.rgb * texel.a;
}

vec3 spread(sampler2D art, vec2 uv, vec2 radius) {
	vec2 dx = vec2(radius.x, 0.0);
	vec2 dy = vec2(0.0, radius.y);
	return (light_at(art, uv - dx) + light_at(art, uv + dx)
		+ light_at(art, uv - dy) + light_at(art, uv + dy)) * 0.25;
}

void fragment() {
	// Divide after interpolation so both triangles follow the same perspective.
	vec2 uv = projected_uv.xy / projected_uv.z;
	vec2 aspect = TEXTURE_PIXEL_SIZE / TEXTURE_PIXEL_SIZE.x;
	vec2 footprint = fwidth(uv);
	vec4 art = texture(TEXTURE, uv);
	vec3 lit = art.rgb;
	vec3 bloom = vec3(0.0);
	if (glow_strength > 0.0) {
		float strength = finish == 0 ? 1.15 : (finish == 1 ? 0.18 : 0.48);
		vec2 radius = aspect * (finish == 0 ? 0.013 : 0.008);
		vec3 near_light = spread(TEXTURE, uv, radius * 0.5);
		vec3 far_light = spread(TEXTURE, uv, radius * 1.6);
		// Suppress the dark backing so the lettering spills light into its surroundings.
		bloom = max(mix(near_light, far_light, 0.4) - vec3(0.12), vec3(0.0));
		bloom *= strength * glow_strength;
	}
	vec3 result;
	if (finish == 0) {
		// Trace high-contrast boundaries rather than lighting the entire printed fill.
		vec3 nearby = spread(TEXTURE, uv, max(aspect * 0.004, footprint));
		vec3 delta = abs(lit * art.a - nearby);
		float tube = smoothstep(0.035, 0.19, max(delta.r, max(delta.g, delta.b)));
		vec3 core = max(lit, nearby);
		core /= max(0.35, max(core.r, max(core.g, core.b)));
		result = lit * 0.055 + tube * (core + 0.15);
	} else if (finish == 1) {
		float glass = 1.0 - smoothstep(0.0, 0.5, uv.y + 0.25 * uv.x);
		result = lit * 1.04 + vec3(0.035, 0.065, 0.09) * glass;
	} else {
		// Modulate the light, not the artwork's resolution: thin strokes can fall between diodes.
		vec2 pitch = aspect / 140.0;
		vec2 cell = fract(uv / pitch) - 0.5;
		float filter_width = max(footprint.x / pitch.x, footprint.y / pitch.y);
		float grid = 1.0 - smoothstep(0.28, 0.55, filter_width);
		float edge = max(0.06, filter_width * 0.5);
		float diode = 1.0 - smoothstep(0.42 - edge, 0.42 + edge, length(cell));
		result = lit * mix(1.0, 0.62 + 0.63 * diode, grid);
	}
	result += bloom;
	if (wear_strength > 0.0) {
		float grain = texture(grain_map, uv).r - 0.5;
		float mottling = texture(grain_map, uv * 0.07).r - 0.5;
		float edge = texture(falloff, uv).r;
		float variation = 0.22 * grain + 0.11 * mottling - 0.21 * edge * edge - 0.01;
		result *= max(0.0, 1.0 + wear_strength * variation);
	}
	COLOR = vec4(result, art.a) * tint;
}
