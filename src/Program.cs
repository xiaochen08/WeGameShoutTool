using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using System.Web;
using System.Windows;
using WeGameShoutTool.Ui;

[assembly: AssemblyTitle("WAGAME 喊话自定义工具")]
[assembly: AssemblyProduct("WAGAME 喊话自定义工具")]
[assembly: AssemblyVersion(WeGameShoutTool.ToolCompatibility.ToolAssemblyVersion)]
[assembly: AssemblyFileVersion(WeGameShoutTool.ToolCompatibility.ToolAssemblyVersion)]

namespace WeGameShoutTool
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            StartupGuard.Initialize();
            try
            {
                RunApplication(args);
            }
            catch (Exception ex)
            {
                StartupGuard.ReportFatalCrash("Main 启动入口", ex);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunApplication(string[] args)
        {
            StartupGuard.WriteBreadcrumb("Entering RunApplication");
            DesktopIntegration.ApplyProcessAppUserModelId();
            AppleWindowChromeHelper.EnablePerMonitorDpi();

            // 1. Registry Version Authority check:
            //    If a newer version was registered in HKCU\Software\WeGameShoutTool:
            //    - File exists  -> launch newest version and exit this legacy copy.
            //    - File deleted -> prompt "当前版本已过时，请尽量更新".
            LegacyLaunchDecision legacyDecision = VersionAuthority.CheckRegistryBeforeStart(args);
            if (legacyDecision == LegacyLaunchDecision.RedirectedToLatest || legacyDecision == LegacyLaunchDecision.Exit)
            {
                StartupGuard.WriteBreadcrumb("VersionAuthority stopped legacy launch: " + legacyDecision);
                return;
            }

            bool shouldExit;
            using (SingleInstanceGuard guard = SingleInstanceGuard.TryAcquireOrHandleConflict(args, out shouldExit))
            {
                if (shouldExit)
                {
                    StartupGuard.WriteBreadcrumb("SingleInstanceGuard requested exit");
                    return;
                }

                // 2. Register current app as latest authority ONLY if >= registry version (never downgrade).
                bool upgradedFromReg;
                string prevRegVer;
                bool isAuthority = VersionAuthority.RegisterIfLatestOrEqual(out upgradedFromReg, out prevRegVer);
                if (upgradedFromReg && string.IsNullOrEmpty(VersionAuthority.PendingUpgradeNotice))
                {
                    VersionAuthority.PendingUpgradeNotice = "已升级至 V" + ToolCompatibility.ToolVersion
                        + "（旧记录 V" + prevRegVer + "），已设为默认主版本。";
                }

                if (isAuthority)
                {
                    bool desktopCreated, startMenuCreated;
                    string shortcutError;
                    DesktopIntegration.EnsureShortcuts(upgradedFromReg, out desktopCreated, out startMenuCreated, out shortcutError);
                }

                Application app = new Application();
                // Use OnExplicitShutdown while running any pre-launch bootstrap dialog,
                // otherwise WPF treats the first closed dialog as MainWindow and shuts down
                // the Application (causing "Application 无法多次运行" when starting the real window).
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                app.SessionEnding += delegate
                {
                    DesktopIntegration.IsSessionEnding = true;
                };
                app.DispatcherUnhandledException += delegate(object sender, System.Windows.Threading.DispatcherUnhandledExceptionEventArgs e)
                {
                    e.Handled = true;
                    StartupGuard.ReportFatalCrash("UI 线程未捕获异常", e.Exception);
                    try { app.Shutdown(1); } catch { }
                };

                string webView2Version;
                string browserFolder;
                if (!WebView2Bootstrap.EnsureRuntimeOrOfferInstall(out webView2Version, out browserFolder))
                {
                    StartupGuard.WriteBreadcrumb("WebView2 runtime unavailable or setup cancelled; exiting without legacy UI fallback");
                    try { app.Shutdown(0); } catch { }
                    return;
                }

                StartupGuard.WriteBreadcrumb("Launching WebView2ShoutWindow (runtime=" + webView2Version + ", folder=" + (browserFolder ?? "auto") + ")");
                Window mainWindow = new WebView2ShoutWindow(browserFolder);
                app.MainWindow = mainWindow;
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                app.Run(mainWindow);
            }
        }
    }

    internal sealed class PhraseServer
    {
        public static readonly TimeSpan PageHeartbeatTimeout = TimeSpan.FromMilliseconds(Patcher.PageHeartbeatTimeoutMilliseconds);
        public static readonly TimeSpan SyncOperationTimeout = TimeSpan.FromMilliseconds(Patcher.PageOperationTimeoutMilliseconds);
        private const string DefaultAllowedOrigin = "https://wegame.gtimg.com";
        private const string DefaultAllowedHeaders = "Content-Type, Cache-Control, Pragma, X-Requested-With, Access-Control-Request-Private-Network";
        private const int MaxRequestLineLength = 8192;
        private const int MaxHeaderLines = 64;
        private const int MaxHeaderBytes = 16384;

        private readonly int port;
        private readonly Func<SyncPayload> payloadProvider;
        private readonly Func<DateTime> utcNow;
        private readonly string serverSessionId = Guid.NewGuid().ToString("N");
        private readonly SyncCoordinator syncCoordinator;
        private readonly object stateLock = new object();
        private readonly object startStopLock = new object();
        private readonly object syncFenceLock = new object();
        private const int MaxConcurrentClients = 32;
        private readonly SemaphoreSlim connectionLimiter = new SemaphoreSlim(MaxConcurrentClients, MaxConcurrentClients);
        private readonly string syncFencePath;

        private TcpListener listener;
        private Thread thread;
        private volatile bool running;
        private volatile bool protectionPaused;
        private int phraseRequestCount;
        private int lastSyncResultCode = int.MinValue;
        private int lastVerifiedSyncResultCode = int.MinValue;
        private int lastPagePureMode = -1;
        private int lastPageAnnounceEnabled = -1;
        private string lastSyncResultStage;
        private string lastVerifiedSyncResultStage;
        private long lastSyncResultUtcTicks;
        private long lastVerifiedSyncResultUtcTicks;
        private long lastVerifiedContentVersion;
        private string lastVerifiedContentHash;
        private DateTime lastPageHeartbeatUtc = DateTime.MinValue;
        private string lastPageId;
        private string lastPageSessionId;
        private string activePageId;
        private string lastVerifiedOperationId;
        private SyncFenceRecord previousProcessFence;
        private string syncFenceLoadError;
        private bool syncFenceStoreBlocked;
        private readonly bool autoExpiredStaleFenceOnLoad;

        public PhraseServer(int port, Func<string> jsonProvider)
            : this(port, delegate
            {
                string json = jsonProvider == null ? null : jsonProvider();
                return new SyncPayload(json, null);
            })
        {
        }

        public PhraseServer(int port, Func<SyncPayload> payloadProvider)
            : this(port, payloadProvider, null)
        {
        }

        internal PhraseServer(int port, Func<SyncPayload> payloadProvider, Func<DateTime> utcNow)
            : this(port, payloadProvider, utcNow, null)
        {
        }

        internal PhraseServer(int port, Func<SyncPayload> payloadProvider, Func<DateTime> utcNow, string syncFencePath)
        {
            this.port = port;
            this.payloadProvider = payloadProvider;
            this.utcNow = utcNow ?? delegate { return DateTime.UtcNow; };
            this.syncFencePath = syncFencePath;
            syncCoordinator = new SyncCoordinator(SyncOperationTimeout, this.utcNow);
            if (!string.IsNullOrWhiteSpace(syncFencePath))
            {
                bool expired;
                if (!SyncFenceStore.TryLoadActiveOrExpireStale(
                    syncFencePath,
                    this.utcNow(),
                    SyncFenceStore.DefaultCrossSessionLease,
                    out previousProcessFence,
                    out expired,
                    out syncFenceLoadError))
                {
                    syncFenceLoadError = string.IsNullOrWhiteSpace(syncFenceLoadError) ? "同步在途记录无法验证。" : syncFenceLoadError;
                }
                autoExpiredStaleFenceOnLoad = expired;
            }
        }

        public Action<string> DiagnosticSink { get; set; }

        public bool AutoExpiredStaleFenceOnLoad
        {
            get { return autoExpiredStaleFenceOnLoad; }
        }

        public bool IsRunning
        {
            get { return running; }
        }

        public string SessionId
        {
            get { return serverSessionId; }
        }

        public bool ProtectionPaused
        {
            get { return protectionPaused; }
        }

        public int PhraseRequestCount
        {
            get { return Interlocked.CompareExchange(ref phraseRequestCount, 0, 0); }
        }

        public int LastSyncResultCode
        {
            get { return Interlocked.CompareExchange(ref lastSyncResultCode, 0, 0); }
        }

        public int LastVerifiedSyncResultCode
        {
            get { return Interlocked.CompareExchange(ref lastVerifiedSyncResultCode, 0, 0); }
        }

        public int LastPagePureMode
        {
            get { return Interlocked.CompareExchange(ref lastPagePureMode, 0, 0); }
        }

        public int LastPageAnnounceEnabled
        {
            get { return Interlocked.CompareExchange(ref lastPageAnnounceEnabled, 0, 0); }
        }

        public string LastSyncResultStage
        {
            get { lock (stateLock) { return lastSyncResultStage; } }
        }

        public string LastVerifiedSyncResultStage
        {
            get { lock (stateLock) { return lastVerifiedSyncResultStage; } }
        }

        public bool HasUnknownSyncResult
        {
            get
            {
                SyncOperation active = syncCoordinator.Active;
                if (active != null && active.TimedOut)
                {
                    return true;
                }
                lock (syncFenceLock)
                {
                    return previousProcessFence != null || syncFenceLoadError != null || syncFenceStoreBlocked;
                }
            }
        }

        public TimeSpan TimeSinceLastPageHeartbeat
        {
            get
            {
                lock (stateLock)
                {
                    if (lastPageHeartbeatUtc == DateTime.MinValue)
                    {
                        return TimeSpan.MaxValue;
                    }
                    DateTime now = utcNow();
                    return now > lastPageHeartbeatUtc ? (now - lastPageHeartbeatUtc) : TimeSpan.Zero;
                }
            }
        }

        public bool ClearFenceOnConfirmedBrowserSubprocessExit(bool browserSubprocessesIdle, out string error)
        {
            TimeSpan silence = TimeSinceLastPageHeartbeat;
            if (!browserSubprocessesIdle && silence < TimeSpan.FromSeconds(45))
            {
                error = "辅助设置浏览器子进程仍在运行且心跳未超时，暂不自动解除同步栅栏。";
                return false;
            }
            return ClearFenceOnVerifiedWeGameExit(out error);
        }

        public string PendingSyncStage
        {
            get
            {
                SyncOperation active = syncCoordinator.Active;
                if (active != null)
                {
                    return active.Stage;
                }
                lock (syncFenceLock)
                {
                    return previousProcessFence == null ? (syncFenceLoadError == null && !syncFenceStoreBlocked ? null : "unknown") : previousProcessFence.Stage;
                }
            }
        }

        public DateTime LastSyncResultUtc
        {
            get { return ReadUtcTicks(lastSyncResultUtcTicks); }
        }

        public DateTime LastVerifiedSyncResultUtc
        {
            get { return ReadUtcTicks(lastVerifiedSyncResultUtcTicks); }
        }

        public long LastVerifiedContentVersion
        {
            get { return Interlocked.Read(ref lastVerifiedContentVersion); }
        }

        public string LastVerifiedOperationId
        {
            get { lock (stateLock) { return lastVerifiedOperationId; } }
        }

        public DateTime LastPageHeartbeatUtc
        {
            get { lock (stateLock) { return lastPageHeartbeatUtc; } }
        }

        public string LastPageId
        {
            get { lock (stateLock) { return lastPageId; } }
        }

        public void SetPageHeartbeatForTesting(DateTime value)
        {
            lock (stateLock)
            {
                lastPageHeartbeatUtc = value;
            }
        }

        public bool IsPageConnected
        {
            get
            {
                DateTime heartbeat = LastPageHeartbeatUtc;
                return running && heartbeat != DateTime.MinValue && DateTime.UtcNow - heartbeat <= PageHeartbeatTimeout;
            }
        }

        public string LastVerifiedContentHash
        {
            get { lock (stateLock) { return lastVerifiedContentHash; } }
        }

        public void SetProtectionPaused(bool paused)
        {
            protectionPaused = paused;
            if (paused)
            {
                ResetSyncResult();
            }
        }

        public void ResetSyncResult()
        {
            Interlocked.Exchange(ref lastSyncResultCode, int.MinValue);
            Interlocked.Exchange(ref lastVerifiedSyncResultCode, int.MinValue);
            Interlocked.Exchange(ref lastSyncResultUtcTicks, 0L);
            Interlocked.Exchange(ref lastVerifiedSyncResultUtcTicks, 0L);
            Interlocked.Exchange(ref lastVerifiedContentVersion, 0L);
            Interlocked.Exchange(ref lastPagePureMode, -1);
            Interlocked.Exchange(ref lastPageAnnounceEnabled, -1);
            lock (stateLock)
            {
                lastSyncResultStage = null;
                lastVerifiedSyncResultStage = null;
                lastVerifiedOperationId = null;
                lastVerifiedContentHash = null;
                activePageId = null;
            }
            syncCoordinator.Invalidate();
        }

        public bool ClearFenceOnVerifiedWeGameExit(out string error)
        {
            error = null;
            bool hadUnresolved;
            lock (syncFenceLock)
            {
                hadUnresolved = syncCoordinator.Active != null
                    || previousProcessFence != null
                    || syncFenceLoadError != null
                    || syncFenceStoreBlocked;
                if (!hadUnresolved)
                {
                    return false;
                }
                PhrasePersistenceResult cleared = SyncFenceStore.Clear(syncFencePath);
                if (!cleared.Succeeded)
                {
                    syncFenceStoreBlocked = true;
                    error = "WeGame 已退出，但本地同步在途标记清除失败：" + (cleared.Error ?? "未知错误");
                    LogDiagnostic(error);
                    return false;
                }
                syncCoordinator.ResolveAfterConfirmedSessionRebuild();
                previousProcessFence = null;
                syncFenceLoadError = null;
                syncFenceStoreBlocked = false;
            }

            ResetSyncResult();
            lock (stateLock)
            {
                lastPageHeartbeatUtc = DateTime.MinValue;
                lastPageId = null;
                lastPageSessionId = null;
                activePageId = null;
            }
            LogDiagnostic("已确认 WeGame 进程退出，自动释放未决同步写入栅栏。");
            return true;
        }

        public bool ResolveAfterConfirmedSessionRebuild(bool userConfirmed, out string error)
        {
            error = null;
            if (!userConfirmed)
            {
                error = "需要先确认 WeGame 已完全退出并重新启动。";
                return false;
            }
            if (!protectionPaused)
            {
                error = "请先暂停自动恢复，再解除旧同步请求。";
                return false;
            }

            lock (syncFenceLock)
            {
                bool hasUnresolvedRequest = syncCoordinator.Active != null
                    || previousProcessFence != null
                    || syncFenceLoadError != null
                    || syncFenceStoreBlocked;
                if (!hasUnresolvedRequest)
                {
                    error = "当前没有待解除的同步请求。";
                    return false;
                }

                PhrasePersistenceResult cleared = SyncFenceStore.Clear(syncFencePath);
                if (!cleared.Succeeded)
                {
                    syncFenceStoreBlocked = true;
                    error = "本地同步在途记录清除失败，新写入仍被阻止：" + (cleared.Error ?? "未知保存错误");
                    LogDiagnostic(error);
                    return false;
                }

                syncCoordinator.ResolveAfterConfirmedSessionRebuild();
                previousProcessFence = null;
                syncFenceLoadError = null;
                syncFenceStoreBlocked = false;
            }

            ResetSyncResult();
            lock (stateLock)
            {
                lastPageHeartbeatUtc = DateTime.MinValue;
                lastPageId = null;
                lastPageSessionId = null;
                activePageId = null;
            }
            LogDiagnostic("用户确认 WeGame 已完全退出并重新启动；旧同步请求栅栏已解除，但不作为内容保存或核对成功。 ");
            return true;
        }

        public void Start()
        {
            lock (startStopLock)
            {
                if (running)
                {
                    return;
                }
                TcpListener next = new TcpListener(IPAddress.Loopback, port);
                try
                {
                    next.Start();
                }
                catch (SocketException ex)
                {
                    next.Stop();
                    throw new InvalidOperationException("本地同步端口 " + port + " 已被占用，可能是工具重复启动或旧进程尚未退出。请关闭重复工具后重试。", ex);
                }
                listener = next;
                running = true;
                thread = new Thread(ListenLoop);
                thread.IsBackground = true;
                thread.Name = "WeGameShoutLocalServer";
                thread.Start();
            }
        }

        public void Stop()
        {
            lock (startStopLock)
            {
                running = false;
                TcpListener current = listener;
                listener = null;
                if (current != null)
                {
                    current.Stop();
                }
                Thread currentThread = thread;
                thread = null;
                if (currentThread != null && currentThread != Thread.CurrentThread)
                {
                    currentThread.Join(2000);
                }
                ResetSyncResult();
                lock (stateLock)
                {
                    lastPageHeartbeatUtc = DateTime.MinValue;
                    lastPageId = null;
                    lastPageSessionId = null;
                    activePageId = null;
                }
            }
        }

        private void ListenLoop()
        {
            while (running)
            {
                try
                {
                    TcpListener current = listener;
                    if (current == null)
                    {
                        return;
                    }
                    TcpClient client = current.AcceptTcpClient();
                    if (!connectionLimiter.Wait(0))
                    {
                        try { client.Dispose(); } catch { }
                        continue;
                    }
                    TcpClient accepted = client;
                    ThreadPool.QueueUserWorkItem(delegate { SafeHandleClient(accepted); });
                }
                catch (SocketException ex)
                {
                    if (running)
                    {
                        LogDiagnostic("本地同步监听异常：" + ex.Message);
                        Thread.Sleep(100);
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
                catch (InvalidOperationException)
                {
                    return;
                }
            }
        }

        private void SafeHandleClient(TcpClient client)
        {
            try
            {
                HandleClient(client);
            }
            catch (Exception ex)
            {
                LogDiagnostic("单个同步请求处理失败：" + ex.GetType().Name + "：" + ex.Message);
                try
                {
                    client.Dispose();
                }
                catch
                {
                }
            }
            finally
            {
                try { connectionLimiter.Release(); } catch { }
            }
        }

        private static string ReadBoundedAsciiLine(NetworkStream stream, int maxBytes, out bool tooLong)
        {
            tooLong = false;
            List<byte> buf = new List<byte>(128);
            int b;
            while ((b = stream.ReadByte()) != -1)
            {
                if (b == '\n')
                {
                    if (buf.Count > 0 && buf[buf.Count - 1] == '\r') buf.RemoveAt(buf.Count - 1);
                    return Encoding.ASCII.GetString(buf.ToArray());
                }
                if (buf.Count >= maxBytes)
                {
                    tooLong = true;
                    return null;
                }
                buf.Add((byte)b);
            }
            if (buf.Count == 0) return null;
            if (buf.Count > 0 && buf[buf.Count - 1] == '\r') buf.RemoveAt(buf.Count - 1);
            return Encoding.ASCII.GetString(buf.ToArray());
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                client.ReceiveTimeout = 2500;
                client.SendTimeout = 2500;
                using (NetworkStream stream = client.GetStream())
                {
                    bool lineTooLong;
                    string requestLine = ReadBoundedAsciiLine(stream, MaxRequestLineLength, out lineTooLong);
                    if (lineTooLong || string.IsNullOrWhiteSpace(requestLine))
                    {
                        WriteResponse(stream, lineTooLong ? "414 URI Too Long" : "400 Bad Request", "invalid request", "text/plain; charset=utf-8", DefaultAllowedOrigin, DefaultAllowedHeaders);
                        return;
                    }

                    int headerBytes = requestLine.Length;
                    int headerLines = 0;
                    string hostHeader = null;
                    string originHeader = null;
                    string requestedHeaders = null;
                    string line;
                    while ((line = ReadBoundedAsciiLine(stream, MaxHeaderBytes, out lineTooLong)) != null && line.Length > 0)
                    {
                        if (lineTooLong)
                        {
                            WriteResponse(stream, "431 Request Header Fields Too Large", "headers too large", "text/plain; charset=utf-8", DefaultAllowedOrigin, DefaultAllowedHeaders);
                            return;
                        }
                        headerLines++;
                        headerBytes += line.Length;
                        if (headerLines > MaxHeaderLines || headerBytes > MaxHeaderBytes)
                        {
                            WriteResponse(stream, "431 Request Header Fields Too Large", "headers too large", "text/plain; charset=utf-8", DefaultAllowedOrigin, DefaultAllowedHeaders);
                            return;
                        }
                        int colon = line.IndexOf(':');
                        if (colon > 0)
                        {
                            string headerName = line.Substring(0, colon).Trim();
                            string headerValue = line.Substring(colon + 1).Trim();
                            if (string.Equals(headerName, "Host", StringComparison.OrdinalIgnoreCase))
                            {
                                hostHeader = headerValue;
                            }
                            else if (string.Equals(headerName, "Origin", StringComparison.OrdinalIgnoreCase))
                            {
                                originHeader = headerValue;
                            }
                            else if (string.Equals(headerName, "Access-Control-Request-Headers", StringComparison.OrdinalIgnoreCase))
                            {
                                requestedHeaders = headerValue;
                            }
                        }
                    }
                    if (lineTooLong)
                    {
                        WriteResponse(stream, "431 Request Header Fields Too Large", "headers too large", "text/plain; charset=utf-8", DefaultAllowedOrigin, DefaultAllowedHeaders);
                        return;
                    }

                    if (!IsAllowedLoopbackHost(hostHeader))
                    {
                        LogDiagnostic("[拦截] 拒绝非本机 Host 请求：" + SanitizeForLog(hostHeader, 80));
                        WriteResponse(stream, "403 Forbidden", "forbidden host", "text/plain; charset=utf-8", DefaultAllowedOrigin, DefaultAllowedHeaders);
                        return;
                    }

                    string allowedOrigin;
                    if (!TryResolveAllowedOrigin(originHeader, out allowedOrigin))
                    {
                        LogDiagnostic("[拦截] 拒绝未授权 Origin 请求：" + SanitizeForLog(originHeader, 120));
                        WriteResponse(stream, "403 Forbidden", "forbidden origin", "text/plain; charset=utf-8", DefaultAllowedOrigin, DefaultAllowedHeaders);
                        return;
                    }
                    string allowedHeaders = BuildAllowedHeaders(requestedHeaders);

                    string target = GetRequestTarget(requestLine);
                    string path;
                    NameValueCollection query;
                    ParseRequestTarget(target, out path, out query);
                    if (requestLine.StartsWith("OPTIONS ", StringComparison.OrdinalIgnoreCase))
                    {
                        LogDiagnostic("[拉取] 收到 CORS 预检 OPTIONS " + SanitizeForLog(path ?? "/", 80) + " | Origin=" + SanitizeForLog(originHeader, 100) + " | Allow=" + allowedOrigin + " → 204");
                        WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }
                    if (string.Equals(path, "/sync-result", StringComparison.OrdinalIgnoreCase))
                    {
                        HandleSyncResult(stream, query, allowedOrigin, allowedHeaders);
                        return;
                    }
                    if (!string.Equals(path, "/phrases", StringComparison.OrdinalIgnoreCase))
                    {
                        LogDiagnostic("[拦截] 未知请求路径：" + SanitizeForLog(requestLine, 120) + " | Origin=" + SanitizeForLog(originHeader, 100) + " → 404");
                        WriteResponse(stream, "404 Not Found", "not found", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }

                    string reqPageId = SanitizeForLog(query["page"] ?? "legacy", 48);
                    string reqOrigin = SanitizeForLog(originHeader ?? "无Origin", 100);
                    if (protectionPaused)
                    {
                        int pausedReqNo = Interlocked.Increment(ref phraseRequestCount);
                        LogDiagnostic("[拦截] 拉取 #" + pausedReqNo + " 被拒 (423 Locked)：当前已暂停自动恢复，未向页面下发方案 | page=" + reqPageId + " | Origin=" + reqOrigin);
                        WriteResponse(stream, "423 Locked", "protection paused", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }
                    string fenceBlockReason;
                    if (IsPersistentSyncFenceBlocked(out fenceBlockReason))
                    {
                        int blockedReqNo = Interlocked.Increment(ref phraseRequestCount);
                        LogDiagnostic("[拦截] 拉取 #" + blockedReqNo + " 被拒 (409 Conflict)：" + fenceBlockReason + " | page=" + reqPageId);
                        WriteResponse(stream, "409 Conflict", fenceBlockReason, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }

                    SyncPayload payload = payloadProvider == null ? null : payloadProvider();
                    if (payload == null || string.IsNullOrWhiteSpace(payload.Json))
                    {
                        int emptyReqNo = Interlocked.Increment(ref phraseRequestCount);
                        LogDiagnostic("[拦截] 拉取 #" + emptyReqNo + " 返回 503：尚未确认受保护方案（请先点击①保存并同步） | page=" + reqPageId + " | Origin=" + reqOrigin);
                        WriteResponse(stream, "503 Service Unavailable", "phrases not configured", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }

                    string clientKnownHash = query["h"];
                    if (!string.IsNullOrWhiteSpace(clientKnownHash)
                        && payload.Snapshot != null
                        && !string.IsNullOrWhiteSpace(payload.Snapshot.ContentHash)
                        && string.Equals(clientKnownHash.Trim(), payload.Snapshot.ContentHash, StringComparison.OrdinalIgnoreCase)
                        && syncCoordinator.Active == null)
                    {
                        lock (stateLock)
                        {
                            activePageId = reqPageId;
                            lastPageHeartbeatUtc = DateTime.UtcNow;
                            lastPageId = reqPageId;
                            lastPageSessionId = serverSessionId;
                        }
                        UpdateLocalSwitchDiagnostics(query);
                        WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }

                    int reqNo = Interlocked.Increment(ref phraseRequestCount);
                    string pageId = reqPageId;
                    if (payload.Snapshot == null)
                    {
                        lock (stateLock)
                        {
                            lastPageHeartbeatUtc = DateTime.UtcNow;
                            lastPageId = pageId;
                            lastPageSessionId = serverSessionId;
                        }
                        LogDiagnostic("[拉取] #" + reqNo + " → 200 OK（兼容快照模式） | page=" + pageId + " | Origin=" + reqOrigin + " | 字节=" + payload.Json.Length);
                        WriteResponse(stream, "200 OK", payload.Json, "application/json; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }
                    lock (stateLock)
                    {
                        if (!string.Equals(activePageId, pageId, StringComparison.Ordinal))
                        {
                            string previousPage = activePageId;
                            if (previousPage != null && !syncCoordinator.ResolveAfterPageCycle(serverSessionId, previousPage))
                            {
                                LogDiagnostic("[拦截] 拉取 #" + reqNo + " 返回 409：旧页面(" + previousPage + ")同步操作仍在途，暂拒新页面(" + pageId + ")切入。");
                                WriteResponse(stream, "409 Conflict", "previous page operation is still pending", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                                return;
                            }
                            activePageId = pageId;
                            LogDiagnostic("[调用] 页面实例切换：旧=" + (previousPage ?? "无") + " → 新=" + pageId + "（旧页面回执将自动失效）。");
                        }
                    }
                    SyncOperation operation = syncCoordinator.Begin(payload.Snapshot, serverSessionId, pageId);
                    if (operation == null)
                    {
                        SyncOperation pending = syncCoordinator.Active;
                        if (pending != null
                            && string.Equals(pending.SessionId, serverSessionId, StringComparison.Ordinal)
                            && string.Equals(pending.PageId, pageId, StringComparison.Ordinal))
                        {
                            lock (stateLock)
                            {
                                if (string.Equals(activePageId, pageId, StringComparison.Ordinal))
                                {
                                    lastPageHeartbeatUtc = DateTime.UtcNow;
                                    lastPageId = pageId;
                                    lastPageSessionId = serverSessionId;
                                }
                            }
                        }
                        string body = pending != null && pending.TimedOut
                            ? "previous sync result is unknown; wait for the current page cycle"
                            : "previous sync result is still pending";
                        LogDiagnostic("[拦截] 拉取 #" + reqNo + " 返回 409：" + body + " | page=" + pageId + (pending != null ? " | 在途op=" + ShortId(pending.OperationId) + " 阶段=" + pending.Stage : string.Empty));
                        WriteResponse(stream, "409 Conflict", body, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }
                    PhrasePersistenceResult fenceSaved = PersistSyncFence(operation);
                    if (!fenceSaved.Succeeded)
                    {
                        syncCoordinator.AbandonUnsent(operation);
                        LogDiagnostic("[拦截] 拉取 #" + reqNo + " 返回 503：无法保存同步在途标记，已阻止下发：" + (fenceSaved.Error ?? "未知保存错误"));
                        WriteResponse(stream, "503 Service Unavailable", "sync fence persistence failed", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return;
                    }
                    lock (stateLock)
                    {
                        lastPageHeartbeatUtc = DateTime.UtcNow;
                        lastPageId = pageId;
                        lastPageSessionId = serverSessionId;
                    }
                    string resultUrl = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture)
                        + "/sync-result?operation=" + Uri.EscapeDataString(operation.OperationId)
                        + "&session=" + Uri.EscapeDataString(serverSessionId)
                        + "&page=" + Uri.EscapeDataString(pageId)
                        + "&version=" + operation.Snapshot.ContentVersion.ToString(CultureInfo.InvariantCulture)
                        + "&hash=" + Uri.EscapeDataString(operation.Snapshot.ContentHash)
                        + "&code=";
                    string protocolJson = payload.BuildProtocolJson(operation.OperationId, serverSessionId, pageId, resultUrl);
                    LogDiagnostic("[拉取] #" + reqNo + " → 200 OK 已下发方案 V" + operation.Snapshot.ContentVersion
                        + "（摘要 " + ShortId(operation.Snapshot.ContentHash, 12) + "）"
                        + " | op=" + ShortId(operation.OperationId)
                        + " | page=" + pageId
                        + " | Origin=" + reqOrigin
                        + " | 字节=" + protocolJson.Length);
                    WriteResponse(stream, "200 OK", protocolJson, "application/json; charset=utf-8", allowedOrigin, allowedHeaders);
                }
            }
        }

        private void HandleSyncResult(NetworkStream stream, NameValueCollection query, string allowedOrigin, string allowedHeaders)
        {
            int code;
            if (query == null || !int.TryParse(query["code"], NumberStyles.Integer, CultureInfo.InvariantCulture, out code))
            {
                WriteResponse(stream, "400 Bad Request", "invalid sync result", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                return;
            }
            DateTime now = utcNow();
            string stage = NormalizeSyncStage(query["stage"]);
            bool timeoutNotice = string.Equals(query["timeout"], "1", StringComparison.Ordinal);
            bool lateTerminal = string.Equals(query["late"], "1", StringComparison.Ordinal);
            string operationId = query["operation"];
            string sessionId = query["session"];
            string pageId = query["page"];
            long contentVersion;
            bool hasVersion = long.TryParse(query["version"], NumberStyles.Integer, CultureInfo.InvariantCulture, out contentVersion);
            string contentHash = query["hash"] ?? string.Empty;
            if (TryHandlePreviousProcessReceipt(stream, operationId, sessionId, pageId, hasVersion, contentVersion,
                contentHash, code, stage, timeoutNotice, allowedOrigin, allowedHeaders))
            {
                return;
            }
            SyncOperation active = syncCoordinator.Active;
            if (string.IsNullOrWhiteSpace(operationId) || string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(pageId) || !hasVersion || active == null)
            {
                // Preserve legacy unbound diagnostic code recording when no operationId was supplied,
                // while rejecting bound/stale receipts from mutating lastSyncResultCode.
                if (string.IsNullOrWhiteSpace(operationId) && !timeoutNotice)
                {
                    Interlocked.Exchange(ref lastSyncResultCode, code);
                    Interlocked.Exchange(ref lastSyncResultUtcTicks, now.Ticks);
                    lock (stateLock) { lastSyncResultStage = stage; }
                }
                LogDiagnostic("[拦截] 收到未关联的回执：op=" + ShortId(operationId) + " | page=" + (pageId ?? "空") + " | 阶段=" + stage + " | 码=" + code + "（active=" + (active == null ? "无" : ShortId(active.OperationId)) + "），未计入核对。");
                WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                return;
            }
            string mismatchReason = null;
            if (!string.Equals(active.OperationId, operationId, StringComparison.Ordinal)) mismatchReason = "operationId不匹配";
            else if (!string.Equals(active.SessionId, sessionId, StringComparison.Ordinal)) mismatchReason = "sessionId不匹配";
            else if (!string.Equals(active.PageId, pageId, StringComparison.Ordinal)) mismatchReason = "pageId不匹配";
            else if (active.Snapshot.ContentVersion != contentVersion) mismatchReason = "版本不一致(期望V" + active.Snapshot.ContentVersion + "/收到V" + contentVersion + ")";
            else if (!string.Equals(active.Snapshot.ContentHash, contentHash, StringComparison.Ordinal)) mismatchReason = "摘要不一致";
            if (mismatchReason != null)
            {
                LogDiagnostic("[拦截] 收到过期/不匹配回执（" + mismatchReason + "）：op=" + ShortId(operationId) + " | 阶段=" + stage + " | 码=" + code + "，未改变当前操作。");
                WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                return;
            }

            // Record diagnostic result only AFTER receipt passes validation (prevents forged/stale pollution)
            Interlocked.Exchange(ref lastSyncResultCode, code);
            Interlocked.Exchange(ref lastSyncResultUtcTicks, now.Ticks);
            lock (stateLock)
            {
                lastSyncResultStage = stage;
            }

            UpdateLocalSwitchDiagnostics(query);
            string switchInfo = FormatSwitchTelemetry(query);

            if (timeoutNotice)
            {
                if (code != -4)
                {
                    WriteResponse(stream, "400 Bad Request", "invalid timeout result", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                    return;
                }
                syncCoordinator.MarkTimedOut(active, stage);
                PersistTimedOutFence(active);
                LogDiagnostic("[未生效] 同步超时（>" + SyncOperationTimeout.TotalSeconds + "s）：op=" + ShortId(operationId) + " | V" + contentVersion + " | 阶段=" + stage + switchInfo + "，已保留写入栅栏。");
                WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                return;
            }
            if (lateTerminal)
            {
                syncCoordinator.MarkTimedOut(active, stage);
            }
            bool accepted;
            lock (syncFenceLock)
            {
                syncCoordinator.Complete(active, code, code != -1 && code != -4, stage);
                accepted = syncCoordinator.AcceptReceipt(new SyncReceipt(operationId, sessionId, pageId, contentVersion, contentHash, code));
                ClearPersistedSyncFence();
            }
            if (accepted)
            {
                Interlocked.Exchange(ref lastVerifiedSyncResultCode, code);
                Interlocked.Exchange(ref lastVerifiedSyncResultUtcTicks, now.Ticks);
                Interlocked.Exchange(ref lastVerifiedContentVersion, contentVersion);
                lock (stateLock)
                {
                    lastVerifiedOperationId = operationId;
                    lastVerifiedContentHash = contentHash;
                    lastVerifiedSyncResultStage = stage;
                }
                LogDiagnostic("[回执] 已核收 V" + contentVersion + " | op=" + ShortId(operationId) + " | page=" + pageId + " | 阶段=" + stage + " | 码=" + code + "（" + DescribeResultCode(code) + "）" + switchInfo);
            }
            else
            {
                LogDiagnostic("[拦截] 迟到或失效回执未采纳：op=" + ShortId(operationId) + " | 阶段=" + stage + " | 码=" + code + switchInfo);
            }
            WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
        }

        private void UpdateLocalSwitchDiagnostics(NameValueCollection query)
        {
            if (query == null)
            {
                return;
            }
            int pureValue;
            if (int.TryParse(query["pure"], out pureValue) && (pureValue == 0 || pureValue == 1))
            {
                Interlocked.Exchange(ref lastPagePureMode, pureValue);
            }
            int annValue;
            if (int.TryParse(query["ann"], out annValue) && (annValue == 0 || annValue == 1))
            {
                Interlocked.Exchange(ref lastPageAnnounceEnabled, annValue);
            }
        }

        public static bool TryResolveAllowedOriginForTesting(string originHeader, out string allowedOrigin)
        {
            return TryResolveAllowedOrigin(originHeader, out allowedOrigin);
        }

        private static bool TryResolveAllowedOrigin(string originHeader, out string allowedOrigin)
        {
            if (string.IsNullOrWhiteSpace(originHeader))
            {
                allowedOrigin = DefaultAllowedOrigin;
                return true;
            }
            string candidate = originHeader.Trim();
            Uri uri;
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out uri))
            {
                allowedOrigin = DefaultAllowedOrigin;
                return false;
            }
            string host = (uri.Host ?? string.Empty).ToLowerInvariant();
            bool isHttpsWeGame = string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase)
                && (host == "wegame.com.cn"
                    || host.EndsWith(".wegame.com.cn", StringComparison.Ordinal)
                    || host == "gtimg.com"
                    || host.EndsWith(".gtimg.com", StringComparison.Ordinal)
                    || host.EndsWith(".qq.com", StringComparison.Ordinal));
            bool isLocalhost = (string.Equals(uri.Scheme, "http", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
                && (host == "127.0.0.1" || host == "localhost");
            if (!isHttpsWeGame && !isLocalhost)
            {
                allowedOrigin = DefaultAllowedOrigin;
                return false;
            }
            allowedOrigin = uri.GetLeftPart(UriPartial.Authority);
            return true;
        }

        private static bool IsAllowedLoopbackHost(string hostHeader)
        {
            if (string.IsNullOrWhiteSpace(hostHeader))
            {
                return true;
            }
            string trimmed = hostHeader.Trim();
            string hostOnly = trimmed;
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                int close = trimmed.IndexOf(']');
                hostOnly = close > 0 ? trimmed.Substring(0, close + 1) : trimmed;
            }
            else
            {
                int colon = trimmed.IndexOf(':');
                if (colon > 0)
                {
                    hostOnly = trimmed.Substring(0, colon);
                }
            }
            return string.Equals(hostOnly, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(hostOnly, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(hostOnly, "[::1]", StringComparison.OrdinalIgnoreCase);
        }

        private static string BuildAllowedHeaders(string requestedHeaders)
        {
            if (string.IsNullOrWhiteSpace(requestedHeaders))
            {
                return DefaultAllowedHeaders;
            }
            StringBuilder clean = new StringBuilder();
            foreach (char c in requestedHeaders)
            {
                if (c == '\r' || c == '\n')
                {
                    continue;
                }
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                    || c == '-' || c == '_' || c == ',' || c == ' ')
                {
                    clean.Append(c);
                }
            }
            string extra = clean.ToString().Trim();
            return extra.Length == 0 ? DefaultAllowedHeaders : DefaultAllowedHeaders + ", " + extra;
        }

        private static string NormalizeSyncStage(string value)
        {
            switch (value)
            {
                case "query":
                case "login":
                case "read":
                case "decode":
                case "save":
                case "readback":
                case "compare":
                case "verified":
                    return value;
                default:
                    return "unknown";
            }
        }

        private PhrasePersistenceResult PersistSyncFence(SyncOperation operation)
        {
            if (string.IsNullOrWhiteSpace(syncFencePath))
            {
                return PhrasePersistenceResult.Success(syncFencePath, 0);
            }
            lock (syncFenceLock)
            {
                PhrasePersistenceResult saved = SyncFenceStore.Save(syncFencePath, serverSessionId, operation);
                if (!saved.Succeeded)
                {
                    syncFenceStoreBlocked = true;
                }
                return saved;
            }
        }

        private void PersistTimedOutFence(SyncOperation operation)
        {
            if (string.IsNullOrWhiteSpace(syncFencePath))
            {
                return;
            }
            lock (syncFenceLock)
            {
                PhrasePersistenceResult saved = SyncFenceStore.Save(syncFencePath, serverSessionId, operation);
                if (!saved.Succeeded)
                {
                    syncFenceStoreBlocked = true;
                    LogDiagnostic("同步超时状态无法更新到本地记录，仍保持写入阻止：" + (saved.Error ?? "未知保存错误"));
                }
            }
        }

        private void ClearPersistedSyncFence()
        {
            if (string.IsNullOrWhiteSpace(syncFencePath))
            {
                return;
            }
            lock (syncFenceLock)
            {
                PhrasePersistenceResult cleared = SyncFenceStore.Clear(syncFencePath);
                if (!cleared.Succeeded)
                {
                    syncFenceStoreBlocked = true;
                    LogDiagnostic("旧同步请求已结束，但本地在途标记清除失败；新的写入保持阻止：" + (cleared.Error ?? "未知保存错误"));
                    return;
                }
                syncFenceStoreBlocked = false;
            }
        }

        private bool IsPersistentSyncFenceBlocked(out string reason)
        {
            lock (syncFenceLock)
            {
                if (syncFenceLoadError != null)
                {
                    reason = "同步在途记录无法验证，已暂停新写入并保留文件供诊断：" + syncFenceLoadError;
                    return true;
                }
                if (previousProcessFence != null)
                {
                    if (previousProcessFence.StartedUtcTicks > 0 && previousProcessFence.StartedUtcTicks <= DateTime.MaxValue.Ticks)
                    {
                        DateTime started = new DateTime(previousProcessFence.StartedUtcTicks, DateTimeKind.Utc);
                        DateTime now = utcNow();
                        if (now > started && (now - started) > SyncFenceStore.DefaultCrossSessionLease)
                        {
                            PhrasePersistenceResult expiredClear = SyncFenceStore.Clear(syncFencePath);
                            if (expiredClear.Succeeded)
                            {
                                previousProcessFence = null;
                                syncFenceStoreBlocked = false;
                                LogDiagnostic("重启前未决同步请求已超过最大租约，自动解除陈旧写入栅栏。");
                                reason = null;
                                return false;
                            }
                        }
                    }
                    reason = "发现工具重启前尚未结束的同步请求，结果未知；等待原页面终态回执或退出 WeGame 后恢复写入。";
                    return true;
                }
                if (syncFenceStoreBlocked)
                {
                    PhrasePersistenceResult cleared = SyncFenceStore.Clear(syncFencePath);
                    if (!cleared.Succeeded)
                    {
                        reason = "本地同步在途标记无法安全更新，已阻止新写入：" + (cleared.Error ?? "未知保存错误");
                        return true;
                    }
                    syncFenceStoreBlocked = false;
                }
                reason = null;
                return false;
            }
        }

        private bool TryHandlePreviousProcessReceipt(NetworkStream stream, string operationId, string sessionId, string pageId,
            bool hasVersion, long contentVersion, string contentHash, int code, string stage, bool timeoutNotice,
            string allowedOrigin, string allowedHeaders)
        {
            lock (syncFenceLock)
            {
                if (syncFenceLoadError != null)
                {
                    LogDiagnostic("收到同步回执，但本地旧在途记录不可解析，未据此解除写入阻止。");
                    WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                    return true;
                }
                if (previousProcessFence == null)
                {
                    return false;
                }
                SyncFenceRecord fence = previousProcessFence;
                bool matches = hasVersion
                    && string.Equals(fence.OperationId, operationId, StringComparison.Ordinal)
                    && string.Equals(fence.SessionId, sessionId, StringComparison.Ordinal)
                    && string.Equals(fence.PageId, pageId, StringComparison.Ordinal)
                    && fence.ContentVersion == contentVersion
                    && string.Equals(fence.ContentHash, contentHash, StringComparison.Ordinal);
                if (!matches)
                {
                    LogDiagnostic("收到旧会话或不匹配的回执，未解除重启前的同步写入栅栏。");
                    WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                    return true;
                }
                if (timeoutNotice)
                {
                    if (code != -4)
                    {
                        WriteResponse(stream, "400 Bad Request", "invalid timeout result", "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                        return true;
                    }
                    fence.TimedOut = true;
                    fence.Stage = stage;
                    PhrasePersistenceResult saved = SyncFenceStore.Save(syncFencePath, fence);
                    if (!saved.Succeeded)
                    {
                        syncFenceStoreBlocked = true;
                        LogDiagnostic("旧同步请求仍未结束，超时阶段无法更新到磁盘；继续阻止新写入。 ");
                    }
                    else
                    {
                        LogDiagnostic("重启前同步请求仍未结束，阶段=" + stage + "，结果未知。 ");
                    }
                    WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                    return true;
                }
                PhrasePersistenceResult cleared = SyncFenceStore.Clear(syncFencePath);
                if (cleared.Succeeded)
                {
                    previousProcessFence = null;
                    syncFenceStoreBlocked = false;
                    LogDiagnostic("收到重启前操作的匹配终态回执，阶段=" + stage + "，错误码=" + code + "；已解除旧栅栏但不恢复旧成功状态。 ");
                }
                else
                {
                    syncFenceStoreBlocked = true;
                    LogDiagnostic("收到重启前操作的终态回执，但本地在途标记清除失败；继续阻止新写入。 ");
                }
                WriteResponse(stream, "204 No Content", string.Empty, "text/plain; charset=utf-8", allowedOrigin, allowedHeaders);
                return true;
            }
        }

        private static string GetRequestTarget(string requestLine)
        {
            string[] parts = requestLine.Split(new char[] { ' ' }, 3, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? parts[1] : string.Empty;
        }

        private static void ParseRequestTarget(string target, out string path, out NameValueCollection query)
        {
            int question = target == null ? -1 : target.IndexOf('?');
            path = question < 0 ? (target ?? string.Empty) : target.Substring(0, question);
            string rawQuery = question < 0 ? string.Empty : target.Substring(question + 1);
            query = HttpUtility.ParseQueryString(rawQuery);
        }

        private static DateTime ReadUtcTicks(long ticks)
        {
            return ticks <= 0 ? DateTime.MinValue : new DateTime(ticks, DateTimeKind.Utc);
        }

        private static string SanitizeForLog(string value, int maxLen = 120)
        {
            if (string.IsNullOrEmpty(value)) return "空";
            StringBuilder sb = new StringBuilder(Math.Min(value.Length, maxLen));
            for (int i = 0; i < value.Length && sb.Length < maxLen; i++)
            {
                char c = value[i];
                sb.Append(c < 32 || c == 127 ? ' ' : c);
            }
            string result = sb.ToString().Trim();
            if (value.Length > maxLen) result += "…";
            return result.Length == 0 ? "空" : result;
        }

        private static string ShortId(string value, int len = 8)
        {
            if (string.IsNullOrWhiteSpace(value)) return "空";
            return value.Length <= len ? value : value.Substring(0, len);
        }

        private static string FormatSwitchTelemetry(NameValueCollection query)
        {
            if (query == null) return string.Empty;
            string pure = query["pure"];
            string ann = query["ann"];
            if (string.IsNullOrEmpty(pure) && string.IsNullOrEmpty(ann)) return string.Empty;
            string pText = pure == "1" ? "纯净模式=开" : (pure == "0" ? "纯净模式=关" : "纯净模式=未报");
            string aText = ann == "1" ? "喊话开关=开" : (ann == "0" ? "喊话开关=关" : "喊话开关=未报");
            return " | " + pText + " / " + aText;
        }

        private static string DescribeResultCode(int code)
        {
            if (code == 0) return "保存并回读一致";
            if (code == Patcher.NoSaveNeededResultCode) return "云端内容已一致，跳过保存";
            if (code == Patcher.ReadbackMismatchResultCode) return "保存返回0但回读内容不一致";
            if (code == -4) return "操作超时结果未知";
            if (code == -1) return "页面脚本异常或接口拒绝";
            return "WeGame接口错误码";
        }

        private void LogDiagnostic(string message)
        {
            Action<string> sink = DiagnosticSink;
            if (sink != null)
            {
                try
                {
                    sink(message);
                }
                catch
                {
                }
            }
        }

        private static void WriteResponse(NetworkStream stream, string status, string body, string contentType, string allowOrigin, string allowHeaders)
        {
            byte[] content = Encoding.UTF8.GetBytes(body ?? string.Empty);
            string headers = "HTTP/1.1 " + status + "\r\n"
                + "Content-Type: " + contentType + "\r\n"
                + "Content-Length: " + content.Length + "\r\n"
                + "Cache-Control: no-store\r\n"
                + "Access-Control-Allow-Origin: " + (string.IsNullOrWhiteSpace(allowOrigin) ? DefaultAllowedOrigin : allowOrigin) + "\r\n"
                + "Access-Control-Allow-Methods: GET, OPTIONS\r\n"
                + "Access-Control-Allow-Headers: " + (string.IsNullOrWhiteSpace(allowHeaders) ? DefaultAllowedHeaders : allowHeaders) + "\r\n"
                + "Access-Control-Allow-Private-Network: true\r\n"
                + "Access-Control-Max-Age: 600\r\n"
                + "Access-Control-Expose-Headers: X-WG-Session, X-WG-Operation\r\n"
                + "Vary: Origin\r\n"
                + "Connection: close\r\n\r\n";
            byte[] headerBytes = Encoding.ASCII.GetBytes(headers);
            stream.Write(headerBytes, 0, headerBytes.Length);
            if (content.Length > 0)
            {
                stream.Write(content, 0, content.Length);
            }
            stream.Flush();
        }
    }
}
