using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace WeGameShoutTool
{
    public static class WeGameProcessController
    {
        private static readonly string[] GameProcessNames = new string[] { "LeagueClient", "LeagueClientUx", "LeagueClientUxRender", "League of Legends" };
        private static readonly string[] UpdateProcessNames = new string[] { "wegame_update", "wegameupdate", "WeGameSetup", "TencentWeGameUpdate" };

        public static bool IsGameClientRunningForTesting()
        {
            bool running;
            string error;
            if (!TryCheckAnyProcess(GameProcessNames, CountProcessesByName, out running, out error))
            {
                throw new InvalidOperationException("无法确认英雄联盟客户端进程状态：" + error);
            }
            return running;
        }

        public static bool IsWeGameUpdatingForTesting()
        {
            bool updating;
            string error;
            if (!TryCheckAnyProcess(UpdateProcessNames, CountProcessesByName, out updating, out error))
            {
                throw new InvalidOperationException("无法确认 WeGame 更新进程状态：" + error);
            }
            return updating;
        }

        public static bool TryCheckRuntimeProcesses(out bool gameRunning, out bool updateRunning, out string error)
        {
            return TryCheckRuntimeProcesses(CountProcessesByName, out gameRunning, out updateRunning, out error);
        }

        public static void EnsureRuntimeProcessesIdle()
        {
            EnsureRuntimeProcessesIdle(CountProcessesByName);
        }

        private static bool TryCheckRuntimeProcesses(
            Func<string, int> processCount,
            out bool gameRunning,
            out bool updateRunning,
            out string error)
        {
            gameRunning = false;
            updateRunning = false;
            error = null;
            if (!TryCheckAnyProcess(GameProcessNames, processCount, out gameRunning, out error))
            {
                return false;
            }
            return TryCheckAnyProcess(UpdateProcessNames, processCount, out updateRunning, out error);
        }

        private static void EnsureRuntimeProcessesIdle(Func<string, int> processCount)
        {
            bool gameRunning;
            bool updateRunning;
            string error;
            if (!TryCheckRuntimeProcesses(processCount, out gameRunning, out updateRunning, out error))
            {
                throw new InvalidOperationException("无法确认游戏或 WeGame 更新进程状态，已停止进程操作与缓存修改。原因：" + error);
            }
            if (gameRunning)
            {
                throw new InvalidOperationException("检测到英雄联盟客户端正在运行，已停止进程操作与缓存修改。");
            }
            if (updateRunning)
            {
                throw new InvalidOperationException("检测到 WeGame 正在更新，已停止进程操作与缓存修改。");
            }
        }

        private static bool TryCheckAnyProcess(string[] names, Func<string, int> processCount, out bool found, out string error)
        {
            found = false;
            error = null;
            if (processCount == null)
            {
                error = "进程查询不可用。";
                return false;
            }
            try
            {
                for (int i = 0; i < names.Length; i++)
                {
                    if (processCount(names[i]) > 0)
                    {
                        found = true;
                        return true;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + "：" + ex.Message;
                return false;
            }
        }

        private static int CountProcessesByName(string name)
        {
            Process[] processes = Process.GetProcessesByName(name);
            try
            {
                return processes.Length;
            }
            finally
            {
                for (int i = 0; i < processes.Length; i++)
                {
                    processes[i].Dispose();
                }
            }
        }

        public static int[] SelectVerifiedProcessIdsForTesting(string executablePath, int[] processIds, string[] processPaths)
        {
            if (processIds == null || processPaths == null || processIds.Length != processPaths.Length)
            {
                throw new ArgumentException("进程编号和路径必须一一对应。");
            }
            string expected = NormalizeWeGameExecutable(executablePath, false);
            List<int> selected = new List<int>();
            for (int i = 0; i < processPaths.Length; i++)
            {
                string candidate;
                try
                {
                    candidate = Path.GetFullPath(processPaths[i]);
                }
                catch
                {
                    continue;
                }
                if (string.Equals(candidate, expected, StringComparison.OrdinalIgnoreCase))
                {
                    selected.Add(processIds[i]);
                }
            }
            return selected.ToArray();
        }

        public static void CloseVerifiedProcesses(string executablePath, Action<string> report)
        {
            EnsureRuntimeProcessesIdle();
            string expected = NormalizeWeGameExecutable(executablePath, true);
            string installRoot = Path.GetDirectoryName(expected);
            string[] processNames = new string[] { "wegame", "wegame_env", "wegame_helper", "pallas", "browser", "tgp_browser", "qbclient", "qbcore_cache_browser", "WeGameOverlayHost" };

            List<Process> targets = CollectVerifiedProcesses(installRoot, processNames, report, out bool sawNamedProcess);
            try
            {
                if (targets.Count == 0)
                {
                    if (sawNamedProcess)
                    {
                        throw new InvalidOperationException("无法确认 WeGame 子进程路径，请手动退出 WeGame 后重试。");
                    }
                    if (report != null)
                    {
                        report("WeGame 已退出，无需关闭。");
                    }
                    return;
                }

                if (report != null)
                {
                    report("正在请求 WeGame 正常退出。");
                }
                foreach (Process process in targets)
                {
                    try
                    {
                        if (string.Equals(process.ProcessName, "wegame", StringComparison.OrdinalIgnoreCase)
                            && process.MainWindowHandle != IntPtr.Zero)
                        {
                            process.CloseMainWindow();
                        }
                    }
                    catch
                    {
                    }
                }

                Stopwatch waitTimer = Stopwatch.StartNew();
                while (waitTimer.ElapsedMilliseconds < 6000)
                {
                    bool anyAlive = false;
                    foreach (Process process in targets)
                    {
                        try
                        {
                            if (!process.HasExited)
                            {
                                anyAlive = true;
                                break;
                            }
                        }
                        catch
                        {
                        }
                    }
                    if (!anyAlive)
                    {
                        break;
                    }
                    System.Threading.Thread.Sleep(200);
                }

                foreach (Process process in targets)
                {
                    process.Dispose();
                }
                targets.Clear();

                bool secondPassSaw;
                targets = CollectVerifiedProcesses(installRoot, processNames, report, out secondPassSaw);
                if (targets.Count == 0 && secondPassSaw && report != null)
                {
                    report("注意：二次检查发现同名进程但无法读取路径，请留意是否存在残留子进程。");
                }
                foreach (Process process in targets)
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            if (report != null)
                            {
                                report("残余进程尚未退出，准备结束：PID=" + process.Id + "，名称=" + process.ProcessName + "。");
                            }
                            process.Kill();
                            process.WaitForExit(8000);
                        }
                        if (!process.HasExited)
                        {
                            throw new TimeoutException("WeGame 没有完全退出。");
                        }
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    catch (Exception ex)
                    {
                        throw new InvalidOperationException("无法自动关闭 WeGame，请手动从系统托盘退出后重试。", ex);
                    }
                }
                if (report != null)
                {
                    report("WeGame 已关闭。");
                }
            }
            finally
            {
                foreach (Process process in targets)
                {
                    process.Dispose();
                }
            }
        }

        public static bool AreBrowserSubprocessesIdle(string executablePath)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                return false;
            }
            string installRoot;
            try
            {
                installRoot = Path.GetDirectoryName(Path.GetFullPath(executablePath));
            }
            catch
            {
                return false;
            }
            if (string.IsNullOrWhiteSpace(installRoot))
            {
                return false;
            }
            string[] browserNames = new string[] { "qbcore_cache_browser", "browser", "tgp_browser" };
            foreach (string name in browserNames)
            {
                Process[] list;
                try
                {
                    list = Process.GetProcessesByName(name);
                }
                catch
                {
                    return false;
                }
                try
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        try
                        {
                            string path = list[i].MainModule == null ? null : list[i].MainModule.FileName;
                            if (path == null || IsUnderDirectory(path, installRoot))
                            {
                                return false;
                            }
                        }
                        catch
                        {
                            return false;
                        }
                    }
                }
                finally
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        list[i].Dispose();
                    }
                }
            }
            return true;
        }

        public static void WaitForFileWritable(string filePath, int timeoutMilliseconds)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                return;
            }
            Stopwatch timer = Stopwatch.StartNew();
            while (timer.ElapsedMilliseconds < timeoutMilliseconds)
            {
                try
                {
                    using (FileStream stream = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    {
                        return;
                    }
                }
                catch (IOException)
                {
                    System.Threading.Thread.Sleep(150);
                }
                catch (UnauthorizedAccessException)
                {
                    return;
                }
            }
        }

        private static List<Process> CollectVerifiedProcesses(string installRoot, string[] processNames, Action<string> report, out bool sawNamedProcess)
        {
            List<Process> targets = new List<Process>();
            sawNamedProcess = false;
            foreach (string processName in processNames)
            {
                foreach (Process process in Process.GetProcessesByName(processName))
                {
                    sawNamedProcess = true;
                    bool keep = false;
                    try
                    {
                        string candidate = process.MainModule == null ? null : process.MainModule.FileName;
                        keep = IsUnderDirectory(candidate, installRoot);
                        if (report != null)
                        {
                            report("进程检查：" + processName + "，PID=" + process.Id + "，路径=" + (candidate ?? "无法读取") + "，属于当前WeGame=" + keep + "。");
                        }
                    }
                    catch (Exception ex)
                    {
                        if (report != null)
                        {
                            report("进程检查失败：" + processName + "，PID=" + process.Id + "，" + ex.GetType().Name + "：" + ex.Message);
                        }
                    }
                    if (keep)
                    {
                        targets.Add(process);
                    }
                    else
                    {
                        process.Dispose();
                    }
                }
            }
            return targets;
        }

        public static void StartVerified(string executablePath, Action<string> report)
        {
            EnsureRuntimeProcessesIdle();
            string expected = NormalizeWeGameExecutable(executablePath, true);
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = expected,
                WorkingDirectory = Path.GetDirectoryName(expected),
                UseShellExecute = true
            };
            Process.Start(startInfo);
            if (report != null)
            {
                report("WeGame 已重新打开。路径=" + expected + "，工作目录=" + startInfo.WorkingDirectory + "。");
            }
        }

        private static string NormalizeWeGameExecutable(string executablePath, bool requireExists)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new InvalidOperationException("没有找到 WeGame 程序位置，无法安全操作。");
            }
            string fullPath = Path.GetFullPath(executablePath);
            if (!string.Equals(Path.GetFileName(fullPath), "wegame.exe", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("检测到的程序不是 wegame.exe，已停止操作。");
            }
            if (requireExists && !File.Exists(fullPath))
            {
                throw new FileNotFoundException("WeGame 程序不存在。", fullPath);
            }
            return fullPath;
        }

        private static bool IsUnderDirectory(string candidatePath, string directory)
        {
            if (string.IsNullOrWhiteSpace(candidatePath) || string.IsNullOrWhiteSpace(directory))
            {
                return false;
            }
            string candidate = Path.GetFullPath(candidatePath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(candidate, root, StringComparison.OrdinalIgnoreCase)
                || candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }
    }
}
