# Generates Windows branding from the original logo, without redrawing it.
# Run in a trusted PowerShell session: .\Generate-Assets.ps1
Add-Type -AssemblyName System.Drawing

$assets = $PSScriptRoot
$source = [System.Drawing.Image]::FromFile((Join-Path $assets 'LogoSource.png'))

function New-LogoBitmap($w, $h, [bool]$padded = $true) {
    $bmp = New-Object System.Drawing.Bitmap($w, $h)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.Clear([System.Drawing.Color]::Transparent)
    $edge = [Math]::Min($w, $h)
    if ($padded) { $edge = [int]($edge * 0.8) }
    if ($edge -ge $source.Width) { $edge = [int]([Math]::Floor($edge / $source.Width) * $source.Width) }
    $g.InterpolationMode = if ($edge -ge $source.Width) { 'NearestNeighbor' } else { 'HighQualityBicubic' }
    $g.PixelOffsetMode = 'Half'
    $destination = New-Object System.Drawing.Rectangle([int](($w-$edge)/2), [int](($h-$edge)/2), $edge, $edge)
    $g.DrawImage($source, $destination, 0, 0, $source.Width, $source.Height, [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()
    return $bmp
}

function New-Logo($path, $w, $h, [bool]$plate = $true) {
    $bmp = New-LogoBitmap $w $h $plate
    $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    Write-Output "wrote $path"
}

New-Logo "$assets\Square44x44Logo.scale-200.png" 88 88
New-Logo "$assets\Square44x44Logo.png" 44 44
New-Logo "$assets\Square44x44Logo.targetsize-24_altform-unplated.png" 24 24 $false
New-Logo "$assets\Square150x150Logo.scale-200.png" 300 300
New-Logo "$assets\Square150x150Logo.png" 150 150
New-Logo "$assets\Wide310x150Logo.scale-200.png" 620 300
New-Logo "$assets\Wide310x150Logo.png" 310 150
New-Logo "$assets\SplashScreen.scale-200.png" 1240 600
New-Logo "$assets\SplashScreen.png" 620 300
New-Logo "$assets\StoreLogo.png" 50 50
New-Logo "$assets\LockScreenLogo.scale-200.png" 48 48 $false
New-Logo "$assets\LockScreenLogo.png" 24 24 $false

# Multi-resolution ICO is embedded in the EXE for Explorer and launch shortcuts.
$sizes = @(16,24,32,48,64,128,256)
$images = New-Object System.Collections.ArrayList
foreach ($size in $sizes) {
    $bmp = New-LogoBitmap $size $size $false
    $stream = New-Object System.IO.MemoryStream
    $frame = New-Object System.IO.BinaryWriter($stream)
    $frame.Write([uint32]40); $frame.Write([int]$size); $frame.Write([int]($size*2))
    $frame.Write([uint16]1); $frame.Write([uint16]32); $frame.Write([uint32]0)
    $frame.Write([uint32]($size*$size*4))
    for ($field=0; $field -lt 4; $field++) { $frame.Write([int]0) }
    for ($y=$size-1; $y -ge 0; $y--) {
        for ($x=0; $x -lt $size; $x++) {
            $pixel = $bmp.GetPixel($x,$y)
            $frame.Write([byte]$pixel.B); $frame.Write([byte]$pixel.G)
            $frame.Write([byte]$pixel.R); $frame.Write([byte]$pixel.A)
        }
    }
    $stride = [int]([Math]::Floor(($size+31)/32)*4)
    for ($y=$size-1; $y -ge 0; $y--) {
        $mask = New-Object byte[] $stride
        for ($x=0; $x -lt $size; $x++) {
            if ($bmp.GetPixel($x,$y).A -eq 0) {
                $index = [int][Math]::Floor($x/8)
                $mask[$index] = $mask[$index] -bor (128 -shr ($x%8))
            }
        }
        $frame.Write([byte[]]$mask)
    }
    $frame.Flush()
    [void]$images.Add($stream.ToArray())
    $frame.Dispose(); $stream.Dispose(); $bmp.Dispose()
}
$writer = New-Object System.IO.BinaryWriter([System.IO.File]::Create("$assets\app.ico"))
$writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i=0; $i -lt $sizes.Count; $i++) {
    $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
    $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
    $writer.Write([byte]0); $writer.Write([byte]0)
    $writer.Write([uint16]1); $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($bytes in $images) { $writer.Write([byte[]]$bytes) }
$writer.Dispose(); $source.Dispose()
Write-Output "wrote app.ico"

# default_alarm.wav — two-tone beep, 44.1 kHz 16-bit mono, ~1.6s
$rate = 44100
$seconds = 1.6
$n = [int]($rate * $seconds)
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$dataSize = $n * 2
$bw.Write([System.Text.Encoding]::ASCII.GetBytes("RIFF"))
$bw.Write([int](36 + $dataSize))
$bw.Write([System.Text.Encoding]::ASCII.GetBytes("WAVE"))
$bw.Write([System.Text.Encoding]::ASCII.GetBytes("fmt "))
$bw.Write([int]16); $bw.Write([int16]1); $bw.Write([int16]1)
$bw.Write([int]$rate); $bw.Write([int]($rate * 2)); $bw.Write([int16]2); $bw.Write([int16]16)
$bw.Write([System.Text.Encoding]::ASCII.GetBytes("data"))
$bw.Write([int]$dataSize)
for ($i = 0; $i -lt $n; $i++) {
    $t = $i / $rate
    $freq = if ([int]($t * 3) % 2 -eq 0) { 880.0 } else { 659.0 }
    $envelope = [Math]::Min(1.0, $i / 500.0) * [Math]::Min(1.0, ($n - $i) / 2000.0)
    $v = [Math]::Sin(2 * [Math]::PI * $freq * $t) * 0.55 * $envelope
    $bw.Write([int16]($v * 32767))
}
$bw.Flush()
[System.IO.File]::WriteAllBytes("$assets\default_alarm.wav", $ms.ToArray())
$bw.Dispose()
Write-Output "wrote default_alarm.wav"
