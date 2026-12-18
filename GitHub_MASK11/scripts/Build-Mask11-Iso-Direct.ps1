param(
    [string]$SourceIso   = 'G:\Windows ISO\Windows 11 Iot LTSC.iso',
    [string]$ProjectRoot = 'C:\Project MASK',
    [string]$OutputIso   = 'C:\Project MASK\output\MASK_11.iso'
)

if (-not (Test-Path $SourceIso) -and (Test-Path "$env:USERPROFILE\Desktop\Windows 11 Iot LTSC.iso")) {
    $SourceIso = "$env:USERPROFILE\Desktop\Windows 11 Iot LTSC.iso"
}

$ErrorActionPreference = 'Stop'

$7z         = 'C:\Program Files\7-Zip\7z.exe'
$wimlib     = Join-Path $ProjectRoot 'tools\wimlib\wimlib-imagex.exe'
$oscdimg    = 'C:\Program Files (x86)\Windows Kits\10\Assessment and Deployment Kit\Deployment Tools\amd64\Oscdimg\oscdimg.exe'
$patcherPs1 = Join-Path $ProjectRoot 'scripts\Patch-Mask11Resources.ps1'
$wimMetaPs1 = Join-Path $ProjectRoot 'scripts\Set-WimMetadata.ps1'

$assetsDir  = Join-Path $ProjectRoot '02_Custom_Assets'
$directDir  = Join-Path $assetsDir   'Direct_Images'
$wpDir      = Join-Path $assetsDir   'OS_Wallpapers'
$userPicDir = Join-Path $assetsDir   'User_Pictures'
$sigFile    = Join-Path $assetsDir   'SIGNATURE_SIRCH.txt'
$unattend   = Join-Path $ProjectRoot '03_Boot_Config\autounattend.xml'
$pkgRoot    = Join-Path $ProjectRoot '06_Phase2_Packages'
$p2Scripts  = Join-Path $ProjectRoot '07_Phase2_Scripts'

$workDir    = Join-Path $ProjectRoot 'work'
$isoStage   = Join-Path $workDir 'iso_stage'
$boot2Dir   = Join-Path $workDir 'boot2_patch'
$instDir    = Join-Path $workDir 'install_brand_patch'
$outDir     = Split-Path $OutputIso -Parent

foreach ($req in @($SourceIso, $7z, $wimlib, $oscdimg, $patcherPs1, $wimMetaPs1, $unattend, "$wpDir\wallpaper.jpg", "$wpDir\mask11.theme")) {
    if (-not (Test-Path $req)) { throw "Fichier requis introuvable : $req" }
}
New-Item -ItemType Directory -Path $outDir, $workDir -Force | Out-Null

function Patch-BcdStringsInPlace([string]$BcdPath) {
    $bytes = [System.IO.File]::ReadAllBytes($BcdPath)
    $pairs = @(
        @{ Find = 'Windows Boot Manager';      Repl = 'MASK 11 Boot Manager' },
        @{ Find = 'Windows Setup';             Repl = 'MASK 11 Setup' },
        @{ Find = 'Windows Memory Diagnostic'; Repl = 'MASK 11 Memory Diagnostic' }
    )
    $totalHits = 0
    foreach ($p in $pairs) {
        $fBytes = [System.Text.Encoding]::Unicode.GetBytes($p.Find)
        $rBytes = [System.Text.Encoding]::Unicode.GetBytes($p.Repl)
        if ($fBytes.Length -ne $rBytes.Length) { throw "BCD replacement length mismatch: $($p.Find)" }
        for ($i = 0x1000; $i -le ($bytes.Length - $fBytes.Length); $i += 2) {
            $match = $true
            for ($j = 0; $j -lt $fBytes.Length; $j++) {
                if ($bytes[$i + $j] -ne $fBytes[$j]) { $match = $false; break }
            }
            if ($match) {
                [Array]::Copy($rBytes, 0, $bytes, $i, $rBytes.Length)
                $totalHits++
            }
        }
    }
    $attrs = [System.IO.File]::GetAttributes($BcdPath)
    if ($attrs -band [IO.FileAttributes]::ReadOnly) {
        [System.IO.File]::SetAttributes($BcdPath, $attrs -bxor [IO.FileAttributes]::ReadOnly)
    }
    [System.IO.File]::WriteAllBytes($BcdPath, $bytes)
    return $totalHits
}

function Invoke-WimUpdate([string]$WimPath, [int]$Index, [string[]]$Commands, [switch]$Rebuild) {
    $cmdFile = Join-Path $workDir "wim_cmd_$Index.txt"
    $utf8NoBom = New-Object System.Text.UTF8Encoding($false)
    [System.IO.File]::WriteAllLines($cmdFile, $Commands, $utf8NoBom)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $wimlib
    $extra = if ($Rebuild) { ' --rebuild' } else { '' }
    $psi.Arguments = "update `"$WimPath`" $Index --no-acls$extra"
    $psi.UseShellExecute = $false
    $psi.RedirectStandardInput = $true
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $proc = [System.Diagnostics.Process]::Start($psi)
    $proc.StandardInput.Write([System.IO.File]::ReadAllText($cmdFile, $utf8NoBom))
    $proc.StandardInput.Close()
    $stdOut = $proc.StandardOutput.ReadToEnd()
    $stdErr = $proc.StandardError.ReadToEnd()
    $proc.WaitForExit()
    Remove-Item $cmdFile -Force -ErrorAction SilentlyContinue
    if ($proc.ExitCode -ne 0) {
        throw "wimlib update failed (exit $($proc.ExitCode)):`n$stdOut`n$stdErr"
    }
    Write-Output ($stdOut.Trim())
}

Write-Output "=============================================================="
Write-Output "   MASK 11 — BUILD COMPLET PHASE 1 (BOOT) + PHASE 2 (OS)      "
Write-Output "=============================================================="

# 1. Extract original ISO cleanly
Write-Output "`n[1/9] Extraction de l'ISO source (4,78 Go) vers $isoStage ..."
if (Test-Path $isoStage) { Remove-Item $isoStage -Recurse -Force }
New-Item -ItemType Directory -Path $isoStage -Force | Out-Null
& $7z x "$SourceIso" "-o$isoStage" -y | Out-Null
if ($LASTEXITCODE -ne 0) { throw "7z extraction failed: $LASTEXITCODE" }

Get-ChildItem $isoStage -Recurse -Force | ForEach-Object {
    if ($_.Attributes -band [IO.FileAttributes]::ReadOnly) {
        $_.Attributes = $_.Attributes -bxor [IO.FileAttributes]::ReadOnly
    }
}

# 2. Direct Boot (BIOS + UEFI) & BCD -> MASK 11
Write-Output "`n[2/9] Configuration Boot Direct (sans invite) & BCD -> MASK 11 ..."
$bootfix = Join-Path $isoStage 'boot\bootfix.bin'
if (Test-Path $bootfix) { Remove-Item $bootfix -Force }
foreach ($bcdRel in @('boot\bcd', 'efi\microsoft\boot\bcd')) {
    $bcdPath = Join-Path $isoStage $bcdRel
    if (Test-Path $bcdPath) {
        $hits = Patch-BcdStringsInPlace $bcdPath
        Write-Output "  - Patch BCD $bcdRel : $hits entree(s) -> MASK 11"
    }
}

# 3. ISO-level luxury black backgrounds, autorun.inf MASK 11 icon, & sources DLL/MUI/EXE patching
Write-Output "`n[3/9] Patch des fichiers ISO\sources (fond noir, icones MASK 11, MUI) ..."
Copy-Item "$directDir\background_cli.bmp" "$isoStage\sources\background_cli.bmp" -Force
if (Test-Path "$isoStage\sources\asz\background_asz.bmp") {
    Copy-Item "$directDir\background_asz.bmp" "$isoStage\sources\asz\background_asz.bmp" -Force
}
Copy-Item "$directDir\mask11.ico" "$isoStage\sources\mask11.ico" -Force
if (Test-Path $sigFile) { Copy-Item $sigFile "$isoStage\SIGNATURE_SIRCH.txt" -Force }
@"
[Autorun.Amd64]
open=setup.exe
icon=sources\mask11.ico
label=MASK 11 by Sirch

[Autorun]
open=setup.exe
icon=sources\mask11.ico
label=MASK 11 by Sirch
"@ | Set-Content "$isoStage\autorun.inf" -Encoding ASCII

& $patcherPs1 -TargetRoot $isoStage -CustomAssetsRoot $assetsDir -BrandName 'MASK 11' -IsIsoSources

$bootWim    = Join-Path $isoStage 'sources\boot.wim'
$installWim = Join-Path $isoStage 'sources\install.wim'

# 4. Update boot.wim Index 1 (WinPE) -> jet black winpe.jpg & winre.jpg
Write-Output "`n[4/9] Mise a jour de boot.wim [Index 1 - MASK 11 PE] ..."
Invoke-WimUpdate -WimPath $bootWim -Index 1 -Commands @(
    "add `"$directDir\winpe.jpg`" `"\Windows\System32\winpe.jpg`"",
    "add `"$directDir\winre.jpg`" `"\Windows\System32\winre.jpg`""
)

# 5. Extract, patch, and re-inject boot.wim Index 2 (MASK 11 Setup)
Write-Output "`n[5/9] Extraction & patch complet de boot.wim [Index 2 - MASK 11 Setup] ..."
if (Test-Path $boot2Dir) { Remove-Item $boot2Dir -Recurse -Force }
New-Item -ItemType Directory -Path $boot2Dir -Force | Out-Null

$boot2Targets = @(
    '2\setup.exe',
    '2\sources\setup.exe',
    '2\sources\SetupPrep.exe',
    '2\sources\spwizimg.dll',
    '2\sources\w32uiimg.dll',
    '2\sources\ARUNIMG.dll',
    '2\sources\MediaSetupUIMgr.dll',
    '2\sources\fr-FR\w32uires.dll.mui',
    '2\sources\fr-FR\spwizres.dll.mui',
    '2\sources\fr-FR\arunres.dll.mui',
    '2\sources\fr-FR\MediaSetupUIMgr.dll.mui',
    '2\sources\fr-FR\SetupPrep.exe.mui',
    '2\sources\fr-FR\setup.exe.mui',
    '2\sources\fr-FR\rollback.exe.mui',
    '2\sources\fr-FR\SetupCore.dll.mui',
    '2\sources\fr-FR\setupplatform.exe.mui',
    '2\sources\fr-FR\setupcompat.dll.mui',
    '2\sources\fr-FR\upgloader.dll.mui',
    '2\sources\recovery\fr-FR\RecEnv.exe.mui',
    '2\sources\recovery\fr-FR\StartRep.exe.mui',
    '2\Windows\Branding\Basebrd\fr-FR\basebrd.dll.mui',
    '2\Windows\Branding\ShellBrd\shellbrd.dll'
)
& $7z x $bootWim "-o$boot2Dir" -y @boot2Targets | Out-Null
if ($LASTEXITCODE -ne 0) { throw "7z extract boot.wim[2] failed" }

$boot2Root = Join-Path $boot2Dir '2'
& $patcherPs1 -TargetRoot $boot2Root -CustomAssetsRoot $assetsDir -BrandName 'MASK 11'

$boot2Cmds = New-Object System.Collections.Generic.List[string]
$boot2Cmds.Add("add `"$directDir\background.bmp`" `"\sources\background.bmp`"")
$boot2Cmds.Add("add `"$directDir\setup.bmp`" `"\Windows\System32\setup.bmp`"")
$boot2Cmds.Add("add `"$directDir\winpe.jpg`" `"\Windows\System32\winpe.jpg`"")
$boot2Cmds.Add("add `"$directDir\winre.jpg`" `"\Windows\System32\winre.jpg`"")
Get-ChildItem $boot2Root -Recurse -File | ForEach-Object {
    $rel = $_.FullName.Substring($boot2Root.Length)
    $boot2Cmds.Add("add `"$($_.FullName)`" `"$rel`"")
}
Invoke-WimUpdate -WimPath $bootWim -Index 2 -Commands $boot2Cmds.ToArray()

# 6. Trim install.wim to single clean edition (remove LTSC N Index 2 without codecs -> skips edition picker!)
Write-Output "`n[6/9] Suppression de l'edition N sans codecs (Index 2) dans install.wim ..."
& $wimlib delete $installWim 2 --soft | Out-Null
if ($LASTEXITCODE -ne 0) { throw "wimlib delete index 2 failed" }

# 7. Inject Phase 2 OS Branding, Dark Theme, Unique User Wallpaper (deleting ALL other wallpapers!), Scripts & Offline Chrome/Brave/WinGet
Write-Output "`n[7/9] Injection Phase 2 dans install.wim [Index 1 - MASK 11 LTSC] ..."
if (Test-Path $instDir) { Remove-Item $instDir -Recurse -Force }
New-Item -ItemType Directory -Path "$instDir\Windows\Branding\Basebrd\fr-FR" -Force | Out-Null
New-Item -ItemType Directory -Path "$instDir\Windows\Branding\shellbrd" -Force | Out-Null
New-Item -ItemType Directory -Path "$instDir\Windows\System32\fr-FR" -Force | Out-Null

& $wimlib extract $installWim 1 '\Windows\Branding\Basebrd\basebrd.dll' "--dest-dir=$instDir\Windows\Branding\Basebrd" --no-acls | Out-Null
& $wimlib extract $installWim 1 '\Windows\Branding\Basebrd\fr-FR\basebrd.dll.mui' "--dest-dir=$instDir\Windows\Branding\Basebrd\fr-FR" --no-acls | Out-Null
& $wimlib extract $installWim 1 '\Windows\Branding\shellbrd\shellbrd.dll' "--dest-dir=$instDir\Windows\Branding\shellbrd" --no-acls | Out-Null
& $wimlib extract $installWim 1 '\Windows\System32\fr-FR\winver.exe.mui' "--dest-dir=$instDir\Windows\System32\fr-FR" --no-acls | Out-Null

& $patcherPs1 -TargetRoot $instDir -CustomAssetsRoot $assetsDir -BrandName 'MASK 11'

$instCmds = New-Object System.Collections.Generic.List[string]
# Delete Edge, GameBar, useless SystemApps, legacy bloat shortcuts & extra wallpapers OFFLINE (keeps EdgeWebView2!)
foreach ($delPath in @(
    '\Program Files (x86)\Microsoft\Edge',
    '\Program Files (x86)\Microsoft\EdgeCore',
    '\Program Files (x86)\Microsoft\EdgeUpdate',
    '\Users\Public\Desktop\Microsoft Edge.lnk',
    '\ProgramData\Microsoft\Windows\Start Menu\Programs\Microsoft Edge.lnk',
    '\Windows\System32\GameBarPresenceWriter.exe',
    '\Windows\System32\GameBarPresenceWriter.proxy.dll',
    '\Windows\SystemApps\Microsoft.XboxGameCallableUI_cw5n1h2txyewy',
    '\Windows\SystemApps\Microsoft.Windows.PeopleExperienceHost_cw5n1h2txyewy',
    '\Windows\SystemApps\Microsoft.Windows.AssignedAccessLockApp_cw5n1h2txyewy',
    '\Windows\SystemApps\Microsoft.Windows.SecureAssessmentBrowser_cw5n1h2txyewy',
    '\Windows\SystemApps\microsoft.windows.narratorquickstart_8wekyb3d8bbwe',
    '\Windows\SystemApps\Microsoft.MicrosoftEdgeDevToolsClient_8wekyb3d8bbwe',
    '\Windows\SystemApps\ParentalControls_cw5n1h2txyewy',
    '\ProgramData\Microsoft\Windows\Start Menu\Programs\Accessories\Steps Recorder.lnk',
    '\ProgramData\Microsoft\Windows\Start Menu\Programs\Accessories\Windows Media Player Legacy.lnk',
    '\ProgramData\Microsoft\Windows\Start Menu\Programs\Windows PowerShell\Windows PowerShell ISE.lnk',
    '\ProgramData\Microsoft\Windows\Start Menu\Programs\Windows PowerShell\Windows PowerShell ISE (x86).lnk',
    '\Windows\Web\Wallpaper\Extended',
    '\Windows\Web\Wallpaper\Spotlight',
    '\Windows\Web\Wallpaper\ThemeA',
    '\Windows\Web\Wallpaper\ThemeB',
    '\Windows\Web\Wallpaper\ThemeC',
    '\Windows\Web\Wallpaper\ThemeD',
    '\Windows\Web\Screen\img101.jpg',
    '\Windows\Web\Screen\img102.jpg',
    '\Windows\Web\Screen\img103.jpg',
    '\Windows\Web\Screen\img104.jpg',
    '\Windows\Web\Screen\img105.jpg',
    '\Windows\Resources\Themes\spotlight.theme',
    '\Windows\Resources\Themes\themeA.theme',
    '\Windows\Resources\Themes\themeB.theme',
    '\Windows\Resources\Themes\themeC.theme',
    '\Windows\Resources\Themes\themeD.theme'
)) {
    $instCmds.Add("delete --force --recursive `"$delPath`"")
}

# OS Branding DLLs, winver.exe.mui, Offline Backup Vault, OEM logo, Sirch signature & MASK 11 Default User Account Pictures
$instCmds.Add("add `"$instDir\Windows\Branding\Basebrd\basebrd.dll`" `"\Windows\Branding\Basebrd\basebrd.dll`"")
$instCmds.Add("add `"$instDir\Windows\Branding\Basebrd\fr-FR\basebrd.dll.mui`" `"\Windows\Branding\Basebrd\fr-FR\basebrd.dll.mui`"")
$instCmds.Add("add `"$instDir\Windows\Branding\shellbrd\shellbrd.dll`" `"\Windows\Branding\shellbrd\shellbrd.dll`"")
$instCmds.Add("add `"$instDir\Windows\System32\fr-FR\winver.exe.mui`" `"\Windows\System32\fr-FR\winver.exe.mui`"")
$instCmds.Add("add `"$instDir\Windows\Branding\Basebrd\basebrd.dll`" `"\Windows\Branding\MASK11\backup\basebrd.dll`"")
$instCmds.Add("add `"$instDir\Windows\Branding\Basebrd\fr-FR\basebrd.dll.mui`" `"\Windows\Branding\MASK11\backup\basebrd.dll.mui`"")
$instCmds.Add("add `"$instDir\Windows\Branding\shellbrd\shellbrd.dll`" `"\Windows\Branding\MASK11\backup\shellbrd.dll`"")
$instCmds.Add("add `"$instDir\Windows\System32\fr-FR\winver.exe.mui`" `"\Windows\Branding\MASK11\backup\winver.exe.mui`"")
$instCmds.Add("add `"$directDir\mask11_oem.bmp`" `"\Windows\Branding\MASK11\mask11_oem.bmp`"")
$instCmds.Add("add `"$directDir\mask11.ico`" `"\Windows\Branding\MASK11\mask11.ico`"")
$instCmds.Add("add `"$directDir\mask11_oem.bmp`" `"\Windows\Branding\MASK11\backup\mask11_oem.bmp`"")
$instCmds.Add("add `"$directDir\mask11.ico`" `"\Windows\Branding\MASK11\backup\mask11.ico`"")
$instCmds.Add("add `"$wpDir\wallpaper.jpg`" `"\Windows\Branding\MASK11\backup\wallpaper.jpg`"")
if (Test-Path $sigFile) {
    $instCmds.Add("add `"$sigFile`" `"\Windows\Branding\MASK11\SIGNATURE_SIRCH.txt`"")
}
if (Test-Path $userPicDir) {
    Get-ChildItem $userPicDir -File | ForEach-Object {
        $instCmds.Add("add `"$($_.FullName)`" `"\ProgramData\Microsoft\User Account Pictures\$($_.Name)`"")
        $instCmds.Add("add `"$($_.FullName)`" `"\Windows\Branding\MASK11\backup\User_Pictures\$($_.Name)`"")
    }
}

# Unique User Wallpaper EVERYWHERE (desktop, 4K, lockscreen) + Dark MASK 11 Theme
$instCmds.Add("add `"$wpDir\wallpaper.jpg`" `"\Windows\Web\Wallpaper\Windows\img0.jpg`"")
$instCmds.Add("add `"$wpDir\wallpaper.jpg`" `"\Windows\Web\Wallpaper\Windows\img19.jpg`"")
$instCmds.Add("add `"$wpDir\wallpaper.jpg`" `"\Windows\Web\4K\Wallpaper\Windows\img0_1920x1200.jpg`"")
$instCmds.Add("add `"$wpDir\wallpaper.jpg`" `"\Windows\Web\4K\Wallpaper\Windows\img19_1920x1200.jpg`"")
$instCmds.Add("add `"$wpDir\wallpaper.jpg`" `"\Windows\Web\Screen\img100.jpg`"")
$instCmds.Add("add `"$wpDir\mask11.theme`" `"\Windows\Resources\Themes\mask11.theme`"")
$instCmds.Add("add `"$wpDir\mask11.theme`" `"\Windows\Resources\Themes\dark.theme`"")
$instCmds.Add("add `"$wpDir\mask11.theme`" `"\Windows\Resources\Themes\aero.theme`"")

# Phase 2 Setup Scripts (ultra-fast specialize + proven OOBE-safe SetupComplete + 100% hidden silent FirstLogon via VBS!)
$instCmds.Add("add `"$p2Scripts\SetupComplete.cmd`" `"\Windows\Setup\Scripts\SetupComplete.cmd`"")
$instCmds.Add("add `"$p2Scripts\Apply-Mask11-System.ps1`" `"\Windows\Setup\MASK11\Apply-Mask11-System.ps1`"")
$instCmds.Add("add `"$p2Scripts\Run-FirstLogon-Hidden.vbs`" `"\Windows\Setup\MASK11\Run-FirstLogon-Hidden.vbs`"")
$instCmds.Add("add `"$p2Scripts\FirstLogon-Mask11.ps1`" `"\Windows\Setup\MASK11\FirstLogon-Mask11.ps1`"")

# Headless MASK Framework (pre-installed in C:\Windows\System32\Mask11\Mask Framework\), OEMDefaultAssociations (Brave+qView+VLC+7-Zip+Notepad!), & ShellNew templates
$maskFwBin   = Join-Path $ProjectRoot 'MASK_Framework\MASK Framework.exe'
$oemAssocXml = Join-Path $assetsDir 'OEMDefaultAssociations.xml'
$shellNewDir = Join-Path $assetsDir 'ShellNew'
if (Test-Path $maskFwBin) {
    $instCmds.Add("add `"$maskFwBin`" `"\Windows\System32\Mask11\Mask Framework\MASK Framework.exe`"")
}
if (Test-Path $oemAssocXml) {
    $instCmds.Add("add `"$oemAssocXml`" `"\Windows\Setup\MASK11\Mask11DefaultAssociations.xml`"")
}
if (Test-Path $shellNewDir) {
    Get-ChildItem $shellNewDir -File | ForEach-Object {
        $instCmds.Add("add `"$($_.FullName)`" `"\Windows\ShellNew\$($_.Name)`"")
    }
}

# Pre-install ALL 4 native apps OFFLINE directly into \Program Files\ (ZERO installers at boot -> ZERO OOBE hang!)
$offlineApps = @(
    @{ Src = (Join-Path $pkgRoot 'tools\7zip_files');     Dst = '\Program Files\7-Zip' },
    @{ Src = (Join-Path $pkgRoot 'unpacked\brave');       Dst = '\Program Files\BraveSoftware\Brave-Browser\Application' },
    @{ Src = (Join-Path $pkgRoot 'unpacked\qView');       Dst = '\Program Files\qView' },
    @{ Src = (Join-Path $pkgRoot 'unpacked\vlc');         Dst = '\Program Files\VideoLAN\VLC' }
)
foreach ($app in $offlineApps) {
    if (Test-Path $app.Src) {
        $srcRoot = $app.Src
        $dstRoot = $app.Dst
        Get-ChildItem $srcRoot -Recurse -File | ForEach-Object {
            $rel = $_.FullName.Substring($srcRoot.Length)
            $instCmds.Add("add `"$($_.FullName)`" `"$dstRoot$rel`"")
        }
    }
}

Invoke-WimUpdate -WimPath $installWim -Index 1 -Commands $instCmds.ToArray()

# 8. Rename WIM XML metadata -> MASK 11 (by Sirch) & copy autounattend.xml
Write-Output "`n[8/10] Mise a jour des metadonnees WIM (MASK 11 by Sirch) & copie de autounattend.xml ..."
& $wimMetaPs1 -WimPath $bootWim    -ImageIndex 1 -Name 'MASK 11 PE (amd64)'           -Description 'MASK 11 PE — by Sirch'                                -DisplayName 'MASK 11 PE (amd64)'           -DisplayDescription 'MASK 11 PE — by Sirch'
& $wimMetaPs1 -WimPath $bootWim    -ImageIndex 2 -Name 'MASK 11 Setup (amd64)'        -Description 'MASK 11 Setup — by Sirch'                             -DisplayName 'MASK 11 Setup (amd64)'        -DisplayDescription 'MASK 11 Setup — by Sirch'
& $wimMetaPs1 -WimPath $installWim -ImageIndex 1 -Name 'MASK 11 LTSC (by Sirch)'      -Description 'MASK 11 LTSC — Concu et signe par Sirch'              -DisplayName 'MASK 11 LTSC (by Sirch)'      -DisplayDescription 'MASK 11 by Sirch — Gamer, Creator & Portable (LTSC 2024)'

Copy-Item $unattend (Join-Path $isoStage 'autounattend.xml') -Force

# 9. MAX COMPRESSION: optimize boot.wim (LZX:100, boot-safe) + convert install.wim -> install.esd (LZMS:100 solid!)
Write-Output "`n[9/10] Compression maximale : boot.wim (LZX:100) + install.esd (LZMS:100 solide) ..."
$threads = [Environment]::ProcessorCount
Write-Output "  - Optimisation boot.wim (LZX:100, $threads threads)..."
& $wimlib optimize $bootWim --recompress --compress=LZX:100 --threads=$threads
if ($LASTEXITCODE -ne 0) { throw "wimlib optimize boot.wim failed ($LASTEXITCODE)" }

$installEsd = Join-Path $isoStage 'sources\install.esd'
Write-Output "  - Compression solide install.wim -> install.esd (LZMS solide, $threads threads)..."
& $wimlib export $installWim 1 $installEsd --solid --threads=$threads
if ($LASTEXITCODE -ne 0) { throw "wimlib export install.esd failed ($LASTEXITCODE)" }
Remove-Item $installWim -Force
$esdGB = [math]::Round((Get-Item $installEsd).Length / 1GB, 2)
Write-Output "  -> install.esd compresse : $esdGB Go !"

# 10. Build final Dual BIOS+UEFI Direct-Boot ISO via oscdimg.exe
Write-Output "`n[10/10] Compilation de l'ISO finale ultra-compressee MASK 11 by Sirch ($OutputIso) ..."
$etfsboot = Join-Path $isoStage 'boot\etfsboot.com'
$efisys   = Join-Path $isoStage 'efi\microsoft\boot\efisys_noprompt.bin'
$bootData = "2#p0,e,b`"$etfsboot`"#pEF,e,b`"$efisys`""

if (Test-Path $OutputIso) { Remove-Item $OutputIso -Force }
& $oscdimg -m -o -u2 -udfver102 -lMASK_11_SIRCH "-bootdata:$bootData" "$isoStage" "$OutputIso"
if ($LASTEXITCODE -ne 0) { throw "oscdimg failed with exit code $LASTEXITCODE" }

# Cleanup staging folders
Remove-Item $boot2Dir, $instDir, $isoStage -Recurse -Force -ErrorAction SilentlyContinue

# Copy to Desktop & generate SHA-256 cryptographic authorship fingerprint for Sirch
$desktopIso = "$env:USERPROFILE\Desktop\MASK 11.iso"
Copy-Item $OutputIso $desktopIso -Force

$isoHash  = (Get-FileHash $OutputIso -Algorithm SHA256).Hash
$logoHash = (Get-FileHash (Join-Path $assetsDir 'Source_Logo\MASK11_logo_original.png') -Algorithm SHA256).Hash
$stamp    = Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz'
$sizeGB   = [math]::Round((Get-Item $OutputIso).Length / 1GB, 2)
@"
======================================================================
    EMPREINTE CRYPTOGRAPHIQUE D'ANTERIORITE — MASK 11 BY SIRCH
======================================================================
Auteur         : Sirch
Projet         : MASK 11 (Windows 11 24H2 LTSC Edition)
Date de build  : $stamp
Taille ISO     : $sizeGB Go ($((Get-Item $OutputIso).Length) octets)

SHA-256 ISO    : $isoHash
SHA-256 Logo   : $logoHash
======================================================================
"@ | Set-Content (Join-Path $ProjectRoot 'SIGNATURE_PROUVE_AUTEUR_SIRCH.txt') -Encoding UTF8

Write-Output "`n=============================================================="
Write-Output "   SUCCES ! ISO MASK 11 BY SIRCH GENEREE : $OutputIso ($sizeGB Go)"
Write-Output "   COPIEE SUR LE BUREAU : $desktopIso"
Write-Output "   SHA-256 : $isoHash"
Write-Output "=============================================================="
