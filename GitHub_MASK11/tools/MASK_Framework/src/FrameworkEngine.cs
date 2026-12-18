using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace MaskFramework
{
    public static class FrameworkEngine
    {
        public const string InstallDir       = @"C:\Windows\System32\Mask11\Mask Framework";
        public const string BackupDir        = @"C:\Windows\Branding\MASK11\backup";
        public const string FrameworkTask    = "MASK11_Framework_Shield";

        private static readonly string[] TelemetryHosts = new[]
        {
            "vortex.data.microsoft.com",
            "vortex-win.data.microsoft.com",
            "telecommand.telemetry.microsoft.com",
            "oca.telemetry.microsoft.com",
            "sqm.telemetry.microsoft.com",
            "watson.telemetry.microsoft.com",
            "watson.ppe.telemetry.microsoft.com",
            "watson.microsoft.com",
            "settings-win.data.microsoft.com",
            "events.data.microsoft.com",
            "self.events.data.microsoft.com",
            "v10.events.data.microsoft.com",
            "v20.events.data.microsoft.com",
            "browser.events.data.msn.com",
            "wdcp.microsoft.com",
            "wdcpalt.microsoft.com",
            "feedback.microsoft-hohm.com",
            "feedback.search.microsoft.com",
            "rad.msn.com",
            "ads.msn.com",
            "arc.msn.com",
            "ris.api.iris.microsoft.com"
        };

        private static readonly string[] TelemetryServices = new[]
        {
            "DiagTrack", "dmwappushservice", "diagnosticshub.standardcollector.service",
            "WerSvc", "DPS", "WdiServiceHost", "WdiSystemHost", "PcaSvc",
            "XblAuthManager", "XblGameSave", "XboxGipSvc", "XboxNetApiSvc", "BcastDVRUserService",
            "Fax", "MapsBroker", "lfsvc", "RetailDemo", "RemoteRegistry", "RemoteAccess",
            "SharedAccess", "WMPNetworkSvc", "WalletService", "PhoneSvc", "SmsRouter",
            "SensorDataService", "SensorService", "SensrSvc", "SysMain"
        };

        private static readonly string[] TelemetryTasks = new[]
        {
            @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser",
            @"\Microsoft\Windows\Application Experience\Microsoft Compatibility Appraiser Exp",
            @"\Microsoft\Windows\Application Experience\MareBackup",
            @"\Microsoft\Windows\Application Experience\ProgramDataUpdater",
            @"\Microsoft\Windows\Application Experience\StartupAppTask",
            @"\Microsoft\Windows\Application Experience\PcaPatchDbTask",
            @"\Microsoft\Windows\Application Experience\SdbinstMergeDbTask",
            @"\Microsoft\Windows\Autochk\Proxy",
            @"\Microsoft\Windows\Customer Experience Improvement Program\Consolidator",
            @"\Microsoft\Windows\Customer Experience Improvement Program\UsbCeip",
            @"\Microsoft\Windows\DiskDiagnostic\Microsoft-Windows-DiskDiagnosticDataCollector",
            @"\Microsoft\Windows\Feedback\Siuf\DmClient",
            @"\Microsoft\Windows\Feedback\Siuf\DmClientOnScenarioDownload",
            @"\Microsoft\Windows\Maps\MapsToastTask",
            @"\Microsoft\Windows\Maps\MapsUpdateTask",
            @"\Microsoft\Windows\Power Efficiency Diagnostics\AnalyzeSystem",
            @"\Microsoft\Windows\Windows Error Reporting\QueueReporting",
            @"\Microsoft\Windows\Device Information\Device",
            @"\Microsoft\Windows\Device Information\Device User",
            @"\Microsoft\Windows\CloudExperienceHost\CreateObjectTask",
            @"\Microsoft\Windows\Flighting\FeatureConfig\GovernedFeatureUsageProcessing",
            @"\Microsoft\Windows\Flighting\FeatureConfig\ReconcileConfigs",
            @"\Microsoft\Windows\Flighting\FeatureConfig\ReconcileFeatures",
            @"\Microsoft\Windows\Flighting\FeatureConfig\SafeguardsReconciliation",
            @"\Microsoft\Windows\Flighting\FeatureConfig\UsageDataFlushing",
            @"\Microsoft\Windows\Flighting\FeatureConfig\UsageDataReceiver",
            @"\Microsoft\Windows\Flighting\FeatureConfig\UsageDataReporting",
            @"\Microsoft\Windows\Flighting\OneSettings\RefreshCache",
            @"\Microsoft\Windows\Diagnosis\RecommendedTroubleshootingScanner",
            @"\Microsoft\Windows\Diagnosis\Scheduled",
            @"\Microsoft\Windows\Diagnosis\UnexpectedCodepath",
            @"\Microsoft\Windows\Shell\FamilySafetyMonitor",
            @"\Microsoft\Windows\Shell\FamilySafetyRefreshTask",
            @"\Microsoft\Windows\Shell\ThemesSyncedImageDownload",
            @"\Microsoft\Windows\Maintenance\WinSAT",
            @"\Microsoft\XblGameSave\XblGameSaveTask"
        };

        public static bool IsAdmin()
        {
            try
            {
                using (var id = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch { return false; }
        }

        public static bool IsMask11Os()
        {
            try
            {
                using (var rk = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Sirch\MASK11"))
                    if (rk != null) return true;
                string pn = GetRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName");
                string dv = GetRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion");
                return pn.IndexOf("MASK 11", StringComparison.OrdinalIgnoreCase) >= 0
                    || dv.IndexOf("MASK 11", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch { return false; }
        }

        public static int RunSilentEnforcement(Action<string> log)
        {
            Action<string> emit = s => { if (log != null) log(s); };
            if (!IsAdmin())
            {
                emit("[SKIP] Admin/SYSTEM rights required.");
                return 5;
            }

            bool isMask = IsMask11Os();
            emit("=== MASK Framework v1.0 (by Sirch) — Silent Integrity Pass (isMask11=" + isMask + ") ===");

            // 1. Telemetry, AI, Ads, Edge, OneDrive, GameBar & Store Bloat Policies
            int regFixes = 0;
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowTelemetry", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "MaxTelemetryAllowed", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DoNotShowFeedbackNotifications", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "DisableOneSettingsDownloads", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "AllowDeviceNameInTelemetry", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DataCollection", "LimitDiagnosticLogCollection", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", 0);

            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsConsumerFeatures", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableSoftLanding", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableCloudOptimizedContent", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableTailoredExperiencesWithDiagnosticData", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\CloudContent", "DisableWindowsSpotlightFeatures", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AdvertisingInfo", "DisabledByGroupPolicy", 1);

            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\Windows Error Reporting", "Disabled", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "AITEnable", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableInventory", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisablePCA", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppCompat", "DisableUAR", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableActivityFeed", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "UploadUserActivities", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\SQMClient\Windows", "CEIPEnable", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableLocation", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors", "DisableWindowsLocationProvider", 1);

            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "AllowCortana", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "DisableWebSearch", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "ConnectedSearchUseWeb", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Windows Search", "BingSearchEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", "HideRecommendedSection", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsAI", "AllowRecallEnablement", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\DeliveryOptimization", "DODownloadMode", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppPrivacy", "LetAppsRunInBackground", 2);

            // Edge, OneDrive, GameBar & Store silent bloat prevention
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Microsoft\EdgeUpdate", "DoNotUpdateToEdgeWithChromium", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\EdgeUpdate", "AutoUpdateCheckPeriodMinutes", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\OneDrive", "DisableFileSyncNGSC", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\WindowsStore", "AutoDownload", 2);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\GameDVR", "AllowGameDVR", 0);

            // Defender 100% Local + SmartScreen Active (Zero file uploads!)
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "SpynetReporting", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "SubmitSamplesConsent", 2);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "DisableBlockAtFirstSeen", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Spynet", "LocalSettingOverrideSpynetReporting", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Scan", "AvgCPULoadFactor", 25);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Scan", "DisableScanningNetworkFiles", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen", 1);
            regFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "ShellSmartScreenLevel", "Warn");
            regFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer", "SmartScreenEnabled", "Warn");
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\AppHost", "EnableWebContentEvaluation", 1);

            // Brave Hardening
            string bravePol = @"SOFTWARE\Policies\BraveSoftware\Brave";
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BraveRewardsDisabled", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BraveWalletDisabled", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BraveVPNDisabled", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BraveAIChatEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BraveNewsDisabled", 1);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BraveP3AEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BraveStatsPingEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "MetricsReportingEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "SafeBrowsingExtendedReportingEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "UrlKeyedAnonymizedDataCollectionEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "FeedbackSurveysEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "BackgroundModeEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "PromotionalTabsEnabled", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, bravePol, "DefaultBrowserSettingEnabled", 0);

            // Official Windows Update kept Manual (zero forced reboot!) + Classic Notepad
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate", 0);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "AUOptions", 2);
            regFixes += EnsureRegDword(Registry.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoRebootWithLoggedOnUsers", 1);
            regFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\notepad.exe", "", @"C:\Windows\System32\notepad.exe");
            regFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Classes\txtfile\shell\open\command", "", "\"C:\\Windows\\System32\\notepad.exe\" \"%1\"");

            emit("  [Registry] Policies checked (" + regFixes + " restored).");

            // 2. Telemetry Services (keep disabled) & Remove any re-spawned Edge orphan services/shortcuts
            int svcFixes = 0;
            foreach (string svc in TelemetryServices)
            {
                string key = @"SYSTEM\CurrentControlSet\Services\" + svc;
                if (RegistryKeyExists(Registry.LocalMachine, key))
                    svcFixes += EnsureRegDword(Registry.LocalMachine, key, "Start", 4);
            }
            CleanupEdgeGhosts(emit);
            emit("  [Services] Checked (" + svcFixes + " re-disabled).");

            // 3. Telemetry Scheduled Tasks (disable any re-enabled by Windows Update)
            foreach (string task in TelemetryTasks)
                RunHidden("schtasks.exe", "/Change /TN \"" + task + "\" /Disable");

            // 4. Hosts telemetry shield + Firewall anti-ping rules
            EnsureTelemetryHosts(emit);
            EnsureAntiPingFirewallRules();

            // 5. MASK 11 Signatures, Branding DLLs & Visual Assets Verification / Restoration
            if (isMask)
            {
                int sigFixes = 0;
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "ProductName", "MASK 11 LTSC");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "DisplayVersion", "MASK 11 by Sirch (24H2)");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "RegisteredOwner", "MASK 11");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows NT\CurrentVersion", "RegisteredOrganization", "Sirch");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation", "Manufacturer", "Sirch");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation", "Model", "MASK 11 (Edition par Sirch)");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation", "SupportHours", "MASK 11 — Concu et signe par Sirch");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\OEMInformation", "Logo", @"C:\Windows\Branding\MASK11\mask11_oem.bmp");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Sirch\MASK11", "Author", "Sirch");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Sirch\MASK11", "Project", "MASK 11");
                sigFixes += EnsureRegStr(Registry.LocalMachine, @"SOFTWARE\Sirch\MASK11", "Edition", "MASK 11 LTSC (24H2) by Sirch");
                if (sigFixes > 0)
                {
                    RunHidden("bcdedit.exe", @"/set {current} description ""MASK 11 by Sirch""");
                    emit("  [Signature] Restored " + sigFixes + " MASK 11 by Sirch signature entries.");
                }

                // Live in-place PE branding repair (re-patches Microsoft's updated DLLs without downgrading!)
                int patchedDlls = PeBrandingPatcher.RepairAllBrandingInPlace(emit);
                if (patchedDlls > 0)
                    emit("  [Branding] Live re-patched " + patchedDlls + " PE branding file(s)!");

                // Vault fallback + OS image assets (wallpaper, OEM BMP, icon, user account pictures)
                RestoreBrandingAssetsIfChanged(emit, patchedDlls > 0);
            }

            emit("=== MASK Framework Pass Complete ===");
            return 0;
        }

        private static void CleanupEdgeGhosts(Action<string> emit)
        {
            foreach (string edgeSvc in new[] { "edgeupdate", "edgeupdatem", "MicrosoftEdgeElevationService" })
            {
                if (RegistryKeyExists(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Services\" + edgeSvc))
                    RunHidden("sc.exe", "delete " + edgeSvc);
            }
            foreach (string lnk in new[]
            {
                @"C:\Users\Public\Desktop\Microsoft Edge.lnk",
                @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs\Microsoft Edge.lnk"
            })
            {
                try { if (File.Exists(lnk)) File.Delete(lnk); } catch { }
            }
            foreach (string asPath in new[]
            {
                @"SOFTWARE\Microsoft\Active Setup\Installed Components",
                @"SOFTWARE\WOW6432Node\Microsoft\Active Setup\Installed Components"
            })
            {
                try
                {
                    using (var root = Registry.LocalMachine.OpenSubKey(asPath, true))
                    {
                        if (root == null) continue;
                        foreach (string sub in root.GetSubKeyNames())
                        {
                            bool isEdge = false;
                            using (var k = root.OpenSubKey(sub))
                            {
                                if (k == null) continue;
                                string d = (k.GetValue("") ?? "").ToString();
                                string s = (k.GetValue("StubPath") ?? "").ToString();
                                if (d.IndexOf("Microsoft Edge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    s.IndexOf(@"Microsoft\Edge", StringComparison.OrdinalIgnoreCase) >= 0)
                                    isEdge = true;
                            }
                            if (isEdge)
                            {
                                root.DeleteSubKeyTree(sub, false);
                                emit("  [Edge] Removed orphan Active Setup key: " + sub);
                            }
                        }
                    }
                }
                catch { }
            }
        }

        private static void RestoreBrandingAssetsIfChanged(Action<string> emit, bool livePatchedDlls)
        {
            // 1. Restore OEM BMP, icon, unique wallpaper & user account pictures if overwritten by Windows Update
            var imagePairs = new List<Tuple<string, string>>
            {
                Tuple.Create(Path.Combine(BackupDir, "mask11_oem.bmp"), @"C:\Windows\Branding\MASK11\mask11_oem.bmp"),
                Tuple.Create(Path.Combine(BackupDir, "mask11.ico"),     @"C:\Windows\Branding\MASK11\mask11.ico"),
                Tuple.Create(Path.Combine(BackupDir, "wallpaper.jpg"),  @"C:\Windows\Web\Wallpaper\Windows\img0.jpg"),
                Tuple.Create(Path.Combine(BackupDir, "wallpaper.jpg"),  @"C:\Windows\Web\Wallpaper\Windows\img19.jpg"),
                Tuple.Create(Path.Combine(BackupDir, "wallpaper.jpg"),  @"C:\Windows\Web\4K\Wallpaper\Windows\img0_1920x1200.jpg"),
                Tuple.Create(Path.Combine(BackupDir, "wallpaper.jpg"),  @"C:\Windows\Web\4K\Wallpaper\Windows\img19_1920x1200.jpg"),
                Tuple.Create(Path.Combine(BackupDir, "wallpaper.jpg"),  @"C:\Windows\Web\Screen\img100.jpg")
            };

            string userPicBackup = Path.Combine(BackupDir, "User_Pictures");
            if (Directory.Exists(userPicBackup))
            {
                foreach (string src in Directory.GetFiles(userPicBackup))
                {
                    string dst = Path.Combine(@"C:\ProgramData\Microsoft\User Account Pictures", Path.GetFileName(src));
                    imagePairs.Add(Tuple.Create(src, dst));
                }
            }

            int restoredImgs = 0;
            foreach (var pair in imagePairs)
            {
                if (!File.Exists(pair.Item1)) continue;
                if (File.Exists(pair.Item2) && FilesMatchHash(pair.Item1, pair.Item2)) continue;
                try
                {
                    string parent = Path.GetDirectoryName(pair.Item2);
                    if (!Directory.Exists(parent)) Directory.CreateDirectory(parent);
                    if (File.Exists(pair.Item2)) PeBrandingPatcher.TakeFullControlUniversal(pair.Item2);
                    File.Copy(pair.Item1, pair.Item2, true);
                    restoredImgs++;
                    emit("  [Image] Restored: " + pair.Item2);
                }
                catch (Exception ex)
                {
                    emit("  [Image] Restore warning (" + Path.GetFileName(pair.Item2) + "): " + ex.Message);
                }
            }
            if (restoredImgs == 0)
                emit("  [Images] All MASK 11 visual assets intact.");

            // 2. Fallback DLL copy only if live PE patcher did nothing AND a DLL was somehow missing/corrupted
            if (!livePatchedDlls)
            {
                var dllPairs = new[]
                {
                    Tuple.Create(Path.Combine(BackupDir, "basebrd.dll"),     @"C:\Windows\Branding\Basebrd\basebrd.dll"),
                    Tuple.Create(Path.Combine(BackupDir, "basebrd.dll.mui"), @"C:\Windows\Branding\Basebrd\fr-FR\basebrd.dll.mui"),
                    Tuple.Create(Path.Combine(BackupDir, "shellbrd.dll"),    @"C:\Windows\Branding\ShellBrd\shellbrd.dll"),
                    Tuple.Create(Path.Combine(BackupDir, "winver.exe.mui"),  @"C:\Windows\System32\fr-FR\winver.exe.mui")
                };
                foreach (var p in dllPairs)
                {
                    if (!File.Exists(p.Item1) || File.Exists(p.Item2)) continue;
                    try { File.Copy(p.Item1, p.Item2, true); emit("  [Branding] Restored missing: " + p.Item2); } catch { }
                }
            }
        }

        private static void EnsureTelemetryHosts(Action<string> emit)
        {
            try
            {
                string hp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
                if (File.Exists(hp))
                {
                    var attrs = File.GetAttributes(hp);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(hp, attrs & ~FileAttributes.ReadOnly);
                }
                string existing = File.Exists(hp) ? File.ReadAllText(hp) : "";
                var lines = existing.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None).ToList();
                lines = lines.Where(l => !l.Contains("checkappexec.microsoft.com") && !l.Contains("smartscreen.microsoft.com")).ToList();
                string joined = string.Join("\r\n", lines);

                var missing = new List<string>();
                foreach (string dom in TelemetryHosts)
                {
                    if (joined.IndexOf(dom, StringComparison.OrdinalIgnoreCase) < 0)
                        missing.Add("0.0.0.0 " + dom);
                }
                if (missing.Count > 0 || joined.Length != existing.Length)
                {
                    if (missing.Count > 0)
                    {
                        lines.Add("");
                        lines.Add("# === MASK Framework (by Sirch) - Zero Telemetry (Windows Update & SmartScreen PRESERVED) ===");
                        lines.AddRange(missing);
                    }
                    File.WriteAllLines(hp, lines, Encoding.ASCII);
                    emit("  [Hosts] Restored " + missing.Count + " telemetry host block(s).");
                }
            }
            catch (Exception ex) { emit("  [Hosts] Warning: " + ex.Message); }
        }

        private static void EnsureAntiPingFirewallRules()
        {
            foreach (var fwApp in new[]
            {
                Tuple.Create("MASK11_Block_StartMenu_Cloud",  @"C:\Windows\SystemApps\Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\StartMenuExperienceHost.exe"),
                Tuple.Create("MASK11_Block_SearchHost_Cloud", @"C:\Windows\SystemApps\MicrosoftWindows.Client.CBS_cw5n1h2txyewy\SearchHost.exe"),
                Tuple.Create("MASK11_Block_CompatTel",        @"C:\Windows\System32\CompatTelRunner.exe"),
                Tuple.Create("MASK11_Block_DeviceCensus",     @"C:\Windows\System32\DeviceCensus.exe")
            })
            {
                if (!File.Exists(fwApp.Item2)) continue;
                int check = RunHidden("netsh.exe", string.Format("advfirewall firewall show rule name=\"{0}\"", fwApp.Item1));
                if (check != 0)
                {
                    RunHidden("netsh.exe", string.Format("advfirewall firewall add rule name=\"{0}\" dir=out action=block program=\"{1}\" enable=yes", fwApp.Item1, fwApp.Item2));
                }
            }
        }

        public static bool RunSelfTest(out string summary)
        {
            var sb = new StringBuilder();
            var asm = typeof(FrameworkEngine).Assembly;
            string[] names = asm.GetManifestResourceNames();
            int pngs = names.Count(n => n.EndsWith(".png", StringComparison.OrdinalIgnoreCase));
            sb.AppendFormat("MASK Framework SelfTest | EmbeddedPNGs={0} | TelemetryHosts={1} | TelemetryServices={2} | TelemetryTasks={3} | IsAdmin={4} | IsMask11={5}",
                pngs, TelemetryHosts.Length, TelemetryServices.Length, TelemetryTasks.Length, IsAdmin(), IsMask11Os());
            summary = sb.ToString();
            return pngs == 12 && TelemetryHosts.Length >= 20 && TelemetryTasks.Length >= 30;
        }

        private static bool FilesMatchHash(string p1, string p2)
        {
            try
            {
                using (var sha = SHA256.Create())
                {
                    byte[] h1, h2;
                    using (var s1 = File.OpenRead(p1)) h1 = sha.ComputeHash(s1);
                    using (var s2 = File.OpenRead(p2)) h2 = sha.ComputeHash(s2);
                    return h1.SequenceEqual(h2);
                }
            }
            catch { return false; }
        }

        private static int RunHidden(string exe, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit(15000);
                    return p.ExitCode;
                }
            }
            catch { return -1; }
        }

        private static string GetRegStr(RegistryKey root, string sub, string val)
        {
            try { using (var k = root.OpenSubKey(sub)) return k != null ? (k.GetValue(val) ?? "").ToString() : ""; }
            catch { return ""; }
        }

        private static bool RegistryKeyExists(RegistryKey root, string sub)
        {
            try { using (var k = root.OpenSubKey(sub)) return k != null; }
            catch { return false; }
        }

        private static int EnsureRegDword(RegistryKey root, string sub, string name, int expected)
        {
            try
            {
                using (var k = root.CreateSubKey(sub))
                {
                    if (k == null) return 0;
                    object cur = k.GetValue(name);
                    if (cur != null && Convert.ToInt32(cur) == expected) return 0;
                    k.SetValue(name, expected, RegistryValueKind.DWord);
                    return 1;
                }
            }
            catch { return 0; }
        }

        private static int EnsureRegStr(RegistryKey root, string sub, string name, string expected)
        {
            try
            {
                using (var k = root.CreateSubKey(sub))
                {
                    if (k == null) return 0;
                    string cur = (k.GetValue(name) ?? "").ToString();
                    if (string.Equals(cur, expected, StringComparison.Ordinal)) return 0;
                    k.SetValue(name, expected, RegistryValueKind.String);
                    return 1;
                }
            }
            catch { return 0; }
        }
    }
}
