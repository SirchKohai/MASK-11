using System;
using System.IO;
using System.Text;

namespace MaskFramework
{
    // 100% Headless / Zero-UI Executable (0 MB idle RAM — invoked by MASK11_Framework_Shield Scheduled Task)
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // Safe read-only selftest mode for build verification
            if (args != null && args.Length > 0 && string.Equals(args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
            {
                string summary;
                bool ok = FrameworkEngine.RunSelfTest(out summary);
                string testLog = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest.txt");
                try { File.WriteAllText(testLog, summary + Environment.NewLine, Encoding.UTF8); } catch { }
                return ok ? 0 : 1;
            }

            string logPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "framework.log");
            var lines = new StringBuilder();
            lines.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss}] Start{1}", DateTime.Now, Environment.NewLine);

            int rc = FrameworkEngine.RunSilentEnforcement(msg =>
            {
                lines.AppendFormat("  {0}{1}", msg, Environment.NewLine);
            });

            lines.AppendFormat("[{0:yyyy-MM-dd HH:mm:ss}] Done (Exit={1}){2}", DateTime.Now, rc, Environment.NewLine);

            try
            {
                // Auto-rotate log if > 256 KB so it never grows unbounded
                if (File.Exists(logPath) && new FileInfo(logPath).Length > 262144)
                    File.WriteAllText(logPath, lines.ToString(), Encoding.UTF8);
                else
                    File.AppendAllText(logPath, lines.ToString(), Encoding.UTF8);
            }
            catch { }

            return rc;
        }
    }
}
