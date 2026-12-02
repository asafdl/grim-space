shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec4 stroke_color : source_color;
instance uniform float reveal = 1.0;
instance uniform float shaft_length = 3.24;
varying float stroke_x;

void vertex() {
	// UV stores each tube ring's center so stretching preserves the stroke radius.
	float stretch = shaft_length / 3.24;
	vec2 offset = VERTEX.xy - UV;
	vec2 stretched_offset = vec2(offset.x, offset.y * stretch);
	VERTEX.xy = vec2(UV.x * stretch, UV.y)
		+ stretched_offset * (length(offset) / length(stretched_offset));
	stroke_x = VERTEX.x / shaft_length;
}

void fragment() {
	if (reveal <= 0.0 || (reveal < 1.0 && stroke_x < mix(0.01, -1.01, reveal))) {
		discard;
	}
	ALBEDO = stroke_color.rgb;
}
