shader_type canvas_item;
render_mode unshaded;
uniform vec2 seed_offset;
uniform float cut;
uniform float chips;
uniform float scratches;
uniform bool bezel;
uniform sampler2D glass;

float noise_at(vec2 p) {
	vec3 q = fract(vec3(p.xyx) * vec3(.1031, .1030, .0973));
	q += dot(q, q.yzx + 33.33);
	return fract((q.x + q.y) * q.z);
}

// Sample the untinted SVG so dark palettes don't get mistaken for outlines.
float metal(sampler2D part, vec2 uv) {
	vec4 ink = texture(part, uv);
	float fill = smoothstep(.12, .38, ink.r * ink.a);
	return bezel ? fill * (1.0 - texture(glass, uv).a) : fill;
}

void fragment() {
	float mask = metal(TEXTURE, UV);
	if (mask > 0.0) {
		vec2 p = UV * 320.0 + seed_offset;
		float grain = noise_at(floor(p * 2.0));
		float patchiness = noise_at(floor(p / 4.0));
		vec2 reach = TEXTURE_PIXEL_SIZE * (1.0 + 2.5 * patchiness);
		float top = 1.0 - metal(TEXTURE, UV - vec2(0.0, reach.y));
		float left = 1.0 - metal(TEXTURE, UV - vec2(reach.x, 0.0));
		float bottom = 1.0 - metal(TEXTURE, UV + vec2(0.0, reach.y));
		float right = 1.0 - metal(TEXTURE, UV + vec2(reach.x, 0.0));
		float highlight = max(top, left);
		float shadow = max(bottom, right);
		vec3 paint = mix(COLOR.rgb, vec3(.03,.06,.10), shadow * cut * .7);
		paint = mix(paint, vec3(.84,.91,.97), highlight * cut * .6);

		float wear = max(highlight, shadow) * (.58 * grain + .42 * patchiness);
		vec3 steel = vec3(.56,.55,.52) + .28 * grain;
		paint = mix(paint, steel, smoothstep(.5,.72,wear) * chips);

		// One short scored line per occupied tile, with a dark groove and light lip.
		vec2 tile = floor(p / 20.0);
		vec2 local = mod(p, 20.0) - 10.0;
		float angle = noise_at(tile) * 3.14159;
		vec2 axis = vec2(cos(angle), sin(angle));
		float across = dot(local, vec2(-axis.y, axis.x));
		float length_mask = 1.0 - smoothstep(3.0, 9.0, abs(dot(local, axis)));
		float score = length_mask * (1.0 - smoothstep(.25,1.0,abs(across)));
		vec3 lip = across < 0.0 ? vec3(.03) : vec3(.92,.88,.8);
		paint = mix(paint, lip, score * scratches * step(.47,noise_at(tile.yx + 17.0)));
		COLOR.rgb = mix(COLOR.rgb, paint, mask);
	}
}
