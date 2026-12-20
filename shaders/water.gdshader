// =====================================================================
// Voda (úkol 6.1): rovina těsně nad terénem přes celou mapu. Kde je podle
// HERNÍ vrstvy voda, kreslí se – mělká světlá a průhledná, hluboká tmavá;
// jinde se pixel zahodí (discard).
//
// Hloubka se bere z herní vrstvy, ne z grafické: hráč musí poznat, kudy
// pozemní jednotka projde (mělká voda – pomalu) a kudy ne (hluboká).
// =====================================================================
shader_type spatial;
render_mode blend_mix, cull_back, depth_draw_opaque, diffuse_lambert, specular_schlick_ggx;

// Herní vrstva (RG8): R = voda (0 souš, 0,5 mělká, 1 hluboká). Lineárně filtrovaná,
// takže hodnota plynule klesá ke břehu – z ní je měkký okraj vody.
uniform sampler2D terrain_look : filter_linear, repeat_disable;

// Mlha války (R8), stejná jako u terénu.
uniform sampler2D fog : filter_linear, repeat_disable;

uniform vec2 map_size = vec2(256.0, 256.0);

// Barva a průhlednost (alfa) mělké a hluboké vody.
uniform vec4 shallow_color : source_color = vec4(0.40, 0.78, 0.86, 0.45);
uniform vec4 deep_color : source_color = vec4(0.04, 0.13, 0.32, 0.92);

// Síla a rychlost vlnek (jen změna jasu – výška terénu je zatím jen vizuální).
uniform float wave_strength = 0.07;
uniform float wave_speed = 1.2;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 map_uv = world_pos.xz / map_size;
	float water = texture(terrain_look, map_uv).r;

	// Břeh: mezi souší (0) a mělkou vodou (0,5) – pod hranicí nic nekreslit.
	if (water < 0.2) {
		discard;
	}

	// 0 = mělká, 1 = hluboká (přechod mezi hodnotami 0,5 a 1).
	float depth = smoothstep(0.55, 0.95, water);
	vec4 color = mix(shallow_color, deep_color, depth);

	// Vlnky: dvě posunuté sinusovky (čas TIME je jen vizuální, simulace ho nezná).
	float wave = sin(world_pos.x * 1.7 + TIME * wave_speed) * sin(world_pos.z * 1.3 - TIME * wave_speed * 0.8);

	float visibility = texture(fog, map_uv).r;
	ALBEDO = color.rgb * (1.0 + wave_strength * wave) * visibility;
	ALPHA = color.a * smoothstep(0.2, 0.32, water);
	ROUGHNESS = 0.12;
	SPECULAR = 0.6;
}
