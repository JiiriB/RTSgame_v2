# Prototyp jádra – úkoly pro Claude Code

Zadávej je postupně, vždy až po dokončení předchozího (zelené testy + commit).
Každý řádek „Zadání“ můžeš vložit do Claude Code přímo.

---

## Fáze 0 – Kostra projektu

**0.1 Založení projektu**
Zadání: *Podle CLAUDE.md založ strukturu repozitáře: Godot 4 .NET projekt,
knihovnu `src/Sim` (net8.0, bez Godotu), xUnit projekt `src/Sim.Tests`
a solution, která je spojuje. Přidej .gitignore pro Godot a .NET
a `.gitattributes` s Git LFS pro *.glb, *.png, *.wav. Ověř, že `dotnet test`
proběhne.*

Hotovo, když: prázdný testovací projekt projde, Godot projekt jde otevřít.

---

## Fáze 1 – Deterministické základy

**1.1 Fixed-point matematika**
Zadání: *Implementuj `Fix`, `FixVec2` a `FixMath` podle CLAUDE.md
(škála 1024, celočíselná odmocnina, sin/cos přes tabulku, délka vektoru,
normalizace, vzdálenost). Napiš testy včetně okrajových hodnot
a přetečení v rozsahu mapy 256×256.*

**1.2 Náhoda a ID**
Zadání: *Implementuj `SimRandom` (deterministický PRNG, např. xorshift64*
nebo PCG) a `EntityId`. Test: stejný seed = stejná posloupnost.*

**1.3 Svět, takt a hash**
Zadání: *Implementuj `World`, `Entity`, `Simulation.Step(commands)`,
`World.ComputeHash()` a základní `Command`. Napiš test determinismu:
dvě simulace se stejným seedem a náhodně generovanými Commandy
mají po 2 000 krocích stejný hash.*

Hotovo, když: test determinismu existuje a od teď běží při každém úkolu.

---

## Fáze 2 – Data a mapa

**2.1 Herní data**
Zadání: *Vytvoř datový formát podle CLAUDE.md: `resources.json`
(6 surovin), `combat.json`, a pro elfy a nemrtvé jednotky stavitel,
bojovník, střelec + budovy hlavní budova a kasárna se zástupnými hodnotami
(elfové populace 2, kvalitnější a dražší; nemrtví populace 1, levnější a slabší).
Napiš načítání a validaci dat s testy.*

**2.2 Mapa**
Zadání: *Implementuj mapu 256×256 s průchozími a neprůchozími dlaždicemi
a ložisky všech 6 surovin. Načítání z textového souboru. Vytvoř testovací
mapu pro 2 hráče a jednu pro 8 hráčů.*

---

## Fáze 3 – Pohyb

**3.1 Hledání cesty**
Zadání: *Implementuj deterministický A* na mřížce a flow field pro skupinu
se stejným cílem. Testy: cesta kolem překážky, nedosažitelný cíl,
stejný výsledek při opakování.*

**3.2 Pohyb a kolize**
Zadání: *Implementuj `MoveCommand`, pohyb jednotek po cestě a jednoduché
odpuzování jednotek přes prostorovou mřížku. Test: 200 jednotek
se přesune přes mapu, nikdo neuvízne v překážce, hash je deterministický.*

---

## Fáze 4 – Ekonomika a výroba

**4.1 Těžba**
Zadání: *Implementuj těžbu: stavitel jde k ložisku, těží, nese omezené
množství, odnese ho do hlavní budovy a vrátí se. Ložiska se vyčerpávají.*

**4.2 Stavba budov**
Zadání: *Implementuj stavbu kasáren stavitelem: kontrola místa, odečtení
surovin, průběh stavby v čase.*

**4.3 Výroba jednotek**
Zadání: *Implementuj frontu výroby: hlavní budova vyrábí stavitele,
kasárna bojovníky a střelce. Kontrola surovin a limitu populace 200.*

---

## Fáze 5 – Souboj

**5.1 Útok a smrt**
Zadání: *Implementuj `AttackCommand`, automatické vyhledání cíle v dosahu,
boj zblízka i na dálku, cooldown, tabulku typů útoku a brnění, smrt jednotky
a zničení budovy. Konec hry, když hráč přijde o všechny budovy.*

---

## Fáze 6 – Zobrazení v Godotu

**6.1 Prezentace**
Zadání: *V Godotu zobraz stav simulace: mapa jako plocha, jednotky jako
barevné válce/kostky podle rasy a typu (MultiMesh), budovy jako kvádry,
interpolace pozic mezi kroky. RTS kamera (posun, zoom).*

**6.2 Ovládání**
Zadání: *Výběr jednotek (klik, obdélník), pravé tlačítko = pohyb/útok/těžba
podle cíle, stavba kasáren, fronta výroby v jednoduchém UI,
zobrazení surovin a populace.*

---

## Fáze 7 – Výkon a replay

**7.1 Zátěžový test**
Zadání: *Headless benchmark: 8 hráčů × 200 populace v boji.
Změř průměrnou a maximální délku kroku simulace a najdi úzká místa.
Cíl: krok pod 20 ms.*

**7.2 Replay**
Zadání: *Ukládání a přehrání replaye (seed + nastavení + Commandy).
Test: přehraný replay dá stejný konečný hash jako původní hra.*

---

**Konec prototypu jádra:** dva hráči (nebo hráč proti hráči na jednom PC)
mohou těžit, stavět, vyrábět a bojovat, simulace je deterministická
a zvládne plný počet jednotek.
Další krok podle návrhu: lokální multiplayer (lockstep přes LAN).
