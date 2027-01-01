using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

[assembly: AssemblyTitle("捕风 WindCatch 卸载程序")]
[assembly: AssemblyProduct("捕风 WindCatch")]
[assembly: AssemblyDescription("捕风 WindCatch 卸载程序")]
[assembly: AssemblyCompany("极光")]
[assembly: AssemblyVersion("1.6.6.0")]
[assembly: AssemblyFileVersion("1.6.6.0")]

namespace WindCatchSetup
{
    internal static class UninstallProgram
    {
        [STAThread]
        public static int Main(string[] args)
        {
            bool silent = false;
            if (args != null)
            {
                foreach (string arg in args)
                {
                    if (string.Equals(arg, "/silent", StringComparison.OrdinalIgnoreCase))
                    {
                        silent = true;
                    }
                }
            }
            try
            {
                string directory = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
                if (string.IsNullOrEmpty(directory))
                {
                    throw new Exception("找不到安装目录。");
                }
                if (!silent)
                {
                    DialogResult answer = MessageBox.Show(
                        "确定要卸载 捕风 WindCatch 吗？\n\n下载记录、设置和登录信息会保留在本机。",
                        "卸载 捕风 WindCatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (answer != DialogResult.Yes)
                    {
                        return 0;
                    }
                }

                List<Process> running = SetupCore.GetRunningInstances(directory);
                if (running.Count > 0)
                {
                    if (silent)
                    {
                        WriteErrorLog("请先关闭正在运行的捕风 WindCatch，再卸载。");
                        return 1;
                    }
                    DialogResult closeAnswer = MessageBox.Show(
                        "检测到 捕风 WindCatch 正在运行。卸载前需要关闭它，是否继续？",
                        "卸载 捕风 WindCatch", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (closeAnswer != DialogResult.Yes)
                    {
                        return 0;
                    }
                    SetupCore.CloseRunningInstances(running);
                    System.Threading.Thread.Sleep(400);
                }

                SetupCore.Uninstall(directory);
                return 0;
            }
            catch (Exception ex)
            {
                if (silent)
                {
                    WriteErrorLog(ex.Message);
                }
                else
                {
                    MessageBox.Show(ex.Message, "卸载 捕风 WindCatch", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return 1;
            }
        }

        private static void WriteErrorLog(string message)
        {
            try
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "windcatch_uninstall_error.txt"), message ?? "");
            }
            catch
            {
            }
        }
    }
}
