using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Web.Script.Serialization;

namespace MaskNetAnalyzer
{
    public enum TrafficCategory
    {
        TelemetryMS,
        CloudAdsBingMS,
        SmartScreenSecurity,
        WindowsUpdateStore,
        Browser,
        LocalOrNtp,
        ThirdPartyApp
    }

    public static class CategoryMeta
    {
        public static string GetLabel(TrafficCategory cat)
        {
            switch (cat)
            {
                case TrafficCategory.TelemetryMS:         return "Télémétrie Microsoft";
                case TrafficCategory.CloudAdsBingMS:      return "Cloud / Pub / Bing MS";
                case TrafficCategory.SmartScreenSecurity: return "SmartScreen / Sécurité";
                case TrafficCategory.WindowsUpdateStore:  return "Windows Update / Store";
                case TrafficCategory.Browser:             return "Navigateur";
                case TrafficCategory.LocalOrNtp:          return "Local / Horloge NTP";
                default:                                  return "Application / Tiers";
            }
        }

        public static Color GetColor(TrafficCategory cat)
        {
            switch (cat)
            {
                case TrafficCategory.TelemetryMS:         return Color.FromArgb(244, 67, 84);   // Crimson Red
                case TrafficCategory.CloudAdsBingMS:      return Color.FromArgb(245, 148, 52);  // Amber Orange
                case TrafficCategory.SmartScreenSecurity: return Color.FromArgb(234, 198, 72);  // Gold
                case TrafficCategory.WindowsUpdateStore:  return Color.FromArgb(72, 168, 245);  // Sky Blue
                case TrafficCategory.Browser:             return Color.FromArgb(166, 120, 246); // Violet
                case TrafficCategory.LocalOrNtp:          return Color.FromArgb(132, 142, 158); // Slate
                default:                                  return Color.FromArgb(62, 204, 144);  // Emerald
            }
        }

        public static string GetHex(TrafficCategory cat)
        {
            Color c = GetColor(cat);
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static int GetSeverityOrder(TrafficCategory cat)
        {
            switch (cat)
            {
                case TrafficCategory.TelemetryMS:         return 0;
                case TrafficCategory.CloudAdsBingMS:      return 1;
                case TrafficCategory.SmartScreenSecurity: return 2;
                case TrafficCategory.WindowsUpdateStore:  return 3;
                case TrafficCategory.Browser:             return 4;
                case TrafficCategory.ThirdPartyApp:       return 5;
                default:                                  return 6;
            }
        }
    }

    public static class DomainClassifier
    {
        private static readonly string[] TelemetryPatterns = new[]
        {
            "telemetry.microsoft.com", "vortex.data.microsoft.com", "vortex-win.data.microsoft.com",
            "vortex-cy2.data.microsoft.com", "events.data.microsoft.com", "settings-win.data.microsoft.com",
            "settings.data.microsoft.com", "watson.microsoft.com", "watson.telemetry", "watson.ppe",
            "oca.telemetry", "sqm.telemetry", "telecommand.telemetry", "browser.events.data.msn.com",
            "pipe.aria.microsoft.com", "aria.microsoft.com", "wdcp.microsoft.com", "wdcpalt.microsoft.com",
            "feedback.microsoft", "feedback.search.microsoft", "diagnostics.", "ceip.", "compat.microsoft",
            "umwatson", "v10.events.data", "v20.events.data", "self.events.data", "functional.events.data",
            "mobile.events.data", "eu-v10.events", "eu-v20.events", "us-v10.events", "us-v20.events",
            "nexusrules.officeapps", "telemetry.urs.microsoft", "activity.windows.com",
            "data.microsoft.com"
        };

        private static readonly string[] CloudAdsPatterns = new[]
        {
            "bing.com", "msn.com", "iris.microsoft.com", "arc.msn.com", "ads.msn.com", "rad.msn.com",
            "edge.microsoft.com", "config.edge.skype.com", "copilot.", "sydney.bing", "cortana",
            "onedrive.", "1drv.com", "live.com", "xboxlive.com", "xbox.com", "skype.com",
            "teams.microsoft.com", "graph.microsoft.com", "office.com", "office365.com", "office.net",
            "sharepoint.com", "doubleclick.net", "googlesyndication", "google-analytics", "adservice",
            "advertising.", "contentdelivery", "spotlight", "weather.microsoft", "news.microsoft",
            "assets.msn.com", "img-s-msn-com", "prod.do.dsp.mp.microsoft.com", "clientservices.googleapis.com",
            "safebrowsing.googleapis.com", "accounts.google.com", "update.googleapis.com", "p3a.brave.com",
            "variations.brave.com", "ads.brave.com", "rewards.brave.com"
        };

        private static readonly string[] SmartScreenSecPatterns = new[]
        {
            "smartscreen.microsoft.com", "checkappexec.microsoft.com", "nav-edge.smartscreen",
            "wd.microsoft.com", "definitionupdates.microsoft.com", "security.microsoft.com",
            "ctldl.windowsupdate.com", "crl.microsoft.com", "ocsp.", "digicert.com", "globalsign.com",
            "sectigo.com", "verisign.com", "pki.goog", "letsencrypt.org", "msocsp.com"
        };

        private static readonly string[] UpdateStorePatterns = new[]
        {
            "windowsupdate.com", "update.microsoft.com", "delivery.mp.microsoft.com",
            "storeedgefd.dsx.mp.microsoft.com", "displaycatalog.mp.microsoft.com",
            "licensing.mp.microsoft.com", "purchase.mp.microsoft.com", "storecatalogrevocation",
            "winget.azureedge.net", "cdn.winget.microsoft.com", "msftconnecttest.com", "msftncsi.com",
            "dl.delivery.mp.microsoft.com", "fe2.update.microsoft.com", "fe3.delivery.mp.microsoft.com",
            "fe2cr.update.microsoft.com", "sls.update.microsoft.com", "tlu.dl.delivery.mp.microsoft.com"
        };

        private static readonly string[] BrowserProcs = new[]
        {
            "brave", "chrome", "msedge", "firefox", "opera", "vivaldi", "waterfox", "librewolf"
        };

        public static bool IsLocalAddress(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return true;
            if (ip == "0.0.0.0" || ip == "::" || ip == "::1" || ip == "127.0.0.1") return true;
            if (ip.StartsWith("127.") || ip.StartsWith("10.") || ip.StartsWith("192.168.") || ip.StartsWith("169.254.")) return true;
            if (ip.StartsWith("fe80:", StringComparison.OrdinalIgnoreCase) || ip.StartsWith("fc", StringComparison.OrdinalIgnoreCase) || ip.StartsWith("fd", StringComparison.OrdinalIgnoreCase)) return true;
            if (ip.StartsWith("ff", StringComparison.OrdinalIgnoreCase)) return true; // IPv6 multicast
            if (ip.StartsWith("172."))
            {
                string[] parts = ip.Split('.');
                int b;
                if (parts.Length >= 2 && int.TryParse(parts[1], out b) && b >= 16 && b <= 31) return true;
            }
            if (ip.StartsWith("224.") || ip.StartsWith("239.") || ip.StartsWith("255.")) return true;
            return false;
        }

        public static TrafficCategory Classify(string domain, string ip, string processName)
        {
            string d = (domain ?? "").ToLowerInvariant().Trim();
            string p = (processName ?? "").ToLowerInvariant().Replace(".exe", "").Trim();

            if (!string.IsNullOrEmpty(d))
            {
                if (d.Contains("pool.ntp.org") || d == "time.windows.com" || d == "time.nist.gov" || d == "localhost" || d.EndsWith(".local"))
                    return TrafficCategory.LocalOrNtp;

                foreach (string pat in TelemetryPatterns)
                    if (d.Contains(pat)) return TrafficCategory.TelemetryMS;

                foreach (string pat in SmartScreenSecPatterns)
                    if (d.Contains(pat)) return TrafficCategory.SmartScreenSecurity;

                foreach (string pat in UpdateStorePatterns)
                    if (d.Contains(pat)) return TrafficCategory.WindowsUpdateStore;

                foreach (string pat in CloudAdsPatterns)
                    if (d.Contains(pat)) return TrafficCategory.CloudAdsBingMS;
            }

            if (IsLocalAddress(ip))
                return TrafficCategory.LocalOrNtp;

            // Process-level heuristic for Microsoft telemetry processes when reverse DNS is generic Azure/Akamai IP
            if (p == "compattelrunner" || p == "diagtrack" || p == "wermgr" || p == "werfault" || p == "devicecensus")
                return TrafficCategory.TelemetryMS;

            if (p == "smartscreen")
                return TrafficCategory.SmartScreenSecurity;

            if (p == "searchhost" || p == "searchapp" || p == "widgets" || p == "widgetservice" || p.Contains("onedrive") || p == "gamebar" || p == "msedgewebview2")
                return TrafficCategory.CloudAdsBingMS;

            foreach (string bp in BrowserProcs)
                if (p == bp) return TrafficCategory.Browser;

            if (!string.IsNullOrEmpty(d) && (d.EndsWith(".microsoft.com") || d.EndsWith(".msedge.net") || d.EndsWith(".msecnd.net") || d.EndsWith(".azureedge.net") || d.EndsWith(".trafficmanager.net")))
                return TrafficCategory.CloudAdsBingMS;

            return TrafficCategory.ThirdPartyApp;
        }
    }

    public class ConnectionRecord
    {
        public string Key { get; set; }
        public string ProcessName { get; set; }
        public string ProcessPath { get; set; }
        public int Pid { get; set; }
        public string Domain { get; set; }
        public string RemoteIp { get; set; }
        public int RemotePort { get; set; }
        public string Protocol { get; set; }
        public TrafficCategory Category { get; set; }
        public string CategoryLabel { get; set; }
        public bool BlockedByHosts { get; set; }
        public long BytesSent { get; set; }
        public long BytesReceived { get; set; }
        public int HitCount { get; set; }
        public string FirstSeen { get; set; }
        public string LastSeen { get; set; }
        public string Source { get; set; } // "ETW", "TCP", "UDP", "DNS"
    }

    public class ProcessSummary
    {
        public string ProcessName { get; set; }
        public string ProcessPath { get; set; }
        public int UniqueDestinations { get; set; }
        public int TelemetryDestinations { get; set; }
        public long BytesSent { get; set; }
        public long BytesReceived { get; set; }
        public int TotalHits { get; set; }
        public string TopCategory { get; set; }
        public TrafficCategory DominantCategory { get; set; }
    }

    public class CaptureReport
    {
        public string SchemaVersion { get; set; }
        public string ToolSignature { get; set; }
        public string ProfileLabel { get; set; } // e.g., "MASK 11 (by Sirch)" or "Windows 11 Classique"
        public bool IsMask11 { get; set; }
        public string OsProductName { get; set; }
        public string OsDisplayVersion { get; set; }
        public string OsBuild { get; set; }
        public string MachineName { get; set; }
        public bool CaptureWasAdminEtw { get; set; }
        public string CaptureStartUtc { get; set; }
        public string CaptureEndUtc { get; set; }
        public int DurationSeconds { get; set; }

        // System metrics snapshot
        public double TotalRamGb { get; set; }
        public double UsedRamGb { get; set; }
        public double UsedRamPercent { get; set; }
        public int RunningProcessCount { get; set; }
        public int RunningServiceCount { get; set; }
        public int HostsBlockedTelemetryEntries { get; set; }

        // Network summary metrics (external connections only, excluding loopback/LAN/NTP)
        public int TotalExternalEndpoints { get; set; }
        public int UniqueExternalDomains { get; set; }
        public int TelemetryAndAdsCount { get; set; }
        public int TelemetryOnlyCount { get; set; }
        public int CloudAdsOnlyCount { get; set; }
        public int SmartScreenCount { get; set; }
        public int WindowsUpdateStoreCount { get; set; }
        public int ActiveTalkingProcesses { get; set; }
        public int BlockedByHostsCount { get; set; }
        public long TotalBytesSent { get; set; }
        public long TotalBytesReceived { get; set; }
        public long NicDeltaBytesSent { get; set; }
        public long NicDeltaBytesReceived { get; set; }

        public List<ConnectionRecord> Connections { get; set; }
        public List<ProcessSummary> Processes { get; set; }

        public CaptureReport()
        {
            SchemaVersion = "1.0";
            ToolSignature = "MASK NetAnalyzer by Sirch";
            Connections = new List<ConnectionRecord>();
            Processes = new List<ProcessSummary>();
        }

        public static void SaveJson(CaptureReport report, string path)
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = 64 * 1024 * 1024;
            string raw = js.Serialize(report);
            File.WriteAllText(path, FormatJsonPretty(raw), System.Text.Encoding.UTF8);
        }

        public static CaptureReport LoadJson(string path)
        {
            var js = new JavaScriptSerializer();
            js.MaxJsonLength = 64 * 1024 * 1024;
            string raw = File.ReadAllText(path, System.Text.Encoding.UTF8);
            return js.Deserialize<CaptureReport>(raw);
        }

        private static string FormatJsonPretty(string json)
        {
            var sb = new System.Text.StringBuilder(json.Length * 2);
            int indent = 0;
            bool inStr = false;
            bool esc = false;
            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (esc) { sb.Append(ch); esc = false; continue; }
                if (ch == '\\' && inStr) { sb.Append(ch); esc = true; continue; }
                if (ch == '"') { inStr = !inStr; sb.Append(ch); continue; }
                if (inStr) { sb.Append(ch); continue; }

                if (ch == '{' || ch == '[')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    indent++;
                    sb.Append(' ', indent * 2);
                }
                else if (ch == '}' || ch == ']')
                {
                    sb.AppendLine();
                    indent = Math.Max(0, indent - 1);
                    sb.Append(' ', indent * 2);
                    sb.Append(ch);
                }
                else if (ch == ',')
                {
                    sb.Append(ch);
                    sb.AppendLine();
                    sb.Append(' ', indent * 2);
                }
                else if (ch == ':')
                {
                    sb.Append(": ");
                }
                else if (!char.IsWhiteSpace(ch))
                {
                    sb.Append(ch);
                }
            }
            return sb.ToString();
        }
    }

    public static class FormatUtils
    {
        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 o";
            if (bytes < 1024) return bytes + " o";
            if (bytes < 1024 * 1024) return (bytes / 1024.0).ToString("0.0") + " Ko";
            if (bytes < 1024L * 1024L * 1024L) return (bytes / (1024.0 * 1024.0)).ToString("0.00") + " Mo";
            return (bytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00") + " Go";
        }

        public static string FormatDeltaPercent(double baseline, double maskVal)
        {
            if (baseline <= 0.0001 && maskVal <= 0.0001) return "0 %";
            if (baseline <= 0.0001) return "+100 %";
            double pct = ((maskVal - baseline) / baseline) * 100.0;
            return (pct > 0 ? "+" : "") + pct.ToString("0") + " %";
        }
    }
}
