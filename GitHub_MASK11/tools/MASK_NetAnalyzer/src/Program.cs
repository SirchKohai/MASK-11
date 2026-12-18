using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace MaskNetAnalyzer
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // Automated verification mode (--selftest <outDir>) for fast CLI smoke testing
            if (args != null && args.Length >= 1 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                string outDir = args.Length >= 2 ? args[1] : Path.Combine(Path.GetTempPath(), "MaskNetAnalyzer_SelfTest");
                Directory.CreateDirectory(outDir);
                using (var eng = new NetworkEngine())
                {
                    eng.StartCapture();
                    Thread.Sleep(3500);
                    eng.StopCapture();

                    var rep = eng.BuildReport("SelfTest Host");
                    string jsonPath = Path.Combine(outDir, "selftest_report.json");
                    string htmlPath = Path.Combine(outDir, "selftest_report.html");
                    CaptureReport.SaveJson(rep, jsonPath);
                    var reloaded = CaptureReport.LoadJson(jsonPath);
                    HtmlReportGenerator.GenerateSingleReport(reloaded, htmlPath);

                    // Also test side-by-side comparison report generation
                    var mockMask = eng.BuildReport("MASK 11 (by Sirch)");
                    mockMask.IsMask11 = true;
                    mockMask.TelemetryAndAdsCount = 0;
                    mockMask.TelemetryOnlyCount = 0;
                    mockMask.CloudAdsOnlyCount = 0;
                    string compPath = Path.Combine(outDir, "selftest_compare.html");
                    HtmlReportGenerator.GenerateComparisonReport(reloaded, mockMask, compPath);

                    Console.WriteLine("SELFTEST_OK");
                    Console.WriteLine("OS: " + reloaded.OsProductName + " | Build: " + reloaded.OsBuild + " | Admin: " + eng.IsAdmin);
                    Console.WriteLine("RAM: " + reloaded.UsedRamGb + "/" + reloaded.TotalRamGb + " GB | Procs: " + reloaded.RunningProcessCount + " | Services: " + reloaded.RunningServiceCount);
                    Console.WriteLine("External Endpoints: " + reloaded.TotalExternalEndpoints + " | Unique Domains: " + reloaded.UniqueExternalDomains + " | Telemetry/Ads: " + reloaded.TelemetryAndAdsCount);
                    Console.WriteLine("Files: " + jsonPath + " (" + new FileInfo(jsonPath).Length + " B), " + htmlPath + " (" + new FileInfo(htmlPath).Length + " B), " + compPath + " (" + new FileInfo(compPath).Length + " B)");
                }
                return 0;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }
    }
}
