<#
.SYNOPSIS
  Gera os blocos promocionais da Chrome Web Store em store\ (440x280 e 1400x560).
  Arte abstrata: ícone do olho + "balões" desfocados. Sem logotipo ou interface do WhatsApp.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$outDir = Join-Path $root 'store'

function New-RoundRect([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

# "Desfoque" simulado: várias camadas translúcidas levemente deslocadas.
function Draw-SoftBar($g, [float]$x, [float]$y, [float]$w, [float]$h, [System.Drawing.Color]$c) {
    for ($i = 6; $i -ge 0; $i--) {
        $alpha = [int](18 + (6 - $i) * 10)
        $b = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb($alpha, $c))
        $path = New-RoundRect ($x - $i) ($y - $i / 2) ($w + 2 * $i) ($h + $i) (($h + $i) / 2)
        $g.FillPath($b, $path)
        $path.Dispose(); $b.Dispose()
    }
}

function Draw-Eye($g, [float]$cx, [float]$cy, [float]$s) {
    $green = [System.Drawing.Color]::FromArgb(0x1F, 0xA8, 0x55)
    $fill = New-Object System.Drawing.SolidBrush $green
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $k = $s / 32.0
    $x0 = $cx - 16 * $k; $y0 = $cy - 16 * $k
    $g.FillEllipse($fill, $x0 + 1 * $k, $y0 + 1 * $k, 30 * $k, 30 * $k)
    $g.FillEllipse($white, $x0 + 6 * $k, $y0 + 10 * $k, 20 * $k, 12 * $k)
    $g.FillEllipse($fill, $x0 + 12 * $k, $y0 + 12 * $k, 8 * $k, 8 * $k)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::White), (3 * $k)
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawLine($pen, $x0 + 7 * $k, $y0 + 25 * $k, $x0 + 25 * $k, $y0 + 7 * $k)
    $fill.Dispose(); $white.Dispose(); $pen.Dispose()
}

function New-Tile([int]$W, [int]$H, [string]$file) {
    $bmp = New-Object System.Drawing.Bitmap $W, $H
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'

    $rect = New-Object System.Drawing.Rectangle 0, 0, $W, $H
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, ([System.Drawing.Color]::FromArgb(0x0E, 0x2A, 0x22)), ([System.Drawing.Color]::FromArgb(0x13, 0x5E, 0x3E)), 25.0
    $g.FillRectangle($bg, $rect)

    $u = $H / 280.0   # unidade relativa ao bloco pequeno
    # Balões abstratos desfocados à direita.
    $bubbleBrush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(40, 255, 255, 255))
    $bx = $W - 200 * $u
    $bubbles = @(@(36, 150, 46), @(96, 120, 40), @(150, 160, 52), @(216, 110, 36))
    if ($W -lt 1000) { $bubbles = $bubbles[0..2] }  # no bloco pequeno a 4ª bolha encostaria no texto
    foreach ($b in $bubbles) {
        $by = $b[0] * $u; $bw = $b[1] * $u; $bh = $b[2] * $u
        $x = if ([array]::IndexOf($bubbles, $b) % 2 -eq 0) { $bx } else { $bx + 40 * $u }
        $path = New-RoundRect $x $by $bw $bh (10 * $u)
        $g.FillPath($bubbleBrush, $path); $path.Dispose()
        Draw-SoftBar $g ($x + 12 * $u) ($by + 12 * $u) ($bw - 40 * $u) (8 * $u) ([System.Drawing.Color]::White)
        if ($bh -gt 40 * $u) { Draw-SoftBar $g ($x + 12 * $u) ($by + 27 * $u) ($bw - 70 * $u) (7 * $u) ([System.Drawing.Color]::White) }
    }

    # Ícone + texto à esquerda.
    $left = if ($W -gt 1000) { 120 * $u } else { 28 * $u }
    Draw-Eye $g ($left + 40 * $u) (92 * $u) (76 * $u)
    $titleFont = New-Object System.Drawing.Font 'Segoe UI', ([float](34 * $u)), ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $subFont = New-Object System.Drawing.Font 'Segoe UI', ([float](17 * $u)), ([System.Drawing.FontStyle]::Regular), ([System.Drawing.GraphicsUnit]::Pixel)
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $soft = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(210, 255, 255, 255))
    $g.DrawString('Privacy Blur', $titleFont, $white, $left, 150 * $u)
    $g.DrawString('for WhatsApp Web', $subFont, $soft, $left + 2 * $u, 194 * $u)
    $g.DrawString('Hover to reveal. No data collected.', $subFont, $soft, $left + 2 * $u, 222 * $u)

    $g.Dispose()
    $bmp.Save((Join-Path $outDir $file), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Host "Gerado: store\$file ($W x $H)"
}

New-Item -ItemType Directory -Force $outDir | Out-Null
New-Tile 440 280 'promo-small-440x280.png'
New-Tile 1400 560 'promo-marquee-1400x560.png'
