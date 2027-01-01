using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using Microsoft.Win32;

namespace WindCatchSetup
{
    public sealed class SetupOptions
    {
        public string InstallDir;
        public bool CreateDesktopShortcut;
        public bool CreateStartMenuShortcut;
        public bool WriteRegistry;
        public bool LaunchAfterInstall;
        public bool Silent;
        public bool Uninstall;

        public SetupOptions()
        {
            InstallDir = null;
            CreateDesktopShortcut = true;
            CreateStartMenuShortcut = true;
            WriteRegistry = true;
            LaunchAfterInstall = true;
            Silent = false;
            Uninstall = false;
        }
    }

    public sealed class SetupResult
    {
        public bool Success;
        public string Error;
        public string InstallDir;
        public string ExePath;
        public readonly List<string> Warnings = new List<string>();
    }

    public static class SetupCore
    {
        public const string DisplayName = "捕风 WindCatch";
        public const string Version = "1.6.6";
        public const string Publisher = "极光";
        public const string AppExeName = "WindCatch.exe";
        public const string CoreExeName = "WindCatch-core.exe";
        public const string UninstallerName = "Uninstall.exe";
        public const string ChangelogName = "更新日志.txt";
        public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\WindCatch";
        private const string PayloadResource = "payload.zip";
        private const string UninstallerResource = "Uninstall.exe";

        private static readonly string[] InstalledTopFiles =
        {
            AppExeName,
            CoreExeName,
            "README.txt",
            ChangelogName
        };

        private static readonly string[] InstalledToolFiles =
        {
            "curl.exe",
            "ffmpeg.exe",
            "yt-dlp.exe"
        };

        private static readonly string[] WatchedProcessNames =
        {
            "WindCatch",
            "WindCatch-core",
            "curl",
            "ffmpeg",
            "yt-dlp"
        };

        public static string DefaultInstallDir
        {
            get
            {
                string programFiles = Environment.GetEnvironmentVariable("ProgramW6432");
                if (string.IsNullOrEmpty(programFiles))
                {
                    programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
                }
                if (string.IsNullOrEmpty(programFiles))
                {
                    programFiles = @"C:\Program Files";
                }
                return Path.Combine(programFiles, "WindCatch");
            }
        }

        public static string DesktopShortcutPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    DisplayName + ".lnk");
            }
        }

        public static string StartMenuShortcutPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    DisplayName + ".lnk");
            }
        }

        public static SetupOptions ParseOptions(string[] args)
        {
            SetupOptions options = new SetupOptions();
            if (args == null)
            {
                return options;
            }
            foreach (string arg in args)
            {
                if (string.IsNullOrEmpty(arg))
                {
                    continue;
                }
                if (arg.StartsWith("/dir=", StringComparison.OrdinalIgnoreCase))
                {
                    options.InstallDir = arg.Substring(5).Trim().Trim('"');
                }
                else if (string.Equals(arg, "/silent", StringComparison.OrdinalIgnoreCase))
                {
                    options.Silent = true;
                }
                else if (string.Equals(arg, "/uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    options.Uninstall = true;
                }
                else if (string.Equals(arg, "/nodesktop", StringComparison.OrdinalIgnoreCase))
                {
                    options.CreateDesktopShortcut = false;
                }
                else if (string.Equals(arg, "/noshortcuts", StringComparison.OrdinalIgnoreCase))
                {
                    options.CreateDesktopShortcut = false;
                    options.CreateStartMenuShortcut = false;
                }
                else if (string.Equals(arg, "/noregistry", StringComparison.OrdinalIgnoreCase))
                {
                    options.WriteRegistry = false;
                }
                else if (string.Equals(arg, "/nolaunch", StringComparison.OrdinalIgnoreCase))
                {
                    options.LaunchAfterInstall = false;
                }
            }
            return options;
        }

        public static string EnsureInstallFolder(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return path;
            }
            string text = path.Trim().Trim('"');
            if (text.Length == 0)
            {
                return text;
            }
            string full;
            try
            {
                full = Path.GetFullPath(text);
            }
            catch
            {
                return text;
            }
            string root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root))
            {
                return full;
            }
            string clean = full.TrimEnd('\\');
            if (string.Equals(clean, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                return Path.Combine(root, "WindCatch");
            }
            string leaf = Path.GetFileName(clean);
            if (string.Equals(leaf, "WindCatch", StringComparison.OrdinalIgnoreCase))
            {
                return clean;
            }
            return Path.Combine(clean, "WindCatch");
        }

        public static string GetInitialInstallDir(string requestedDir)
        {
            if (!string.IsNullOrEmpty(requestedDir))
            {
                return EnsureInstallFolder(Path.GetFullPath(requestedDir));
            }
            // Program Files is now the default; do not silently keep a previous install
            // under the per-user directory. The user can still type/browse another path.
            return DefaultInstallDir;
        }

        public static string GetInstalledVersion()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    if (key != null)
                    {
                        return key.GetValue("DisplayVersion") as string;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        public static List<Process> GetRunningInstances(string installDir)
        {
            List<Process> result = new List<Process>();
            string fullDir;
            try
            {
                fullDir = Path.GetFullPath(installDir).TrimEnd('\\');
            }
            catch
            {
                return result;
            }
            foreach (string processName in WatchedProcessNames)
            {
                Process[] processes;
                try
                {
                    processes = Process.GetProcessesByName(processName);
                }
                catch
                {
                    continue;
                }
                foreach (Process process in processes)
                {
                    try
                    {
                        string modulePath = process.MainModule.FileName;
                        if (!string.IsNullOrEmpty(modulePath))
                        {
                            string fullModule = Path.GetFullPath(modulePath);
                            if (fullModule.StartsWith(fullDir + "\\", StringComparison.OrdinalIgnoreCase))
                            {
                                result.Add(process);
                            }
                        }
                    }
                    catch
                    {
                    }
                }
            }
            return result;
        }

        public static void CloseRunningInstances(List<Process> processes)
        {
            if (processes == null)
            {
                return;
            }
            foreach (Process process in processes)
            {
                try
                {
                    if (!process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit(4000);
                    }
                }
                catch
                {
                }
            }
        }

        public static SetupResult Install(SetupOptions options)
        {
            SetupResult result = new SetupResult();
            if (options == null)
            {
                options = new SetupOptions();
            }
            try
            {
                string installDir = GetInitialInstallDir(options.InstallDir);
                installDir = ValidateInstallDir(installDir);
                List<Process> running = GetRunningInstances(installDir);
                if (running.Count > 0)
                {
                    throw new Exception("请先关闭正在运行的捕风 WindCatch，再继续安装。");
                }

                result.InstallDir = installDir;
                result.ExePath = Path.Combine(installDir, AppExeName);
                Directory.CreateDirectory(installDir);
                ExtractPayload(installDir);
                ExtractResource(UninstallerResource, Path.Combine(installDir, UninstallerName));
                if (!File.Exists(result.ExePath))
                {
                    throw new Exception("安装包不完整：没有解出 " + AppExeName);
                }

                if (options.CreateDesktopShortcut)
                {
                    try
                    {
                        CreateShortcut(DesktopShortcutPath, result.ExePath);
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add("桌面快捷方式创建失败：" + ex.Message);
                    }
                }
                if (options.CreateStartMenuShortcut)
                {
                    try
                    {
                        CreateShortcut(StartMenuShortcutPath, result.ExePath);
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add("开始菜单快捷方式创建失败：" + ex.Message);
                    }
                }
                if (options.WriteRegistry)
                {
                    try
                    {
                        WriteRegistry(installDir, result.ExePath);
                    }
                    catch (Exception ex)
                    {
                        result.Warnings.Add("卸载信息写入失败：" + ex.Message);
                    }
                }

                result.Success = true;
            }
            catch (Exception ex)
            {
                result.Success = false;
                result.Error = ex.Message;
            }
            return result;
        }

        public static void Uninstall(string installDir)
        {
            string fullDir = ValidateInstallDir(installDir);
            List<Process> running = GetRunningInstances(fullDir);
            if (running.Count > 0)
            {
                throw new Exception("请先关闭正在运行的捕风 WindCatch，再卸载。");
            }

            string exePath = Path.Combine(fullDir, AppExeName);
            string uninstallerPath = Path.Combine(fullDir, UninstallerName);
            if (!File.Exists(exePath) && !File.Exists(uninstallerPath))
            {
                throw new Exception("没有在这个目录找到捕风 WindCatch：" + fullDir);
            }

            DeleteFileOrThrow(DesktopShortcutPath, "桌面快捷方式");
            DeleteFileOrThrow(StartMenuShortcutPath, "开始菜单快捷方式");
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            }
            catch
            {
            }

            try
            {
                foreach (string name in InstalledTopFiles)
                {
                    TryDeleteFile(Path.Combine(fullDir, name));
                }
                string toolsDir = Path.Combine(fullDir, "tools");
                foreach (string name in InstalledToolFiles)
                {
                    TryDeleteFile(Path.Combine(toolsDir, name));
                }
                try
                {
                    if (Directory.Exists(toolsDir) && Directory.GetFileSystemEntries(toolsDir).Length == 0)
                    {
                        Directory.Delete(toolsDir, false);
                    }
                }
                catch
                {
                }
            }
            catch
            {
            }

            if (File.Exists(exePath))
            {
                throw new Exception("请先关闭正在运行的捕风 WindCatch，再卸载。");
            }
            ScheduleCleanup(fullDir, uninstallerPath);
        }

        public static void LaunchApp(string exePath)
        {
            ProcessStartInfo info = new ProcessStartInfo(exePath);
            info.WorkingDirectory = Path.GetDirectoryName(exePath);
            info.UseShellExecute = false;
            Process.Start(info);
        }

        private static string ValidateInstallDir(string installDir)
        {
            if (string.IsNullOrEmpty(installDir) || installDir.Trim().Length == 0)
            {
                throw new Exception("请填写安装目录。");
            }
            string fullDir = Path.GetFullPath(installDir).TrimEnd('\\');
            string root = Path.GetPathRoot(fullDir);
            if (string.IsNullOrEmpty(root) || string.Equals(fullDir, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                throw new Exception("不能安装到磁盘根目录。");
            }
            return fullDir;
        }

        private static string GetInstalledLocation()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(UninstallKey))
                {
                    if (key != null)
                    {
                        return key.GetValue("InstallLocation") as string;
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static void ExtractPayload(string installDir)
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream input = assembly.GetManifestResourceStream(PayloadResource))
            {
                if (input == null)
                {
                    throw new Exception("安装包损坏：找不到应用文件");
                }
                using (ZipArchive archive = new ZipArchive(input, ZipArchiveMode.Read))
                {
                    string prefix = installDir.TrimEnd('\\') + "\\";
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        if (string.IsNullOrEmpty(entry.FullName) || entry.FullName.EndsWith("/", StringComparison.Ordinal))
                        {
                            continue;
                        }
                        string relative = entry.FullName.Replace('/', '\\');
                        string targetPath = Path.GetFullPath(Path.Combine(installDir, relative));
                        if (!targetPath.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new Exception("安装包内容路径异常");
                        }
                        string directory = Path.GetDirectoryName(targetPath);
                        if (!string.IsNullOrEmpty(directory))
                        {
                            Directory.CreateDirectory(directory);
                        }
                        string tempPath = targetPath + ".new";
                        TryDeleteFile(tempPath);
                        using (Stream entryStream = entry.Open())
                        using (FileStream output = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                        {
                            entryStream.CopyTo(output);
                        }
                        if (File.Exists(targetPath))
                        {
                            try
                            {
                                File.Delete(targetPath);
                            }
                            catch (IOException)
                            {
                                TryDeleteFile(tempPath);
                                throw new Exception("请先关闭正在运行的捕风 WindCatch");
                            }
                            catch (UnauthorizedAccessException)
                            {
                                TryDeleteFile(tempPath);
                                throw new Exception("无法覆盖旧版本，请关闭捕风 WindCatch 或检查权限");
                            }
                        }
                        try
                        {
                            File.Move(tempPath, targetPath);
                        }
                        catch (Exception ex)
                        {
                            TryDeleteFile(tempPath);
                            throw new Exception("写入应用文件失败：" + ex.Message);
                        }
                    }
                }
            }
        }

        private static void ExtractResource(string resourceName, string targetPath)
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream input = assembly.GetManifestResourceStream(resourceName))
            {
                if (input == null)
                {
                    throw new Exception("安装包损坏：找不到 " + resourceName);
                }
                string tempPath = targetPath + ".new";
                TryDeleteFile(tempPath);
                using (FileStream output = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                {
                    input.CopyTo(output);
                }
                if (File.Exists(targetPath))
                {
                    try
                    {
                        File.Delete(targetPath);
                    }
                    catch (IOException)
                    {
                        TryDeleteFile(tempPath);
                        throw new Exception("请先关闭正在运行的捕风 WindCatch");
                    }
                    catch (UnauthorizedAccessException)
                    {
                        TryDeleteFile(tempPath);
                        throw new Exception("无法覆盖旧版本，请关闭捕风 WindCatch 或检查权限");
                    }
                }
                try
                {
                    File.Move(tempPath, targetPath);
                }
                catch (Exception ex)
                {
                    TryDeleteFile(tempPath);
                    throw new Exception("写入文件失败：" + ex.Message);
                }
            }
        }

        private static void CreateShortcut(string shortcutPath, string targetPath)
        {
            string directory = Path.GetDirectoryName(shortcutPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null)
            {
                throw new Exception("系统缺少 WScript.Shell，无法创建快捷方式");
            }
            dynamic shell = Activator.CreateInstance(shellType);
            dynamic shortcut = shell.CreateShortcut(shortcutPath);
            shortcut.TargetPath = targetPath;
            shortcut.WorkingDirectory = Path.GetDirectoryName(targetPath);
            shortcut.IconLocation = targetPath + ",0";
            shortcut.Description = DisplayName;
            shortcut.Save();
        }

        private static void WriteRegistry(string installDir, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                if (key == null)
                {
                    throw new Exception("无法写入注册表");
                }
                string uninstallerPath = Path.Combine(installDir, UninstallerName);
                key.SetValue("DisplayName", DisplayName);
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", Publisher);
                key.SetValue("InstallLocation", installDir);
                key.SetValue("DisplayIcon", exePath + ",0");
                key.SetValue("UninstallString", "\"" + uninstallerPath + "\"");
                key.SetValue("QuietUninstallString", "\"" + uninstallerPath + "\" /silent");
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                key.SetValue("EstimatedSize", EstimateSizeKb(installDir), RegistryValueKind.DWord);
            }
        }

        private static int EstimateSizeKb(string installDir)
        {
            long bytes = 0;
            try
            {
                foreach (string file in Directory.GetFiles(installDir, "*", SearchOption.AllDirectories))
                {
                    bytes += new FileInfo(file).Length;
                }
            }
            catch
            {
            }
            int kb = (int)(bytes / 1024);
            return kb < 1 ? 1 : kb;
        }

        private static void ScheduleCleanup(string installDir, string uninstallerPath)
        {
            string dir = Path.GetFullPath(installDir).TrimEnd('\\');
            string root = Path.GetPathRoot(dir);
            if (root != null)
            {
                root = root.TrimEnd('\\');
            }
            if (dir.Length == 0 || string.Equals(dir, root, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            string command = "/c ping -n 3 127.0.0.1 >nul & del /f /q \"" + uninstallerPath + "\" & rmdir \"" + dir + "\"";
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("cmd.exe", command);
                info.WindowStyle = ProcessWindowStyle.Hidden;
                info.CreateNoWindow = true;
                info.UseShellExecute = false;
                info.WorkingDirectory = Path.GetTempPath();
                Process.Start(info);
            }
            catch
            {
            }
        }

        private static void DeleteFileOrThrow(string path, string label)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }
            Exception lastError = null;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    File.SetAttributes(path, FileAttributes.Normal);
                    File.Delete(path);
                    return;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    System.Threading.Thread.Sleep(250);
                }
            }
            throw new Exception("无法删除" + label + "：" + (lastError == null ? "未知错误" : lastError.Message));
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }
    }
}
