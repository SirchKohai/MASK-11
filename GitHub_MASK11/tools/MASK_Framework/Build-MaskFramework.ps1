$ErrorActionPreference = 'Stop'
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$src  = 'C:\Project MASK\MASK_Framework\src'
$out  = 'C:\Project MASK\MASK_Framework\MASK Framework.exe'
$ico  = 'C:\Project MASK\02_Custom_Assets\Direct_Images\mask11.ico'
$dll  = 'C:\Project MASK\02_Custom_Assets\DLL_Overrides'

# Sync proven PeBrandingPatcher.cs with MaskFramework namespace
$peSrc = [System.IO.File]::ReadAllText('C:\Project MASK\MASK_Update\src\PeBrandingPatcher.cs', [System.Text.Encoding]::UTF8)
$peSrc = $peSrc -replace 'namespace\s+MaskUpdate', 'namespace MaskFramework'
[System.IO.File]::WriteAllText("$src\PeBrandingPatcher.cs", $peSrc, [System.Text.Encoding]::UTF8)

& $csc /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ `
    "/out:$out" `
    "/win32icon:$ico" `
    "/resource:$dll\basebrd_IMAGE_123.png,basebrd_123.png" `
    "/resource:$dll\basebrd_IMAGE_124.png,basebrd_124.png" `
    "/resource:$dll\basebrd_IMAGE_1123.png,basebrd_1123.png" `
    "/resource:$dll\basebrd_IMAGE_1124.png,basebrd_1124.png" `
    "/resource:$dll\basebrd_IMAGE_2123.png,basebrd_2123.png" `
    "/resource:$dll\basebrd_IMAGE_2124.png,basebrd_2124.png" `
    "/resource:$dll\shellbrd_IMAGE_1100.png,shellbrd_1100.png" `
    "/resource:$dll\shellbrd_IMAGE_1110.png,shellbrd_1110.png" `
    "/resource:$dll\shellbrd_IMAGE_2100.png,shellbrd_2100.png" `
    "/resource:$dll\shellbrd_IMAGE_2110.png,shellbrd_2110.png" `
    "/resource:$dll\shellbrd_IMAGE_3100.png,shellbrd_3100.png" `
    "/resource:$dll\shellbrd_IMAGE_3110.png,shellbrd_3110.png" `
    /reference:System.dll `
    /reference:System.Core.dll `
    "$src\AssemblyInfo.cs" `
    "$src\PeBrandingPatcher.cs" `
    "$src\FrameworkEngine.cs" `
    "$src\Program.cs"

if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
Write-Output "Build OK: $out ($([math]::Round((Get-Item $out).Length/1KB,1)) KB)"

# Run live --selftest (read-only verification of embedded 12 PNGs + telemetry lists)
$p = Start-Process -FilePath $out -ArgumentList '--selftest' -Wait -PassThru -WindowStyle Hidden
$st = Get-Content 'C:\Project MASK\MASK_Framework\selftest.txt' -Raw
Write-Output "SelfTest ExitCode=$($p.ExitCode) | $st"
Remove-Item 'C:\Project MASK\MASK_Framework\selftest.txt' -Force -ErrorAction SilentlyContinue
if ($p.ExitCode -ne 0) { throw "MASK Framework selftest failed!" }
