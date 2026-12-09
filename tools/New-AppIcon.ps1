<#
.SYNOPSIS
    Builds src/FreeSpaceManager.App/Assets/AppIcon.ico from the SVG sources next to it (UX-11).
.DESCRIPTION
    Run with Windows PowerShell on any Windows machine: it draws with WPF and needs no other tools or packages.
    It understands only what the two sources use: <circle> and <path> with fill, stroke, stroke-width and
    stroke-linecap. Sizes of 24 px and less come from AppIcon-small.svg, which has a thicker ring.
.EXAMPLE
    powershell -NoProfile -File tools/New-AppIcon.ps1
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore, WindowsBase

$assets = Join-Path $PSScriptRoot '..\src\FreeSpaceManager.App\Assets'
$invariant = [Globalization.CultureInfo]::InvariantCulture

function ConvertTo-Brush([string]$color) {
    if (-not $color -or $color -eq 'none') { return $null }
    New-Object Windows.Media.SolidColorBrush ([Windows.Media.ColorConverter]::ConvertFromString($color))
}

function New-PngBytes([xml]$svg, [int]$size) {
    $visual = New-Object Windows.Media.DrawingVisual
    $context = $visual.RenderOpen()
    $scale = $size / 32.0
    $context.PushTransform((New-Object Windows.Media.ScaleTransform $scale, $scale))
    foreach ($element in $svg.DocumentElement.ChildNodes) {
        if ($element.NodeType -ne 'Element') { continue }
        $fill = ConvertTo-Brush $element.fill
        $stroke = ConvertTo-Brush $element.stroke
        $pen = $null
        if ($stroke) {
            $pen = New-Object Windows.Media.Pen $stroke, ([double]::Parse($element.'stroke-width', $invariant))
            if ($element.'stroke-linecap' -eq 'round') {
                $pen.StartLineCap = 'Round'
                $pen.EndLineCap = 'Round'
            }
        }

        switch ($element.LocalName) {
            'circle' {
                $center = New-Object Windows.Point ([double]::Parse($element.cx, $invariant)), ([double]::Parse($element.cy, $invariant))
                $radius = [double]::Parse($element.r, $invariant)
                $context.DrawEllipse($fill, $pen, $center, $radius, $radius)
            }
            'path' { $context.DrawGeometry($fill, $pen, [Windows.Media.Geometry]::Parse($element.d)) }
            default { throw "Unsupported element <$($element.LocalName)>." }
        }
    }

    $context.Close()
    $bitmap = New-Object Windows.Media.Imaging.RenderTargetBitmap $size, $size, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream = New-Object IO.MemoryStream
    $encoder.Save($stream)
    , $stream.ToArray()
}

[xml]$large = Get-Content -Raw -Encoding utf8 (Join-Path $assets 'AppIcon.svg')
[xml]$small = Get-Content -Raw -Encoding utf8 (Join-Path $assets 'AppIcon-small.svg')
$sizes = 16, 20, 24, 32, 48, 64, 256
$images = foreach ($size in $sizes) {
    $source = if ($size -le 24) { $small } else { $large }
    , (New-PngBytes $source $size)
}

# ICONDIR, one ICONDIRENTRY per size, then the PNG images (supported inside .ico since Windows Vista).
$output = New-Object IO.MemoryStream
$writer = New-Object IO.BinaryWriter $output
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $edge = [byte]($sizes[$i] % 256)  # 0 means 256
    $writer.Write($edge)
    $writer.Write($edge)
    $writer.Write([byte]0)
    $writer.Write([byte]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length)
    $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}

foreach ($image in $images) { $writer.Write([byte[]]$image) }
$writer.Flush()
$target = Join-Path (Resolve-Path $assets) 'AppIcon.ico'
[IO.File]::WriteAllBytes($target, $output.ToArray())
Write-Output "$target ($($output.Length) bytes: $($sizes -join ', ') px)"

# Logos of the Microsoft Store package (ADR-020): the manifest of the Store build names these three files.
$store = Join-Path (Resolve-Path $assets) 'Store'
New-Item -ItemType Directory -Force $store | Out-Null
$logos = [ordered]@{ 'StoreLogo.png' = 50; 'Square44x44Logo.png' = 44; 'Square150x150Logo.png' = 150 }
foreach ($name in $logos.Keys) {
    [IO.File]::WriteAllBytes((Join-Path $store $name), [byte[]](New-PngBytes $large $logos[$name]))
    Write-Output (Join-Path $store $name)
}
