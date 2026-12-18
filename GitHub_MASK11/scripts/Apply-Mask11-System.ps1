# ==============================================================================
# MASK 11 — Ultra-Fast System Configuration (runs in specialize pass — < 2 sec!)
# Tailored for: Etudiant + Gamer + Content Creator + Petit PC Portable
# - ZERO bloat, ZERO GameBar/Xbox, ZERO telemetry (Windows Update KEPT Manual!)
# - Classic Win32 Notepad locked (Store AutoDownload=2 prevents UWP Notepad hijack!)
# - Preserves: Store, Audio/Mic, Webcam, Wi-Fi/BT, Print/PDF, SnippingTool, Calc, Paint, Anti-Cheat
# ==============================================================================
$ErrorActionPreference = 'Continue'
$baseDir = 'C:\Windows\Setup\MASK11'
New-Item -ItemType Directory -Path $baseDir -Force | Out-Null
Start-Transcript -Path (Join-Path $baseDir 'system_setup.log') -Append | Out-Null

function Set-RegVal {
    param([string]$Path, [string]$Name, $Value, [string]$Type = 'DWord')
    if (-not (Test-Path $Path)) { New-Item -Path $Path -Force | Out-Null }
    New-ItemProperty -Path $Path -Name $Name -Value $Value -PropertyType $Type -Force | Out-Null
}

# Native Win32 .NET helper for (Default) & string values — NEVER stripped by PowerShell 5.1 CLI quoting!
function Set-RegNative {
    param(
        [string]$KeyPath,
        [string]$Name = '',
        $Value,
        [Microsoft.Win32.RegistryValueKind]$Kind = [Microsoft.Win32.RegistryValueKind]::String
    )
    [Microsoft.Win32.Registry]::SetValue($KeyPath, $Name, $Value, $Kind)
}

Write-Output "=== [1/7] Block Edge Reinstall, OneDrive, & Store Silent Bloat Auto-Downloads ==="
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\EdgeUpdate' 'DoNotUpdateToEdgeWithChromium' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\EdgeUpdate' 'AutoUpdateCheckPeriodMinutes' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\OneDrive' 'DisableFileSyncNGSC' 1
# Store AutoDownload = 2 (Off): Manual Microsoft Store works 100%, NEVER silently installs UWP Notepad / GameBar / Bloat!
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\WindowsStore' 'AutoDownload' 2

# Lock Classic Win32 Notepad (C:\Windows\System32\notepad.exe) via native Win32 Registry API (exact quotes preserved!)
$npCmd = '"C:\Windows\System32\notepad.exe" "%1"'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\notepad.exe' '' 'C:\Windows\System32\notepad.exe'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\notepad.exe\shell\open\command' '' $npCmd
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\txtfile\shell\open\command' '' $npCmd
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\txtfilelegacy\shell\open\command' '' $npCmd

# Register 7-Zip 26.06 (ALREADY pre-installed offline in C:\Program Files\7-Zip\!) BEFORE OOBE creates the user!
$szDir = 'C:\Program Files\7-Zip'
$szFm  = 'C:\Program Files\7-Zip\7zFM.exe'
$szDll = 'C:\Program Files\7-Zip\7z.dll'
$szShx = 'C:\Program Files\7-Zip\7-zip.dll'
$szCmd = "`"$szFm`" `"%1`""
Set-RegVal 'HKLM:\SOFTWARE\7-Zip' 'Path' "$szDir\" 'String'
Set-RegVal 'HKLM:\SOFTWARE\7-Zip' 'Path64' "$szDir\" 'String'
if (Test-Path $szShx) {
    & regsvr32.exe /s "$szShx" | Out-Null
    $clsid7z = '{23170F69-40C1-278A-1000-000100020000}'
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\*\shellex\ContextMenuHandlers\7-Zip'         '' $clsid7z
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Directory\shellex\ContextMenuHandlers\7-Zip' '' $clsid7z
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Folder\shellex\ContextMenuHandlers\7-Zip'    '' $clsid7z
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Drive\shellex\ContextMenuHandlers\7-Zip'     '' $clsid7z
}
$archiveIcons = @{
    '.7z'=0; '.zip'=1; '.bz2'=2; '.rar'=3; '.arj'=4; '.z'=5; '.lzh'=6; '.cab'=7;
    '.001'=9; '.rpm'=10; '.deb'=11; '.cpio'=12; '.tar'=13; '.gz'=14; '.lzma'=16;
    '.tgz'=14; '.tbz2'=2; '.xz'=23; '.txz'=23; '.zst'=0
}
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\7zFM.exe' '' $szFm
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\7zFM.exe' 'Path' $szDir
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\7zFM.exe' 'FriendlyAppName' '7-Zip File Manager'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\7zFM.exe\DefaultIcon' '' "$szFm,0"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\7zFM.exe\shell\open\command' '' $szCmd
Set-RegVal 'HKLM:\SOFTWARE\RegisteredApplications' '7-Zip' 'Software\7-Zip\Capabilities' 'String'
Set-RegVal 'HKLM:\SOFTWARE\7-Zip\Capabilities' 'ApplicationName' '7-Zip File Manager' 'String'
Set-RegVal 'HKLM:\SOFTWARE\7-Zip\Capabilities' 'ApplicationDescription' 'Gestionnaire d archives 7-Zip' 'String'
foreach ($ext in $archiveIcons.Keys) {
    $clean  = $ext.TrimStart('.')
    $progId = "7-Zip.$clean"
    $idx    = $archiveIcons[$ext]
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId" '' "Archive $($clean.ToUpper()) (7-Zip)"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\DefaultIcon" '' "$szDll,$idx"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell" '' 'open'
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell\open" '' 'Ouvrir avec 7-Zip'
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell\open\command" '' $szCmd
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$ext" '' $progId
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$ext\OpenWithProgids" $progId ''
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\7zFM.exe\SupportedTypes' $ext ''
    Set-RegVal 'HKLM:\SOFTWARE\7-Zip\Capabilities\FileAssociations' $ext $progId 'String'
    # Remove Windows 11 24H2 Explorer 'ArchiveFolder' & 'CompressedFolder' hijacks from OpenWithProgids!
    Remove-ItemProperty -Path "HKLM:\SOFTWARE\Classes\$ext\OpenWithProgids" -Name 'ArchiveFolder' -ErrorAction SilentlyContinue
    Remove-ItemProperty -Path "HKLM:\SOFTWARE\Classes\$ext\OpenWithProgids" -Name 'CompressedFolder' -ErrorAction SilentlyContinue
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\SystemFileAssociations\$ext\shell\open\command" '' $szCmd
}
$verify7z = [Microsoft.Win32.Registry]::GetValue('HKEY_LOCAL_MACHINE\SOFTWARE\Classes\7-Zip.7z\shell\open\command', '', '')
Write-Output "  [7-Zip] Verify 7-Zip.7z\shell\open\command = $verify7z"

# Right-Click -> Nouveau -> Archive ZIP (.zip) & Archive 7z (.7z) using valid templates in C:\Windows\ShellNew\
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\.zip\ShellNew' 'FileName' 'C:\Windows\ShellNew\empty.zip'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\.zip\7-Zip.zip\ShellNew' 'FileName' 'C:\Windows\ShellNew\empty.zip'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\.7z\ShellNew' 'FileName' 'C:\Windows\ShellNew\empty.7z'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\.7z\7-Zip.7z\ShellNew' 'FileName' 'C:\Windows\ShellNew\empty.7z'

# Register Brave Browser (pre-installed offline in C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe!)
$braveExe = 'C:\Program Files\BraveSoftware\Brave-Browser\Application\brave.exe'
$braveCmd = "`"$braveExe`" --single-argument %1"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\brave.exe' '' $braveExe
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\brave.exe' 'Path' (Split-Path $braveExe -Parent)
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\brave.exe' 'FriendlyAppName' 'Brave'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\brave.exe\DefaultIcon' '' "$braveExe,0"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\brave.exe\shell\open\command' '' $braveCmd
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\BraveHTML' '' 'Brave HTML Document'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\BraveHTML\DefaultIcon' '' "$braveExe,0"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\BraveHTML\shell' '' 'open'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\BraveHTML\shell\open\command' '' $braveCmd
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave' '' 'Brave'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\DefaultIcon' '' "$braveExe,0"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\shell\open\command' '' "`"$braveExe`""
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\Capabilities' 'ApplicationName' 'Brave'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\Capabilities' 'ApplicationDescription' 'Navigateur web Brave'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\Capabilities' 'ApplicationIcon' "$braveExe,0"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\Capabilities\URLAssociations' 'http' 'BraveHTML'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\Capabilities\URLAssociations' 'https' 'BraveHTML'
foreach ($bExt in @('.htm','.html','.shtml','.xht','.xhtml','.pdf')) {
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Clients\StartMenuInternet\Brave\Capabilities\FileAssociations' $bExt 'BraveHTML'
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$bExt\OpenWithProgids" 'BraveHTML' ''
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\brave.exe\SupportedTypes' $bExt ''
}
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\RegisteredApplications' 'Brave' 'Software\Clients\StartMenuInternet\Brave\Capabilities'

# Register qView 7.1 (pre-installed offline in C:\Program Files\qView\qView.exe — ALL 20 photo/image formats!)
$qViewExe = 'C:\Program Files\qView\qView.exe'
$qvCmd    = "`"$qViewExe`" `"%1`""
$photoExts = @('.jpg','.jpeg','.jpe','.jfif','.png','.bmp','.dib','.gif','.webp','.ico','.tif','.tiff','.avif','.heic','.heif','.svg','.jxl','.dds','.tga','.psd')
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\qView.exe' '' $qViewExe
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\qView.exe' 'Path' 'C:\Program Files\qView'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\qView.exe' 'FriendlyAppName' 'qView'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\qView.exe\DefaultIcon' '' "$qViewExe,0"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\qView.exe\shell\open\command' '' $qvCmd
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\RegisteredApplications' 'qView' 'Software\qView\Capabilities'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\qView\Capabilities' 'ApplicationName' 'qView'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\qView\Capabilities' 'ApplicationDescription' 'Visionneuse d images rapide qView'
foreach ($ext in $photoExts) {
    $clean  = $ext.TrimStart('.')
    $progId = "qView.$clean"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId" '' "Image $($clean.ToUpper()) (qView)"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\DefaultIcon" '' "$qViewExe,0"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell" '' 'open'
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell\open" '' 'Ouvrir avec qView'
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell\open\command" '' $qvCmd
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$ext" '' $progId
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$ext\OpenWithProgids" $progId ''
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\qView.exe\SupportedTypes' $ext ''
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\qView\Capabilities\FileAssociations' $ext $progId
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\SystemFileAssociations\$ext\shell\open\command" '' $qvCmd
}

# Register VLC 3.0.24 (pre-installed offline in C:\Program Files\VideoLAN\VLC\vlc.exe — ALL 45 audio & video formats!)
$vlcExe = 'C:\Program Files\VideoLAN\VLC\vlc.exe'
$vlcCmd = "`"$vlcExe`" --started-from-file `"%1`""
$vlcExts = @(
    '.mp4','.m4v','.mkv','.avi','.mov','.wmv','.webm','.flv','.mpg','.mpeg','.m2ts','.mts','.ts','.vob','.3gp','.3g2','.ogv','.asf','.rm','.rmvb','.divx','.f4v',
    '.mp3','.wav','.flac','.ogg','.oga','.opus','.aac','.m4a','.wma','.aiff','.aif','.alac','.ape','.mid','.midi','.m3u','.m3u8','.pls','.ac3','.dts','.amr','.wv','.mka'
)
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\vlc.exe' '' $vlcExe
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\vlc.exe' 'Path' 'C:\Program Files\VideoLAN\VLC'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\vlc.exe' 'FriendlyAppName' 'VLC media player'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\vlc.exe\DefaultIcon' '' "$vlcExe,0"
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\vlc.exe\shell\open\command' '' $vlcCmd
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\RegisteredApplications' 'VLC' 'Software\VideoLAN\VLC\Capabilities'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\VideoLAN\VLC\Capabilities' 'ApplicationName' 'VLC media player'
Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\VideoLAN\VLC\Capabilities' 'ApplicationDescription' 'Lecteur multimedia VLC'
foreach ($ext in $vlcExts) {
    $clean  = $ext.TrimStart('.')
    $progId = "VLC.$clean"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId" '' "Media $($clean.ToUpper()) (VLC)"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\DefaultIcon" '' "$vlcExe,0"
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell" '' 'open'
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell\open" '' 'Lire avec VLC'
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$progId\shell\open\command" '' $vlcCmd
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$ext" '' $progId
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\$ext\OpenWithProgids" $progId ''
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\Classes\Applications\vlc.exe\SupportedTypes' $ext ''
    Set-RegNative 'HKEY_LOCAL_MACHINE\SOFTWARE\VideoLAN\VLC\Capabilities\FileAssociations' $ext $progId
    Set-RegNative "HKEY_LOCAL_MACHINE\SOFTWARE\Classes\SystemFileAssociations\$ext\shell\open\command" '' $vlcCmd
}

# Merge MASK 11 Brave + qView + VLC + 7-Zip + Classic Notepad defaults into inbox OEMDefaultAssociations.xml & import cleanly via DISM!
$maskAssocSrc = Join-Path $baseDir 'Mask11DefaultAssociations.xml'
$mergedAssoc  = Join-Path $baseDir 'MergedOEMDefaultAssociations.xml'
$sysAssoc     = 'C:\Windows\System32\OEMDefaultAssociations.xml'
if (Test-Path $maskAssocSrc) {
    try {
        [xml]$maskXml = Get-Content $maskAssocSrc -Raw -Encoding UTF8
        $overrideIds = @{}
        foreach ($node in $maskXml.DefaultAssociations.Association) {
            $overrideIds[$node.Identifier.ToLowerInvariant()] = $true
        }
        $outXml = New-Object System.Xml.XmlDocument
        $decl = $outXml.CreateXmlDeclaration('1.0', 'UTF-8', $null)
        [void]$outXml.AppendChild($decl)
        $root = $outXml.CreateElement('DefaultAssociations')
        [void]$outXml.AppendChild($root)
        if (Test-Path $sysAssoc) {
            [xml]$sysXml = Get-Content $sysAssoc -Raw -Encoding UTF8
            foreach ($node in $sysXml.DefaultAssociations.Association) {
                $id = ($node.Identifier + '').ToLowerInvariant()
                if ($id -and -not $overrideIds.ContainsKey($id)) {
                    [void]$root.AppendChild($outXml.ImportNode($node, $true))
                }
            }
        }
        foreach ($node in $maskXml.DefaultAssociations.Association) {
            [void]$root.AppendChild($outXml.ImportNode($node, $true))
        }
        $outXml.Save($mergedAssoc)
        $dismOut = & dism.exe /Online /Import-DefaultAppAssociations:"$mergedAssoc" 2>&1
        Write-Output "  [DISM DefaultAppAssociations] ExitCode=$LASTEXITCODE | $($dismOut -join ' ')"
    } catch {
        Write-Output "  [DISM DefaultAppAssociations] Merge warning: $($_.Exception.Message)"
        $dismOut = & dism.exe /Online /Import-DefaultAppAssociations:"$maskAssocSrc" 2>&1
        Write-Output "  [DISM Fallback] ExitCode=$LASTEXITCODE | $($dismOut -join ' ')"
    }
}

Write-Output "=== [2/7] Complete Telemetry, AI, Ads & GameBar Kill (Windows Update KEPT!) ==="
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'AllowTelemetry' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'MaxTelemetryAllowed' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'DoNotShowFeedbackNotifications' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'DisableOneSettingsDownloads' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'AllowDeviceNameInTelemetry' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DataCollection' 'LimitDiagnosticLogCollection' 1
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection' 'AllowTelemetry' 0

Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableWindowsConsumerFeatures' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableSoftLanding' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableCloudOptimizedContent' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableTailoredExperiencesWithDiagnosticData' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\CloudContent' 'DisableWindowsSpotlightFeatures' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo' 'DisabledByGroupPolicy' 1

Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting' 'Disabled' 1
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\Windows Error Reporting' 'Disabled' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat' 'AITEnable' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat' 'DisableInventory' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat' 'DisablePCA' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppCompat' 'DisableUAR' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableActivityFeed' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'PublishUserActivities' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'UploadUserActivities' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\SQMClient\Windows' 'CEIPEnable' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors' 'DisableLocation' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors' 'DisableWindowsLocationProvider' 1

Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search' 'AllowCortana' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search' 'DisableWebSearch' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search' 'ConnectedSearchUseWeb' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Windows Search' 'BingSearchEnabled' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Explorer' 'DisableSearchBoxSuggestions' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\Explorer' 'HideRecommendedSection' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Dsh' 'AllowNewsAndInterests' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot' 'TurnOffWindowsCopilot' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'DisableAIDataAnalysis' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsAI' 'AllowRecallEnablement' 0

# Delivery Optimization: Direct HTTP only (zero P2P upload, Windows Update & Store stay 100% functional)
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization' 'DODownloadMode' 0
# Disable background UWP apps globally (saves RAM/CPU on laptops; Store/Update unaffected)
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppPrivacy' 'LetAppsRunInBackground' 2

# Nuke GameBar / GameDVR completely + hide GameBar pages from Settings (keeps Game Mode ON!)
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\GameDVR' 'AllowGameDVR' 0
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\PolicyManager\default\ApplicationManagement\AllowGameDVR' 'value' 0
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\WindowsRuntime\ActivatableClassId\Windows.Gaming.GameBar.PresenceServer.Internal.PresenceWriter' 'ActivationType' 0
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\Explorer' 'SettingsPageVisibility' 'hide:gaming-gamebar;gaming-gamedvr' 'String'

# ==============================================================================
# WINDOWS DEFENDER = LOCAL ANTIVIRUS + SMARTSCREEN ENABLED (ZERO FILE UPLOADS!)
# Real-Time Protection & SmartScreen stay ON; cloud MAPS & sample file uploads stay OFF; CPU capped at 25%
# ==============================================================================
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Spynet' 'SpynetReporting' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Spynet' 'SubmitSamplesConsent' 2
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Spynet' 'DisableBlockAtFirstSeen' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Spynet' 'LocalSettingOverrideSpynetReporting' 0
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Scan' 'AvgCPULoadFactor' 25
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Scan' 'DisableScanningNetworkFiles' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Reporting' 'DisableEnhancedNotifications' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows Defender\Reporting' 'DisableGenericReports' 1
# Keep Windows Defender SmartScreen ACTIVE (Warn mode: warns on suspicious downloaded .exe/.msi without uploading personal files!)
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'EnableSmartScreen' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\System' 'ShellSmartScreenLevel' 'Warn' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer' 'SmartScreenEnabled' 'Warn' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\AppHost' 'EnableWebContentEvaluation' 1

# ==============================================================================
# BRAVE BROWSER HARDENING (Official Group Policies: ZERO Crypto/AI/VPN/Telemetry/Background!)
# ==============================================================================
$bravePol = 'HKLM:\SOFTWARE\Policies\BraveSoftware\Brave'
Set-RegVal $bravePol 'BraveRewardsDisabled' 1
Set-RegVal $bravePol 'BraveWalletDisabled' 1
Set-RegVal $bravePol 'BraveVPNDisabled' 1
Set-RegVal $bravePol 'BraveAIChatEnabled' 0
Set-RegVal $bravePol 'BraveNewsDisabled' 1
Set-RegVal $bravePol 'BraveP3AEnabled' 0
Set-RegVal $bravePol 'BraveStatsPingEnabled' 0
Set-RegVal $bravePol 'MetricsReportingEnabled' 0
Set-RegVal $bravePol 'SafeBrowsingExtendedReportingEnabled' 0
Set-RegVal $bravePol 'UrlKeyedAnonymizedDataCollectionEnabled' 0
Set-RegVal $bravePol 'FeedbackSurveysEnabled' 0
Set-RegVal $bravePol 'BackgroundModeEnabled' 0
Set-RegVal $bravePol 'PromotionalTabsEnabled' 0
Set-RegVal $bravePol 'DefaultBrowserSettingEnabled' 0

# ==============================================================================
# ZERO RESIDUAL MICROSOFT PINGS: NTP -> pool.ntp.org + Surgical Telemetry-Only Hosts Blocklist
# (NEVER blocks Windows Update, Microsoft Store, HTTPS root certs ctldl, or connectivity check!)
# ==============================================================================
Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Services\W32Time\Parameters' 'NtpServer' '0.pool.ntp.org,0x9 1.pool.ntp.org,0x9' 'String'
$hostsPath = 'C:\Windows\System32\drivers\etc\hosts'
$telemetryBlock = @"

# === MASK 11 (by Sirch) - Zero Telemetry & Zero Cloud File Uploads (Windows Update, Store & SmartScreen PRESERVED) ===
0.0.0.0 vortex.data.microsoft.com
0.0.0.0 vortex-win.data.microsoft.com
0.0.0.0 telecommand.telemetry.microsoft.com
0.0.0.0 oca.telemetry.microsoft.com
0.0.0.0 sqm.telemetry.microsoft.com
0.0.0.0 watson.telemetry.microsoft.com
0.0.0.0 watson.ppe.telemetry.microsoft.com
0.0.0.0 watson.microsoft.com
0.0.0.0 settings-win.data.microsoft.com
0.0.0.0 events.data.microsoft.com
0.0.0.0 self.events.data.microsoft.com
0.0.0.0 v10.events.data.microsoft.com
0.0.0.0 v20.events.data.microsoft.com
0.0.0.0 browser.events.data.msn.com
0.0.0.0 wdcp.microsoft.com
0.0.0.0 wdcpalt.microsoft.com
0.0.0.0 feedback.microsoft-hohm.com
0.0.0.0 feedback.search.microsoft.com
0.0.0.0 rad.msn.com
0.0.0.0 ads.msn.com
0.0.0.0 arc.msn.com
0.0.0.0 ris.api.iris.microsoft.com
# === END MASK 11 ===
"@
try {
    if (Test-Path $hostsPath) {
        $attrs = [System.IO.File]::GetAttributes($hostsPath)
        if ($attrs -band [IO.FileAttributes]::ReadOnly) {
            [System.IO.File]::SetAttributes($hostsPath, $attrs -bxor [IO.FileAttributes]::ReadOnly)
        }
    }
    $existingHosts = if (Test-Path $hostsPath) { [System.IO.File]::ReadAllText($hostsPath) } else { '' }
    if ($existingHosts -notmatch 'vortex\.data\.microsoft\.com') {
        [System.IO.File]::AppendAllText($hostsPath, $telemetryBlock, [System.Text.Encoding]::ASCII)
    }
} catch {}

# Disable ALL useless services for Student / Gamer / Content Creator
# (NEVER touches Windows Update, Store, Audio/Mic, Webcam, Wi-Fi, Bluetooth, Print/PDF, Defender, Anti-Cheat!)
foreach ($svc in @(
    # Edge & Telemetry / Diagnostics
    'edgeupdate','edgeupdatem','MicrosoftEdgeElevationService',
    'DiagTrack','dmwappushservice','diagnosticshub.standardcollector.service',
    'WerSvc','DPS','WdiServiceHost','WdiSystemHost','PcaSvc',
    # Xbox & GameBar / Capture bloat
    'XblAuthManager','XblGameSave','XboxGipSvc','XboxNetApiSvc','BcastDVRUserService',
    # Enterprise / Legacy / Tablet / Mobile junk useless for Student / Gamer / Creator
    'Fax','MapsBroker','lfsvc','RetailDemo','RemoteRegistry','RemoteAccess','SharedAccess',
    'TapiSrv','SCardSvr','ScDeviceEnum','SCPolicySvc','CertPropSvc','WorkFolders',
    'WMPNetworkSvc','WalletService','PhoneSvc','SmsRouter',
    'SensorDataService','SensorService','SensrSvc','fhsvc','wbengine','SysMain'
)) {
    $regSvc = "HKLM:\SYSTEM\CurrentControlSet\Services\$svc"
    if (Test-Path $regSvc) { Set-RegVal $regSvc 'Start' 4 'DWord' }
}

Write-Output "=== [3/7] Triple-Lock OOBE Update Skip (FirstLogon restores Manual-Only Windows Update!) ==="
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE' 'BypassNRO' 1
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE' 'DisableOobeZdp' 1
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OOBE' 'SkipOOBEUpdate' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'DoNotConnectToWindowsUpdateInternetLocations' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'DisableWindowsUpdateAccess' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'WUServer' 'http://127.0.0.1' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate' 'WUStatusServer' 'http://127.0.0.1' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'UseWUServer' 1
Set-RegVal 'HKLM:\SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU' 'NoAutoUpdate' 1
Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Services\wuauserv' 'Start' 4 'DWord'
Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Services\UsoSvc' 'Start' 4 'DWord'

Write-Output "=== [4/7] Balanced Gaming, Content Creation & Laptop Optimizations (Auto-Adaptive) ==="
# MMCSS: Games + Pro Audio (low-latency gaming + zero audio dropouts for OBS/Premiere/DaVinci!)
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'SystemResponsiveness' 10
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile' 'NetworkThrottlingIndex' ([int]0xFFFFFFFF)
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games' 'GPU Priority' 8
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games' 'Priority' 6
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games' 'Scheduling Category' 'High' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Games' 'SFIO Priority' 'High' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Pro Audio' 'Priority' 6
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Pro Audio' 'Scheduling Category' 'High' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Pro Audio' 'SFIO Priority' 'High' 'String'

# Foreground priority boost (0x26), HAGS ON, fast clean shutdown (2s), SSD NTFS optimizations
Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control\PriorityControl' 'Win32PrioritySeparation' 0x26
Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control\GraphicsDrivers' 'HwSchMode' 2
Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control' 'WaitToKillServiceTimeout' '2000' 'String'
Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Services\LanmanServer\Parameters' 'IRPStackSize' 32
& fsutil.exe behavior set disablelastaccess 1 2>$null | Out-Null
& fsutil.exe behavior set disable8dot3 1 2>$null | Out-Null

# Instant hardware check via ACPI Battery key (0.001s, zero WMI delay!)
$hasBattery = Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Enum\ACPI\PNP0C0A'
if ($hasBattery) {
    Write-Output "Laptop detected -> Balanced power plan + battery-friendly throttling."
    & powercfg.exe /setactive 381b4222-f694-41f0-9685-ff5bb260df2e 2>$null | Out-Null
} else {
    Write-Output "Desktop PC detected -> High Performance + PowerThrottlingOff + USB full polling."
    & powercfg.exe /setactive 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c 2>$null | Out-Null
    Set-RegVal 'HKLM:\SYSTEM\CurrentControlSet\Control\Power\PowerThrottling' 'PowerThrottlingOff' 1
    # Disable USB selective suspend on Desktop only (1000Hz mouse/mic/interface stability!)
    & powercfg.exe /setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 0 2>$null | Out-Null
    & powercfg.exe /setactive SCHEME_CURRENT 2>$null | Out-Null
}

# Classic Windows Photo Viewer (Zero-RAM Fallback alongside MS Photos)
foreach ($ext in @('.bmp', '.dib', '.gif', '.jfif', '.jpe', '.jpeg', '.jpg', '.jxr', '.png', '.tif', '.tiff', '.wdp', '.ico')) {
    Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows Photo Viewer\Capabilities\FileAssociations' $ext 'PhotoViewer.FileAssoc.Tiff' 'String'
}

Write-Output "=== [5/7] Apply Luxury Dark Theme, Classic Notepad & Anti-GameBar-Popup to Default User (NTUSER.DAT) ==="
$defHive = 'C:\Users\Default\NTUSER.DAT'
& reg.exe load HKU\MASK11_DEF "$defHive" | Out-Null
try {
    $u = 'Registry::HKEY_USERS\MASK11_DEF'

    # Full Luxury Dark Theme
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" 'AppsUseLightTheme' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" 'SystemUsesLightTheme' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" 'EnableTransparency' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" 'ColorPrevalence' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Themes" 'CurrentTheme' 'C:\Windows\Resources\Themes\mask11.theme' 'String'
    Set-RegVal "$u\Software\Microsoft\Windows\DWM" 'ColorPrevalence' 0
    Set-RegVal "$u\Software\Microsoft\Windows\DWM" 'AccentColor' 0xff322c2a

    # User's Unique Wallpaper & Crisp Ultra-Snappy UI + Fast Shutdown
    Set-RegVal "$u\Control Panel\Desktop" 'Wallpaper' 'C:\Windows\Web\Wallpaper\Windows\img19.jpg' 'String'
    Set-RegVal "$u\Control Panel\Desktop" 'WallpaperStyle' '10' 'String'
    Set-RegVal "$u\Control Panel\Desktop" 'TileWallpaper' '0' 'String'
    Set-RegVal "$u\Control Panel\Desktop" 'MenuShowDelay' '20' 'String'
    Set-RegVal "$u\Control Panel\Desktop" 'AutoEndTasks' '1' 'String'
    Set-RegVal "$u\Control Panel\Desktop" 'HungAppTimeout' '2000' 'String'
    Set-RegVal "$u\Control Panel\Desktop" 'WaitToKillAppTimeout' '2000' 'String'
    Set-RegVal "$u\Control Panel\Desktop\WindowMetrics" 'MinAnimate' '0' 'String'
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'TaskbarAnimations' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'ListviewShadow' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\VisualEffects" 'VisualFXSetting' 3
    # Keep Smooth Fonts (FontSmoothing=2) & Thumbnails (IconsOnly=0) so UI stays crisp & modern!
    Set-RegVal "$u\Control Panel\Desktop" 'FontSmoothing' '2' 'String'
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'IconsOnly' 0
    # Keep user-level SmartScreen enabled for download protection
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\AppHost" 'EnableWebContentEvaluation' 1

    # Disable Sticky Keys / Filter Keys / Toggle Keys popups (never alt-tabbed in games on 5x Shift!)
    Set-RegVal "$u\Control Panel\Accessibility\StickyKeys" 'Flags' '506' 'String'
    Set-RegVal "$u\Control Panel\Accessibility\Keyboard Response" 'Flags' '122' 'String'
    Set-RegVal "$u\Control Panel\Accessibility\ToggleKeys" 'Flags' '58' 'String'

    # No Explorer OneDrive / sync provider ad banners
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'ShowSyncProviderNotifications' 0

    # Raw Mouse (No Acceleration — Gaming Standard)
    Set-RegVal "$u\Control Panel\Mouse" 'MouseSpeed' '0' 'String'
    Set-RegVal "$u\Control Panel\Mouse" 'MouseThreshold1' '0' 'String'
    Set-RegVal "$u\Control Panel\Mouse" 'MouseThreshold2' '0' 'String'

    # Game Mode ON, GameBar & GameDVR COMPLETELY OFF + Suppress "ms-gamebar:" popup forever!
    Set-RegVal "$u\Software\Microsoft\GameBar" 'AutoGameModeEnabled' 1
    Set-RegVal "$u\Software\Microsoft\GameBar" 'AllowAutoGameMode' 1
    Set-RegVal "$u\Software\Microsoft\GameBar" 'UseNexusForGameBarEnabled' 0
    Set-RegVal "$u\Software\Microsoft\GameBar" 'ShowStartupPanel' 0
    Set-RegVal "$u\System\GameConfigStore" 'GameDVR_Enabled' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\GameDVR" 'AppCaptureEnabled' 0
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebar' '' 'URL:ms-gamebar'
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebar' 'URL Protocol' ''
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebar' 'NoOpenWith' ''
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebar\shell\open\command' '' 'C:\Windows\System32\systray.exe'
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebarservices' '' 'URL:ms-gamebarservices'
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebarservices' 'URL Protocol' ''
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebarservices' 'NoOpenWith' ''
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\ms-gamebarservices\shell\open\command' '' 'C:\Windows\System32\systray.exe'

    # Clean Taskbar & Explorer (GENUINE Classic Right-Click Menu via native empty Default string, File Extensions, Open to Ce PC)
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'HideFileExt' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'LaunchTo' 1
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'ShowTaskViewButton' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'TaskbarDa' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'TaskbarMn' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'Start_AccountNotifications' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'Start_IrisRecommendations' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" 'Start_TrackDocs' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Search" 'SearchboxTaskbarMode' 1
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Search" 'BingSearchEnabled' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Search" 'CortanaConsent' 0
    Set-RegNative 'HKEY_USERS\MASK11_DEF\Software\Classes\CLSID\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32' '' ''

    # 7-Zip FULL Right-Click Menu (French UI + Open, Extract, Extract Here, Extract To, Test, Add to archive, Add to .7z, Add to .zip!)
    Set-RegVal "$u\Software\7-Zip" 'Lang' 'fr' 'String'
    Set-RegVal "$u\Software\7-Zip\Options" 'CascadedMenu' 1
    Set-RegVal "$u\Software\7-Zip\Options" 'MenuIcons' 1
    Set-RegVal "$u\Software\7-Zip\Options" 'ContextMenu' 0x00151701

    # Privacy & Zero Ads/Tips in User Profile
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\BackgroundAccessApplications" 'GlobalUserDisabled' 1
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo" 'Enabled' 0
    Set-RegVal "$u\Software\Microsoft\Windows\CurrentVersion\Privacy" 'TailoredExperiencesWithDiagnosticDataEnabled' 0
    $cdm = "$u\Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager"
    foreach ($v in @(
        'ContentDeliveryAllowed','FeatureManagementEnabled','OemPreInstalledAppsEnabled',
        'PreInstalledAppsEnabled','PreInstalledAppsEverEnabled','SilentInstalledAppsEnabled',
        'SoftLandingEnabled','SubscribedContent-310093Enabled','SubscribedContent-338387Enabled',
        'SubscribedContent-338388Enabled','SubscribedContent-338389Enabled','SubscribedContent-338393Enabled',
        'SubscribedContent-353694Enabled','SubscribedContent-353696Enabled','SystemPaneSuggestionsEnabled'
    )) { Set-RegVal $cdm $v 0 }
}
finally {
    for ($uTry = 0; $uTry -lt 5; $uTry++) {
        [gc]::Collect(); [gc]::WaitForPendingFinalizers(); Start-Sleep -Milliseconds 300
        & reg.exe unload HKU\MASK11_DEF 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) { break }
    }
    Write-Output "  [NTUSER.DAT] reg unload exit=$LASTEXITCODE"
}

Write-Output "=== [6/7] Sign Installed OS & Boot Entry as MASK 11 (by Sirch) ==="
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'ProductName' 'MASK 11 LTSC' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'DisplayVersion' 'MASK 11 by Sirch (24H2)' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'RegisteredOwner' 'MASK 11' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion' 'RegisteredOrganization' 'Sirch' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation' 'Manufacturer' 'Sirch' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation' 'Model' 'MASK 11 (Edition par Sirch)' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation' 'SupportHours' 'MASK 11 — Concu et signe par Sirch' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation' 'Logo' 'C:\Windows\Branding\MASK11\mask11_oem.bmp' 'String'

# Authorship Registry Seal — Sirch
Set-RegVal 'HKLM:\SOFTWARE\Sirch\MASK11' 'Author' 'Sirch' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Sirch\MASK11' 'Project' 'MASK 11' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Sirch\MASK11' 'Edition' 'MASK 11 LTSC (24H2) by Sirch' 'String'
Set-RegVal 'HKLM:\SOFTWARE\Sirch\MASK11' 'Signature' 'Original creation by Sirch — All rights reserved' 'String'

& bcdedit.exe /set '{current}' description "MASK 11 by Sirch" 2>$null | Out-Null
& bcdedit.exe /set '{bootmgr}' description "MASK 11 Boot Manager" 2>$null | Out-Null

Write-Output "=== [7/7] MASK 11 Specialize Complete (< 2s) ==="
Stop-Transcript | Out-Null
