# アプリのアイコン（.ico）を作る。出力：src\app.ico と、README 用の docs\icon.png
# 形：角丸の四角＋白い CPU チップ（周りにピン）＋中の 4 つのコア。左上の 1 つだけオレンジ（予約したコア）
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path $PSScriptRoot

function Draw-Icon([int]$s) {
    $bmp = New-Object Drawing.Bitmap $s, $s, ([Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([Drawing.Color]::Transparent)

    # 角丸の四角（背景）
    [single]$d = [Math]::Max(4, $s * 0.44)
    [single]$w = $s - 1
    [single]$z = 0
    $bgPath = New-Object Drawing.Drawing2D.GraphicsPath
    $bgPath.AddArc($z, $z, $d, $d, [single]180, [single]90)
    $bgPath.AddArc([single]($w - $d), $z, $d, $d, [single]270, [single]90)
    $bgPath.AddArc([single]($w - $d), [single]($w - $d), $d, $d, [single]0, [single]90)
    $bgPath.AddArc($z, [single]($w - $d), $d, $d, [single]90, [single]90)
    $bgPath.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x1B, 0x26, 0x38))), $bgPath)

    $white = [Drawing.Color]::FromArgb(0xF2, 0xF5, 0xFA)
    # ピン（各辺 3 本。小さいサイズは 2 本）
    $pins = if ($s -ge 32) { 0.36, 0.50, 0.64 } else { 0.40, 0.60 }
    $pinPen = New-Object Drawing.Pen $white, ([single][Math]::Max(1.0, $s * 0.045))
    foreach ($p in $pins) {
        [single]$a = $s * $p
        $g.DrawLine($pinPen, $a, [single]($s * 0.13), $a, [single]($s * 0.24))
        $g.DrawLine($pinPen, $a, [single]($s * 0.76), $a, [single]($s * 0.87))
        $g.DrawLine($pinPen, [single]($s * 0.13), $a, [single]($s * 0.24), $a)
        $g.DrawLine($pinPen, [single]($s * 0.76), $a, [single]($s * 0.87), $a)
    }

    # チップ本体（白い四角）
    [single]$c0 = $s * 0.22; [single]$cw = $s * 0.56
    $g.FillRectangle((New-Object Drawing.SolidBrush $white), $c0, $c0, $cw, $cw)

    # 中の 4 つのコア。左上だけオレンジ（予約）、ほかは背景と同じ紺
    [single]$gap = [Math]::Max(1.0, $s * 0.04)
    [single]$in = $c0 + $gap * 1.5
    [single]$cell = ($cw - $gap * 4) / 2
    $navy = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0x3A, 0x4A, 0x66))
    $orange = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(0xFF, 0x8A, 0x1F))
    for ($i = 0; $i -lt 2; $i++) {
        for ($j = 0; $j -lt 2; $j++) {
            $brush = if ($i -eq 0 -and $j -eq 0) { $orange } else { $navy }
            $g.FillRectangle($brush, [single]($in + $j * ($cell + $gap)), [single]($in + $i * ($cell + $gap)), $cell, $cell)
        }
    }
    $g.Dispose()
    return $bmp
}

function Write-Ico([string]$file, [string]$previewPng) {
    $sizes = 16, 24, 32, 48, 64, 128, 256
    # 256 は PNG、それより小さいものは昔ながらの BMP 形式（古い読み込み方でも崩れないように）
    $imgs = foreach ($s in $sizes) {
        $b = Draw-Icon $s
        if ($s -eq 256 -and $previewPng) { $b.Save($previewPng) }
        $ms = New-Object IO.MemoryStream
        if ($s -ge 256) { $b.Save($ms, [Drawing.Imaging.ImageFormat]::Png) }
        else {
            $w = New-Object IO.BinaryWriter $ms
            $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
            $w.Write([UInt32]40); $w.Write([Int32]$s); $w.Write([Int32]($s * 2)); $w.Write([UInt16]1); $w.Write([UInt16]32)
            $w.Write([UInt32]0); $w.Write([UInt32]($s * $s * 4 + $maskRow * $s)); $w.Write([Int32]0); $w.Write([Int32]0); $w.Write([UInt32]0); $w.Write([UInt32]0)
            for ($y = $s - 1; $y -ge 0; $y--) {          # 下の行から
                for ($x = 0; $x -lt $s; $x++) { $c = $b.GetPixel($x, $y); $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A) }
            }
            $w.Write((New-Object byte[] ($maskRow * $s)))   # 透明度は上のアルファで表すので、マスクは全部 0
            $w.Flush()
        }
        $b.Dispose()
        ,$ms.ToArray()
    }
    $out = New-Object IO.MemoryStream
    $bw = New-Object IO.BinaryWriter $out
    $bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $s = $sizes[$i]; $len = $imgs[$i].Length
        $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s }))); $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
        $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([UInt16]1); $bw.Write([UInt16]32)
        $bw.Write([UInt32]$len); $bw.Write([UInt32]$offset)
        $offset += $len
    }
    foreach ($p in $imgs) { $bw.Write($p) }
    $bw.Flush()
    [IO.File]::WriteAllBytes($file, $out.ToArray())
    "wrote $file"
}

Write-Ico (Join-Path $root 'src\app.ico') (Join-Path $root 'docs\icon.png')
