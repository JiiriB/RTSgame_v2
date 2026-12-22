// =====================================================================
// Voda (úkoly 6.1 a 6.5a): jedna rovina hladiny těsně pod úrovní souše. Kde je
// podle HERNÍ vrstvy voda, kreslí se – mělká světlá a průhledná, hluboká tmavá;
// jinde se pixel zahodí (discard), takže ani údolí pod hladinou se nezaplaví.
// Břehovou čáru udělá terén sám: kde vystoupí nad hladinu, vodu zakryje.
//
// Dno se počítá z herní vrstvy, ne z grafické: hráč musí poznat, kudy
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

// Výška terénu (R32F, bod na ½ dlaždice) – rozdíl od hladiny = hloubka.
uniform sampler2D height_map : filter_linear, repeat_disable;

// Síla a rychlost vlnek (jen změna jasu).
uniform float wave_strength = 0.07;
uniform float wave_speed = 1.2;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec2 map_uv = world_pos.xz / map_size;
	float water = texture(terrain_look, map_uv).r;

	// Filtrovaná hodnota sahá ½ dlaždice do souše; tam vodu zakryje terén.
	if (water < 0.01) {
		discard;
	}

	// Střed texelu výškové textury [i] leží na i · ½ dlaždice.
	vec2 height_uv = (world_pos.xz * 2.0 + 0.5) / vec2(textureSize(height_map, 0));
	float metres = max(world_pos.y - texture(height_map, height_uv).r, 0.0);

	// 0 = mělká (dno ~0,35 m pod hladinou), 1 = hluboká (~1,85 m).
	float depth = smoothstep(0.5, 1.5, metres);
	vec4 color = mix(shallow_color, deep_color, depth);

	// Vlnky: dvě posunuté sinusovky (čas TIME je jen vizuální, simulace ho nezná).
	float wave = sin(world_pos.x * 1.7 + TIME * wave_speed) * sin(world_pos.z * 1.3 - TIME * wave_speed * 0.8);

	float visibility = texture(fog, map_uv).r;
	ALBEDO = color.rgb * (1.0 + wave_strength * wave) * visibility;
	ALPHA = color.a * smoothstep(0.0, 0.12, metres); // u břehu do ztracena
	ROUGHNESS = 0.12;
	SPECULAR = 0.6;
}
