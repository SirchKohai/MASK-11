$ErrorActionPreference = 'Stop'
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$src  = 'C:\Project MASK\MASK_NetAnalyzer\src'
$out  = 'C:\Project MASK\MASK_NetAnalyzer\MASK_NetAnalyzer.exe'
$ico  = 'C:\Project MASK\02_Custom_Assets\Direct_Images\mask11.ico'
$logo = 'C:\Project MASK\02_Custom_Assets\App_Logos\MASK_ANALYZER_logo.png'

& $csc /nologo /codepage:65001 /target:winexe /platform:anycpu /optimize+ `
    "/out:$out" `
    "/win32icon:$ico" `
    "/resource:$ico,mask11.ico" `
    "/resource:$logo,logo_dark.png" `
    /reference:System.dll `
    /reference:System.Core.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    /reference:System.ServiceProcess.dll `
    /reference:System.Web.Extensions.dll `
    "$src\AssemblyInfo.cs" `
    "$src\Models.cs" `
    "$src\NetworkEngine.cs" `
    "$src\HtmlReportGenerator.cs" `
    "$src\MainForm.cs" `
    "$src\Program.cs"

if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
Copy-Item $out "$env:USERPROFILE\Desktop\MASK NetAnalyzer.exe" -Force
Write-Output "Build OK: $out ($([math]::Round((Get-Item $out).Length/1KB,1)) KB)"
