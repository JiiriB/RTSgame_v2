// =====================================================================
// Terén – prolínání povrchů přes INDEXOVOU SPLATMAPU (úkol 6.1).
//
// Princip:
//  - Textura `surface_index` má jeden pixel na dlaždici mapy a v něm ČÍSLO
//    povrchu (0 = tráva, 1 = poušť … podle pořadí v data/surfaces.json).
//  - Textury povrchů jsou v jednom poli textur (`surface_albedo`, vrstva = číslo
//    povrchu), takže povrchů může být libovolně mnoho (až 256) bez změny shaderu.
//  - Každý pixel obrazovky leží mezi středy 4 dlaždic. Shader přečte jejich čísla
//    povrchů, navzorkuje 4 textury a smíchá je podle vzdálenosti od středů
//    (bilineární váhy). Tím vzniknou plynulé přechody mezi povrchy.
//
// Proč ne klasická splatmapa s vahami v kanálech RGBA: ta unese 4 povrchy
// na texturu (6 povrchů = 2 textury, každý další povrch = změna shaderu).
// Indexová splatmapa unese libovolný počet povrchů z dat – „nový povrch =
// nová data, ne kód“ (CLAUDE.md, „Grafická vrstva mapy“).
//
// Navíc shader kreslí HERNÍ vrstvu: skály (neprůchozí terén) ztmavené a šrafované,
// dno pod vodou ztmavené (vodu samotnou kreslí water.gdshader), a mlhu války.
// =====================================================================
shader_type spatial;
render_mode cull_back, diffuse_lambert, specular_disabled, skip_vertex_transform;

// Číslo povrchu na dlaždici (R8). Čte se přesně po pixelech (texelFetch) – čísla
// se NESMÍ filtrovat (průměr povrchu 1 a 3 není povrch 2).
uniform sampler2D surface_index : filter_nearest, repeat_disable;

// Herní vrstva (RG8): R = voda (0 souš, 0,5 mělká, 1 hluboká), G = skály.
// Filtrovaná lineárně – okraj vody a skal je tak měkký.
uniform sampler2D terrain_look : filter_linear, repeat_disable;

// Mlha války (R8): 0 neprozkoumáno, ~0,43 prozkoumáno, 1 vidět.
uniform sampler2D fog : filter_linear, repeat_disable;

// Textury povrchů (vrstva = číslo povrchu).
uniform sampler2DArray surface_albedo : source_color, filter_linear_mipmap, repeat_enable;

// Rozměr mapy v dlaždicích (= rozměr textur surface_index, terrain_look a fog).
uniform vec2 map_size = vec2(256.0, 256.0);

// Na kolik dlaždic se roztáhne jedna textura povrchu.
uniform float texture_tiles = 4.0;

// Ostrost přechodu mezi povrchy: 1 = plynulý přes celou dlaždici, víc = užší pruh.
uniform float blend_sharpness = 1.6;

// Výška terénu (R32F, úkol 6.5a): bod na každou ½ dlaždice, jen vzhled.
uniform sampler2D height_map : filter_nearest, repeat_disable;

// Výška hladiny – kam až sahá mokrý břeh.
uniform float water_level = -0.15;

varying vec3 world_pos;

float height_at(ivec2 point) {
	return texelFetch(height_map, clamp(point, ivec2(0), textureSize(height_map, 0) - ivec2(1)), 0).r;
}

void vertex() {
	// Souřadnice ve světě: 1 jednotka = 1 dlaždice, x = sloupec, z = řádek mapy.
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;

	// Kus na kraji mapy může přesahovat: vrcholy za okrajem srovnat na okraj.
	vec2 inside = min(world_pos.xz, map_size);
	world_pos.xz = inside;

	ivec2 point = ivec2(round(inside * 2.0));
	world_pos.y = height_at(point);

	// Normála z rozdílu výšek sousedů (vzdálených 2 × ½ dlaždice) – z ní vzniká stínování svahů.
	NORMAL = normalize(vec3(
		height_at(point - ivec2(1, 0)) - height_at(point + ivec2(1, 0)),
		1.0,
		height_at(point - ivec2(0, 1)) - height_at(point + ivec2(0, 1))));

	// Převod do prostoru kamery až ze SVĚTOVÉ polohy (skip_vertex_transform): společný
	// vrchol dvou kusů tak vyjde na bit stejně. Přes matici každého kusu by se lišil
	// zaokrouhlením a mezi kusy by problikávaly tečky pozadí.
	VERTEX = (VIEW_MATRIX * vec4(world_pos, 1.0)).xyz;
	NORMAL = normalize((VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

// Číslo povrchu dlaždice (oříznuté na mapu).
int surface_at(ivec2 tile) {
	ivec2 size = ivec2(map_size);
	tile = clamp(tile, ivec2(0), size - ivec2(1));
	return int(texelFetch(surface_index, tile, 0).r * 255.0 + 0.5);
}

void fragment() {
	vec2 tile = world_pos.xz;

	// Středy dlaždic leží na x + 0,5. Bod mezi středy 4 dlaždic:
	vec2 p = tile - 0.5;
	ivec2 base = ivec2(floor(p));
	vec2 f = fract(p);
	f = clamp((f - 0.5) * blend_sharpness + 0.5, 0.0, 1.0);
	f = f * f * (3.0 - 2.0 * f); // smoothstep – měkčí začátek a konec přechodu

	vec2 uv = tile / texture_tiles;
	vec3 c00 = texture(surface_albedo, vec3(uv, float(surface_at(base)))).rgb;
	vec3 c10 = texture(surface_albedo, vec3(uv, float(surface_at(base + ivec2(1, 0))))).rgb;
	vec3 c01 = texture(surface_albedo, vec3(uv, float(surface_at(base + ivec2(0, 1))))).rgb;
	vec3 c11 = texture(surface_albedo, vec3(uv, float(surface_at(base + ivec2(1, 1))))).rgb;
	vec3 color = mix(mix(c00, c10, f.x), mix(c01, c11, f.x), f.y);

	// Herní vrstva: střed pixelu textury [x] leží na (x + 0,5) / šířka = střed dlaždice.
	vec2 map_uv = tile / map_size;
	vec2 look = texture(terrain_look, map_uv).rg;

	// Skály: ztmavit a přidat šikmé šrafování, aby byly neprůchozí místa poznat.
	// Šrafy jsou jen jemné a s plynulým okrajem: překážku ukazuje hlavně výška skály (6.5a),
	// ostré pruhy by z hladkého povrchu opticky dělaly hrubý.
	float hatch = 0.5 + 0.5 * sin((tile.x + tile.y) * 1.5 * TAU);
	color = mix(color, color * mix(0.46, 0.54, hatch), look.g);

	// Dno pod vodou: tmavší a do modra (voda nad ním je průhledná).
	float under_water = step(0.01, look.r) * smoothstep(0.0, 0.4, water_level - world_pos.y);
	color = mix(color, color * vec3(0.55, 0.65, 0.75), under_water);

	// Mlha války.
	float visibility = texture(fog, map_uv).r;

	ALBEDO = color * visibility;
	ROUGHNESS = 0.95;
}
