using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace WeGameShoutTool
{
    /// <summary>
    /// Zero-dependency startup bootstrapper:
    /// 1. Loads embedded WebView2 managed assemblies via AssemblyResolve.
    /// 2. Extracts native WebView2Loader.dll to LocalAppData when missing alongside the EXE.
    /// 3. Captures all unhandled exceptions, writes a desktop crash report, and shows a native Win32 MessageBox.
    /// Must NOT reference WPF or WebView2 types directly so it always runs even when external DLLs are missing.
    /// </summary>
    internal static class StartupGuard
    {
        private const string NativeLoaderResource = "WeGameShoutTool.native.WebView2Loader.dll";
        private const string CoreDllResource = "WeGameShoutTool.lib.Microsoft.Web.WebView2.Core.dll";
        private const string WpfDllResource = "WeGameShoutTool.lib.Microsoft.Web.WebView2.Wpf.dll";
        private const string SafetyRulesResource = "WeGameShoutTool.data.safety-rules.v1.json";
        private const string TemplatesResource = "WeGameShoutTool.data.templates.v5.json";
        private const string SevenZipExeResource = "WeGameShoutTool.runtime.7z.exe";
        private const string SevenZipDllResource = "WeGameShoutTool.runtime.7z.dll";

        private static readonly object CrashLock = new object();
        private static readonly object ExtractLock = new object();
        private static readonly System.Collections.Generic.Dictionary<string, Assembly> ResolvedAssemblies =
            new System.Collections.Generic.Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);
        private static int crashReported;
        private static bool initialized;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string lpFileName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int MessageBox(IntPtr hWnd, string text, string caption, uint type);

        private const uint MB_OK = 0x00000000;
        private const uint MB_OKCANCEL = 0x00000001;
        private const uint MB_ICONERROR = 0x00000010;
        private const uint MB_TOPMOST = 0x00040000;
        private const int IDOK = 1;

        public static void Initialize()
        {
            if (initialized) return;
            initialized = true;

            // Hook crash handlers BEFORE resolving any external assemblies
            AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

            // Resolve embedded managed DLLs (so a single EXE dropped on Desktop still launches!)
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

            // Ensure native WebView2Loader.dll is discoverable
            EnsureNativeWebView2Loader();

            // Record lightweight breadcrumb for post-mortem diagnosis
            WriteBreadcrumb("StartupGuard initialized");
        }

        public static string EnsureBundledDataFile(string preferredPath, string fallbackDirectory, string fileName)
        {
            if (File.Exists(preferredPath)) return preferredPath;

            string resourceName = null;
            if (string.Equals(fileName, "safety-rules.v1.json", StringComparison.OrdinalIgnoreCase))
            {
                resourceName = SafetyRulesResource;
            }
            else if (string.Equals(fileName, "templates.v5.json", StringComparison.OrdinalIgnoreCase))
            {
                resourceName = TemplatesResource;
            }
            if (resourceName == null) return preferredPath;

            string targetDir = Path.Combine(fallbackDirectory, "data");
            string targetPath = Path.Combine(targetDir, fileName);
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream stream = asm.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return preferredPath;
                    Directory.CreateDirectory(targetDir);
                    byte[] bytes;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        stream.CopyTo(ms);
                        bytes = ms.ToArray();
                    }
                    bool needWrite = !File.Exists(targetPath);
                    if (!needWrite)
                    {
                        long existingLen = new FileInfo(targetPath).Length;
                        if (existingLen != bytes.Length) needWrite = true;
                    }
                    if (needWrite)
                    {
                        File.WriteAllBytes(targetPath, bytes);
                    }
                    return targetPath;
                }
            }
            catch
            {
                return File.Exists(targetPath) ? targetPath : preferredPath;
            }
        }

        public static string GetSafeLocalAppDataRoot()
        {
            try
            {
                string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (!string.IsNullOrWhiteSpace(local))
                {
                    local = local.Trim().Trim('"');
                    if (Path.IsPathRooted(local))
                    {
                        return local;
                    }
                }
            }
            catch
            {
            }
            try
            {
                string tmp = Path.GetTempPath();
                if (!string.IsNullOrWhiteSpace(tmp) && Path.IsPathRooted(tmp))
                {
                    return tmp.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }
            }
            catch
            {
            }
            return AppDomain.CurrentDomain.BaseDirectory;
        }

        public static string ResolveSevenZipExecutable()
        {
            string besideExe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime", "7z.exe");
            string besideDll = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "runtime", "7z.dll");
            if (File.Exists(besideExe) && File.Exists(besideDll))
            {
                return besideExe;
            }

            string targetDir = Path.Combine(
                GetSafeLocalAppDataRoot(),
                "WeGameShoutTool",
                "runtime",
                ToolCompatibility.ToolVersion);
            string targetExe = Path.Combine(targetDir, "7z.exe");
            string targetDll = Path.Combine(targetDir, "7z.dll");
            try
            {
                Directory.CreateDirectory(targetDir);
                ExtractResourceIfNeeded(SevenZipExeResource, targetExe);
                ExtractResourceIfNeeded(SevenZipDllResource, targetDll);
                if (File.Exists(targetExe) && File.Exists(targetDll))
                {
                    return targetExe;
                }
            }
            catch (Exception ex)
            {
                WriteBreadcrumb("ResolveSevenZipExecutable failed: " + ex.Message);
            }
            return besideExe;
        }

        private static void ExtractResourceIfNeeded(string resourceName, string targetPath)
        {
            lock (ExtractLock)
            {
                System.Threading.Mutex mutex = null;
                bool acquired = false;
                try
                {
                    try
                    {
                        bool created;
                        mutex = new System.Threading.Mutex(false, @"Local\WAGAME.Extract." + Path.GetFileName(targetPath), out created);
                        acquired = mutex.WaitOne(4000, false);
                    }
                    catch (System.Threading.AbandonedMutexException) { acquired = true; }
                    catch { }

                    Assembly asm = Assembly.GetExecutingAssembly();
                    using (Stream stream = asm.GetManifestResourceStream(resourceName))
                    {
                        if (stream == null) return;
                        if (File.Exists(targetPath) && new FileInfo(targetPath).Length == stream.Length) return;
                        string tmp = targetPath + "." + Process.GetCurrentProcess().Id + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        try
                        {
                            using (FileStream fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.Read))
                            {
                                stream.CopyTo(fs);
                                fs.Flush(true);
                            }
                            if (File.Exists(targetPath))
                            {
                                try { File.Replace(tmp, targetPath, null, true); }
                                catch
                                {
                                    // Existing file may be in use by another running instance with same content
                                    if (File.Exists(targetPath) && new FileInfo(targetPath).Length == stream.Length) return;
                                    throw;
                                }
                            }
                            else
                            {
                                File.Move(tmp, targetPath);
                            }
                        }
                        finally
                        {
                            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                        }
                    }
                }
                finally
                {
                    if (mutex != null)
                    {
                        if (acquired) { try { mutex.ReleaseMutex(); } catch { } }
                        try { mutex.Dispose(); } catch { }
                    }
                }
            }
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            try
            {
                string simpleName = new AssemblyName(args.Name).Name;
                lock (ResolvedAssemblies)
                {
                    Assembly cached;
                    if (ResolvedAssemblies.TryGetValue(simpleName, out cached)) return cached;
                }

                string resourceName = null;
                string dllFileName = null;
                if (string.Equals(simpleName, "Microsoft.Web.WebView2.Core", StringComparison.OrdinalIgnoreCase))
                {
                    resourceName = CoreDllResource;
                    dllFileName = "Microsoft.Web.WebView2.Core.dll";
                }
                else if (string.Equals(simpleName, "Microsoft.Web.WebView2.Wpf", StringComparison.OrdinalIgnoreCase))
                {
                    resourceName = WpfDllResource;
                    dllFileName = "Microsoft.Web.WebView2.Wpf.dll";
                }
                if (resourceName == null) return null;

                // Ensure native WebView2Loader.dll folder is prepared first so managed DLLs
                // can be extracted into the exact same directory with a valid on-disk Assembly.Location!
                // (Loading Microsoft.Web.WebView2.Core.dll via Assembly.Load(byte[]) leaves Assembly.Location == "",
                // causing CoreWebView2Environment.GetAssemblyLocationDirectory() -> Path.GetDirectoryName("")
                // to throw ArgumentException: "路径的形式不合法。")
                if (string.IsNullOrEmpty(LastNativeLoaderFolder))
                {
                    EnsureNativeWebView2Loader();
                }

                string besidePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, dllFileName);
                if (File.Exists(besidePath))
                {
                    try
                    {
                        Assembly besideLoaded = Assembly.LoadFrom(besidePath);
                        lock (ResolvedAssemblies)
                        {
                            ResolvedAssemblies[simpleName] = besideLoaded;
                        }
                        return besideLoaded;
                    }
                    catch
                    {
                    }
                }

                string[] candidateDirs = BuildNativeCacheDirectories();
                foreach (string dir in candidateDirs)
                {
                    if (string.IsNullOrWhiteSpace(dir)) continue;
                    try
                    {
                        Directory.CreateDirectory(dir);
                        string targetDllPath = Path.Combine(dir, dllFileName);
                        ExtractResourceIfNeeded(resourceName, targetDllPath);
                        // Also ensure WebView2Loader.dll sits right beside Core.dll in this directory
                        string companionLoader = Path.Combine(dir, "WebView2Loader.dll");
                        if (!File.Exists(companionLoader))
                        {
                            ExtractResourceIfNeeded(NativeLoaderResource, companionLoader);
                        }
                        if (File.Exists(targetDllPath))
                        {
                            Assembly diskLoaded = Assembly.LoadFrom(targetDllPath);
                            lock (ResolvedAssemblies)
                            {
                                ResolvedAssemblies[simpleName] = diskLoaded;
                            }
                            return diskLoaded;
                        }
                    }
                    catch (Exception diskEx)
                    {
                        WriteBreadcrumb("Disk LoadFrom fallback for " + dllFileName + " in " + dir + ": " + diskEx.Message);
                    }
                }

                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream stream = asm.GetManifestResourceStream(resourceName))
                {
                    if (stream == null) return null;
                    byte[] raw = new byte[stream.Length];
                    int offset = 0;
                    while (offset < raw.Length)
                    {
                        int read = stream.Read(raw, offset, raw.Length - offset);
                        if (read <= 0) break;
                        offset += read;
                    }
                    Assembly loaded = Assembly.Load(raw);
                    lock (ResolvedAssemblies)
                    {
                        ResolvedAssemblies[simpleName] = loaded;
                    }
                    return loaded;
                }
            }
            catch (Exception ex)
            {
                WriteBreadcrumb("AssemblyResolve failed for " + args.Name + ": " + ex.Message);
                return null;
            }
        }

        private static string[] BuildNativeCacheDirectories()
        {
            System.Collections.Generic.List<string> dirs = new System.Collections.Generic.List<string>(3);
            if (!string.IsNullOrWhiteSpace(LastNativeLoaderFolder))
            {
                dirs.Add(LastNativeLoaderFolder);
            }
            string localDir = Path.Combine(GetSafeLocalAppDataRoot(), "WeGameShoutTool", "native", ToolCompatibility.ToolVersion);
            if (!dirs.Contains(localDir))
            {
                dirs.Add(localDir);
            }
            try
            {
                string tempDir = Path.Combine(Path.GetTempPath(), "WAGAME-Native", ToolCompatibility.ToolVersion);
                if (!dirs.Contains(tempDir))
                {
                    dirs.Add(tempDir);
                }
            }
            catch
            {
            }
            return dirs.ToArray();
        }

        public static void EnsureNativeWebView2LoaderPublic()
        {
            EnsureNativeWebView2Loader();
        }

        public static string LastNativeLoaderStatus { get; private set; }

        public static string LastNativeLoaderFolder { get; private set; }

        private static void EnsureNativeWebView2Loader()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string besideExe = Path.Combine(baseDir, "WebView2Loader.dll");
                string besideCore = Path.Combine(baseDir, "Microsoft.Web.WebView2.Core.dll");
                if (File.Exists(besideExe) && File.Exists(besideCore))
                {
                    SetDllDirectory(baseDir);
                    IntPtr h = LoadLibrary(besideExe);
                    LastNativeLoaderStatus = "beside=" + besideExe + " handle=" + h;
                    if (h != IntPtr.Zero)
                    {
                        LastNativeLoaderFolder = baseDir;
                        return;
                    }
                }

                string[] cacheDirs = new string[]
                {
                    Path.Combine(GetSafeLocalAppDataRoot(), "WeGameShoutTool", "native", ToolCompatibility.ToolVersion),
                    Path.Combine(Path.GetTempPath(), "WAGAME-Native", ToolCompatibility.ToolVersion)
                };

                StringBuilder sb = new StringBuilder();
                foreach (string cacheDir in cacheDirs)
                {
                    try
                    {
                        Directory.CreateDirectory(cacheDir);
                        string target = Path.Combine(cacheDir, "WebView2Loader.dll");
                        ExtractResourceIfNeeded(NativeLoaderResource, target);
                        ExtractResourceIfNeeded(CoreDllResource, Path.Combine(cacheDir, "Microsoft.Web.WebView2.Core.dll"));
                        ExtractResourceIfNeeded(WpfDllResource, Path.Combine(cacheDir, "Microsoft.Web.WebView2.Wpf.dll"));
                        if (!File.Exists(target))
                        {
                            sb.Append(cacheDir).Append(":missing; ");
                            continue;
                        }
                        SetDllDirectory(cacheDir);
                        IntPtr h = LoadLibrary(target);
                        int err = h == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
                        sb.Append(target).Append(":h=").Append(h).Append(",err=").Append(err).Append("; ");
                        if (h != IntPtr.Zero)
                        {
                            LastNativeLoaderFolder = cacheDir;
                            LastNativeLoaderStatus = sb.ToString();
                            return;
                        }
                    }
                    catch (Exception inner)
                    {
                        sb.Append(cacheDir).Append(":ex=").Append(inner.Message).Append("; ");
                    }
                }
                LastNativeLoaderStatus = sb.ToString();
            }
            catch (Exception ex)
            {
                LastNativeLoaderStatus = "outer=" + ex.Message;
                WriteBreadcrumb("EnsureNativeWebView2Loader failed: " + ex.Message);
            }
        }

        public static void WriteBreadcrumb(string message)
        {
            try
            {
                string dir = Path.Combine(
                    GetSafeLocalAppDataRoot(),
                    "WeGameShoutTool");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "startup-trace.log");
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " | PID=" + Process.GetCurrentProcess().Id + " | " + message + Environment.NewLine;
                File.AppendAllText(path, line, Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception ex = e.ExceptionObject as Exception;
            ReportFatalCrash("未捕获运行时异常 (IsTerminating=" + e.IsTerminating + ")", ex ?? new Exception(Convert.ToString(e.ExceptionObject)));
        }

        private static void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            WriteBreadcrumb("UnobservedTaskException: " + e.Exception);
            e.SetObserved();
        }

        public static void ReportFatalCrash(string stage, Exception ex)
        {
            lock (CrashLock)
            {
                if (System.Threading.Interlocked.Exchange(ref crashReported, 1) == 1)
                {
                    return;
                }
            }

            string report = BuildCrashReport(stage, ex);
            string savedPath = TrySaveCrashReport(report);
            WriteBreadcrumb("FATAL CRASH at " + stage + " | report=" + (savedPath ?? "FAILED"));

            string friendlyReason = FriendlyReason(ex);
            StringBuilder msg = new StringBuilder();
            msg.AppendLine("WAGAME 喊话自定义工具启动或运行遇到异常。");
            msg.AppendLine();
            msg.AppendLine("可能原因：" + friendlyReason);
            msg.AppendLine("出错阶段：" + stage);
            msg.AppendLine();
            if (!string.IsNullOrEmpty(savedPath))
            {
                msg.AppendLine("已自动生成报错日志：");
                msg.AppendLine(savedPath);
                msg.AppendLine();
                msg.AppendLine("请把该日志发给作者定位。点击“确定”可打开日志所在位置。");
            }
            else
            {
                msg.AppendLine("错误详情：" + (ex == null ? "未知" : ex.Message));
            }

            try
            {
                int res = MessageBox(IntPtr.Zero, msg.ToString(), "WAGAME 喊话自定义工具 - 启动报错", (string.IsNullOrEmpty(savedPath) ? MB_OK : MB_OKCANCEL) | MB_ICONERROR | MB_TOPMOST);
                if (res == IDOK && !string.IsNullOrEmpty(savedPath) && File.Exists(savedPath))
                {
                    try
                    {
                        Process.Start("explorer.exe", "/select,\"" + savedPath + "\"");
                    }
                    catch
                    {
                    }
                }
            }
            catch
            {
            }
        }

        private static string FriendlyReason(Exception ex)
        {
            if (ex == null) return "未知异常";
            string t = ex.GetType().FullName ?? string.Empty;
            string m = ex.Message ?? string.Empty;
            if (t.Contains("FileNotFoundException") || t.Contains("BadImageFormatException") || m.Contains("WebView2"))
            {
                return "缺少运行依赖组件（如 WebView2 运行时或 DLL），或被杀毒软件误删隔离。";
            }
            if (t.Contains("UnauthorizedAccessException") || m.Contains("Access is denied") || m.Contains("拒绝访问"))
            {
                return "目录写入被拒绝或被安全软件拦截，请尝试放行或换到非系统目录运行。";
            }
            if (t.Contains("TypeInitializationException"))
            {
                return "组件初始化失败，可能缺少 .NET Framework 4.7.2+ 或 WebView2 运行时。";
            }
            return m.Length > 120 ? m.Substring(0, 120) + "…" : m;
        }

        private static string BuildCrashReport(string stage, Exception ex)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("=== WAGAME 喊话自定义工具 崩溃诊断报告 ===");
            sb.AppendLine("时间: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
            sb.AppendLine("版本: V" + ToolCompatibility.ToolVersion);
            sb.AppendLine("阶段: " + stage);
            sb.AppendLine("系统: " + Environment.OSVersion + " | 64位OS=" + Environment.Is64BitOperatingSystem + " | 64位进程=" + Environment.Is64BitProcess);
            sb.AppendLine(".NET CLR: " + Environment.Version);
            sb.AppendLine("程序目录: " + AppDomain.CurrentDomain.BaseDirectory);
            try
            {
                string[] entries = Directory.GetFileSystemEntries(AppDomain.CurrentDomain.BaseDirectory);
                sb.AppendLine("同目录文件数: " + entries.Length);
                int max = Math.Min(25, entries.Length);
                for (int i = 0; i < max; i++)
                {
                    sb.AppendLine("  - " + Path.GetFileName(entries[i]));
                }
            }
            catch (Exception listEx)
            {
                sb.AppendLine("列出同目录失败: " + listEx.Message);
            }
            sb.AppendLine();
            sb.AppendLine("=== 异常详情 ===");
            Exception cur = ex;
            int depth = 0;
            while (cur != null && depth < 6)
            {
                sb.AppendLine("--- 异常层级 " + depth + " ---");
                sb.AppendLine(cur.GetType().FullName + ": " + cur.Message);
                sb.AppendLine(cur.StackTrace ?? "(无堆栈)");
                cur = cur.InnerException;
                depth++;
            }
            return sb.ToString();
        }

        private static string TrySaveCrashReport(string content)
        {
            string fileName = "WAGAME喊话工具-报错日志-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt";
            string[] candidates = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), fileName),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WeGame喊话自定义工具", fileName),
                Path.Combine(Path.GetTempPath(), fileName)
            };
            foreach (string path in candidates)
            {
                try
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllText(path, content, new UTF8Encoding(false));
                    return path;
                }
                catch
                {
                }
            }
            return null;
        }
    }
}
