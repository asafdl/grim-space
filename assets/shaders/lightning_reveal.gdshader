shader_type spatial;
render_mode unshaded, cull_disabled;

uniform vec4 color : source_color;
uniform float emission_energy = 1.0;
instance uniform float reveal_cutoff = 1000000.0;
varying float local_x;

void vertex() {
	local_x = VERTEX.x;
}

void fragment() {
	if (local_x < reveal_cutoff) {
		discard;
	}
	ALBEDO = color.rgb;
	EMISSION = color.rgb * emission_energy;
	ALPHA = color.a;
}
