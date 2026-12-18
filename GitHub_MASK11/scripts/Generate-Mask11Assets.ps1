param(
    [string]$ProjectRoot = 'C:\Project MASK',
    [string]$SourceLogo  = 'C:\Project MASK\02_Custom_Assets\Source_Logo\MASK11_logo_original.png'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$logoDir   = Join-Path $ProjectRoot '02_Custom_Assets\Source_Logo'
$directDir = Join-Path $ProjectRoot '02_Custom_Assets\Direct_Images'
$dllDir    = Join-Path $ProjectRoot '02_Custom_Assets\DLL_Overrides'
$userPicDir = Join-Path $ProjectRoot '02_Custom_Assets\User_Pictures'
New-Item -ItemType Directory -Path $logoDir, $directDir, $dllDir, $userPicDir -Force | Out-Null

# Save permanent copy of user's uploaded logo inside project
$savedLogo = Join-Path $logoDir 'MASK11_logo_original.png'
if (Test-Path $SourceLogo) {
    Copy-Item $SourceLogo $savedLogo -Force
} elseif (-not (Test-Path $savedLogo)) {
    throw "Logo source introuvable: $SourceLogo"
}

# Fast C# GDI+ helper for pixel-accurate emblem extraction, alpha trim, and dark-surface platinum rim treatment
$csHelper = @"
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

public static class Mask11LogoProcessor
{
    public static Bitmap TrimAlpha(Bitmap src, int pad)
    {
        int w = src.Width, h = src.Height;
        int minX = w, minY = h, maxX = -1, maxY = -1;
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (src.GetPixel(x, y).A > 12)
                {
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }
        if (maxX < minX) return new Bitmap(src);
        minX = Math.Max(0, minX - pad);
        minY = Math.Max(0, minY - pad);
        maxX = Math.Min(w - 1, maxX + pad);
        maxY = Math.Min(h - 1, maxY + pad);
        int cw = maxX - minX + 1;
        int ch = maxY - minY + 1;
        var dst = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(dst))
        {
            g.Clear(Color.Transparent);
            g.DrawImage(src, new Rectangle(0, 0, cw, ch), new Rectangle(minX, minY, cw, ch), GraphicsUnit.Pixel);
        }
        return dst;
    }

    // Surgical extraction of Shield + Orbital Ring from 1024x341 MASK 11 logo
    // Excludes 'M' wordmark (x >= 349 && y >= 117) and bottom chevron underline (x >= 314 && y >= 220)
    public static Bitmap ExtractShieldOrbitEmblem(Bitmap src)
    {
        int w = src.Width, h = src.Height;
        var masked = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                if (x > 384) continue;
                if (x >= 349 && y >= 117) continue;
                if (x >= 314 && y >= 220) continue;
                Color p = src.GetPixel(x, y);
                if (p.A > 8) masked.SetPixel(x, y, p);
            }
        }
        var trimmed = TrimAlpha(masked, 6);
        masked.Dispose();
        return trimmed;
    }

    // Create luxury dark-surface variant (for pure #000000 black boot screens, OEM dark tile, dark user avatar)
    // - Keeps white shield/orbit/star/MASK/underline crisp bright platinum
    // - Lifts dark grey "11" (x >= 835 in original coords) to brushed titanium silver so it gleams on #000000
    // - Lifts dark right shield half slightly to rich anthracite titanium so half-light/half-dark reads cleanly
    // - Adds a crisp subtle 2px silver-platinum outer rim around exterior edges so dark contours pop off #000000!
    public static Bitmap CreateDarkSurfaceVariant(Bitmap src, bool isFullLogo)
    {
        int w = src.Width, h = src.Height;
        byte[,] alphaMap = new byte[w, h];
        Color[,] basePx = new Color[w, h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Color p = src.GetPixel(x, y);
                alphaMap[x, y] = p.A;
                if (p.A < 10)
                {
                    basePx[x, y] = Color.FromArgb(0, 0, 0, 0);
                    continue;
                }
                int lum = (int)(0.299 * p.R + 0.587 * p.G + 0.114 * p.B);
                if (isFullLogo && x >= 835)
                {
                    // "11" digits -> sleek metallic brushed titanium silver (visible & classy on black)
                    if (lum > 35)
                    {
                        int v = Math.Min(232, lum + 115);
                        basePx[x, y] = Color.FromArgb(p.A, v, Math.Min(238, v + 3), Math.Min(245, v + 10));
                    }
                    else
                    {
                        // Outer stroke of "11" -> crisp dark slate
                        basePx[x, y] = Color.FromArgb(p.A, 22, 24, 30);
                    }
                }
                else
                {
                    if (lum >= 185)
                    {
                        // Bright white areas (left shield, orbit, star, MASK, underline) -> crisp platinum white
                        int v = Math.Min(252, lum + 4);
                        basePx[x, y] = Color.FromArgb(p.A, v, v, Math.Min(255, v + 3));
                    }
                    else if (lum >= 26 && lum <= 75)
                    {
                        // Right dark shield half -> rich gunmetal anthracite (clearly separated from pure black bg)
                        int v = Math.Min(92, lum + 24);
                        basePx[x, y] = Color.FromArgb(p.A, v, v + 2, v + 8);
                    }
                    else
                    {
                        // Crisp black inner outlines & eye curve stay sharp
                        basePx[x, y] = p;
                    }
                }
            }
        }

        // Composite subtle 2px silver rim halo behind exterior silhouette so black outlines pop cleanly on pure #000000
        var outBmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                Color fg = basePx[x, y];
                if (fg.A >= 245)
                {
                    outBmp.SetPixel(x, y, fg);
                    continue;
                }
                // Check 2px neighborhood for max nearby alpha to cast subtle crisp platinum edge rim
                int maxNear1 = 0, maxNear2 = 0;
                for (int dy = -2; dy <= 2; dy++)
                {
                    int ny = y + dy;
                    if (ny < 0 || ny >= h) continue;
                    for (int dx = -2; dx <= 2; dx++)
                    {
                        int nx = x + dx;
                        if (nx < 0 || nx >= w) continue;
                        int d2 = dx * dx + dy * dy;
                        byte na = alphaMap[nx, ny];
                        if (d2 <= 2 && na > maxNear1) maxNear1 = na;
                        else if (d2 <= 5 && na > maxNear2) maxNear2 = na;
                    }
                }
                int rimA = Math.Max((int)(maxNear1 * 0.72), (int)(maxNear2 * 0.30));
                if (rimA == 0 && fg.A == 0)
                {
                    outBmp.SetPixel(x, y, Color.FromArgb(0, 0, 0, 0));
                }
                else if (fg.A == 0)
                {
                    outBmp.SetPixel(x, y, Color.FromArgb(rimA, 208, 214, 226));
                }
                else
                {
                    // Alpha-composite fg over silver rim
                    double fa = fg.A / 255.0;
                    double ba = rimA / 255.0;
                    double oa = fa + ba * (1.0 - fa);
                    int r = (int)Math.Round((fg.R * fa + 208 * ba * (1.0 - fa)) / oa);
                    int g = (int)Math.Round((fg.G * fa + 214 * ba * (1.0 - fa)) / oa);
                    int b = (int)Math.Round((fg.B * fa + 226 * ba * (1.0 - fa)) / oa);
                    outBmp.SetPixel(x, y, Color.FromArgb(Math.Min(255, (int)Math.Round(oa * 255.0)), r, g, b));
                }
            }
        }
        return outBmp;
    }
}
"@

if (-not ([System.Management.Automation.PSTypeName]'Mask11LogoProcessor').Type) {
    Add-Type -TypeDefinition $csHelper -ReferencedAssemblies 'System.Drawing'
}

$srcBmp = [System.Drawing.Bitmap]::FromFile($savedLogo)

# Trim full logo cleanly + build dark-surface full logo (trimmed identically)
$logoLight = [Mask11LogoProcessor]::TrimAlpha($srcBmp, 6)
$darkFullRaw = [Mask11LogoProcessor]::CreateDarkSurfaceVariant($srcBmp, $true)
$logoDark = [Mask11LogoProcessor]::TrimAlpha($darkFullRaw, 6)
$darkFullRaw.Dispose()

$logoDark.Save((Join-Path $logoDir 'MASK11_logo_platinum_darkbg.png'), [System.Drawing.Imaging.ImageFormat]::Png)

# Extract surgical Shield + Orbit emblem (both Light/Original and Dark-Surface Platinum Rim)
$emblemLight = [Mask11LogoProcessor]::ExtractShieldOrbitEmblem($srcBmp)
$emblemDark  = [Mask11LogoProcessor]::CreateDarkSurfaceVariant($emblemLight, $false)

# Helper: Center bitmap inside square transparent canvas preserving aspect ratio
function New-SquareCenteredBitmap {
    param([System.Drawing.Bitmap]$Source, [int]$Size, [double]$PadRatio = 0.05)
    $dst = New-Object System.Drawing.Bitmap($Size, $Size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($dst)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode    = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $avail = $Size * (1.0 - 2.0 * $PadRatio)
    $scale = [math]::Min($avail / $Source.Width, $avail / $Source.Height)
    $dw = [int][math]::Round($Source.Width * $scale)
    $dh = [int][math]::Round($Source.Height * $scale)
    $g.DrawImage($Source, [int](($Size - $dw) / 2), [int](($Size - $dh) / 2), $dw, $dh)
    $g.Dispose()
    return $dst
}

# Helper: High-quality resize inside (W x H) transparent canvas
function Save-FitTransparentPng {
    param([System.Drawing.Bitmap]$Source, [string]$OutPath, [int]$W, [int]$H, [double]$PadRatio = 0.04)
    $dst = New-Object System.Drawing.Bitmap($W, $H, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($dst)
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode    = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality

    $availW = $W * (1.0 - 2.0 * $PadRatio)
    $availH = $H * (1.0 - 2.0 * $PadRatio)
    $scale = [math]::Min($availW / $Source.Width, $availH / $Source.Height)
    $drawW = [int][math]::Round($Source.Width * $scale)
    $drawH = [int][math]::Round($Source.Height * $scale)
    $ox = [int][math]::Round(($W - $drawW) / 2.0)
    $oy = [int][math]::Round(($H - $drawH) / 2.0)

    $g.DrawImage($Source, $ox, $oy, $drawW, $drawH)
    $g.Dispose()
    $dst.Save($OutPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $dst.Dispose()
}

# Helper: Build genuine multi-resolution Windows .ICO (16..256px PNG frames)
function New-MultiSizeIco {
    param([System.Drawing.Bitmap]$SquareSource, [string]$OutIcoPath)
    $sizes = @(16, 24, 32, 48, 64, 128, 256)
    $frames = New-Object System.Collections.Generic.List[byte[]]
    foreach ($sz in $sizes) {
        $bmp = New-Object System.Drawing.Bitmap($sz, $sz, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.Clear([System.Drawing.Color]::Transparent)
        $g.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
        $g.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
        $g.PixelOffsetMode    = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
        $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
        $pad = [int][math]::Max(1, [math]::Round($sz * 0.03))
        $g.DrawImage($SquareSource, $pad, $pad, ($sz - 2 * $pad), ($sz - 2 * $pad))
        $g.Dispose()
        $ms = New-Object System.IO.MemoryStream
        $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
        $frames.Add($ms.ToArray())
        $ms.Dispose(); $bmp.Dispose()
    }

    $outMs = New-Object System.IO.MemoryStream
    $bw = New-Object System.IO.BinaryWriter($outMs)
    $bw.Write([uint16]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]$sizes.Count)

    $offset = [uint32](6 + 16 * $sizes.Count)
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $sz = $sizes[$i]
        $bDim = if ($sz -ge 256) { [byte]0 } else { [byte]$sz }
        $bw.Write($bDim)
        $bw.Write($bDim)
        $bw.Write([byte]0)
        $bw.Write([byte]0)
        $bw.Write([uint16]1)
        $bw.Write([uint16]32)
        $bw.Write([uint32]$frames[$i].Length)
        $bw.Write($offset)
        $offset += [uint32]$frames[$i].Length
    }
    foreach ($f in $frames) { $bw.Write($f) }
    [System.IO.File]::WriteAllBytes($OutIcoPath, $outMs.ToArray())
    $bw.Dispose(); $outMs.Dispose()
}

# 1. Generate 256x256 Emblem PNG + Universal Multi-Size .ICO (subtle silver rim pops on BOTH dark & light taskbars!)
$shieldSquare = New-SquareCenteredBitmap -Source $emblemDark -Size 256 -PadRatio 0.04
$shieldSquare.Save((Join-Path $logoDir 'MASK11_shield_256.png'), [System.Drawing.Imaging.ImageFormat]::Png)

$shieldIcoPath = Join-Path $logoDir 'MASK11_shield.ico'
New-MultiSizeIco -SquareSource $shieldSquare -OutIcoPath $shieldIcoPath
Copy-Item $shieldIcoPath (Join-Path $directDir 'mask11.ico') -Force

# Replace ALL 8 installer icon overrides in DLL_Overrides\
$iconTargets = @(
    'ARUNIMG_ICON_214.ico',
    'ARUNIMG_ICON_215.ico',
    'MediaSetupUIMgr_ICON_2001.ico',
    'setup_exe_ICON_1.ico',
    'setup_exe_ICON_1000.ico',
    'SetupPrep_ICON_107.ico',
    'SetupPrep_ICON_2001.ico',
    'w32uiimg_ICON_310.ico'
)
foreach ($ic in $iconTargets) {
    Copy-Item $shieldIcoPath (Join-Path $dllDir $ic) -Force
}

# 2. Generate LUXURY OBSIDIAN BLACK BOOT BACKGROUND (1024x768) with NEW Logo + "BY SIRCH" footer
$bgBmp = New-Object System.Drawing.Bitmap(1024, 768, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$gb = [System.Drawing.Graphics]::FromImage($bgBmp)
$gb.Clear([System.Drawing.Color]::FromArgb(255, 0, 0, 0))
$gb.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
$gb.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$gb.PixelOffsetMode    = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
$gb.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
$gb.TextRenderingHint  = [System.Drawing.Text.TextRenderingHint]::AntiAliasGridFit

# Subtle luxury radial obsidian studio glow
$gp = New-Object System.Drawing.Drawing2D.GraphicsPath
$gp.AddEllipse(-120, -100, 1264, 968)
$pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush($gp)
$pgb.CenterColor = [System.Drawing.Color]::FromArgb(255, 16, 18, 24)
$pgb.SurroundColors = @([System.Drawing.Color]::FromArgb(255, 0, 0, 0))
$gb.FillRectangle($pgb, 0, 0, 1024, 768)
$pgb.Dispose(); $gp.Dispose()

# Draw NEW dark-surface MASK 11 logo centered cleanly in the top band (above centered 672x511 setup dialog)
$logoH = 64
$logoW = [int][math]::Round($logoDark.Width * ($logoH / $logoDark.Height))
$logoX = [int][math]::Round((1024 - $logoW) / 2.0)
$logoY = 24
$gb.DrawImage($logoDark, $logoX, $logoY, $logoW, $logoH)

# Thin brushed-platinum hairline under header logo
$lineRect = New-Object System.Drawing.Rectangle(302, 100, 420, 1)
$lineBrush = New-Object System.Drawing.Drawing2D.LinearGradientBrush(
    $lineRect,
    [System.Drawing.Color]::FromArgb(0, 180, 185, 195),
    [System.Drawing.Color]::FromArgb(95, 195, 200, 210),
    [System.Drawing.Drawing2D.LinearGradientMode]::Horizontal
)
$cb = New-Object System.Drawing.Drawing2D.ColorBlend(3)
$cb.Colors = @(
    [System.Drawing.Color]::FromArgb(0, 180, 185, 195),
    [System.Drawing.Color]::FromArgb(115, 215, 220, 232),
    [System.Drawing.Color]::FromArgb(0, 180, 185, 195)
)
$cb.Positions = @(0.0, 0.5, 1.0)
$lineBrush.InterpolationColors = $cb
$gb.FillRectangle($lineBrush, $lineRect)
$lineBrush.Dispose()

# Luxury footer signature: MASK 11 | BY SIRCH
$footFont = New-Object System.Drawing.Font('Segoe UI', 11.5, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$footBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(125, 200, 206, 218))
$sf = New-Object System.Drawing.StringFormat
$sf.Alignment = [System.Drawing.StringAlignment]::Center
$gb.DrawString('MASK 11   |   LTSC EDITION   •   BY SIRCH', $footFont, $footBrush, (New-Object System.Drawing.RectangleF(0, 724, 1024, 24)), $sf)
$sf.Dispose(); $footBrush.Dispose(); $footFont.Dispose()
$gb.Dispose()

$bgBmp.Save((Join-Path $directDir 'background.bmp'),     [System.Drawing.Imaging.ImageFormat]::Bmp)
$bgBmp.Save((Join-Path $directDir 'setup.bmp'),          [System.Drawing.Imaging.ImageFormat]::Bmp)
$bgBmp.Save((Join-Path $directDir 'background_cli.bmp'), [System.Drawing.Imaging.ImageFormat]::Bmp)
$bgBmp.Save((Join-Path $directDir 'background_asz.bmp'), [System.Drawing.Imaging.ImageFormat]::Bmp)
$bgBmp.Save((Join-Path $dllDir 'spwizimg_IMAGE_517.png'), [System.Drawing.Imaging.ImageFormat]::Png)

$jpgCodec = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq 'image/jpeg' }
$encParams = New-Object System.Drawing.Imaging.EncoderParameters(1)
$encParams.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter([System.Drawing.Imaging.Encoder]::Quality, [long]95)
$bgBmp.Save((Join-Path $dllDir 'MediaSetupUIMgr_10_2008.jpg'), $jpgCodec, $encParams)
$bgBmp.Dispose()

# Pure jet-black winpe.jpg, winre.jpg & MediaSetupUIMgr accent
$blk32 = New-Object System.Drawing.Bitmap(32, 32, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$g32 = [System.Drawing.Graphics]::FromImage($blk32); $g32.Clear([System.Drawing.Color]::Black); $g32.Dispose()
$blk32.Save((Join-Path $directDir 'winpe.jpg'), $jpgCodec, $encParams)
$blk32.Save((Join-Path $directDir 'winre.jpg'), $jpgCodec, $encParams)
$blk32.Dispose()

$blk1 = New-Object System.Drawing.Bitmap(1, 1, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$blk1.SetPixel(0, 0, [System.Drawing.Color]::FromArgb(255, 18, 18, 22))
$blk1.Save((Join-Path $dllDir 'MediaSetupUIMgr_BITMAP_2009.bmp'), [System.Drawing.Imaging.ImageFormat]::Bmp)
$blk1.Dispose()

# 3. OEM System Info Logo (120x120 luxury obsidian tile with NEW Shield+Orbit emblem)
$oem = New-Object System.Drawing.Bitmap(120, 120, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
$go = [System.Drawing.Graphics]::FromImage($oem)
$go.Clear([System.Drawing.Color]::FromArgb(255, 10, 11, 15))
$go.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$go.SmoothingMode     = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
$oemScale = 96.0 / [math]::Max($emblemDark.Width, $emblemDark.Height)
$oemW = [int][math]::Round($emblemDark.Width * $oemScale)
$oemH = [int][math]::Round($emblemDark.Height * $oemScale)
$go.DrawImage($emblemDark, [int]((120 - $oemW)/2), [int]((120 - $oemH)/2), $oemW, $oemH)
$go.Dispose()
$oem.Save((Join-Path $directDir 'mask11_oem.bmp'), [System.Drawing.Imaging.ImageFormat]::Bmp)
$oem.Dispose()

# 4. Default User Account Pictures (Lock Screen & Start Menu avatar -> Luxury Obsidian MASK 11 Emblem!)
function Save-UserAvatar {
    param([int]$Size, [string]$OutPath, [System.Drawing.Imaging.ImageFormat]$Fmt)
    $pf = if ($Fmt -eq [System.Drawing.Imaging.ImageFormat]::Bmp) { [System.Drawing.Imaging.PixelFormat]::Format24bppRgb } else { [System.Drawing.Imaging.PixelFormat]::Format32bppArgb }
    $bmp = New-Object System.Drawing.Bitmap($Size, $Size, $pf)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.Clear([System.Drawing.Color]::FromArgb(255, 8, 9, 13))
    # Subtle dark studio radial backdrop
    $gpA = New-Object System.Drawing.Drawing2D.GraphicsPath
    $gpA.AddEllipse(-$Size * 0.15, -$Size * 0.15, $Size * 1.3, $Size * 1.3)
    $pgbA = New-Object System.Drawing.Drawing2D.PathGradientBrush($gpA)
    $pgbA.CenterColor = [System.Drawing.Color]::FromArgb(255, 24, 27, 35)
    $pgbA.SurroundColors = @([System.Drawing.Color]::FromArgb(255, 8, 9, 13))
    $g.FillRectangle($pgbA, 0, 0, $Size, $Size)
    $pgbA.Dispose(); $gpA.Dispose()

    $avScale = ($Size * 0.72) / [math]::Max($emblemDark.Width, $emblemDark.Height)
    $aw = [int][math]::Round($emblemDark.Width * $avScale)
    $ah = [int][math]::Round($emblemDark.Height * $avScale)
    $g.DrawImage($emblemDark, [int](($Size - $aw)/2), [int](($Size - $ah)/2), $aw, $ah)
    $g.Dispose()
    $bmp.Save($OutPath, $Fmt)
    $bmp.Dispose()
}
Save-UserAvatar -Size 448 -OutPath (Join-Path $userPicDir 'user.png')     -Fmt ([System.Drawing.Imaging.ImageFormat]::Png)
Save-UserAvatar -Size 192 -OutPath (Join-Path $userPicDir 'user-192.png') -Fmt ([System.Drawing.Imaging.ImageFormat]::Png)
Save-UserAvatar -Size 48  -OutPath (Join-Path $userPicDir 'user-48.png')  -Fmt ([System.Drawing.Imaging.ImageFormat]::Png)
Save-UserAvatar -Size 40  -OutPath (Join-Path $userPicDir 'user-40.png')  -Fmt ([System.Drawing.Imaging.ImageFormat]::Png)
Save-UserAvatar -Size 32  -OutPath (Join-Path $userPicDir 'user-32.png')  -Fmt ([System.Drawing.Imaging.ImageFormat]::Png)
Save-UserAvatar -Size 448 -OutPath (Join-Path $userPicDir 'user.bmp')     -Fmt ([System.Drawing.Imaging.ImageFormat]::Bmp)
Save-UserAvatar -Size 448 -OutPath (Join-Path $userPicDir 'guest.png')    -Fmt ([System.Drawing.Imaging.ImageFormat]::Png)
Save-UserAvatar -Size 448 -OutPath (Join-Path $userPicDir 'guest.bmp')    -Fmt ([System.Drawing.Imaging.ImageFormat]::Bmp)

# 5. shellbrd.dll ALL 12 images (banners 1100/2100/3100 + dark banners 1110/2110/3110 + emblem watermarks 1101..3111!)
$shellSizes = @(
    @{ IdColor = 1100; IdMono = 1110; W = 348; H = 58 },
    @{ IdColor = 2100; IdMono = 2110; W = 435; H = 72 },
    @{ IdColor = 3100; IdMono = 3110; W = 522; H = 87 }
)
foreach ($s in $shellSizes) {
    Save-FitTransparentPng -Source $logoLight -OutPath "$dllDir\shellbrd_IMAGE_$($s.IdColor).png" -W $s.W -H $s.H -PadRatio 0.04
    Save-FitTransparentPng -Source $logoDark  -OutPath "$dllDir\shellbrd_IMAGE_$($s.IdMono).png"  -W $s.W -H $s.H -PadRatio 0.04
}

$shellMarks = @(
    @{ Id = 1101; W = 157; H = 151; Src = $emblemLight },
    @{ Id = 1111; W = 118; H = 113; Src = $emblemDark  },
    @{ Id = 2101; W = 196; H = 189; Src = $emblemLight },
    @{ Id = 2111; W = 146; H = 141; Src = $emblemDark  },
    @{ Id = 3101; W = 236; H = 227; Src = $emblemLight },
    @{ Id = 3111; W = 176; H = 169; Src = $emblemDark  }
)
foreach ($m in $shellMarks) {
    Save-FitTransparentPng -Source $m.Src -OutPath "$dllDir\shellbrd_IMAGE_$($m.Id).png" -W $m.W -H $m.H -PadRatio 0.06
}

# 6. basebrd.dll banners (winver & System About) — NEW Logo + crisp "by Sirch" signature!
#    - #123/#1123/#2123: exact winver COLOR_BTNFACE RGB(240,240,240) -> ZERO black square bug!
#    - #124/#1124/#2124: 24bpp opaque pure white RGB(255,255,255)
function Save-WinverBanner {
    param(
        [System.Drawing.Bitmap]$Source,
        [string]$OutPath,
        [int]$W,
        [int]$H,
        [System.Drawing.Color]$BgColor
    )
    $dst = New-Object System.Drawing.Bitmap($W, $H, [System.Drawing.Imaging.PixelFormat]::Format24bppRgb)
    $g = [System.Drawing.Graphics]::FromImage($dst)
    $g.Clear($BgColor)
    $g.InterpolationMode  = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.SmoothingMode      = [System.Drawing.Drawing2D.SmoothingMode]::HighQuality
    $g.PixelOffsetMode    = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.CompositingQuality = [System.Drawing.Drawing2D.CompositingQuality]::HighQuality
    $g.TextRenderingHint  = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit

    # Reserve subtle right/bottom space for clean "by Sirch" signature
    $availW = $W * 0.78
    $availH = $H * 0.86
    $scale = [math]::Min($availW / $Source.Width, $availH / $Source.Height)
    $drawW = [int][math]::Round($Source.Width * $scale)
    $drawH = [int][math]::Round($Source.Height * $scale)
    $ox = [int][math]::Round(($W - $drawW) * 0.32)
    $oy = [int][math]::Round(($H - $drawH) / 2.0)

    $g.DrawImage($Source, $ox, $oy, $drawW, $drawH)

    # Clean, luxury "by Sirch" tag to the right of the logo
    $fontSize = [float][math]::Max(10.0, $H * 0.165)
    $sigFont  = New-Object System.Drawing.Font('Segoe UI Semibold', $fontSize, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
    $sigBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 82, 86, 96))
    $sigX = $ox + $drawW + [int]([math]::Round($W * 0.018))
    $sigY = [int]([math]::Round($H * 0.56))
    $g.DrawString('by Sirch', $sigFont, $sigBrush, $sigX, $sigY)
    $sigFont.Dispose(); $sigBrush.Dispose()

    $g.Dispose()
    $dst.Save($OutPath, [System.Drawing.Imaging.ImageFormat]::Png)
    $dst.Dispose()
}

$winverBg  = [System.Drawing.Color]::FromArgb(255, 240, 240, 240)
$pureWhite = [System.Drawing.Color]::FromArgb(255, 255, 255, 255)
$basebrdSizes = @(
    @{ IdLight = 123;  IdDark = 124;  W = 458; H = 72 },
    @{ IdLight = 1123; IdDark = 1124; W = 573; H = 90 },
    @{ IdLight = 2123; IdDark = 2124; W = 687; H = 108 }
)
foreach ($b in $basebrdSizes) {
    Save-WinverBanner -Source $logoLight -OutPath "$dllDir\basebrd_IMAGE_$($b.IdLight).png" -W $b.W -H $b.H -BgColor $winverBg
    Save-WinverBanner -Source $logoLight -OutPath "$dllDir\basebrd_IMAGE_$($b.IdDark).png"  -W $b.W -H $b.H -BgColor $pureWhite
}

$shieldSquare.Dispose()
$emblemLight.Dispose()
$emblemDark.Dispose()
$logoLight.Dispose()
$logoDark.Dispose()
$srcBmp.Dispose()

Write-Output "=== ALL NEW MASK 11 (BY SIRCH) ASSETS GENERATED SUCCESSFULLY ==="
Get-ChildItem $logoDir, $directDir, $dllDir, $userPicDir -File | Sort-Object DirectoryName, Name | ForEach-Object {
    "  $($_.Directory.Name)\$($_.Name) ($([math]::Round($_.Length/1KB,1)) KB)"
}
