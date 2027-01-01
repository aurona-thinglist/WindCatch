using System;
using System.IO;
using System.Reflection;
using System.Windows;

[assembly: AssemblyTitle("捕风 WindCatch 安装程序")]
[assembly: AssemblyProduct("捕风 WindCatch")]
[assembly: AssemblyDescription("捕风 WindCatch 安装程序")]
[assembly: AssemblyCompany("极光")]
[assembly: AssemblyVersion("1.6.5.0")]
[assembly: AssemblyFileVersion("1.6.5.0")]

namespace WindCatchSetup
{
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            SetupOptions options = SetupCore.ParseOptions(args);
            try
            {
                if (options.Silent)
                {
                    return DoSilentInstall(options);
                }
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                InstallerWindow window = new InstallerWindow(options);
                window.Icon = InstallerWindow.LoadAppIcon();
                app.Run(window);
                return 0;
            }
            catch (Exception ex)
            {
                if (options.Silent)
                {
                    WriteErrorLog(ex.Message);
                }
                else
                {
                    MessageBox.Show(ex.Message, "捕风 WindCatch 安装程序", MessageBoxButton.OK, MessageBoxImage.Error);
                }
                return 1;
            }
        }

        private static int DoSilentInstall(SetupOptions options)
        {
            SetupResult result = SetupCore.Install(options);
            if (!result.Success)
            {
                WriteErrorLog(result.Error ?? "安装失败");
                return 2;
            }
            if (options.LaunchAfterInstall)
            {
                try
                {
                    SetupCore.LaunchApp(result.ExePath);
                }
                catch
                {
                }
            }
            return 0;
        }

        private static void WriteErrorLog(string message)
        {
            try
            {
                File.WriteAllText(Path.Combine(Path.GetTempPath(), "windcatch_setup_error.txt"), message ?? "");
            }
            catch
            {
            }
        }
    }
}
