using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows;

namespace WindCatch
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest(args);
            if (args.Length > 0 && args[0] == "--extract") return Extract(args);
            var app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            var window = new MainWindow();
            app.Run(window);
            return 0;
        }

        // WindCatch.exe --selftest <url> <folder> <report.txt>
        private static int SelfTest(string[] args)
        {
            if (args.Length < 4) return 2;
            string reportPath = args[3];
            var lines = new StringBuilder();
            int exit = 1;
            try
            {
                string rawInput = args[1];
                string folder = args[2];
                string extracted = Engine.ExtractUrl(rawInput);
                string url = extracted ?? rawInput.Trim();
                lines.AppendLine("RAW=" + rawInput);
                lines.AppendLine("URL=" + url);
                string error = Engine.ValidateUrl(url);
                if (error != null) throw new Exception(error);
                DownloadPlan plan;
                if (Engine.IsDouyinUrl(url))
                {
                    DouyinResult resolved = Engine.ResolveDouyin(url);
                    lines.AppendLine("TITLE=" + (resolved.Title ?? ""));
                    lines.AppendLine("MEDIA=" + (resolved.MediaUrl ?? ""));
                    if (!string.IsNullOrEmpty(resolved.Error)) throw new Exception(resolved.Error);
                    plan = Engine.CreateDouyinPlan(url, folder, resolved);
                    lines.AppendLine("KIND=douyin");
                    lines.AppendLine("ISIMAGE=" + resolved.IsImagePost);
                    if (resolved.IsImagePost && resolved.ImageUrls != null) lines.AppendLine("IMAGES=" + resolved.ImageUrls.Count);
                    if (plan.IsImagePost && plan.ImageOutputPaths != null) lines.AppendLine("IMAGE_FILES=" + string.Join("|", plan.ImageOutputPaths));
                    lines.AppendLine("ENGINE=" + Engine.ToolPath("curl.exe"));
                }
                else
                {
                    plan = Engine.CreatePlan(url, folder);
                    lines.AppendLine("KIND=" + (plan.IsHls ? "hls" : plan.IsDirect ? "direct" : "webpage"));
                    lines.AppendLine("ENGINE=" + Engine.CorePath);
                }
                lines.AppendLine("OUTPUT=" + plan.OutputPath);
                var runner = new DownloadRunner();
                var done = new ManualResetEventSlim(false);
                DownloadResult final = null;
                runner.Progress += delegate(DownloadProgress update)
                {
                    if (update.Line == null) return;
                    lock (lines) lines.AppendLine("LOG " + update.Line);
                };
                runner.Completed += delegate(DownloadResult result)
                {
                    final = result;
                    done.Set();
                };
                runner.Start(plan);
                if (!done.Wait(TimeSpan.FromMinutes(10))) throw new Exception("timeout");
                if (final == null) throw new Exception("no result");
                lines.AppendLine("EXIT=" + final.ExitCode);
                lines.AppendLine("SUCCESS=" + final.Success);
                lines.AppendLine("SAVED=" + (final.SavedPath ?? ""));
                lines.AppendLine("ERROR=" + (final.Error ?? ""));
                exit = final.Success ? 0 : 1;
            }
            catch (Exception ex)
            {
                lines.AppendLine("EXCEPTION=" + ex);
                exit = 3;
            }
            try
            {
                string full = Path.GetFullPath(reportPath);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                File.WriteAllText(full, lines.ToString(), new UTF8Encoding(false));
            }
            catch { }
            return exit;
        }

        // WindCatch.exe --extract <text> [outfile]
        private static int Extract(string[] args)
        {
            string input = args.Length > 1 ? args[1] : "";
            string output = args.Length > 2 ? args[2] : null;
            string found = Engine.ExtractUrl(input);
            if (output != null)
            {
                try
                {
                    string full = Path.GetFullPath(output);
                    Directory.CreateDirectory(Path.GetDirectoryName(full));
                    File.WriteAllText(full, found ?? "", new UTF8Encoding(false));
                }
                catch { return 3; }
            }
            return found == null ? 1 : 0;
        }
    }
}
