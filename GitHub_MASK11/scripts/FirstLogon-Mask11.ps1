# ==============================================================================
# MASK 11 (by Sirch) — Completely Silent Elevated First-Logon Finalizer
# Launched via Run-FirstLogon-Hidden.vbs (ZERO terminal window, ZERO flash!)
#   - NO Microsoft Store (replaced by native offline Brave + qView + VLC + 7-Zip!)
#   - Official Windows Update restored in Manual mode + Headless MASK Framework active
# ==============================================================================
$ErrorActionPreference = 'Continue'
$baseDir = 'C:\Windows\Setup\MASK11'
$pkgDir  = Join-Path $baseDir 'packages'
Start-Transcript -Path (Join-Path $baseDir 'firstlogon.log') -Append | Out-Null

function Set-RegVal {
    param([string]$Path, [string]$Name, $Value, [string]$Type = 'DWord')
    if (-not (Test-Path $Path)) { New-Item -Path $Path -Force | Out-Null }
    New-ItemProperty -Path $Path -Name $Name -Value $Value -PropertyType $Type -Force | Out-Null
}

function Invoke-ProcessWithTimeout {
    param([string]$FilePath, [string]$Arguments = '', [int]$TimeoutSeconds = 120)
    $psi = New-Object System.Diagnostics.ProcessStartInfo
    $psi.FileName = $FilePath
    if ($Arguments) { $psi.Arguments = $Arguments }
    $psi.UseShellExecute = $false
    $psi.CreateNoWindow = $true
    $psi.WindowStyle = [System.Diagnostics.ProcessWindowStyle]::Hidden
    $p = [System.Diagnostics.Process]::Start($psi)
    if ($p.WaitForExit($TimeoutSeconds * 1000)) { return $p.ExitCode }
    else { try { $p.Kill() } catch {}; return -999 }
}

# 1. Immediately re-enable network adapters, Official Manual-Only Windows Update & Firewall anti-ping blocks
Write-Output "[1/4] Restoring network, Manual Windows Update, Firewall blocks & verifying MASK Framework..."
Get-NetAdapter -ErrorAction SilentlyContinue | Enable-NetAdapter -Confirm:$false -ErrorAction SilentlyContinue

foreach ($k in @('DoNotConnectToWindowsUpdateInternetLocations','DisableWindowsUpdateAccess','WUServer','WUStatusServer')) {
    Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' -Name $k -ErrorAction SilentlyContinue
}
Remove-ItemProperty -Path 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' -Name 'UseWUServer' -ErrorAction SilentlyContinue
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoUpdate' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'AUOptions' 2
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoRebootWithLoggedOnUsers' 1

& sc.exe config wuauserv start= demand | Out-Null
& sc.exe config UsoSvc start= demand | Out-Null
& sc.exe config BITS start= demand | Out-Null
& sc.exe config DoSvc start= demand | Out-Null
Start-Service -Name 'BITS' -ErrorAction SilentlyContinue
Start-Service -Name 'wuauserv' -ErrorAction SilentlyContinue

# Block residual StartMenu / SearchHost / Telemetry outbound pings via Windows Firewall (100% local Start & Search!)
$fwBlocks = @{
    'MASK11_Block_StartMenu_Cloud'  = 'C:\Windows\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe'
    'MASK11_Block_SearchHost_Cloud' = 'C:\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\SearchHost.exe'
    'MASK11_Block_CompatTel'        = 'C:\Windows\System32\CompatTelRunner.exe'
    'MASK11_Block_DeviceCensus'     = 'C:\Windows\System32\DeviceCensus.exe'
}
foreach ($ruleName in $fwBlocks.Keys) {
    $prog = $fwBlocks[$ruleName]
    if (Test-Path $prog) {
        & netsh.exe advfirewall firewall delete rule name="$ruleName" 2>$null | Out-Null
        & netsh.exe advfirewall firewall add rule name="$ruleName" dir=out action=block program="$prog" enable=yes 2>$null | Out-Null
    }
}

# Create clean Start Menu & Desktop shortcuts for pre-installed Brave, VLC, qView & 7-Zip (ZERO shortcut for headless MASK Framework!)
try {
    $ws = New-Object -ComObject WScript.Shell
    $shortcuts = @(
        @{ Lnk = 'C:\Users\Public\Desktop\Brave.lnk';                                        Exe = 'C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe' },
        @{ Lnk = 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Brave.lnk';           Exe = 'C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe' },
        @{ Lnk = 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\VLC media player.lnk';Exe = 'C:\Program Files\VideoLAN\VLC\vlc.exe' },
        @{ Lnk = 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\qView.lnk';           Exe = 'C:\Program Files\qView\qView.exe' },
        @{ Lnk = 'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\7-Zip File Manager.lnk'; Exe = 'C:\Program Files\7-Zip\7zFM.exe' }
    )
    foreach ($s in $shortcuts) {
        if (Test-Path $s.Exe) {
            $sc = $ws.CreateShortcut($s.Lnk)
            $sc.TargetPath = $s.Exe
            $sc.WorkingDirectory = Split-Path $s.Exe -Parent
            $sc.Save()
        }
    }
    [System.Runtime.InteropServices.Marshal]::ReleaseComObject($ws) | Out-Null
} catch {}

# Register headless MASK11_Framework_Shield scheduled task (universal SID S-1-5-18: Boot +25s, Logon +10s, WU Event ID 19!)
# Runs AFTER OOBE finishes — NEVER interferes with OOBE!
$fwExe = 'C:\Windows\System32\Mask11\Mask Framework\MASK Framework.exe'
if (Test-Path $fwExe) {
    $taskXmlPath = Join-Path $baseDir 'MASK11_Framework_Shield.xml'
    @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo>
    <Author>Sirch</Author>
    <Description>MASK Framework (by Sirch) — Vérification silencieuse anti-télémétrie, signatures MASK 11 et intégrité des logos/images.</Description>
  </RegistrationInfo>
  <Triggers>
    <BootTrigger>
      <Enabled>true</Enabled>
      <Delay>PT25S</Delay>
    </BootTrigger>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <Delay>PT10S</Delay>
    </LogonTrigger>
    <EventTrigger>
      <Enabled>true</Enabled>
      <Delay>PT10S</Delay>
      <Subscription>&lt;QueryList&gt;&lt;Query Id="0" Path="Microsoft-Windows-WindowsUpdateClient/Operational"&gt;&lt;Select Path="Microsoft-Windows-WindowsUpdateClient/Operational"&gt;*[System[Provider[@Name='Microsoft-Windows-WindowsUpdateClient'] and EventID=19]]&lt;/Select&gt;&lt;/Query&gt;&lt;/QueryList&gt;</Subscription>
    </EventTrigger>
  </Triggers>
  <Principals>
    <Principal id="Author">
      <UserId>S-1-5-18</UserId>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings>
      <StopOnIdleEnd>false</StopOnIdleEnd>
      <RestartOnIdle>false</RestartOnIdle>
    </IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <DisallowStartOnRemoteAppSession>false</DisallowStartOnRemoteAppSession>
    <UseUnifiedSchedulingEngine>true</UseUnifiedSchedulingEngine>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT3M</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context="Author">
    <Exec>
      <Command>$fwExe</Command>
    </Exec>
  </Actions>
</Task>
"@ | Set-Content $taskXmlPath -Encoding Unicode

    $stOut = & schtasks.exe /Create /TN "MASK11_Framework_Shield" /XML "$taskXmlPath" /F 2>&1
    Write-Output "  [MASK Framework Task] ExitCode=$LASTEXITCODE | $($stOut -join ' ')"
    # Run 1st silent pass immediately (disables all 36 telemetry tasks incl. MareBackup/Appraiser Exp, cleans Edge ghosts, locks policies/hosts/signatures!)
    $fwRc = Invoke-ProcessWithTimeout -FilePath $fwExe -Arguments '' -TimeoutSeconds 45
    Write-Output "  [MASK Framework First Pass] ExitCode=$fwRc"
}

# Replace legacy iexplore.exe fallback on htmlfile/http/https with Brave AFTER OOBE!
$braveExe = 'C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe'
if (Test-Path $braveExe) {
    $bCmd = "`"$braveExe`" --single-argument %1"
    [Microsoft.Win32.Registry]::SetValue('HKEY_LOCAL_MACHINE\SOFTWARE\Classes\htmlfile\shell\open\command', '', $bCmd, [Microsoft.Win32.RegistryValueKind]::String)
    [Microsoft.Win32.Registry]::SetValue('HKEY_LOCAL_MACHINE\SOFTWARE\Classes\http\shell\open\command', '', $bCmd, [Microsoft.Win32.RegistryValueKind]::String)
    [Microsoft.Win32.Registry]::SetValue('HKEY_LOCAL_MACHINE\SOFTWARE\Classes\https\shell\open\command', '', $bCmd, [Microsoft.Win32.RegistryValueKind]::String)
}

# Reinforce Windows Defender 100% LOCAL Antivirus Mode (Zero cloud uploads, SmartScreen ON, CPU capped 25%)
try {
    Set-MpPreference -MAPSReporting Disabled -SubmitSamplesConsent NeverSend -DisableBlockAtFirstSeen $true -ScanAvgCPULoadFactor 25 -DisableScanningNetworkFiles $true -ErrorAction SilentlyContinue
} catch {}

# 2. Enforce Dark Theme, Classic Right-Click, Wallpaper, Classic Notepad & Instant 7-Zip Refresh
Write-Output "[2/4] Applying Dark Theme, Classic Right-Click, Wallpaper & 7-Zip shell refresh..."
[Microsoft.Win32.Registry]::SetValue('HKEY_CURRENT_USER\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32', '', '', [Microsoft.Win32.RegistryValueKind]::String)
Set-RegVal 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'AppsUseLightTheme' 0
Set-RegVal 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'SystemUsesLightTheme' 0
Set-RegVal 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'EnableTransparency' 0
Set-RegVal 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize' 'ColorPrevalence' 0
Set-RegVal 'HKCU:\Software\Microsoft\Windows\DWM' 'ColorPrevalence' 0

if (Test-Path 'C:\Program Files\7-Zip\7-zip.dll') {
    & regsvr32.exe /s "C:\Program Files\7-Zip\7-zip.dll" | Out-Null
    Set-RegVal 'HKCU:\Software\7-Zip' 'Lang' 'fr' 'String'
    Set-RegVal 'HKCU:\Software\7-Zip\Options' 'CascadedMenu' 1
    Set-RegVal 'HKCU:\Software\7-Zip\Options' 'MenuIcons' 1
    Set-RegVal 'HKCU:\Software\7-Zip\Options' 'ContextMenu' 0x00151701
}

# Also ensure current user's VLC & qView zero-nag configs exist (in case Default User copy was bypassed)
$usrVlcDir = Join-Path $env:APPDATA 'vlc'
if (-not (Test-Path (Join-Path $usrVlcDir 'vlcrc'))) {
    New-Item -ItemType Directory -Path $usrVlcDir -Force | Out-Null
    @"
[qt]
qt-privacy-ask=0
qt-updates-notif=0

[core]
metadata-network-access=0
"@ | Set-Content (Join-Path $usrVlcDir 'vlcrc') -Encoding ASCII
}
Set-RegVal 'HKCU:\Software\qView\qView\options' 'updatenotifications' 'false' 'String'

$wp = 'C:\Windows\Web\Wallpaper\Windows\img19.jpg'
if (Test-Path $wp) {
    Set-RegVal 'HKCU:\Control Panel\Desktop' 'Wallpaper' $wp 'String'
    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class MaskUiRefresh {
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    public static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    public static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam, uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int id, uint flags, IntPtr i1, IntPtr i2);
}
"@
    [MaskUiRefresh]::SystemParametersInfo(20, 0, $wp, 3) | Out-Null
    $res = [UIntPtr]::Zero
    [MaskUiRefresh]::SendMessageTimeout([IntPtr]0xFFFF, 0x001A, [UIntPtr]::Zero, 'ImmersiveColorSet', 2, 1000, [ref]$res) | Out-Null
    [MaskUiRefresh]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)
}

$npAlias = Join-Path $env:LOCALAPPDATA 'Microsoft\WindowsApps\notepad.exe'
if (Test-Path $npAlias) { Remove-Item $npAlias -Force -ErrorAction SilentlyContinue }
foreach ($lnk in @(
    'C:\Users\Public\Desktop\Microsoft Edge.lnk',
    (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Microsoft Edge.lnk'),
    'C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Microsoft Edge.lnk'
)) { if (Test-Path $lnk) { Remove-Item $lnk -Force -ErrorAction SilentlyContinue } }

# 3. Clean up any legacy packages folder (all 4 apps are ALREADY pre-installed offline in Program Files!)
Write-Output "[3/4] All 4 native apps (Brave, qView, VLC, 7-Zip) are pre-installed in Program Files!"
if (Test-Path $pkgDir) { Remove-Item $pkgDir -Recurse -Force -ErrorAction SilentlyContinue }

# 4. Deep Bloatware & Legacy Capability Cleanup LAST (runs quietly in background — NO Store!)
Write-Output "[4/4] Background removal of bloat AppX, legacy capabilities & Recall/Fax..."
$bloatAppxPatterns = @(
    '*WindowsStore*','*StorePurchaseApp*','*WindowsNotepad*',
    '*XboxGamingOverlay*','*XboxGameOverlay*','*XboxSpeechToTextOverlay*','*Xbox.TCUI*','*GamingApp*','*XboxApp*',
    '*BingNews*','*BingWeather*','*BingSearch*','*BingFinance*','*BingSports*',
    '*GetHelp*','*Getstarted*','*MicrosoftSolitaireCollection*','*YourPhone*','*PhoneLink*',
    '*Clipchamp*','*MicrosoftTeams*','*MSTeams*','*Todos*','*WindowsFeedbackHub*',
    '*WindowsMaps*','*OutlookForWindows*','*549981C3F5F10*','*QuickAssist*','*DevHome*',
    '*People*','*ZuneVideo*','*MixedReality*','*3DViewer*','*Microsoft3DViewer*','*Wallet*','*Copilot*'
)
$allAppx = Get-AppxPackage -AllUsers -ErrorAction SilentlyContinue
$allProv = Get-AppxProvisionedPackage -Online -ErrorAction SilentlyContinue
foreach ($pat in $bloatAppxPatterns) {
    $allAppx | Where-Object { $_.Name -like $pat } | ForEach-Object {
        Remove-AppxPackage -Package $_.PackageFullName -AllUsers -ErrorAction SilentlyContinue
    }
    $allProv | Where-Object { $_.DisplayName -like $pat } | ForEach-Object {
        Remove-AppxProvisionedPackage -Online -PackageName $_.PackageName -ErrorAction SilentlyContinue | Out-Null
    }
}

$removeCaps = @(
    'App.StepsRecorder*',
    'Browser.InternetExplorer*',
    'Media.WindowsMediaPlayer*',
    'MathRecognizer*',
    'Microsoft.Windows.PowerShell.ISE*',
    'App.Support.QuickAssist*',
    'Microsoft.Windows.WordPad*'
)
$installedCaps = Get-WindowsCapability -Online -ErrorAction SilentlyContinue | Where-Object { $_.State -eq 'Installed' }
foreach ($capPat in $removeCaps) {
    $installedCaps | Where-Object { $_.Name -like $capPat } | ForEach-Object {
        Remove-WindowsCapability -Online -Name $_.Name -ErrorAction SilentlyContinue | Out-Null
    }
}

foreach ($feat in @('Recall','Printing-XPSServices-Features','WorkFolders-Client','FaxServicesClientPackage','MicrosoftWindowsPowerShellV2Root')) {
    try {
        $f = Get-WindowsOptionalFeature -Online -FeatureName $feat -ErrorAction SilentlyContinue
        if ($f -and $f.State -eq 'Enabled') {
            Disable-WindowsOptionalFeature -Online -FeatureName $feat -NoRestart -ErrorAction SilentlyContinue | Out-Null
        }
    } catch {}
}

Write-Output "=== MASK 11 Silent First-Logon Complete ==="
Stop-Transcript | Out-Null
