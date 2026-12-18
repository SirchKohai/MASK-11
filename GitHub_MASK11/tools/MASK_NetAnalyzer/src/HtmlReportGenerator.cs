using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace MaskNetAnalyzer
{
    public static class HtmlReportGenerator
    {
        private static string Esc(string s)
        {
            return WebUtility.HtmlEncode(s ?? "");
        }

        private const string BaseCss = @"
:root {
  --bg: #090a0f; --card: #12141d; --card2: #181b27; --border: #252a3b;
  --text: #eef1f7; --muted: #939db2; --red: #f44354; --orange: #f59434;
  --gold: #eac648; --blue: #48a8f5; --emerald: #3ecc90; --purple: #a678f6;
}
* { box-sizing: border-box; margin: 0; padding: 0; }
body { background: var(--bg); color: var(--text); font-family: 'Segoe UI', system-ui, sans-serif; padding: 32px; line-height: 1.5; }
.wrap { max-width: 1220px; margin: 0 auto; }
.header { display: flex; justify-content: space-between; align-items: center; border-bottom: 1px solid var(--border); padding-bottom: 20px; margin-bottom: 28px; }
.brand h1 { font-size: 26px; letter-spacing: 1.2px; font-weight: 700; }
.brand span { color: var(--muted); font-size: 13px; letter-spacing: 1.8px; text-transform: uppercase; }
.badge { padding: 6px 14px; border-radius: 999px; font-size: 12px; font-weight: 600; border: 1px solid var(--border); background: var(--card2); }
.badge.mask { border-color: var(--emerald); color: var(--emerald); }
.badge.win { border-color: var(--red); color: var(--red); }
.grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(210px, 1fr)); gap: 16px; margin-bottom: 28px; }
.kpi { background: var(--card); border: 1px solid var(--border); border-radius: 12px; padding: 18px; }
.kpi .lbl { color: var(--muted); font-size: 12px; text-transform: uppercase; letter-spacing: 0.8px; }
.kpi .val { font-size: 28px; font-weight: 700; margin-top: 6px; }
.kpi .sub { color: var(--muted); font-size: 12px; margin-top: 4px; }
.section { background: var(--card); border: 1px solid var(--border); border-radius: 14px; padding: 22px; margin-bottom: 24px; }
.section h2 { font-size: 16px; margin-bottom: 16px; color: #dbe2f0; letter-spacing: 0.4px; }
table { width: 100%; border-collapse: collapse; font-size: 13px; }
th, td { text-align: left; padding: 10px 12px; border-bottom: 1px solid #1e2230; }
th { color: var(--muted); font-weight: 600; font-size: 11px; text-transform: uppercase; letter-spacing: 0.7px; }
tr:hover td { background: rgba(255,255,255,0.025); }
.pill { display: inline-block; padding: 2px 9px; border-radius: 999px; font-size: 11px; font-weight: 600; }
.bar-row { margin-bottom: 18px; }
.bar-head { display: flex; justify-content: space-between; font-size: 13px; margin-bottom: 6px; }
.bar-track { background: #1a1e2c; border-radius: 8px; height: 22px; overflow: hidden; margin-bottom: 6px; position: relative; }
.bar-fill { height: 100%; border-radius: 8px; display: flex; align-items: center; padding-left: 10px; font-size: 11px; font-weight: 700; color: #090a0f; min-width: 44px; }
.bar-fill.win { background: linear-gradient(90deg, #f44354, #ff707e); }
.bar-fill.mask { background: linear-gradient(90deg, #2fb880, #5de6ab); }
.delta-good { color: var(--emerald); font-weight: 700; }
.delta-bad { color: var(--red); font-weight: 700; }
.two-col { display: grid; grid-template-columns: 1fr 1fr; gap: 20px; }
.tag-list { display: flex; flex-wrap: wrap; gap: 8px; }
.dom-tag { background: #1c1419; border: 1px solid #4d222a; color: #ff8e98; padding: 4px 10px; border-radius: 6px; font-family: Consolas, monospace; font-size: 12px; }
.dom-tag.good { background: #11211b; border-color: #225440; color: #74e6b5; }
.footer { text-align: center; color: var(--muted); font-size: 12px; margin-top: 32px; padding-top: 16px; border-top: 1px solid var(--border); }
@media (max-width: 780px) { .two-col { grid-template-columns: 1fr; } }
";

        public static void GenerateSingleReport(CaptureReport r, string outputPath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html lang='fr'><head><meta charset='utf-8'>");
            sb.AppendLine("<title>MASK NetAnalyzer — " + Esc(r.ProfileLabel) + "</title>");
            sb.AppendLine("<style>" + BaseCss + "</style></head><body><div class='wrap'>");

            sb.AppendLine("<div class='header'>");
            sb.AppendLine("  <div class='brand'><h1>MASK NET ANALYZER</h1><span>Conçu et signé par Sirch • Audit Réseau &amp; Télémétrie</span></div>");
            sb.AppendLine("  <div class='badge " + (r.IsMask11 ? "mask" : "win") + "'>" + Esc(r.ProfileLabel) + " • " + r.DurationSeconds + "s</div>");
            sb.AppendLine("</div>");

            long sentDisplay = r.TotalBytesSent > 0 ? r.TotalBytesSent : r.NicDeltaBytesSent;
            long recvDisplay = r.TotalBytesReceived > 0 ? r.TotalBytesReceived : r.NicDeltaBytesReceived;

            sb.AppendLine("<div class='grid'>");
            sb.AppendLine("  <div class='kpi'><div class='lbl'>Télémétrie &amp; Pub MS</div><div class='val' style='color:" + (r.TelemetryAndAdsCount == 0 ? "var(--emerald)" : "var(--red)") + "'>" + r.TelemetryAndAdsCount + "</div><div class='sub'>Télémétrie: " + r.TelemetryOnlyCount + " • Cloud/Pub: " + r.CloudAdsOnlyCount + "</div></div>");
            sb.AppendLine("  <div class='kpi'><div class='lbl'>Destinations externes</div><div class='val'>" + r.UniqueExternalDomains + "</div><div class='sub'>" + r.ActiveTalkingProcesses + " processus communicants</div></div>");
            sb.AppendLine("  <div class='kpi'><div class='lbl'>Données Envoyées (Upload)</div><div class='val' style='color:var(--orange)'>" + Esc(FormatUtils.FormatBytes(sentDisplay)) + "</div><div class='sub'>Reçues: " + Esc(FormatUtils.FormatBytes(recvDisplay)) + "</div></div>");
            sb.AppendLine("  <div class='kpi'><div class='lbl'>RAM &amp; Processus au repos</div><div class='val' style='color:var(--blue)'>" + r.UsedRamGb.ToString("0.00") + " Go</div><div class='sub'>" + r.RunningProcessCount + " processus • " + r.RunningServiceCount + " services</div></div>");
            sb.AppendLine("</div>");

            sb.AppendLine("<div class='section'><h2>Connexions &amp; Destinations détectées (" + r.Connections.Count + ")</h2>");
            sb.AppendLine("<table><thead><tr><th>Catégorie</th><th>Processus</th><th>Domaine / Hôte</th><th>IP : Port</th><th>Hits</th><th>Envoyé</th><th>Reçu</th><th>Statut</th></tr></thead><tbody>");
            foreach (var c in r.Connections.Where(x => x.Category != TrafficCategory.LocalOrNtp))
            {
                string hex = CategoryMeta.GetHex(c.Category);
                string status = c.BlockedByHosts ? "<span class='pill' style='background:#153629;color:#5de6ab'>Bloqué (hosts)</span>" : "<span style='color:var(--muted)'>Actif (" + Esc(c.Source) + ")</span>";
                sb.AppendLine("<tr>");
                sb.AppendLine("  <td><span class='pill' style='background:" + hex + "22;color:" + hex + ";border:1px solid " + hex + "55'>" + Esc(c.CategoryLabel) + "</span></td>");
                sb.AppendLine("  <td><strong>" + Esc(c.ProcessName) + "</strong> <span style='color:var(--muted)'>(" + c.Pid + ")</span></td>");
                sb.AppendLine("  <td style='font-family:Consolas,monospace'>" + Esc(string.IsNullOrEmpty(c.Domain) ? "(IP directe)" : c.Domain) + "</td>");
                sb.AppendLine("  <td style='font-family:Consolas,monospace;color:var(--muted)'>" + Esc(c.RemoteIp) + ":" + c.RemotePort + "</td>");
                sb.AppendLine("  <td>" + c.HitCount + "</td>");
                sb.AppendLine("  <td>" + Esc(FormatUtils.FormatBytes(c.BytesSent)) + "</td>");
                sb.AppendLine("  <td>" + Esc(FormatUtils.FormatBytes(c.BytesReceived)) + "</td>");
                sb.AppendLine("  <td>" + status + "</td>");
                sb.AppendLine("</tr>");
            }
            sb.AppendLine("</tbody></table></div>");

            sb.AppendLine("<div class='footer'>Généré par <strong>MASK NetAnalyzer</strong> • Conçu et signé par <strong>Sirch</strong> • " + Esc(r.OsProductName) + " (" + Esc(r.OsDisplayVersion) + " / Build " + Esc(r.OsBuild) + ")</div>");
            sb.AppendLine("</div></body></html>");
            File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
        }

        public static void GenerateComparisonReport(CaptureReport winClassic, CaptureReport mask11, string outputPath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html lang='fr'><head><meta charset='utf-8'>");
            sb.AppendLine("<title>Comparatif Officiel : MASK 11 (by Sirch) vs Windows 11 Classique</title>");
            sb.AppendLine("<style>" + BaseCss + "</style></head><body><div class='wrap'>");

            sb.AppendLine("<div class='header'>");
            sb.AppendLine("  <div class='brand'><h1>MASK 11 vs WINDOWS 11 CLASSIQUE</h1><span>Rapport Comparatif Réseau &amp; Confidentialité • MASK NetAnalyzer by Sirch</span></div>");
            sb.AppendLine("  <div class='badge mask'>AUDIT CÔTE À CÔTE</div>");
            sb.AppendLine("</div>");

            long winSent = winClassic.TotalBytesSent > 0 ? winClassic.TotalBytesSent : winClassic.NicDeltaBytesSent;
            long maskSent = mask11.TotalBytesSent > 0 ? mask11.TotalBytesSent : mask11.NicDeltaBytesSent;

            sb.AppendLine("<div class='section'><h2>Comparaison Directe des Indicateurs Clés</h2>");
            AppendCompBar(sb, "Pings Télémétrie & Pub Microsoft (non bloqués)", winClassic.TelemetryAndAdsCount, mask11.TelemetryAndAdsCount, winClassic.TelemetryAndAdsCount + " pings", mask11.TelemetryAndAdsCount + " pings");
            AppendCompBar(sb, "Domaines / IP externes uniques contactés", winClassic.UniqueExternalDomains, mask11.UniqueExternalDomains, winClassic.UniqueExternalDomains + " destinations", mask11.UniqueExternalDomains + " destinations");
            AppendCompBar(sb, "Processus qui communiquent vers l'extérieur", winClassic.ActiveTalkingProcesses, mask11.ActiveTalkingProcesses, winClassic.ActiveTalkingProcesses + " processus", mask11.ActiveTalkingProcesses + " processus");
            AppendCompBar(sb, "Données envoyées (Upload pendant la capture)", winSent, maskSent, FormatUtils.FormatBytes(winSent), FormatUtils.FormatBytes(maskSent));
            AppendCompBar(sb, "RAM utilisée au repos (Go)", winClassic.UsedRamGb, mask11.UsedRamGb, winClassic.UsedRamGb.ToString("0.00") + " Go", mask11.UsedRamGb.ToString("0.00") + " Go");
            AppendCompBar(sb, "Nombre total de processus actifs", winClassic.RunningProcessCount, mask11.RunningProcessCount, winClassic.RunningProcessCount + " proc.", mask11.RunningProcessCount + " proc.");
            sb.AppendLine("</div>");

            // Eliminated Microsoft Telemetry/Ads domains
            var winTelDomains = new HashSet<string>(
                winClassic.Connections.Where(c => (c.Category == TrafficCategory.TelemetryMS || c.Category == TrafficCategory.CloudAdsBingMS) && !c.BlockedByHosts)
                .Select(c => string.IsNullOrEmpty(c.Domain) ? c.RemoteIp : c.Domain),
                StringComparer.OrdinalIgnoreCase);

            var maskTelDomains = new HashSet<string>(
                mask11.Connections.Where(c => (c.Category == TrafficCategory.TelemetryMS || c.Category == TrafficCategory.CloudAdsBingMS) && !c.BlockedByHosts)
                .Select(c => string.IsNullOrEmpty(c.Domain) ? c.RemoteIp : c.Domain),
                StringComparer.OrdinalIgnoreCase);

            var eliminated = winTelDomains.Except(maskTelDomains, StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();

            var winProcs = new HashSet<string>(winClassic.Processes.Select(p => p.ProcessName), StringComparer.OrdinalIgnoreCase);
            var maskProcs = new HashSet<string>(mask11.Processes.Select(p => p.ProcessName), StringComparer.OrdinalIgnoreCase);
            var silencedProcs = winProcs.Except(maskProcs, StringComparer.OrdinalIgnoreCase).OrderBy(x => x).ToList();

            sb.AppendLine("<div class='two-col'>");
            sb.AppendLine("<div class='section'><h2>Domaines Télémétrie / Pub éliminés sur MASK 11 (" + eliminated.Count + ")</h2><div class='tag-list'>");
            if (eliminated.Count == 0) sb.AppendLine("<span style='color:var(--muted)'>Aucun domaine différent détecté dans ces deux captures.</span>");
            else foreach (var d in eliminated) sb.AppendLine("<span class='dom-tag'>" + Esc(d) + "</span>");
            sb.AppendLine("</div></div>");

            sb.AppendLine("<div class='section'><h2>Processus devenus silencieux sur MASK 11 (" + silencedProcs.Count + ")</h2><div class='tag-list'>");
            if (silencedProcs.Count == 0) sb.AppendLine("<span style='color:var(--muted)'>Aucun processus différent détecté dans ces deux captures.</span>");
            else foreach (var p in silencedProcs) sb.AppendLine("<span class='dom-tag good'>" + Esc(p) + "</span>");
            sb.AppendLine("</div></div>");
            sb.AppendLine("</div>");

            sb.AppendLine("<div class='footer'>Rapport généré par <strong>MASK NetAnalyzer</strong> • Conçu et signé par <strong>Sirch</strong><br>");
            sb.AppendLine("Windows 11 Classique : " + Esc(winClassic.OsProductName) + " (" + winClassic.DurationSeconds + "s) &nbsp;|&nbsp; MASK 11 : " + Esc(mask11.OsProductName) + " (" + mask11.DurationSeconds + "s)</div>");
            sb.AppendLine("</div></body></html>");
            File.WriteAllText(outputPath, sb.ToString(), Encoding.UTF8);
        }

        private static void AppendCompBar(StringBuilder sb, string title, double winVal, double maskVal, string winTxt, string maskTxt)
        {
            double max = Math.Max(1.0, Math.Max(winVal, maskVal));
            int wPct = Math.Max(4, (int)Math.Round((winVal / max) * 100.0));
            int mPct = Math.Max(4, (int)Math.Round((maskVal / max) * 100.0));
            string delta = FormatUtils.FormatDeltaPercent(winVal, maskVal);
            bool good = maskVal <= winVal;

            sb.AppendLine("<div class='bar-row'>");
            sb.AppendLine("  <div class='bar-head'><span>" + Esc(title) + "</span><span class='" + (good ? "delta-good" : "delta-bad") + "'>" + Esc(delta) + " sur MASK 11</span></div>");
            sb.AppendLine("  <div class='bar-track'><div class='bar-fill win' style='width:" + wPct + "%'>Windows 11 : " + Esc(winTxt) + "</div></div>");
            sb.AppendLine("  <div class='bar-track'><div class='bar-fill mask' style='width:" + mPct + "%'>MASK 11 : " + Esc(maskTxt) + "</div></div>");
            sb.AppendLine("</div>");
        }
    }
}
