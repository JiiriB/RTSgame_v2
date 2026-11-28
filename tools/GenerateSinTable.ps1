# Generátor tabulky sinů pro FixMath (src/Sim/Core/FixMath.cs).
#
# Proč generátor a ne výpočet při startu hry:
#   Math.Sin pracuje s double a jeho výsledek se může mezi CPU / runtimy lišit
#   v posledním bitu. Po zaokrouhlení na škálu 1024 by se to projevilo jen
#   vzácně (hodnota přesně na hranici zaokrouhlení) – ale i jediný rozdíl
#   = desync. Proto se tabulka vygeneruje JEDNOU tímto skriptem a do simulace
#   se vloží jako pevný literál. Všechny počítače pak mají bit po bitu stejná čísla.
#
# Použití:  powershell -File tools/GenerateSinTable.ps1
# Výstup vlož do pole SinQuarterTable ve FixMath.cs.

$scale = 1024          # Fix.One
$quarterTurn = 256     # FixMath.QuarterTurn (celá otočka = 1024 jednotek úhlu)

$values = for ($i = 0; $i -le $quarterTurn; $i++) {
    $radians = [Math]::PI / 2 * $i / $quarterTurn
    [int][Math]::Round([Math]::Sin($radians) * $scale, [MidpointRounding]::AwayFromZero)
}

# 16 hodnot na řádek, odsazení odpovídá kódu ve FixMath.cs.
for ($row = 0; $row -lt $values.Count; $row += 16) {
    $last = [Math]::Min($row + 15, $values.Count - 1)
    $line = ($values[$row..$last] | ForEach-Object { $_.ToString().PadLeft(4) }) -join ","
    Write-Output ("            " + $line + ",")
}
