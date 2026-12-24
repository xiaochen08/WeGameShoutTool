using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace WeGameShoutTool.Ui
{
    public sealed class UserSavedTemplate
    {
        public string id { get; set; }
        public string name { get; set; }
        public string[] lines { get; set; }
    }

    public sealed class UserTemplateSelectionState
    {
        public string selectedLabel { get; set; }
        public string selectedKind { get; set; }
        public string selectedUserId { get; set; }
        public List<UserSavedTemplate> savedTemplates { get; set; }
    }

    public sealed class ShoutPresetSlot
    {
        public int index { get; set; }
        public string name { get; set; }
        public string sourceLabel { get; set; }
        public string[] phrases { get; set; }
        public bool lastSynced { get; set; }
    }

    public sealed class ShoutPresetStore
    {
        public int activeIndex { get; set; }
        public List<ShoutPresetSlot> presets { get; set; }
    }

    internal sealed class LogEntry
    {
        public DateTime Timestamp;
        public string Level;
        public string Message;
        public SemanticTone Tone;

        public string FormattedLine
        {
            get { return "[" + Timestamp.ToString("HH:mm:ss") + "] [" + Level + "] " + Message; }
        }
    }

    internal sealed class RowIssue
    {
        public int RowIndex;
        public string Message;
        public SemanticTone Tone;
    }

    internal enum CacheProbeState
    {
        Unknown,
        NoCacheYet,
        LegacyOnly,
        PatchMissing,
        PatchPresent
    }

    internal sealed class CacheProbeSnapshot
    {
        public CacheProbeState State = CacheProbeState.Unknown;
        public string Summary = "尚未检测缓存";
        public string Detail = string.Empty;
        public string CandidatePath = string.Empty;
        public string PatchVersion = string.Empty;
        public bool IsChecking;
        public bool HotUpdateDetected;
        public bool ForceCompatible;
    }

    internal sealed class TelemetrySnapshot
    {
        public string ServerText = "准备中";
        public SemanticTone ServerTone = SemanticTone.Neutral;
        public string ConnectionText = "等待辅助设置页面连接";
        public SemanticTone ConnectionTone = SemanticTone.Neutral;
        public bool PageConnected;
        public string PlanText = "尚未确认";
        public SemanticTone PlanTone = SemanticTone.Neutral;
        public string PlanTooltip = "点击①后确认当前 10 条内容为受保护方案。";
        public string VerifyText = "尚未收到当前方案回执";
        public SemanticTone VerifyTone = SemanticTone.Neutral;
        public int PureMode = -1;
        public int AnnounceEnabled = -1;
    }

    /// <summary>
    /// 与 UI 彻底解耦的核心业务与交互联动控制器。
    /// 保留 V6.24 全部可靠性保障（受保护方案、SyncFence、更新基线、安全校验、诊断账本），
    /// 并新增 Undo/Redo 编辑历史、草稿差异计数、行级问题定位与结构化日志流。
    /// </summary>
    internal sealed class ShoutController
    {
        public const int PhraseCount = 10;
        private const int MaxUndoSteps = 40;

        // Core services
        private readonly Dispatcher uiDispatcher;
        private readonly Random random = new Random();
        private readonly PhraseServer server;
        private readonly string toolDirectory;
        private readonly string phraseFile;
        private readonly string customTemplateFile;
        private readonly string legacyPhraseFile;
        private readonly string stateFile;
        private readonly string userTemplateFile;
        private readonly string presetsFile;
        private readonly string protectedPlanFile;
        private readonly string updateSnapshotFile;
        private readonly string syncFenceFile;
        private readonly string themePrefFile;
        private readonly RuntimeLogger logger;
        private readonly ProtectedPhraseState protectedState = new ProtectedPhraseState();
        private readonly DiagnosticReportLedger diagnosisLedger = new DiagnosticReportLedger();
        private readonly DispatcherTimer autoSaveTimer;
        private readonly DispatcherTimer statusTimer;

        // Undo / Redo stacks (snapshots of 10 raw phrases)
        private readonly List<string[]> undoStack = new List<string[]>();
        private readonly List<string[]> redoStack = new List<string[]>();
        private string[] lastRecordedSnapshot = new string[PhraseCount];

        // Live state
        public readonly string[] CurrentPhrases = new string[PhraseCount];
        public readonly List<LogEntry> Logs = new List<LogEntry>();
        public readonly TelemetrySnapshot Telemetry = new TelemetrySnapshot();
        public readonly CacheProbeSnapshot CacheProbe = new CacheProbeSnapshot();

        public TemplateLibrary Library { get; private set; }
        internal IdiomLibrary Idioms { get; private set; }
        private readonly HashSet<string> protectedBuiltinBodies = new HashSet<string>(StringComparer.Ordinal);
        public string SelectedTemplateSource { get; private set; }
        public string SelectedTemplateLabel { get; private set; }
        public int SelectedThemeIndex { get; private set; }
        public int SelectedPackIndex { get; private set; }
        private readonly List<UserSavedTemplate> savedUserTemplates = new List<UserSavedTemplate>();
        private string lastUserTemplateKind = string.Empty;
        private string lastUserTemplateUserId;
        private ShoutPresetStore presetStore;
        private bool suppressPresetSync;
        private readonly JavaScriptSerializer userTplJson = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 };
        public bool HasCustomTemplateFile { get { return File.Exists(customTemplateFile); } }
        public bool RunningAsAdministrator { get; private set; }
        public bool PatchBusy { get; private set; }
        public bool PatchAppliedThisSession { get; private set; }
        public bool IsPatchReady
        {
            get
            {
                return PatchAppliedThisSession
                    || CacheProbe.State == CacheProbeState.PatchPresent
                    || Telemetry.PageConnected;
            }
        }
        public string ServerStartError { get; private set; }
        public bool HasSeenWeGameRunning { get; private set; }
        public bool HasConfirmedContent { get; private set; }
        public bool DraftDirty { get; private set; }
        private volatile bool closing;
        public bool Closing { get { return closing; } private set { closing = value; } }
        public int CompatibilityCode { get; private set; }
        public WeGameStatus WeGameStatus { get; private set; }
        public WorkflowPresentation Workflow { get; private set; }
        public StatusBadgePresentation SafetyBadge { get; private set; }
        public StatusBadgePresentation CompatibilityBadge { get; private set; }
        public SafetyFinding CurrentSafetyFinding { get; private set; }
        public string CacheStatusText { get; private set; }
        public SemanticTone CacheStatusTone { get; private set; }
        public int ProgressValue { get; private set; }
        public string ProgressText { get; private set; }
        public SemanticTone ProgressTone { get; private set; }
        public int PendingChangeCount { get; private set; }
        public bool CanUndo { get { return undoStack.Count > 0; } }
        public bool CanRedo { get { return redoStack.Count > 0; } }
        public bool ProtectionPaused { get { return server != null && server.ProtectionPaused; } }
        public bool ServerRunning { get { return server != null && server.IsRunning; } }
        public string PhraseFilePath { get { return phraseFile; } }
        public string LogFilePath { get { return logger.LogPath; } }
        public string ToolDirectoryPath { get { return toolDirectory; } }
        public int LastPhraseRequestCount { get { return server == null ? 0 : server.PhraseRequestCount; } }

        private volatile string currentJson;
        private bool statusRefreshInProgress;
        private bool cacheProbeInProgress;
        private bool initialStatusChecked;
        private bool lastWeGameRunningForProbe;
        private string lastWeGameSignature;
        private string lastCompatibilityAlertSignature;
        private int lastObservedSyncResultCode = int.MinValue;
        private bool lastObservedPageConnected;
        private int lastObservedPhraseRequestCount;
        private string lastObservedUnknownSyncStage;
        private string lastObservedInGameGateWarning;
        private int lastLoggedProgressValue = -1;
        private string lastLoggedProgressText;
        private string lastDiagnosisReport;
        private string lastUpdateSignature;
        private UpdateSnapshot lastUpdateSnapshot;
        private string forceCompatCheckedVersionPair;
        private bool forceCompatAllowedForVersionPair;
        private bool forceCompatRejectedForVersionPair;
        private DateTime lastHotUpdateProbeUtc = DateTime.MinValue;
        private string lastAlertedHotUpdateKey;

        // UI callback events
        public event Action PhrasesChanged;
        public event Action StateUpdated;
        public event Action TemplateLibraryChanged;
        public event Action PresetsChanged;
        public event Action<LogEntry> LogAppended;
        public event Action<int, string, SemanticTone> ProgressUpdated;
        public event Action<string, SemanticTone, double> ToastRequested;
        public event Action<string, string, SemanticTone> InfoSheetRequested;
        public event Action<string, string, SemanticTone, string, string, Action<bool>> ConfirmSheetRequested;
        public event Action<int> FocusRowRequested;
        public event Action RequestClose;

        public ShoutController(Dispatcher dispatcher)
        {
            uiDispatcher = dispatcher;
            RunningAsAdministrator = PrivilegeManager.IsAdministrator();
            SelectedTemplateSource = "builtin";
            WeGameStatus = new WeGameStatus { IsRunning = false, Version = "未知" };
            CacheStatusText = "本地草稿：等待输入";
            CacheStatusTone = SemanticTone.Neutral;
            ProgressText = "等待操作";
            ProgressTone = SemanticTone.Neutral;
            SafetyBadge = new StatusBadgePresentation("安全检查：准备中", SemanticTone.Neutral);
            CompatibilityBadge = new StatusBadgePresentation("校验：检测中", SemanticTone.Neutral);

            for (int i = 0; i < PhraseCount; i++)
            {
                CurrentPhrases[i] = string.Empty;
                lastRecordedSnapshot[i] = string.Empty;
            }

            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            toolDirectory = Patcher.GetToolDirectoryForTesting(documents);
            phraseFile = Patcher.GetLocalPhraseFileForTesting(documents);
            customTemplateFile = Path.Combine(toolDirectory, "自定义模板.json");
            stateFile = Path.Combine(toolDirectory, "工具状态.json");
            userTemplateFile = Path.Combine(toolDirectory, "当前模板.json");
            presetsFile = Path.Combine(toolDirectory, "预设方案.json");
            protectedPlanFile = Path.Combine(toolDirectory, "受保护方案.json");
            updateSnapshotFile = Path.Combine(toolDirectory, "更新检测.json");
            syncFenceFile = Path.Combine(toolDirectory, "同步在途.json");
            themePrefFile = Path.Combine(toolDirectory, "ui-theme.txt");
            legacyPhraseFile = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "喊话内容.txt");
            logger = new RuntimeLogger(Path.Combine(toolDirectory, "运行日志.txt"));
            logger.FailureSink = delegate(string message) { PostToUi(delegate { PushUiLog("失败", message); }); };

            autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
            autoSaveTimer.Tick += AutoSaveTimerTick;
            statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            statusTimer.Tick += StatusTimerTick;

            server = new PhraseServer(27777, BuildSyncPayload, null, syncFenceFile);
            server.DiagnosticSink = delegate(string message)
            {
                PostToUi(delegate
                {
                    string level = "同步诊断";
                    if (!string.IsNullOrEmpty(message))
                    {
                        if (message.StartsWith("[拉取]", StringComparison.Ordinal)) { level = "拉取"; message = message.Substring(4).TrimStart(); }
                        else if (message.StartsWith("[回执]", StringComparison.Ordinal)) { level = "回执"; message = message.Substring(4).TrimStart(); }
                        else if (message.StartsWith("[拦截]", StringComparison.Ordinal)) { level = "拦截"; message = message.Substring(4).TrimStart(); }
                        else if (message.StartsWith("[调用]", StringComparison.Ordinal)) { level = "调用"; message = message.Substring(4).TrimStart(); }
                        else if (message.StartsWith("[未生效]", StringComparison.Ordinal)) { level = "未生效"; message = message.Substring(5).TrimStart(); }
                    }
                    AppendLog(level, message);
                    if (level == "拉取" || level == "回执" || level == "拦截" || level == "未生效")
                    {
                        UpdateStrongOverrideStatus();
                    }
                });
            };
        }

        public AppleThemeMode LoadPreferredTheme()
        {
            try
            {
                if (File.Exists(themePrefFile))
                {
                    string val = (File.ReadAllText(themePrefFile, Encoding.UTF8) ?? string.Empty).Trim();
                    if (string.Equals(val, "dark", StringComparison.OrdinalIgnoreCase))
                    {
                        return AppleThemeMode.Dark;
                    }
                }
            }
            catch
            {
            }
            return AppleThemeMode.Light;
        }

        public void SavePreferredTheme(AppleThemeMode mode)
        {
            try
            {
                Directory.CreateDirectory(toolDirectory);
                File.WriteAllText(themePrefFile, mode == AppleThemeMode.Dark ? "dark" : "light", new UTF8Encoding(false));
            }
            catch
            {
            }
        }

        public void Initialize()
        {
            if (server.AutoExpiredStaleFenceOnLoad)
            {
                AppendLog("恢复", "已自动清理上次遗留的过期同步锁，同步服务可正常接收请求。");
            }
            if (server.HasUnknownSyncResult)
            {
                AppendLog("等待", "发现上次工具运行时尚未结束的同步请求；结果未知，新的写入保持阻止，阶段=" + ShoutViewModel.FormatSyncStage(server.PendingSyncStage) + "。");
            }

            LoadSafetyAndTemplates();
            lastUpdateSnapshot = UpdateSnapshotStore.Load(updateSnapshotFile);
            LoadPhrases();
            LoadOrInitializePresets();

            AppendLog("信息", "工具启动。");
            AppendLog("诊断", "工具版本：V" + ToolCompatibility.ToolVersion + "，程序路径：" + Process.GetCurrentProcess().MainModule.FileName);
            AppendLog("诊断", "运行目录：" + AppDomain.CurrentDomain.BaseDirectory + "，数据目录：" + toolDirectory);
            AppendLog("诊断", "支持版本：WeGame " + ToolCompatibility.SupportedWeGameVersionsDisplay + "（含新版语义特征强行兼容），助手 " + ToolCompatibility.SupportedAssistantVersion);
            AppendLog(RunningAsAdministrator ? "成功" : "提示", RunningAsAdministrator
                ? "当前已使用管理员权限运行。"
                : "当前不是管理员权限，请点击右上角“管理员重开”。");

            try
            {
                server.Start();
                ServerStartError = null;
                Telemetry.ServerText = "等待 WeGame 打开辅助设置";
                Telemetry.ServerTone = SemanticTone.Warning;
                AppendLog("成功", "强力覆盖服务已启动，只监听本机。");
            }
            catch (Exception ex)
            {
                ServerStartError = ex.Message;
                Telemetry.ServerText = "本地服务启动失败";
                Telemetry.ServerTone = SemanticTone.Danger;
                AppendException("同步服务启动失败", ex);
            }

            RefreshWorkflowAndMetrics();
            statusTimer.Start();
            StatusTimerTick(this, EventArgs.Empty);
        }

        public bool CanCloseNow(out string blockTitle, out string blockMessage)
        {
            blockTitle = null;
            blockMessage = null;
            if (PatchBusy)
            {
                blockTitle = "正在处理中";
                blockMessage = "缓存修复还在进行中。请等待当前结果后再关闭，避免写入和恢复流程被打断。";
                return false;
            }
            if (DraftDirty)
            {
                autoSaveTimer.Stop();
                if (!PersistDraft(GetTrimmedPhrases(), "关闭前保存编辑内容。"))
                {
                    blockTitle = "无法安全关闭";
                    blockMessage = "还有未保存的编辑内容，但本地保存失败。请先检查本地缓存状态后再关闭工具。";
                    return false;
                }
                DraftDirty = false;
            }
            Closing = true;
            autoSaveTimer.Stop();
            statusTimer.Stop();
            if (server != null)
            {
                server.SetProtectionPaused(true);
            }
            AppendLog("信息", "窗口正在关闭：已停止自动保存并暂停新的同步请求。");
            return true;
        }

        public void Dispose()
        {
            Closing = true;
            autoSaveTimer.Stop();
            statusTimer.Stop();
            if (server != null)
            {
                server.Stop();
            }
            bool lockTaken = false;
            try
            {
                System.Threading.Monitor.TryEnter(presetDiskIoLock, 1500, ref lockTaken);
            }
            finally
            {
                if (lockTaken) System.Threading.Monitor.Exit(presetDiskIoLock);
            }
            AppendLog("信息", "工具关闭。");
        }

        private void LoadSafetyAndTemplates()
        {
            try
            {
                string rulesPath = StartupGuard.EnsureBundledDataFile(
                    Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "safety-rules.v1.json"),
                    toolDirectory,
                    "safety-rules.v1.json");
                SafetyTextPolicy.LoadRules(rulesPath);
                AppendLog("读取", "已读取安全规则：" + rulesPath);
                ToolState state = ToolStateStore.Load(stateFile);
                LoadUserTemplateState();
                LoadEmbeddedIdioms();
                string requestedSource = ToolStateStore.ResolveTemplateSource(state, File.Exists(customTemplateFile));
                ActivateTemplateSource(requestedSource, state, false);
                CacheBuiltinProtectedBodies();
                AppendLog("读取", "已读取模板库（" + (SelectedTemplateSource == "custom" ? "我的模板" : "内置模板") + "）：" + Library.ThemeCount + " 个主题、" + Library.PackCount + " 套、" + Library.PhraseCount + " 条。");
            }
            catch (Exception ex)
            {
                Library = null;
                SafetyBadge = new StatusBadgePresentation("安全检查：规则不可用", SemanticTone.Danger);
                AppendException("安全规则或模板库载入失败", ex);
                RaiseTemplateChanged();
            }
        }

        public void SwitchTemplateSource(string requestedSource)
        {
            if (string.Equals(requestedSource, SelectedTemplateSource, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            try
            {
                ActivateTemplateSource(requestedSource, ToolStateStore.Load(stateFile), true);
                string msg = string.Equals(SelectedTemplateSource, "custom", StringComparison.OrdinalIgnoreCase)
                    ? "已切换到我的模板库"
                    : "已切换到内置模板库";
                AppendLog("操作", msg + "。");
                RaiseToast(msg, SemanticTone.Accent);
                if (!string.Equals(requestedSource, SelectedTemplateSource, StringComparison.OrdinalIgnoreCase))
                {
                    RaiseInfo("模板库读取失败", "我的模板无法读取，已切回内置模板。原文件没有删除。", SemanticTone.Warning);
                }
            }
            catch (Exception ex)
            {
                AppendException("切换模板库失败", ex);
                RaiseInfo("模板库切换失败", ex.Message, SemanticTone.Warning);
            }
        }

        private void ActivateTemplateSource(string requestedSource, ToolState state, bool persistSelection)
        {
            string source = string.Equals(requestedSource, "custom", StringComparison.OrdinalIgnoreCase) && File.Exists(customTemplateFile)
                ? "custom"
                : "builtin";
            string bundledTemplatePath = StartupGuard.EnsureBundledDataFile(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "templates.v5.json"),
                toolDirectory,
                "templates.v5.json");
            string selectedPath = source == "custom" ? customTemplateFile : bundledTemplatePath;
            TemplateLibrary loaded;
            try
            {
                loaded = TemplateLibrary.Load(selectedPath, SafetyTextPolicy.CheckTextForTesting);
            }
            catch (Exception customException)
            {
                if (source != "custom")
                {
                    throw;
                }
                AppendLog("警告", "我的模板无法载入，已改用内置模板；原文件保留。" + customException.Message);
                logger.WriteException("我的模板载入失败，回退内置模板", customException);
                source = "builtin";
                loaded = TemplateLibrary.Load(bundledTemplatePath, SafetyTextPolicy.CheckTextForTesting);
            }

            SelectedTemplateSource = source;
            Library = loaded;
            SelectedThemeIndex = state == null ? 0 : Math.Max(0, Math.Min(state.ThemeIndex, Math.Max(0, loaded.ThemeCount - 1)));
            string[] packs = loaded.ThemeCount > 0 ? loaded.GetPackNames(SelectedThemeIndex) : new string[0];
            SelectedPackIndex = state == null ? 0 : Math.Max(0, Math.Min(state.PackIndex, Math.Max(0, packs.Length - 1)));

            if (persistSelection || !string.Equals(requestedSource, source, StringComparison.OrdinalIgnoreCase))
            {
                SaveToolState();
            }
            RaiseTemplateChanged();
        }

        public void SelectThemeAndPack(int themeIndex, int packIndex)
        {
            if (Library == null || Library.ThemeCount == 0) return;
            SelectedThemeIndex = Math.Max(0, Math.Min(themeIndex, Library.ThemeCount - 1));
            string[] packs = Library.GetPackNames(SelectedThemeIndex);
            SelectedPackIndex = Math.Max(0, Math.Min(packIndex, Math.Max(0, packs.Length - 1)));
            SaveToolState();
            RaiseTemplateChanged();
        }

        private void SaveToolState()
        {
            try
            {
                ToolStateStore.Save(stateFile, new ToolState
                {
                    ThemeIndex = Math.Max(0, SelectedThemeIndex),
                    PackIndex = Math.Max(0, SelectedPackIndex),
                    TemplateSource = SelectedTemplateSource
                });
            }
            catch (Exception ex)
            {
                AppendException("工具状态保存失败", ex);
            }
        }

        private void LoadPhrases()
        {
            string sourceFile = File.Exists(phraseFile) ? phraseFile : (File.Exists(legacyPhraseFile) ? legacyPhraseFile : null);
            if (sourceFile == null)
            {
                CacheStatusText = "本地草稿：尚未保存";
                CacheStatusTone = SemanticTone.Neutral;
                UpdateSafetyAndDiff();
                AppendLog("信息", "尚未保存喊话草稿，请填写正好 10 条。");
            }
            else
            {
                try
                {
                    string[] loaded = File.ReadAllLines(sourceFile, Encoding.UTF8);
                    for (int i = 0; i < PhraseCount; i++)
                    {
                        CurrentPhrases[i] = i < loaded.Length ? (loaded[i] ?? string.Empty) : string.Empty;
                    }
                    if (!string.Equals(sourceFile, phraseFile, StringComparison.OrdinalIgnoreCase))
                    {
                        PhrasePersistenceResult migrated = Patcher.SavePhrasesFileForTesting(phraseFile, CurrentPhrases);
                        if (!migrated.Succeeded)
                        {
                            AppendLog("失败", "旧版喊话迁移失败：" + (migrated.Error ?? "未知保存错误"));
                        }
                        else
                        {
                            AppendLog("信息", "已复制迁移旧内容，旧文件继续保留。");
                        }
                    }
                    int nonEmpty = 0;
                    for (int i = 0; i < PhraseCount; i++) if (!string.IsNullOrWhiteSpace(CurrentPhrases[i])) nonEmpty++;
                    AppendLog("读取", "已读取本地喊话草稿：" + sourceFile + "（非空 " + nonEmpty + "/" + PhraseCount + " 条）");
                }
                catch (Exception ex)
                {
                    AppendException("读取喊话草稿失败", ex);
                }
            }

            PhrasePlanSnapshot confirmed;
            if (PhrasePlanStore.TryLoadConfirmed(protectedPlanFile, out confirmed))
            {
                protectedState.SetConfirmed(confirmed);
                if (sourceFile == null)
                {
                    for (int i = 0; i < PhraseCount; i++)
                    {
                        CurrentPhrases[i] = i < confirmed.Phrases.Length ? (confirmed.Phrases[i] ?? string.Empty) : string.Empty;
                    }
                }
                SetDraftState(GetTrimmedPhrases(), "已加载");
                currentJson = Patcher.BuildPhrasesJson(confirmed.Phrases);
                HasConfirmedContent = true;
                UpdateProtectedPlanStatus(confirmed, false);
                AppendLog("读取", "已读取受保护方案：" + protectedPlanFile + "（V" + confirmed.ContentVersion + "，摘要 " + ShoutViewModel.ShortHash(confirmed.ContentHash) + "）");
            }
            else
            {
                currentJson = null;
                HasConfirmedContent = false;
                Telemetry.PlanText = "尚未确认";
                Telemetry.PlanTone = SemanticTone.Neutral;
                if (sourceFile != null)
                {
                    SetDraftState(GetTrimmedPhrases(), "已加载");
                    AppendLog("提示", "当前只有草稿，没有受保护方案；点击①后才会开启持续防覆盖。");
                }
            }

            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            if (sourceFile == null && !HasConfirmedContent)
            {
                UpdateSafetyAndDiff();
            }
            RaisePhrasesChanged();
        }

        // ---- Editing operations with Undo / Redo ----

        private void PushUndoSnapshot()
        {
            if (AreEqual(lastRecordedSnapshot, CurrentPhrases))
            {
                return;
            }
            undoStack.Add(ClonePhrases(lastRecordedSnapshot));
            if (undoStack.Count > MaxUndoSteps)
            {
                undoStack.RemoveAt(0);
            }
            redoStack.Clear();
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
        }

        public void SetPhraseTextFromUser(int index, string text)
        {
            if (index < 0 || index >= PhraseCount) return;
            string next = text ?? string.Empty;
            if (string.Equals(CurrentPhrases[index], next, StringComparison.Ordinal)) return;

            CurrentPhrases[index] = next;
            DraftDirty = true;
            autoSaveTimer.Stop();
            autoSaveTimer.Start();
            UpdateSafetyAndDiff();
            RaiseStateUpdated();
        }

        public void CommitPhraseUndoCheckpoint()
        {
            PushUndoSnapshot();
            RaiseStateUpdated();
        }

        private bool BlockIfPatchBusy(string actionName)
        {
            if (!PatchBusy) return false;
            AppendLog("拦截", "正在安装强力覆盖，已忽略操作：" + actionName);
            RaiseToast("正在处理覆盖安装，请稍候再操作", SemanticTone.Warning, 2000);
            return true;
        }

        public void Undo()
        {
            if (BlockIfPatchBusy("撤销")) return;
            if (undoStack.Count == 0)
            {
                RaiseToast("没有可撤销的更改", SemanticTone.Neutral, 1500);
                return;
            }
            redoStack.Add(ClonePhrases(CurrentPhrases));
            string[] prev = undoStack[undoStack.Count - 1];
            undoStack.RemoveAt(undoStack.Count - 1);
            ApplyRawSnapshot(prev, "已撤销上一步更改");
        }

        public void Redo()
        {
            if (BlockIfPatchBusy("重做")) return;
            if (redoStack.Count == 0)
            {
                RaiseToast("没有可重做的更改", SemanticTone.Neutral, 1500);
                return;
            }
            undoStack.Add(ClonePhrases(CurrentPhrases));
            string[] next = redoStack[redoStack.Count - 1];
            redoStack.RemoveAt(redoStack.Count - 1);
            ApplyRawSnapshot(next, "已重做更改");
        }

        private void ApplyRawSnapshot(string[] snapshot, string toastText)
        {
            for (int i = 0; i < PhraseCount; i++)
            {
                CurrentPhrases[i] = i < snapshot.Length ? (snapshot[i] ?? string.Empty) : string.Empty;
            }
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(GetTrimmedPhrases(), toastText);
            RaisePhrasesChanged();
            RaiseToast(toastText, SemanticTone.Accent, 1800);
        }

        public void RevertDraftToConfirmed()
        {
            if (BlockIfPatchBusy("还原方案")) return;
            PhrasePlanSnapshot confirmed = protectedState.Confirmed;
            if (confirmed == null)
            {
                RaiseToast("尚无已确认的受保护方案", SemanticTone.Warning);
                return;
            }
            PushUndoSnapshot();
            for (int i = 0; i < PhraseCount; i++)
            {
                CurrentPhrases[i] = i < confirmed.Phrases.Length ? (confirmed.Phrases[i] ?? string.Empty) : string.Empty;
            }
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(GetTrimmedPhrases(), "已还原为当前受保护方案 V" + confirmed.ContentVersion);
            RaisePhrasesChanged();
            RaiseToast("已还原为受保护方案 V" + confirmed.ContentVersion, SemanticTone.Success);
        }

        public void ToggleRowAudience(int index, bool allAudience)
        {
            if (BlockIfPatchBusy("切换频道")) return;
            if (index < 0 || index >= PhraseCount) return;
            try
            {
                string updated = Patcher.ApplyAudienceForTesting(CurrentPhrases[index], allAudience);
                if (string.Equals(updated, CurrentPhrases[index], StringComparison.Ordinal)) return;
                PushUndoSnapshot();
                CurrentPhrases[index] = updated;
                lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
                PersistDraft(GetTrimmedPhrases(), allAudience ? "第 " + (index + 1) + " 条已设为所有人。" : "第 " + (index + 1) + " 条已设为队伍。");
                RaisePhrasesChanged();
            }
            catch (Exception ex)
            {
                AppendException("切换第 " + (index + 1) + " 条发送范围失败", ex);
                RaiseToast(ex.Message, SemanticTone.Warning, 3000);
                RaisePhrasesChanged();
            }
        }

        public void ApplyAudienceToAll(bool allAudience)
        {
            if (BlockIfPatchBusy("批量切换频道")) return;
            try
            {
                string[] updated = Patcher.ApplyAudienceToAllForTesting(GetTrimmedPhrases(), allAudience);
                PushUndoSnapshot();
                for (int i = 0; i < PhraseCount; i++) CurrentPhrases[i] = updated[i];
                lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
                PersistDraft(updated, allAudience ? "10 条已全部设为所有人。" : "10 条已全部设为队伍。");
                RaisePhrasesChanged();
                RaiseToast(allAudience ? "全部已切换为「所有人」" : "全部已切换为「队伍」", SemanticTone.Accent);
            }
            catch (Exception ex)
            {
                AppendException("批量切换范围失败", ex);
                RaiseInfo("批量切换失败", ex.Message, SemanticTone.Warning);
            }
        }

        public void ReorderPhrases(int sourceIndex, int targetIndex)
        {
            if (BlockIfPatchBusy("调整顺序")) return;
            if (sourceIndex == targetIndex || sourceIndex < 0 || targetIndex < 0 || sourceIndex >= PhraseCount || targetIndex >= PhraseCount)
            {
                return;
            }
            PushUndoSnapshot();
            string[] reordered = Patcher.ReorderPhrasesForTesting(GetTrimmedPhrases(), sourceIndex, targetIndex);
            for (int i = 0; i < PhraseCount; i++) CurrentPhrases[i] = reordered[i];
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(reordered, "顺序已调整并自动保存。");
            RaisePhrasesChanged();
            RaiseToast("已将第 " + (sourceIndex + 1) + " 条移至第 " + (targetIndex + 1) + " 位", SemanticTone.Accent, 1800);
        }

        public void RandomizeRow(int index)
        {
            if (BlockIfPatchBusy("随机替换单条")) return;
            if (Library == null)
            {
                RaiseToast("模板库不可用", SemanticTone.Warning);
                return;
            }
            if (index < 0 || index >= PhraseCount) return;
            List<string> excluded = new List<string>();
            for (int i = 0; i < PhraseCount; i++)
            {
                if (i != index) excluded.Add(GetBody(CurrentPhrases[i]));
            }
            string line = Library.GetRandomLine(random, excluded);
            bool isAll = Patcher.IsAllAudienceForTesting(CurrentPhrases[index]);
            string updated = Patcher.ApplyAudienceForTesting(line, isAll);

            PushUndoSnapshot();
            CurrentPhrases[index] = updated;
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(GetTrimmedPhrases(), "第 " + (index + 1) + " 条已随机替换。");
            RaisePhrasesChanged();
        }

        public void ClearRow(int index)
        {
            if (BlockIfPatchBusy("清空单条")) return;
            if (index < 0 || index >= PhraseCount) return;
            if (string.IsNullOrEmpty(CurrentPhrases[index])) return;
            PushUndoSnapshot();
            CurrentPhrases[index] = string.Empty;
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(GetTrimmedPhrases(), "已清空第 " + (index + 1) + " 条。");
            RaisePhrasesChanged();
        }

        public void ApplySingleBodyToRow(int index, string body)
        {
            if (BlockIfPatchBusy("填入单条")) return;
            if (index < 0 || index >= PhraseCount) return;
            bool isAll = Patcher.IsAllAudienceForTesting(CurrentPhrases[index]);
            string updated = Patcher.ApplyAudienceForTesting(body ?? string.Empty, isAll);
            PushUndoSnapshot();
            CurrentPhrases[index] = updated;
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(GetTrimmedPhrases(), "已填入第 " + (index + 1) + " 条。");
            RaisePhrasesChanged();
            RaiseToast("已填入第 " + (index + 1) + " 条槽位", SemanticTone.Success, 1800);
        }

        public void FillSelectedPack(int themeIndex, int packIndex)
        {
            if (BlockIfPatchBusy("填入整套")) return;
            if (Library == null) return;
            SelectThemeAndPack(themeIndex, packIndex);
            string[] bodies = Library.GetPack(SelectedThemeIndex, SelectedPackIndex);
            string label = Library.GetThemeNames()[SelectedThemeIndex] + " · " + Library.GetPackNames(SelectedThemeIndex)[SelectedPackIndex];
            ApplyTemplateBodies(bodies, "已填入所选固定阵容。", "已填入「" + label + "」· 记得点第 1 步保存");
            RecordSelectedTemplate(label, "builtin", null);
        }

        public void FillRandomPack()
        {
            if (BlockIfPatchBusy("随机整套")) return;
            if (Library == null) return;
            ApplyTemplateBodies(Library.GetRandomPack(random), "已随机填入一套固定阵容。", "已随机填入一套阵容 · 记得点第 1 步保存");
            RecordSelectedTemplate("随机整套", "builtin", null);
        }

        public void FillMixedRandom()
        {
            if (BlockIfPatchBusy("混合随机")) return;
            if (Library == null) return;
            ApplyTemplateBodies(Library.GetMixedRandom(PhraseCount, random), "已从全库混合随机 10 条。", "已混合随机 10 条 · 记得点第 1 步保存");
            RecordSelectedTemplate("混合随机", "builtin", null);
        }

        public object[] GetUserTemplatesSnapshot()
        {
            List<object> list = new List<object>(savedUserTemplates.Count);
            foreach (UserSavedTemplate item in savedUserTemplates)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.id) || string.IsNullOrWhiteSpace(item.name)) continue;
                string[] lines = item.lines ?? new string[0];
                string[] copy = new string[PhraseCount];
                for (int i = 0; i < PhraseCount; i++) copy[i] = i < lines.Length ? (lines[i] ?? string.Empty) : string.Empty;
                list.Add(new { id = item.id, name = item.name, lines = copy });
            }
            return list.ToArray();
        }

        public void SaveCurrentAsUserTemplate(string name)
        {
            if (BlockIfPatchBusy("保存为我的模板")) return;
            string trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0)
            {
                RaiseToast("请先输入模板名称", SemanticTone.Warning, 2000);
                return;
            }
            if (trimmed.Length > 24)
            {
                trimmed = trimmed.Substring(0, 24);
            }
            string[] snapshot = GetTrimmedPhrases();
            bool anyFilled = false;
            for (int i = 0; i < snapshot.Length; i++)
            {
                if (!string.IsNullOrWhiteSpace(snapshot[i])) { anyFilled = true; break; }
            }
            if (!anyFilled)
            {
                RaiseToast("当前 10 条都是空的，无法保存为模板", SemanticTone.Warning, 2200);
                return;
            }

            UserSavedTemplate existing = savedUserTemplates.Find(t => string.Equals(t.name, trimmed, StringComparison.OrdinalIgnoreCase));
            string savedId;
            if (existing != null)
            {
                existing.name = trimmed;
                existing.lines = snapshot;
                savedId = existing.id;
            }
            else
            {
                savedId = Guid.NewGuid().ToString("N").Substring(0, 12);
                savedUserTemplates.Insert(0, new UserSavedTemplate
                {
                    id = savedId,
                    name = trimmed,
                    lines = snapshot
                });
            }
            SelectedTemplateLabel = "我的模板 · " + trimmed;
            PersistUserTemplateState("user", savedId);
            AppendLog("保存", "已保存自定义模板「" + trimmed + "」到本地文档：" + userTemplateFile);
            RaiseTemplateChanged();
            RaiseToast("已保存为我的模板：「" + trimmed + "」", SemanticTone.Success, 2600);
        }

        public void ApplyUserTemplate(string id)
        {
            if (BlockIfPatchBusy("使用我的模板")) return;
            if (string.IsNullOrWhiteSpace(id)) return;
            UserSavedTemplate item = savedUserTemplates.Find(t => string.Equals(t.id, id, StringComparison.Ordinal));
            if (item == null || item.lines == null)
            {
                RaiseToast("未找到该自定义模板", SemanticTone.Warning, 2000);
                return;
            }
            PushUndoSnapshot();
            string[] updated = new string[PhraseCount];
            for (int i = 0; i < PhraseCount; i++)
            {
                updated[i] = i < item.lines.Length ? (item.lines[i] ?? string.Empty) : string.Empty;
                CurrentPhrases[i] = updated[i];
            }
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(updated, "已应用我的模板「" + item.name + "」。");
            RaisePhrasesChanged();
            RecordSelectedTemplate("我的模板 · " + item.name, "user", item.id);
            RaiseToast("已应用「" + item.name + "」· 记得点第 1 步保存", SemanticTone.Success, 2600);
        }

        public void DeleteUserTemplate(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            int idx = savedUserTemplates.FindIndex(t => string.Equals(t.id, id, StringComparison.Ordinal));
            if (idx < 0) return;
            string removedName = savedUserTemplates[idx].name;
            savedUserTemplates.RemoveAt(idx);
            bool removedSelected = string.Equals(SelectedTemplateLabel, "我的模板 · " + removedName, StringComparison.Ordinal);
            if (removedSelected)
            {
                SelectedTemplateLabel = string.Empty;
                PersistUserTemplateState(string.Empty, null);
            }
            else
            {
                PersistUserTemplateState(lastUserTemplateKind, lastUserTemplateUserId);
            }
            AppendLog("操作", "已删除自定义模板「" + removedName + "」。");
            RaiseTemplateChanged();
            RaiseToast("已删除「" + removedName + "」", SemanticTone.Neutral, 2000);
        }

        public void ClearSelectedTemplateMarker()
        {
            SelectedTemplateLabel = string.Empty;
            PersistUserTemplateState(string.Empty, null);
            RaiseTemplateChanged();
        }

        public void SetSelectedTemplateLabel(string label)
        {
            string trimmed = (label ?? string.Empty).Trim();
            RecordSelectedTemplate(trimmed, trimmed.StartsWith("我的模板", StringComparison.Ordinal) ? "user" : "builtin", null);
        }

        private void RecordSelectedTemplate(string label, string kind, string userId)
        {
            SelectedTemplateLabel = label ?? string.Empty;
            PersistUserTemplateState(kind ?? string.Empty, userId);
            RaiseTemplateChanged();
        }

        private void LoadUserTemplateState()
        {
            savedUserTemplates.Clear();
            SelectedTemplateLabel = string.Empty;
            try
            {
                if (!File.Exists(userTemplateFile)) return;
                string raw = File.ReadAllText(userTemplateFile, Encoding.UTF8);
                UserTemplateSelectionState data = userTplJson.Deserialize<UserTemplateSelectionState>(raw);
                if (data == null) return;
                SelectedTemplateLabel = (data.selectedLabel ?? string.Empty).Trim();
                if (data.savedTemplates != null)
                {
                    foreach (UserSavedTemplate item in data.savedTemplates)
                    {
                        if (item == null || string.IsNullOrWhiteSpace(item.id) || string.IsNullOrWhiteSpace(item.name)) continue;
                        savedUserTemplates.Add(item);
                    }
                }
                AppendLog("读取", "已读取当前模板记忆：" + (string.IsNullOrEmpty(SelectedTemplateLabel) ? "未选择" : SelectedTemplateLabel) + "（自定义模板 " + savedUserTemplates.Count + " 套）。");
            }
            catch (Exception ex)
            {
                AppendLog("警告", "当前模板记忆文件读取失败，已按首次未选择处理：" + ex.Message);
            }
        }

        private void PersistUserTemplateState(string kind, string userId)
        {
            lastUserTemplateKind = kind ?? string.Empty;
            lastUserTemplateUserId = userId;
            try
            {
                Directory.CreateDirectory(toolDirectory);
                UserTemplateSelectionState payload = new UserTemplateSelectionState
                {
                    selectedLabel = SelectedTemplateLabel ?? string.Empty,
                    selectedKind = kind ?? string.Empty,
                    selectedUserId = userId ?? string.Empty,
                    savedTemplates = savedUserTemplates
                };
                string content = userTplJson.Serialize(payload);
                string tmp = userTemplateFile + ".tmp";
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(userTemplateFile))
                {
                    File.Replace(tmp, userTemplateFile, null, true);
                }
                else
                {
                    File.Move(tmp, userTemplateFile);
                }
            }
            catch (Exception ex)
            {
                AppendException("保存当前模板记忆失败", ex);
            }
        }

        private void ApplyTemplateBodies(string[] bodies, string logMsg, string toastMsg)
        {
            PushUndoSnapshot();
            string[] updated = new string[PhraseCount];
            for (int i = 0; i < PhraseCount; i++)
            {
                bool isAll = Patcher.IsAllAudienceForTesting(CurrentPhrases[i]);
                updated[i] = Patcher.ApplyAudienceForTesting(bodies[i], isAll);
                CurrentPhrases[i] = updated[i];
            }
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(updated, logMsg);
            RaisePhrasesChanged();
            RaiseToast(toastMsg, SemanticTone.Success);
        }

        public void ImportTemplateFile(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath)) return;
            try
            {
                AppendLog("操作", "开始导入模板：" + filePath);
                TemplateLibrary imported = TemplateLibrary.ImportAndReplace(filePath, customTemplateFile, SafetyTextPolicy.CheckTextForTesting);
                Library = imported;
                SelectedTemplateSource = "custom";
                SelectedThemeIndex = 0;
                SelectedPackIndex = 0;
                SaveToolState();
                RaiseTemplateChanged();
                AppendLog("成功", "模板已导入并替换：" + imported.ThemeCount + " 个主题、" + imported.PackCount + " 套、" + imported.PhraseCount + " 条。");
                RaiseToast("模板库已导入：" + imported.PhraseCount + " 条", SemanticTone.Success);
            }
            catch (Exception ex)
            {
                AppendException("模板导入失败，当前模板未改变", ex);
                RaiseInfo("导入失败", ex.Message + "\n\n当前模板没有被替换。", SemanticTone.Warning);
            }
        }

        public void ImportShareFile(string filePath)
        {
            if (BlockIfPatchBusy("导入分享")) return;
            if (!SafetyTextPolicy.RulesReady)
            {
                RaiseInfo("无法导入", "本地安全规则当前不可用，不能导入分享内容。请检查工具文件后重试。", SemanticTone.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(filePath)) return;
            try
            {
                AppendLog("操作", "开始导入喊话分享方案：" + filePath);
                string[] imported = PhraseShareFile.Import(filePath, SafetyTextPolicy.CheckTextForTesting);
                PushUndoSnapshot();
                for (int i = 0; i < PhraseCount; i++) CurrentPhrases[i] = imported[i] ?? string.Empty;
                lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
                if (!PersistDraft(imported, "已导入分享方案并保存到本地文档缓存。"))
                {
                    AppendLog("失败", "分享方案已填入当前编辑区，但文档缓存写入失败。");
                    RaiseInfo("本地保存失败", "10 条喊话已填入，但没有成功保存到本地文档。请先检查本地缓存状态。", SemanticTone.Warning);
                }
                else
                {
                    AppendLog("成功", "喊话分享方案已导入，共 10 条；当前模板库没有改变。");
                    RaiseToast("已导入 10 条分享喊话并自动保存", SemanticTone.Success);
                }
                RaisePhrasesChanged();
            }
            catch (Exception ex)
            {
                AppendException("喊话分享导入失败，当前内容未改变", ex);
                RaiseInfo("导入失败", ex.Message + "\n\n当前 10 条内容没有被替换。", SemanticTone.Warning);
            }
        }

        private void LoadEmbeddedIdioms()
        {
            try
            {
                Idioms = IdiomLibrary.LoadEmbedded();
                if (Idioms != null)
                {
                    AppendLog("读取", "已载入成语模板：" + Idioms.Categories.Length + " 个场景、" + Idioms.Count + " 个成语。");
                }
            }
            catch (Exception ex)
            {
                Idioms = null;
                AppendException("内嵌成语合集载入失败", ex);
            }
        }

        private void CacheBuiltinProtectedBodies()
        {
            protectedBuiltinBodies.Clear();
            try
            {
                string bundledTemplatePath = StartupGuard.EnsureBundledDataFile(
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data", "templates.v5.json"),
                toolDirectory,
                "templates.v5.json");
                if (!File.Exists(bundledTemplatePath)) return;
                TemplateLibrary builtin = TemplateLibrary.Load(bundledTemplatePath, SafetyTextPolicy.CheckTextForTesting);
                foreach (string line in builtin.AllPhrases)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        protectedBuiltinBodies.Add(line.Trim());
                    }
                }
            }
            catch
            {
                // Ignore if built-in file missing during fallback
            }
        }

        public object BuildIdiomsPayload()
        {
            if (Idioms == null)
            {
                return new { available = false, count = 0, categories = new string[0], items = new object[0] };
            }
            return Idioms.ToUiPayload();
        }

        public void ApplyIdiomToRow(int rowIndex, int idiomId)
        {
            if (BlockIfPatchBusy("填入成语")) return;
            if (Idioms == null || rowIndex < 0 || rowIndex >= PhraseCount) return;
            IdiomItem item = Idioms.GetById(idiomId);
            if (item == null) return;
            bool isAll = Patcher.IsAllAudienceForTesting(CurrentPhrases[rowIndex]);
            string body = item.s ?? string.Empty;
            string updated = Patcher.ApplyAudienceForTesting(body, isAll);
            PushUndoSnapshot();
            CurrentPhrases[rowIndex] = updated;
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            PersistDraft(GetTrimmedPhrases(), "已将成语「" + item.i + "」填入第 " + (rowIndex + 1) + " 条（" + body.Length + " 字）。");
            RaisePhrasesChanged();
            string[] cats = Idioms.Categories;
            string catName = (item.c >= 0 && item.c < cats.Length) ? cats[item.c] : "大乱斗成语";
            RecordSelectedTemplate("成语 · " + item.i, "idiom", null);
            RaiseToast("已填入「" + item.i + "」到第 " + (rowIndex + 1) + " 条 · 记得点第 1 步保存", SemanticTone.Success, 2600);
            AppendLog("操作", "已填入内嵌成语「" + item.i + "」（" + catName + "）→ 槽位 " + (rowIndex + 1) + "。");
        }

        public void FillRandomTenIdioms(int categoryIndex)
        {
            if (BlockIfPatchBusy("成语随机配置")) return;
            if (Idioms == null) return;
            string[] bodies = Idioms.BuildRandomTenBodies(categoryIndex, random);
            string[] cats = Idioms.Categories;
            string label = (categoryIndex >= 0 && categoryIndex < cats.Length)
                ? ("成语模板 · " + cats[categoryIndex])
                : "成语模板 · 随机配置";
            ApplyTemplateBodies(bodies, "已从成语模板随机配置 10 条。", "已填入「" + label + "」· 记得点第 1 步保存");
            RecordSelectedTemplate(label, "idiom", null);
        }

        public void ApplyIdiomIds(int[] ids, string label)
        {
            if (BlockIfPatchBusy("应用成语模板")) return;
            if (Idioms == null || ids == null || ids.Length == 0) return;
            PushUndoSnapshot();
            string[] updated = GetTrimmedPhrases();
            int applied = 0;
            int limit = Math.Min(PhraseCount, ids.Length);
            for (int i = 0; i < limit; i++)
            {
                if (ids[i] < 0) continue;
                IdiomItem item = Idioms.GetById(ids[i]);
                if (item == null) continue;
                bool isAll = Patcher.IsAllAudienceForTesting(CurrentPhrases[i]);
                updated[i] = Patcher.ApplyAudienceForTesting(item.s ?? string.Empty, isAll);
                CurrentPhrases[i] = updated[i];
                applied++;
            }
            if (applied == 0) return;
            lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
            string finalLabel = string.IsNullOrWhiteSpace(label) ? "成语模板 · 自选配置" : label.Trim();
            PersistDraft(updated, "已应用「" + finalLabel + "」（" + applied + " 条）。");
            RaisePhrasesChanged();
            RecordSelectedTemplate(finalLabel, "idiom", null);
            RaiseToast("已填入「" + finalLabel + "」（" + applied + " 条）· 记得点第 1 步保存", SemanticTone.Success, 2600);
        }

        public bool HasProtectedTemplateInCurrentPhrases()
        {
            for (int i = 0; i < PhraseCount; i++)
            {
                string raw = (CurrentPhrases[i] ?? string.Empty).Trim();
                if (raw.Length == 0) continue;
                string body = Patcher.ApplyAudienceForTesting(raw, false).Trim();
                if (protectedBuiltinBodies.Contains(body)) return true;
                if (Idioms != null && Idioms.ContainsProtectedBody(body)) return true;
            }
            return false;
        }

        public void ExportShareFile(string filePath)
        {
            if (HasProtectedTemplateInCurrentPhrases())
            {
                AppendLog("拦截", "已阻止导出：当前喊话包含软件内置模板或成语合集内容（仅供软件内使用）。");
                RaiseInfo("不支持导出", "当前 10 条喊话包含软件内置模板或成语合集内容。\n\n软件内的模板仅供软件内使用，不支持导出。请改为自己手写的内容后再导出分享。", SemanticTone.Warning);
                return;
            }
            if (!SafetyTextPolicy.RulesReady)
            {
                RaiseInfo("无法导出", "本地安全规则当前不可用，不能导出分享内容。", SemanticTone.Warning);
                return;
            }
            if (string.IsNullOrWhiteSpace(filePath)) return;
            try
            {
                PhraseShareFile.Export(filePath, CurrentPhrases, SafetyTextPolicy.CheckTextForTesting);
                AppendLog("成功", "已导出当前显示的 10 条喊话分享方案：" + filePath);
                RaiseToast("已导出 10 条分享方案", SemanticTone.Success);
            }
            catch (Exception ex)
            {
                AppendException("喊话分享导出失败", ex);
                RaiseInfo("导出失败", ex.Message + "\n\n未覆盖目标文件。", SemanticTone.Warning);
            }
        }

        // ---- Auto-save & safety validation ----

        private void AutoSaveTimerTick(object sender, EventArgs e)
        {
            autoSaveTimer.Stop();
            PushUndoSnapshot();
            string[] trimmed = GetTrimmedPhrases();
            if (PersistDraft(trimmed, "输入内容已自动缓存。"))
            {
                DraftDirty = false;
            }
            RaiseStateUpdated();
        }

        private bool PersistDraft(string[] phrases, string successMessage)
        {
            PhrasePersistenceResult saved = Patcher.SavePhrasesFileForTesting(phraseFile, phrases);
            if (!saved.Succeeded)
            {
                DraftDirty = true;
                CacheStatusText = "本地缓存：保存失败";
                CacheStatusTone = SemanticTone.Danger;
                AppendLog("失败", "草稿保存失败：" + (saved.Error ?? "未知保存错误"));
                RefreshWorkflowAndMetrics();
                return false;
            }
            SetDraftState(phrases, "已保存");
            DraftDirty = false;
            AppendLog("成功", successMessage + "（草稿，不改变受保护方案）");
            return true;
        }

        private void SetDraftState(string[] phrases, string stateText)
        {
            long draftVersion = protectedState.Confirmed == null ? 1 : protectedState.Confirmed.ContentVersion;
            protectedState.SetDraft(PhrasePlanSnapshot.Create(phrases, draftVersion));
            string validation = Patcher.ValidatePhrasesForTesting(phrases);
            string weGameValidation = Patcher.ValidatePhrasesForWeGameForTesting(phrases);
            bool syncReady = validation == null && weGameValidation == null;
            CacheStatusText = syncReady
                ? "本地草稿：" + stateText + " · " + DateTime.Now.ToString("HH:mm:ss")
                : "本地草稿已保存 · 存在超长或空行";
            CacheStatusTone = syncReady ? SemanticTone.Neutral : SemanticTone.Warning;
            UpdateSafetyAndDiff();
        }

        private void UpdateSafetyAndDiff()
        {
            string[] trimmed = GetTrimmedPhrases();
            CurrentSafetyFinding = SafetyTextPolicy.CheckAllForTesting(trimmed);
            SafetyBadge = ShoutViewModel.BuildSafetyBadge(SafetyTextPolicy.RulesReady, CurrentSafetyFinding);

            int diff = 0;
            PhrasePlanSnapshot confirmed = protectedState.Confirmed;
            if (confirmed != null)
            {
                for (int i = 0; i < PhraseCount; i++)
                {
                    string a = i < trimmed.Length ? trimmed[i] : string.Empty;
                    string b = i < confirmed.Phrases.Length ? (confirmed.Phrases[i] ?? string.Empty).Trim() : string.Empty;
                    if (!string.Equals(a, b, StringComparison.Ordinal))
                    {
                        diff++;
                    }
                }
            }
            else
            {
                int filled = 0;
                for (int i = 0; i < PhraseCount; i++) if (!string.IsNullOrEmpty(trimmed[i])) filled++;
                diff = filled > 0 ? filled : 0;
            }
            PendingChangeCount = diff;
            RefreshWorkflowAndMetrics();
        }

        public RowIssue GetRowIssue(int index)
        {
            if (index < 0 || index >= PhraseCount) return null;
            string raw = (CurrentPhrases[index] ?? string.Empty).Trim();
            if (CurrentSafetyFinding != null && CurrentSafetyFinding.LineNumber == index + 1)
            {
                return new RowIssue { RowIndex = index, Message = "安全拦截：" + CurrentSafetyFinding.Category, Tone = SemanticTone.Danger };
            }
            if (raw.Length > Patcher.MaxPhraseLength)
            {
                return new RowIssue { RowIndex = index, Message = "超出最大长度限制", Tone = SemanticTone.Danger };
            }
            if (raw.Length > Patcher.WeGameMaxPhraseLength)
            {
                return new RowIssue { RowIndex = index, Message = "超过 WeGame 50 字符同步上限", Tone = SemanticTone.Warning };
            }
            return null;
        }

        // ---- Primary workflow actions ----

        public void SaveAndConfirmPlan()
        {
            if (BlockIfPatchBusy("保存并同步")) return;
            AppendLog("操作", "用户点击①保存并同步。");
            autoSaveTimer.Stop();
            string[] phrases = GetTrimmedPhrases();
            if (!PersistDraft(phrases, "内容已保存到文档缓存。"))
            {
                RaiseInfo("本地保存失败", "草稿没有成功保存到本地文档，未开启同步。", SemanticTone.Warning);
                return;
            }
            string validation = Patcher.ValidatePhrasesForTesting(phrases);
            if (validation != null)
            {
                int emptyIdx = FindFirstEmptyRow(phrases);
                if (emptyIdx >= 0 && FocusRowRequested != null) FocusRowRequested(emptyIdx);
                AppendLog("提示", "保存校验未通过：" + validation);
                RaiseInfo("内容尚未可同步", validation, SemanticTone.Warning);
                return;
            }
            string weGameValidation = Patcher.ValidatePhrasesForWeGameForTesting(phrases);
            if (weGameValidation != null)
            {
                int overIdx = FindFirstOverLengthRow(phrases, Patcher.WeGameMaxPhraseLength);
                if (overIdx >= 0 && FocusRowRequested != null) FocusRowRequested(overIdx);
                AppendLog("提示", "保存校验未通过：" + weGameValidation);
                RaiseInfo("WeGame 内容限制", weGameValidation, SemanticTone.Warning);
                return;
            }
            SafetyFinding finding = SafetyTextPolicy.CheckAllForTesting(phrases);
            if (finding != null)
            {
                if (FocusRowRequested != null) FocusRowRequested(Math.Max(0, finding.LineNumber - 1));
                AppendLog("提示", "保存时安全检查未通过：第 " + finding.LineNumber + " 条，类别 " + finding.Category + "。");
                RaiseInfo("内容尚未可同步", "第 " + finding.LineNumber + " 条未通过本地安全检查：" + finding.Category + "。", SemanticTone.Danger);
                return;
            }

            // Idempotent short-circuit: skip version bump & receipt reset if confirmed content is already identical
            if (HasConfirmedContent && protectedState.Confirmed != null)
            {
                string currentHash = PhrasePlanSnapshot.ComputeHash(phrases);
                if (string.Equals(protectedState.Confirmed.ContentHash, currentHash, StringComparison.Ordinal))
                {
                    UpdateSafetyAndDiff();
                    MarkActivePresetSynced(true);
                    RaiseToast("当前内容已保存（V" + protectedState.Confirmed.ContentVersion + "），无需重复同步", SemanticTone.Success, 2200);
                    return;
                }
            }

            PushUndoSnapshot();
            PhrasePlanSnapshot confirmed = protectedState.PrepareConfirmation();
            PhrasePersistenceResult protectedSaved = PhrasePlanStore.TrySaveConfirmed(protectedPlanFile, confirmed);
            if (!protectedSaved.Succeeded)
            {
                AppendLog("失败", "受保护方案保存失败：" + (protectedSaved.Error ?? "未知保存错误"));
                RaiseInfo("方案确认失败", "草稿已保存，但受保护方案没有写入成功：\n\n" + (protectedSaved.Error ?? "未知保存错误"), SemanticTone.Warning);
                return;
            }

            protectedState.SetConfirmed(confirmed);
            currentJson = Patcher.BuildPhrasesJson(confirmed.Phrases);
            HasConfirmedContent = true;
            if (server != null)
            {
                server.ResetSyncResult();
                lastObservedSyncResultCode = int.MinValue;
                lastObservedInGameGateWarning = null;
            }
            UpdateProtectedPlanStatus(confirmed, false);
            UpdateSafetyAndDiff();
            MarkActivePresetSynced(true);
            AppendLog("调用", "SaveAndConfirmPlan 已落盘受保护方案 V" + confirmed.ContentVersion + "（摘要 " + ShoutViewModel.ShortHash(confirmed.ContentHash) + "），等待 WeGame 拉取与回执。");

            if (IsPatchReady)
            {
                RaiseToast("① 已保存 V" + confirmed.ContentVersion + " · 辅助设置页将在 10 秒内自动同步", SemanticTone.Success, 3400);
            }
            else if (CacheProbe.State == CacheProbeState.LegacyOnly || CacheProbe.State == CacheProbeState.NoCacheYet)
            {
                RaiseToast("① 已保存 V" + confirmed.ContentVersion + " · 请先在 WeGame 打开一次辅助设置", SemanticTone.Accent, 3800);
            }
            else
            {
                RaiseToast("① 已保存 V" + confirmed.ContentVersion + " · 现在请点击②安装覆盖", SemanticTone.Success, 3400);
            }
        }

        private static int FindFirstEmptyRow(string[] phrases)
        {
            for (int i = 0; i < phrases.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(phrases[i])) return i;
            }
            return -1;
        }

        private static int FindFirstOverLengthRow(string[] phrases, int max)
        {
            for (int i = 0; i < phrases.Length; i++)
            {
                if ((phrases[i] ?? string.Empty).Length > max) return i;
            }
            return -1;
        }

        public async void RunRepairInspection()
        {
            AppendLog("操作", "用户点击③一键检测与修复。");
            if (PatchBusy)
            {
                RaiseToast("当前已有操作正在进行，请稍候", SemanticTone.Warning);
                return;
            }

            AppendLog("调用", "RunRepairInspection 开始只读检测 WeGame 缓存（路径=" + (WeGameStatus.ExecutablePath ?? "未检测到") + "）。");
            RaiseToast("正在执行只读缓存检测…", SemanticTone.Accent, 1800);
            DiagnosticReport report = diagnosisLedger.Begin(Guid.NewGuid().ToString("N"));
            Stopwatch inspectSw = Stopwatch.StartNew();
            CacheInspectionResult inspection = await Task.Run(delegate
            {
                return Patcher.InspectCurrentWeGame(WeGameStatus.ExecutablePath, delegate(string line) { PostToUi(delegate { AppendLog("检测", line); }); });
            });
            inspectSw.Stop();
            if (Closing) return;

            ApplyInspectionToCacheProbe(inspection);
            AppendLog("读取", "缓存检测完成（耗时 " + inspectSw.ElapsedMilliseconds + "ms）：候选数=" + inspection.CandidateCount
                + " | 补丁存在=" + inspection.PatchPresent
                + " | 补丁版本=" + (string.IsNullOrEmpty(inspection.PatchVersion) ? "无" : inspection.PatchVersion)
                + " | 目标=" + (string.IsNullOrEmpty(inspection.CandidatePath) ? "未找到" : inspection.CandidatePath));
            WeGameStatus inspectedStatus = inspection.WeGame ?? WeGameStatus;
            UpdateSnapshot updateSnapshot = new UpdateSnapshot(
                ToolCompatibility.ToolVersion,
                inspectedStatus.Version,
                inspectedStatus.AssistantVersion,
                "未知",
                inspection.PageResourceId,
                inspection.PatchVersion,
                inspection.PatchPresent);
            UpdateCheckResult update = UpdateDetector.Compare(lastUpdateSnapshot, updateSnapshot);
            lastUpdateSnapshot = updateSnapshot;
            PhrasePersistenceResult savedSnapshot = UpdateSnapshotStore.Save(updateSnapshotFile, updateSnapshot);
            if (!savedSnapshot.Succeeded)
            {
                AppendLog("失败", "更新检测快照保存失败：" + (savedSnapshot.Error ?? "未知保存错误"));
            }

            string message = inspection.Message ?? "检查未返回结果。";
            string evidence = BuildInspectionEvidence(inspection);
            AppendLog(inspection.Completed ? "检测" : "失败", "一键检查：" + message);
            if (update.HasRelevantChange)
            {
                AppendLog("更新", "检测到状态变化：工具=" + update.ToolUpdated + "，WeGame=" + update.WeGameUpdated
                    + "，助手=" + update.AssistantUpdated + "，页面=" + update.PageChanged + "，补丁缺失=" + update.PatchMissing + "。");
            }

            RefreshWorkflowAndMetrics();

            // Fixed ordering: always inspect cache & patch presence FIRST (never block on pageConnected before patch exists!)
            if (!inspection.Completed)
            {
                diagnosisLedger.Complete(report, "检查未完成", message);
                lastDiagnosisReport = BuildCurrentStatusReport() + "\r\n\r\n本次一键检查：" + message + evidence;
                RaiseInfo("需要生成新版页面缓存", message + "\n\n本次没有修改缓存。", SemanticTone.Warning);
                return;
            }
            if (!inspection.PatchPresent)
            {
                string missingMsg = "已找到当前版本的喊话设置缓存，但覆盖补丁尚未安装。";
                diagnosisLedger.Complete(report, "待安装补丁", missingMsg);
                lastDiagnosisReport = BuildCurrentStatusReport() + "\r\n\r\n本次一键检查：" + missingMsg + evidence;
                if (!HasConfirmedContent)
                {
                    RaiseInfo("补丁尚未安装", missingMsg + "\n\n请先点击「① 保存并同步」确认 10 条喊话，再点击「② 安装覆盖」。", SemanticTone.Accent);
                    return;
                }
                if (!RunningAsAdministrator)
                {
                    RaiseInfo("需要管理员权限", missingMsg + "\n\n请先点击「以管理员重开」，再点击「② 安装覆盖」。", SemanticTone.Warning);
                    return;
                }
                RaiseConfirm("检测到补丁未安装", missingMsg + "\n\n是否现在直接进入「② 安装覆盖」流程（自动关闭并重开 WeGame）？", SemanticTone.Accent, "立即安装", "取消", delegate(bool ok)
                {
                    if (ok) InstallStrongOverride();
                });
                return;
            }
            if (!HasConfirmedContent)
            {
                string noPlanMsg = "补丁已安装完整，但尚未确认 10 条喊话方案。";
                diagnosisLedger.Complete(report, "待确认方案", noPlanMsg);
                lastDiagnosisReport = BuildCurrentStatusReport() + "\r\n\r\n本次一键检查：" + noPlanMsg + evidence;
                RaiseInfo("请先保存方案", noPlanMsg + "\n\n请点击「① 保存并同步」后，打开 WeGame 辅助设置即可自动生效。", SemanticTone.Accent);
                return;
            }
            if (!server.IsPageConnected)
            {
                string waitMsg = "补丁已安装完整，但 WeGame 辅助设置页面尚未连接到本工具。\n\n请在 WeGame 中打开：英雄联盟 → 辅助设置 → 其他辅助（保持工具运行），等待显示「已核对」。";
                diagnosisLedger.Complete(report, "等待页面", waitMsg);
                lastDiagnosisReport = BuildCurrentStatusReport() + "\r\n\r\n本次一键检查：" + waitMsg + evidence;
                RaiseInfo("补丁已就绪，等待打开页面", waitMsg, SemanticTone.Accent);
                return;
            }
            if (Telemetry.PureMode == 1)
            {
                RaiseInfo("请关闭纯净模式", "云端方案与补丁均已就绪，但 WeGame 开启了「纯净模式」，游戏内喊话将不会生效！请在辅助设置右上角关闭纯净模式。", SemanticTone.Warning);
                return;
            }
            if (Telemetry.AnnounceEnabled == 0)
            {
                RaiseInfo("请开启一键喊话开关", "云端方案与补丁均已就绪，但 WeGame「其他辅助 → 一键喊话」开关处于关闭状态，请在页面中开启。", SemanticTone.Warning);
                return;
            }

            diagnosisLedger.Complete(report, "配置检查完成", "当前页面补丁完整且已连接。");
            lastDiagnosisReport = BuildCurrentStatusReport() + "\r\n\r\n本次一键检查：当前页面补丁完整且已连接。" + evidence;
            RaiseToast("③ 检测通过：补丁完整、页面已连接", SemanticTone.Success, 3000);
        }

        private async Task RefreshCacheProbeQuietlyAsync(string executablePath, bool quietWhenUnchanged = false)
        {
            if (Closing || cacheProbeInProgress || PatchBusy || string.IsNullOrWhiteSpace(executablePath)) return;
            cacheProbeInProgress = true;
            CacheProbe.IsChecking = true;
            try
            {
                CacheProbeState prevState = CacheProbe.State;
                string prevCandidate = CacheProbe.CandidatePath;
                bool prevHot = CacheProbe.HotUpdateDetected;
                bool prevForce = CacheProbe.ForceCompatible;
                CacheInspectionResult result = await Task.Run(delegate
                {
                    return Patcher.InspectCurrentWeGame(executablePath, delegate { });
                });
                if (Closing) return;
                ApplyInspectionToCacheProbe(result);
                bool changed = CacheProbe.State != prevState
                    || !string.Equals(CacheProbe.CandidatePath, prevCandidate, StringComparison.Ordinal)
                    || CacheProbe.HotUpdateDetected != prevHot
                    || CacheProbe.ForceCompatible != prevForce;
                if (!quietWhenUnchanged || changed)
                {
                    AppendLog("读取", "后台缓存探测：" + CacheProbe.Summary
                        + (string.IsNullOrEmpty(CacheProbe.PatchVersion) ? string.Empty : "（补丁 " + CacheProbe.PatchVersion + "）")
                        + (string.IsNullOrEmpty(CacheProbe.Detail) ? string.Empty : " | " + CacheProbe.Detail));
                }
                RefreshWorkflowAndMetrics();
            }
            catch (Exception ex)
            {
                if (!quietWhenUnchanged)
                {
                    AppendLog("警告", "[读取] 后台缓存探测失败：" + ex.Message);
                }
            }
            finally
            {
                CacheProbe.IsChecking = false;
                cacheProbeInProgress = false;
            }
        }

        private void ApplyInspectionToCacheProbe(CacheInspectionResult result)
        {
            if (result == null)
            {
                CacheProbe.State = CacheProbeState.Unknown;
                CacheProbe.Summary = "缓存状态未知";
                CacheProbe.Detail = string.Empty;
                return;
            }
            bool hadPatchBefore = PatchAppliedThisSession
                || CacheProbe.State == CacheProbeState.PatchPresent
                || (lastUpdateSnapshot != null && lastUpdateSnapshot.PatchPresent);
            CacheProbe.CandidatePath = result.CandidatePath ?? string.Empty;
            CacheProbe.PatchVersion = result.PatchVersion ?? string.Empty;
            string msg = result.Message ?? string.Empty;
            bool isMissingCacheMsg = msg.Contains("旧版遗留") || msg.Contains("尚未生成") || msg.Contains("没有找到") || msg.Contains("未找到") || msg.Contains("打开一次");

            if (result.WeGame != null)
            {
                int rawEval = ToolCompatibility.Evaluate(result.WeGame);
                string vPair = (result.WeGame.Version ?? string.Empty) + "|" + (result.WeGame.AssistantVersion ?? string.Empty);
                if (rawEval < 0)
                {
                    forceCompatCheckedVersionPair = vPair;
                    if (result.ForceCompatible || isMissingCacheMsg)
                    {
                        bool firstActivation = !forceCompatAllowedForVersionPair && result.ForceCompatible;
                        forceCompatAllowedForVersionPair = true;
                        forceCompatRejectedForVersionPair = false;
                        CacheProbe.ForceCompatible = result.ForceCompatible;
                        CompatibilityCode = 2;
                        CompatibilityBadge = ShoutViewModel.BuildCompatibilityBadge(2);
                        if (firstActivation)
                        {
                            AppendLog("成功", "特征强行兼容已激活：WeGame " + result.WeGame.Version + " 页面语义锚点 100% 匹配，已自动放行。");
                        }
                    }
                    else
                    {
                        forceCompatAllowedForVersionPair = false;
                        forceCompatRejectedForVersionPair = true;
                        CacheProbe.ForceCompatible = false;
                        CompatibilityCode = -1;
                        CompatibilityBadge = ShoutViewModel.BuildCompatibilityBadge(-1);
                    }
                }
                else
                {
                    CacheProbe.ForceCompatible = false;
                }
            }

            if (result.Completed && result.CandidateFound)
            {
                if (result.PatchPresent)
                {
                    CacheProbe.HotUpdateDetected = false;
                    lastAlertedHotUpdateKey = null;
                    CacheProbe.State = CacheProbeState.PatchPresent;
                    CacheProbe.Summary = result.ForceCompatible ? "强行兼容已就绪" : "补丁已安装";
                    CacheProbe.Detail = "打开辅助设置即可实时同步并显示";
                }
                else
                {
                    CacheProbe.State = CacheProbeState.PatchMissing;
                    if (hadPatchBefore)
                    {
                        CacheProbe.HotUpdateDetected = true;
                        PatchAppliedThisSession = false;
                        if (lastUpdateSnapshot != null && !string.IsNullOrWhiteSpace(result.PageResourceId))
                        {
                            lastUpdateSnapshot = lastUpdateSnapshot.WithPageEvidence(result.PageResourceId, result.PatchVersion, false);
                            UpdateSnapshotStore.Save(updateSnapshotFile, lastUpdateSnapshot);
                        }
                        CacheProbe.Summary = "检测到网页热更";
                        CacheProbe.Detail = "腾讯热更覆盖了缓存，请一键重注";
                        string hotKey = (result.CandidatePath ?? string.Empty) + "|" + (result.PageResourceId ?? string.Empty);
                        if (!string.Equals(lastAlertedHotUpdateKey, hotKey, StringComparison.Ordinal))
                        {
                            lastAlertedHotUpdateKey = hotKey;
                            AppendLog("更新", "检测到腾讯后台热更新了辅助设置网页缓存（原补丁已被新缓存替换），请点击主页横幅「立即强行重注」恢复！");
                            RaiseToast("检测到 WeGame 网页热更，请点击横幅一键强行重注", SemanticTone.Warning, 5200);
                        }
                    }
                    else
                    {
                        CacheProbe.HotUpdateDetected = false;
                        CacheProbe.Summary = "待安装补丁";
                        CacheProbe.Detail = result.ForceCompatible ? "已启用特征强行兼容" : "已识别新版页面缓存";
                    }
                }
                return;
            }
            if (msg.Contains("旧版遗留"))
            {
                CacheProbe.State = CacheProbeState.LegacyOnly;
                CacheProbe.Summary = "缺少新版缓存";
                CacheProbe.Detail = "请先在 WeGame 打开一次辅助设置";
            }
            else if (isMissingCacheMsg)
            {
                CacheProbe.State = CacheProbeState.NoCacheYet;
                CacheProbe.Summary = "尚未生成缓存";
                CacheProbe.Detail = "请先在 WeGame 打开一次辅助设置";
            }
            else
            {
                CacheProbe.State = CacheProbeState.Unknown;
                CacheProbe.Summary = "待检测缓存";
                CacheProbe.Detail = msg;
            }
        }

        public void TogglePauseProtection()
        {
            if (server == null || !server.IsRunning) return;
            if (!server.ProtectionPaused)
            {
                server.SetProtectionPaused(true);
                Telemetry.ServerText = "已暂停自动恢复";
                Telemetry.ServerTone = SemanticTone.Warning;
                AppendLog("操作", "用户暂停自动恢复，允许手动修改 WeGame 内容。");
                RaiseToast("自动恢复已暂停，现在可在 WeGame 手动修改", SemanticTone.Warning, 3200);
                RefreshWorkflowAndMetrics();
            }
            else
            {
                if (server.HasUnknownSyncResult && !WeGameStatus.IsRunning)
                {
                    string autoErr;
                    if (server.ClearFenceOnVerifiedWeGameExit(out autoErr))
                    {
                        lastObservedUnknownSyncStage = null;
                        AppendLog("恢复", "WeGame 未运行，已自动解除上次遗留的同步锁。");
                    }
                }
                if (server.HasUnknownSyncResult)
                {
                    RaiseConfirm(
                        "确认 WeGame 已重新启动",
                        "检测到上次同步请求没有最终结果。为避免新旧请求同时写入，自动恢复仍被安全锁阻止。\n\n只有在你已完全退出 WeGame（包括游戏和助手），再重新打开 WeGame 后，才能解除旧请求。现在是否已完成？",
                        SemanticTone.Warning,
                        "已重启并解除",
                        "暂不解除",
                        delegate(bool ok)
                        {
                            if (!ok)
                            {
                                AppendLog("等待", "用户未确认 WeGame 已完全重启；旧同步请求锁继续保持。");
                                return;
                            }
                            string recoveryError;
                            if (!server.ResolveAfterConfirmedSessionRebuild(true, out recoveryError))
                            {
                                AppendLog("错误", recoveryError ?? "旧同步请求锁未能解除。");
                                RaiseInfo("无法解除旧请求锁", (recoveryError ?? "旧同步请求锁未能解除。") + "\n\n自动恢复仍保持暂停。", SemanticTone.Warning);
                                return;
                            }
                            AppendLog("操作", "用户确认 WeGame 已完全重启；旧请求锁已解除。");
                            server.SetProtectionPaused(false);
                            lastObservedSyncResultCode = int.MinValue;
                            lastObservedInGameGateWarning = null;
                            RaiseToast("已解除旧锁并恢复自动保护", SemanticTone.Success);
                            RefreshWorkflowAndMetrics();
                        });
                    return;
                }
                server.SetProtectionPaused(false);
                lastObservedSyncResultCode = int.MinValue;
                lastObservedInGameGateWarning = null;
                AppendLog("操作", "用户恢复自动恢复，继续保护原已确认方案。");
                RaiseToast("已恢复自动保护", SemanticTone.Success);
                RefreshWorkflowAndMetrics();
            }
        }

        public void InstallStrongOverride()
        {
            AppendLog("操作", "用户点击②安装强力覆盖。");
            if (!RunningAsAdministrator)
            {
                AppendLog("提示", "应用被阻止：当前不是管理员权限。");
                RaiseInfo("需要管理员权限", "当前不是管理员权限。\n\n请点击右上角“管理员重开”，允许 Windows 授权后再安装强力覆盖。", SemanticTone.Warning);
                return;
            }
            if (CompatibilityCode != 1 && CompatibilityCode != 2)
            {
                string msg = CompatibilityCode < 0
                    ? ToolCompatibility.BuildAlertMessage(WeGameStatus)
                    : "无法确认 WeGame 或 WeGame 助手版本。\n\n请先打开 WeGame；仍无法检测请联系作者。";
                AppendLog("提示", "应用被阻止：版本校验未通过。");
                RaiseInfo("版本校验未通过", msg, SemanticTone.Warning);
                return;
            }
            bool installVerified = (CompatibilityCode == 1 || CompatibilityCode == 2) && !string.IsNullOrWhiteSpace(WeGameStatus.ExecutablePath);
            string blockMessage = WorkflowGuide.GetApplyBlockMessage(
                WeGameStatus.IsRunning, HasSeenWeGameRunning, currentJson != null, HasConfirmedContent, PatchBusy, installVerified);
            if (blockMessage != null)
            {
                RaiseInfo("请按提示操作", blockMessage, SemanticTone.Accent);
                return;
            }
            PhrasePlanSnapshot protectedSnapshot = protectedState.Confirmed;
            if (protectedSnapshot == null || string.IsNullOrWhiteSpace(currentJson))
            {
                RaiseInfo("没有受保护方案", "请先点击「① 保存并同步」确认 10 条喊话方案。", SemanticTone.Accent);
                return;
            }
            string weGameValidation = Patcher.ValidatePhrasesForWeGameForTesting(protectedSnapshot.Phrases);
            if (weGameValidation != null)
            {
                RaiseInfo("WeGame 内容限制", weGameValidation, SemanticTone.Warning);
                return;
            }
            if (CacheProbe.State == CacheProbeState.LegacyOnly || CacheProbe.State == CacheProbeState.NoCacheYet)
            {
                RaiseInfo("尚未生成新版辅助设置缓存", "请先打开 WeGame，进入「英雄联盟 → 辅助设置 → 其他辅助」停留 2 秒让新版页面缓存落地，再回来点击「② 安装覆盖」。", SemanticTone.Warning);
                return;
            }

            bool gameClientRunning;
            bool weGameUpdating;
            string processCheckError;
            if (!WeGameProcessController.TryCheckRuntimeProcesses(out gameClientRunning, out weGameUpdating, out processCheckError))
            {
                AppendLog("未知", "无法确认游戏或 WeGame 更新进程状态：" + processCheckError);
                RaiseInfo("进程状态未知", "目前无法确认游戏或 WeGame 是否正在运行或更新，未修改缓存。\n\n原因：" + processCheckError, SemanticTone.Warning);
                return;
            }
            if (gameClientRunning)
            {
                RaiseInfo("游戏正在运行", "检测到英雄联盟客户端正在运行。\n\n请先退出游戏客户端再点击②，本次未关闭 WeGame。", SemanticTone.Warning);
                return;
            }
            if (weGameUpdating)
            {
                RaiseInfo("WeGame 正在更新", "检测到 WeGame 正在更新，请等更新完成后再点击③检测。", SemanticTone.Warning);
                return;
            }
            string weGameExecutable = WeGameStatus.ExecutablePath;
            if (string.IsNullOrWhiteSpace(weGameExecutable))
            {
                RaiseInfo("未找到 WeGame", "没有找到 WeGame 程序位置，无法自动关闭和重新打开。", SemanticTone.Warning);
                return;
            }

            bool closeBeforeApply = WeGameStatus.IsRunning;
            string confirmText = WorkflowGuide.SecuritySoftwareNotice + (closeBeforeApply
                ? "\n\n点击确定后，工具会自动关闭 WeGame、安装强力覆盖补丁，然后重新打开。"
                : "\n\n点击确定后，工具会安装强力覆盖补丁，然后打开 WeGame。");

            RaiseConfirm("使用前安全提示", confirmText, SemanticTone.Warning, "确认安装", "取消", delegate(bool confirmed)
            {
                if (!confirmed)
                {
                    AppendLog("操作", "用户取消安装强力覆盖。");
                    return;
                }
                ExecutePatchAsync(protectedSnapshot, weGameExecutable, closeBeforeApply);
            });
        }

        private async void ExecutePatchAsync(PhrasePlanSnapshot protectedSnapshot, string weGameExecutable, bool closeBeforeApply)
        {
            string[] phrases = (string[])protectedSnapshot.Phrases.Clone();
            string weGameValidation = Patcher.ValidatePhrasesForWeGameForTesting(phrases);
            if (weGameValidation != null)
            {
                RaiseInfo("WeGame 内容限制", weGameValidation, SemanticTone.Warning);
                return;
            }

            DiagnosticReport operationReport = diagnosisLedger.Begin(Guid.NewGuid().ToString("N"));
            AppendLog("诊断", "本次应用操作编号：" + operationReport.OperationId);
            server.ResetSyncResult();
            lastObservedSyncResultCode = int.MinValue;
            PatchBusy = true;
            RefreshWorkflowAndMetrics();
            UpdateProgress(0, "准备开始", SemanticTone.Accent);

            bool restartSucceeded = false;
            string restartError = null;
            CacheInspectionResult postPatchInspection = null;
            Stopwatch patchSw = Stopwatch.StartNew();
            try
            {
                string path = await Task.Run(delegate
                {
                    Action<string> report = delegate(string line) { PostToUi(delegate { AppendLog("调用", line); }); };
                    WeGameProcessController.EnsureRuntimeProcessesIdle();
                    if (closeBeforeApply)
                    {
                        WeGameProcessController.CloseVerifiedProcesses(weGameExecutable, report);
                    }
                    if (server != null && server.HasUnknownSyncResult)
                    {
                        string clearError;
                        if (server.ClearFenceOnVerifiedWeGameExit(out clearError))
                        {
                            report("WeGame 进程已退出，已同步清理未决同步锁。");
                        }
                    }
                    string patchedPath = Patcher.ApplyToCurrentWeGame(
                        phrases,
                        weGameExecutable,
                        report,
                        delegate(int value, string text) { PostToUi(delegate { UpdateProgress(value, text, value >= 100 ? SemanticTone.Success : SemanticTone.Accent); }); });
                    postPatchInspection = Patcher.InspectCurrentWeGame(weGameExecutable, report);
                    try
                    {
                        WeGameProcessController.StartVerified(weGameExecutable, report);
                        restartSucceeded = true;
                    }
                    catch (Exception restartException)
                    {
                        restartError = restartException.Message;
                        logger.WriteException("自动重新打开 WeGame 失败", restartException);
                    }
                    return patchedPath;
                });
                patchSw.Stop();
                // Update CacheProbe on UI thread (avoid cross-thread race)
                ApplyInspectionToCacheProbe(postPatchInspection);
                lastWeGameRunningForProbe = WeGameStatus.IsRunning;
                AppendLog("调用", "ApplyToCurrentWeGame 完成（总耗时 " + patchSw.ElapsedMilliseconds + "ms）：目标=" + path + " | 重启WeGame=" + (restartSucceeded ? "成功" : "失败(" + restartError + ")"));

                WeGameStatus inspectedStatus = postPatchInspection == null ? WeGameStatus : (postPatchInspection.WeGame ?? WeGameStatus);
                UpdateSnapshot baseline = (lastUpdateSnapshot ?? new UpdateSnapshot(
                    ToolCompatibility.ToolVersion, inspectedStatus.Version, inspectedStatus.AssistantVersion, "未知", "未知", "未知", false))
                    .WithClientVersions(ToolCompatibility.ToolVersion, inspectedStatus.Version, inspectedStatus.AssistantVersion);
                UpdateSnapshot verifiedBaseline = baseline.WithVerifiedPatchEvidence(postPatchInspection);
                if (verifiedBaseline != null)
                {
                    lastUpdateSnapshot = verifiedBaseline;
                    lastUpdateSignature = inspectedStatus.Signature() + "|" + verifiedBaseline.PatchPresent;
                    UpdateSnapshotStore.Save(updateSnapshotFile, verifiedBaseline);
                }

                AppendLog("成功", "应用成功：" + path);
                PatchAppliedThisSession = true;
                diagnosisLedger.Complete(operationReport, "缓存写入并验证成功", "目标缓存已写入并完成校验：" + path);
                lastDiagnosisReport = BuildCurrentStatusReport() + "\r\n\r\n本次应用操作编号：" + operationReport.OperationId;
                UpdateProgress(100, "安装完成，等待 WeGame 确认", SemanticTone.Success);

                if (restartSucceeded)
                {
                    RaiseInfo(
                        "补丁已应用 · 页面接管与秒级热切已就绪",
                        "强力覆盖补丁已应用成功！\n\n"
                        + "【V6.40 升级特性】现已强行接管 WeGame 辅助设置页面显示，打开「英雄联盟 → 辅助设置 → 其他辅助」即可直接看到 10 条自定义喊话，切换 5 档预设约 1.5 秒实时热同步！\n\n"
                        + "（若偶遇 WeGame 界面缓存延迟未刷新，请以进游戏内按快捷键实际触发为准，期间保持本工具运行。）",
                        SemanticTone.Success);
                }
                else
                {
                    AppendLog("警告", "内容已应用，但 WeGame 自动重开失败：" + restartError);
                    RaiseInfo("请手动打开 WeGame", "内容已经应用，但 WeGame 没有自动打开，请手动启动 WeGame。", SemanticTone.Warning);
                }
            }
            catch (Exception ex)
            {
                if (closeBeforeApply && !restartSucceeded)
                {
                    try
                    {
                        WeGameProcessController.StartVerified(weGameExecutable, delegate(string line) { AppendLog("信息", line); });
                        restartSucceeded = true;
                    }
                    catch (Exception restartException)
                    {
                        restartError = restartException.Message;
                        logger.WriteException("应用失败后的 WeGame 自动重开失败", restartException);
                    }
                }
                PatchAppliedThisSession = false;
                UpdateProgress(ProgressValue, "应用失败", SemanticTone.Danger);
                AppendException("应用强力覆盖失败", ex);
                lastDiagnosisReport = BuildFailureReport(ex, closeBeforeApply, restartSucceeded, restartError) + "\r\n\r\n本次应用操作编号：" + operationReport.OperationId;
                diagnosisLedger.Complete(operationReport, "应用失败", ex == null ? "未知错误" : ex.Message);
                RaiseInfo("应用失败", lastDiagnosisReport + "\n\n可在「运行日志」页面一键导出诊断报告。", SemanticTone.Danger);
            }
            finally
            {
                PatchBusy = false;
                RefreshWorkflowAndMetrics();
            }
            await RefreshWeGameStatusAsync();
        }

        // ---- Status polling ----

        private async void StatusTimerTick(object sender, EventArgs e)
        {
            if (Closing) return;
            UpdateStrongOverrideStatus();
            await RefreshWeGameStatusAsync();
        }

        private void UpdateStrongOverrideStatus()
        {
            if (!server.IsRunning)
            {
                protectedState.ClearVerified();
                UpdateProtectedPlanStatus(protectedState.Confirmed, false);
                Telemetry.ConnectionText = "本地服务未运行";
                Telemetry.ConnectionTone = SemanticTone.Danger;
                Telemetry.PageConnected = false;
                RefreshWorkflowAndMetrics();
                return;
            }
            if (server.ProtectionPaused)
            {
                protectedState.ClearVerified();
                UpdateProtectedPlanStatus(protectedState.Confirmed, false);
                Telemetry.ConnectionText = "自动恢复已暂停";
                Telemetry.ConnectionTone = SemanticTone.Warning;
                Telemetry.ServerText = "已暂停自动恢复";
                Telemetry.ServerTone = SemanticTone.Warning;
                Telemetry.PageConnected = false;
                RefreshWorkflowAndMetrics();
                return;
            }

            bool pageConnected = server.IsPageConnected;
            DateTime heartbeatUtc = server.LastPageHeartbeatUtc;
            bool syncResultUnknown = server.HasUnknownSyncResult;
            string pendingStage = server.PendingSyncStage;
            Telemetry.PageConnected = pageConnected;
            Telemetry.PureMode = server.LastPagePureMode;
            Telemetry.AnnounceEnabled = server.LastPageAnnounceEnabled;
            Telemetry.ConnectionText = pageConnected
                ? "已连接 · " + heartbeatUtc.ToLocalTime().ToString("HH:mm:ss")
                : (server.PhraseRequestCount > 0 ? "连接中断，等待重连" : "等待辅助设置页打开");
            Telemetry.ConnectionTone = pageConnected ? SemanticTone.Success : SemanticTone.Warning;

            int resultCode = server.LastVerifiedSyncResultCode;
            DateTime resultUtc = server.LastVerifiedSyncResultUtc;
            int requestCount = server.PhraseRequestCount;
            if (requestCount != lastObservedPhraseRequestCount)
            {
                lastObservedPhraseRequestCount = requestCount;
            }
            if (pageConnected != lastObservedPageConnected)
            {
                lastObservedPageConnected = pageConnected;
                if (pageConnected)
                {
                    AppendLog("生效", "WeGame 辅助设置页面心跳已建立，开始监听并同步当前方案。");
                }
                else
                {
                    AppendLog("未生效", "页面心跳超时（>" + (int)PhraseServer.PageHeartbeatTimeout.TotalSeconds + "s 未拉取），WeGame 辅助设置页可能已关闭或切换。");
                }
            }

            if (!pageConnected)
            {
                protectedState.ClearVerified();
                UpdateProtectedPlanStatus(protectedState.Confirmed, false);
                Telemetry.ServerText = syncResultUnknown ? "连接中断 · 结果未知" : "等待页面连接";
                Telemetry.ServerTone = SemanticTone.Warning;
                RefreshWorkflowAndMetrics();
                return;
            }

            if (resultCode == int.MinValue)
            {
                if (syncResultUnknown)
                {
                    protectedState.ClearVerified();
                    UpdateProtectedPlanStatus(protectedState.Confirmed, false);
                    Telemetry.ServerText = "同步结果未知，等待结束";
                    Telemetry.ServerTone = SemanticTone.Warning;
                    Telemetry.VerifyText = ShoutViewModel.FormatSyncStage(pendingStage) + "超时，旧请求未结束";
                    Telemetry.VerifyTone = SemanticTone.Warning;
                    if (!string.Equals(lastObservedUnknownSyncStage, pendingStage, StringComparison.Ordinal))
                    {
                        lastObservedUnknownSyncStage = pendingStage;
                        AppendLog("等待", "同步阶段超时，结果未知；阶段=" + ShoutViewModel.FormatSyncStage(pendingStage) + "。");
                    }
                }
                else
                {
                    lastObservedUnknownSyncStage = null;
                    if (!HasConfirmedContent)
                    {
                        Telemetry.ServerText = "已连接，待完成①保存方案";
                        Telemetry.ServerTone = SemanticTone.Accent;
                    }
                    else
                    {
                        Telemetry.ServerText = server.PhraseRequestCount > 0 ? "已读取，等待保存结果" : "等待页面同步";
                        Telemetry.ServerTone = SemanticTone.Warning;
                    }
                }
                RefreshWorkflowAndMetrics();
                return;
            }

            if (resultCode == 0 || resultCode == Patcher.NoSaveNeededResultCode)
            {
                long version = server.LastVerifiedContentVersion;
                bool currentPlan = protectedState.MarkVerified(version, server.LastVerifiedContentHash);
                if (!currentPlan)
                {
                    Telemetry.ServerText = "收到旧方案回执";
                    Telemetry.ServerTone = SemanticTone.Warning;
                }
                else
                {
                    string timeText = resultUtc.ToLocalTime().ToString("HH:mm:ss");
                    if (server.LastPagePureMode == 1)
                    {
                        Telemetry.ServerText = "已核对 · 纯净模式已开";
                        Telemetry.ServerTone = SemanticTone.Warning;
                        Telemetry.VerifyText = "V" + version + " · 请关闭纯净模式";
                        Telemetry.VerifyTone = SemanticTone.Warning;
                        if (!string.Equals(lastObservedInGameGateWarning, "pure", StringComparison.Ordinal))
                        {
                            lastObservedInGameGateWarning = "pure";
                            AppendLog("警告", "检测到 WeGame 开启了『纯净模式』，游戏内一键喊话将不生效！");
                        }
                    }
                    else if (server.LastPageAnnounceEnabled == 0)
                    {
                        Telemetry.ServerText = "已核对 · 喊话开关未开";
                        Telemetry.ServerTone = SemanticTone.Warning;
                        Telemetry.VerifyText = "V" + version + " · 请开启一键喊话";
                        Telemetry.VerifyTone = SemanticTone.Warning;
                        if (!string.Equals(lastObservedInGameGateWarning, "announce_off", StringComparison.Ordinal))
                        {
                            lastObservedInGameGateWarning = "announce_off";
                            AppendLog("警告", "检测到 WeGame『一键喊话』开关处于关闭状态，请在页面中开启。");
                        }
                    }
                    else
                    {
                        lastObservedInGameGateWarning = null;
                        Telemetry.ServerText = (resultCode == 0 ? "已核对 · " : "已一致 · ") + timeText;
                        Telemetry.ServerTone = SemanticTone.Success;
                        Telemetry.VerifyText = "V" + version + " · " + (resultCode == 0 ? "回读一致" : "内容一致") + " (" + timeText + ")";
                        Telemetry.VerifyTone = SemanticTone.Success;
                    }
                    UpdateProtectedPlanStatus(protectedState.Confirmed, true);
                }
            }
            else if (resultCode == Patcher.ReadbackMismatchResultCode)
            {
                Telemetry.ServerText = "回读不一致";
                Telemetry.ServerTone = SemanticTone.Danger;
                Telemetry.VerifyText = ShoutViewModel.FormatSyncStage(server.LastVerifiedSyncResultStage) + "不一致";
                Telemetry.VerifyTone = SemanticTone.Danger;
            }
            else
            {
                Telemetry.ServerText = "保存失败 · 码 " + resultCode;
                Telemetry.ServerTone = SemanticTone.Danger;
                Telemetry.VerifyText = ShoutViewModel.FormatSyncStage(server.LastVerifiedSyncResultStage) + "失败(" + resultCode + ")";
                Telemetry.VerifyTone = SemanticTone.Danger;
            }

            if (resultCode != lastObservedSyncResultCode)
            {
                lastObservedSyncResultCode = resultCode;
                string stageName = ShoutViewModel.FormatSyncStage(server.LastVerifiedSyncResultStage);
                if (resultCode == 0)
                {
                    if (server.LastPagePureMode == 1)
                        AppendLog("未生效", "方案已保存并回读一致，但 WeGame 开启了『纯净模式』→ 游戏内不会生效！请关闭纯净模式。");
                    else if (server.LastPageAnnounceEnabled == 0)
                        AppendLog("未生效", "方案已保存并回读一致，但 WeGame『一键喊话』开关未开启 → 游戏内不会生效！");
                    else
                        AppendLog("生效", "方案 V" + server.LastVerifiedContentVersion + " 已保存并回读一致，且未拦截开关 → 强力覆盖生效！");
                }
                else if (resultCode == Patcher.NoSaveNeededResultCode)
                {
                    if (server.LastPagePureMode == 1)
                        AppendLog("未生效", "云端内容虽已一致，但『纯净模式』处于开启状态 → 游戏内不会生效！");
                    else if (server.LastPageAnnounceEnabled == 0)
                        AppendLog("未生效", "云端内容虽已一致，但『一键喊话』总开关关闭 → 游戏内不会生效！");
                    else
                        AppendLog("生效", "方案 V" + server.LastVerifiedContentVersion + " 与云端内容完全一致，跳过重复写入。");
                }
                else if (resultCode == Patcher.ReadbackMismatchResultCode)
                {
                    AppendLog("未生效", "保存返回成功但回读比对不一致（阶段=" + stageName + "，码=-3）→ 可能被 WeGame 缓存或云端覆盖。");
                }
                else
                {
                    AppendLog("未生效", "同步失败（阶段=" + stageName + "，错误码=" + resultCode + "）→ 请检查登录态/网络/页面版本。");
                }
            }
            lastObservedUnknownSyncStage = null;
            RefreshWorkflowAndMetrics();
        }

        private async Task RefreshWeGameStatusAsync()
        {
            if (Closing || statusRefreshInProgress) return;
            statusRefreshInProgress = true;
            try
            {
                WeGameStatus next = await Task.Run(delegate { return WeGameDetector.Detect(); });
                if (Closing) return;
                WeGameStatus = next;
                if (next.IsRunning)
                {
                    HasSeenWeGameRunning = true;
                    if (server != null && server.HasUnknownSyncResult && !string.IsNullOrWhiteSpace(next.ExecutablePath))
                    {
                        bool browserIdle = WeGameProcessController.AreBrowserSubprocessesIdle(next.ExecutablePath);
                        string subErr;
                        if (server.ClearFenceOnConfirmedBrowserSubprocessExit(browserIdle, out subErr))
                        {
                            lastObservedUnknownSyncStage = null;
                            AppendLog("恢复", "检测到旧辅助设置页面已关闭或离线，已自动解除遗留的未决同步锁，新打开页面可正常同步。");
                        }
                    }
                }
                else if (server != null && server.HasUnknownSyncResult)
                {
                    string err;
                    if (server.ClearFenceOnVerifiedWeGameExit(out err))
                    {
                        lastObservedUnknownSyncStage = null;
                        AppendLog("恢复", "检测到 WeGame 已完全退出，已自动解除未决同步请求锁。");
                    }
                }

                int rawCompatibility = ToolCompatibility.Evaluate(next);
                string versionPair = (next.Version ?? string.Empty) + "|" + (next.AssistantVersion ?? string.Empty);
                if (rawCompatibility < 0 && !string.IsNullOrWhiteSpace(next.ExecutablePath))
                {
                    if (!string.Equals(forceCompatCheckedVersionPair, versionPair, StringComparison.Ordinal))
                    {
                        await RefreshCacheProbeQuietlyAsync(next.ExecutablePath, false);
                        if (Closing) return;
                    }
                    CompatibilityCode = forceCompatAllowedForVersionPair
                        ? 2
                        : (forceCompatRejectedForVersionPair ? -1 : rawCompatibility);
                }
                else
                {
                    CompatibilityCode = rawCompatibility;
                }
                CompatibilityBadge = ShoutViewModel.BuildCompatibilityBadge(CompatibilityCode);

                UpdateSnapshot liveSnapshot = lastUpdateSnapshot == null
                    ? new UpdateSnapshot(ToolCompatibility.ToolVersion, next.Version, next.AssistantVersion, "未知", "未知", "未知", PatchAppliedThisSession)
                    : lastUpdateSnapshot.WithClientVersions(ToolCompatibility.ToolVersion, next.Version, next.AssistantVersion);
                string liveSignature = next.Signature() + "|" + liveSnapshot.PatchPresent;
                if (!string.Equals(lastUpdateSignature, liveSignature, StringComparison.Ordinal))
                {
                    if (lastUpdateSnapshot != null)
                    {
                        UpdateCheckResult update = UpdateDetector.Compare(lastUpdateSnapshot, liveSnapshot);
                        if (update.ToolUpdated || update.WeGameUpdated || update.AssistantUpdated)
                        {
                            PatchAppliedThisSession = false;
                            protectedState.ClearVerified();
                            server.ResetSyncResult();
                            lastObservedSyncResultCode = int.MinValue;
                            AppendLog("更新", "检测到版本变化，已保留受保护方案并撤销旧的成功状态。");
                        }
                    }
                    lastUpdateSnapshot = liveSnapshot;
                    lastUpdateSignature = liveSignature;
                    UpdateSnapshotStore.Save(updateSnapshotFile, liveSnapshot);
                }

                string sig = next.Signature() + "|" + CompatibilityCode;
                if (!string.Equals(lastWeGameSignature, sig, StringComparison.Ordinal))
                {
                    lastWeGameSignature = sig;
                    string compatText = CompatibilityCode == 1
                        ? "通过"
                        : (CompatibilityCode == 2 ? "强行兼容" : (CompatibilityCode < 0 ? "不适用" : "无法确认"));
                    AppendLog("检测", "WeGame=" + (next.IsRunning ? "运行中" : "未运行")
                        + "，版本=" + next.Version + "，助手=" + (next.AssistantVersion ?? "未知")
                        + "，校验=" + compatText);
                }

                if (CompatibilityCode < 0 && !string.Equals(lastCompatibilityAlertSignature, sig, StringComparison.Ordinal))
                {
                    lastCompatibilityAlertSignature = sig;
                    AppendLog("失败", ToolCompatibility.UnsupportedMessage);
                    RaiseInfo("版本不适用", ToolCompatibility.BuildAlertMessage(next), SemanticTone.Danger);
                }

                bool compatOk = CompatibilityCode == 1 || CompatibilityCode == 2;
                if (!initialStatusChecked)
                {
                    initialStatusChecked = true;
                    lastWeGameRunningForProbe = next.IsRunning;
                    lastHotUpdateProbeUtc = DateTime.UtcNow;
                    if (compatOk && !string.IsNullOrWhiteSpace(next.ExecutablePath))
                    {
                        Task unused = RefreshCacheProbeQuietlyAsync(next.ExecutablePath, false);
                    }
                    bool installVerified = compatOk && !string.IsNullOrWhiteSpace(next.ExecutablePath);
                    if (!next.IsRunning && CompatibilityCode >= 0 && !installVerified)
                    {
                        RaiseToast("未检测到 WeGame，请先打开一次 WeGame", SemanticTone.Warning, 4000);
                    }
                }
                else if (next.IsRunning != lastWeGameRunningForProbe)
                {
                    lastWeGameRunningForProbe = next.IsRunning;
                    lastHotUpdateProbeUtc = DateTime.UtcNow;
                    if (compatOk && !string.IsNullOrWhiteSpace(next.ExecutablePath))
                    {
                        Task unused = RefreshCacheProbeQuietlyAsync(next.ExecutablePath, false);
                    }
                }
                else if (next.IsRunning
                    && compatOk
                    && !PatchBusy
                    && !cacheProbeInProgress
                    && !Telemetry.PageConnected
                    && !string.IsNullOrWhiteSpace(next.ExecutablePath)
                    && (DateTime.UtcNow - lastHotUpdateProbeUtc).TotalSeconds >= 8.0)
                {
                    lastHotUpdateProbeUtc = DateTime.UtcNow;
                    Task unused = RefreshCacheProbeQuietlyAsync(next.ExecutablePath, true);
                }
                RefreshWorkflowAndMetrics();
            }
            catch (Exception ex)
            {
                AppendException("WeGame状态检测失败", ex);
            }
            finally
            {
                statusRefreshInProgress = false;
            }
        }

        private void UpdateProtectedPlanStatus(PhrasePlanSnapshot snapshot, bool verified)
        {
            if (snapshot == null)
            {
                Telemetry.PlanText = "尚未确认";
                Telemetry.PlanTone = SemanticTone.Neutral;
                Telemetry.PlanTooltip = "点击①后确认当前 10 条内容为受保护方案。";
                return;
            }
            Telemetry.PlanText = "V" + snapshot.ContentVersion + " · " + ShoutViewModel.ShortHash(snapshot.ContentHash) + (verified ? "（已核对）" : "（待核对）");
            Telemetry.PlanTone = verified ? SemanticTone.Success : SemanticTone.Accent;
            Telemetry.PlanTooltip = "完整摘要：" + snapshot.ContentHash + "\n受保护方案只在点击①后更新，编辑草稿不会影响它。";
        }

        private void RefreshWorkflowAndMetrics()
        {
            Workflow = ShoutViewModel.BuildWorkflow(
                RunningAsAdministrator,
                CompatibilityCode,
                WeGameStatus,
                HasSeenWeGameRunning,
                currentJson != null,
                HasConfirmedContent,
                PatchBusy,
                PatchAppliedThisSession);
            RaiseStateUpdated();
        }

        // ---- Misc actions ----

        public void RestartAsAdministrator()
        {
            AppendLog("操作", "用户点击以管理员身份重新打开。");
            try
            {
                server.Stop();
                if (!PrivilegeManager.EnsureAdministrator())
                {
                    AppendLog("信息", "已请求以管理员身份重新打开工具。");
                    if (RequestClose != null) RequestClose();
                }
            }
            catch (Exception ex)
            {
                try { server.Start(); } catch { }
                AppendException("管理员方式重开失败", ex);
                RaiseInfo("未获得管理员权限", "请重新点击按钮，并在 Windows UAC 提示中选择“是”。", SemanticTone.Warning);
            }
        }

        public void OpenAuthorHome()
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = WorkflowGuide.ProductHomeUrl, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AppendException("打开主页失败", ex);
            }
        }

        public void OpenLogFolder()
        {
            try
            {
                string dir = Path.GetDirectoryName(logger.LogPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "\"" + dir + "\"", UseShellExecute = true });
                RaiseToast("已打开日志目录", SemanticTone.Accent, 1800);
            }
            catch (Exception ex)
            {
                AppendException("打开日志目录失败", ex);
            }
        }

        public void ExportDiagnosisReport()
        {
            try
            {
                string report = string.IsNullOrWhiteSpace(lastDiagnosisReport) ? BuildCurrentStatusReport() : lastDiagnosisReport;
                report += "\r\n\r\n--- 当前操作记录 ---\r\n" + diagnosisLedger.ExportCurrent();
                string path = Path.Combine(toolDirectory, "诊断报告-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt");
                Directory.CreateDirectory(toolDirectory);
                File.WriteAllText(path, report, new UTF8Encoding(false));
                AppendLog("操作", "已导出诊断报告：" + path);
                Process.Start(new ProcessStartInfo { FileName = "explorer.exe", Arguments = "/select,\"" + path + "\"", UseShellExecute = true });
                RaiseToast("诊断报告已导出并在文件夹中选中", SemanticTone.Success);
            }
            catch (Exception ex)
            {
                AppendException("导出诊断报告失败", ex);
                RaiseInfo("导出失败", "无法导出诊断报告，请打开日志文件夹查看运行日志。", SemanticTone.Warning);
            }
        }

        public void ClearLogView()
        {
            Logs.Clear();
            AppendLog("信息", "已清空当前日志视图（磁盘日志文件未删除）。");
        }

        public string BuildAllLogsText()
        {
            StringBuilder sb = new StringBuilder();
            foreach (LogEntry entry in Logs)
            {
                sb.AppendLine(entry.FormattedLine);
            }
            return sb.ToString();
        }

        private SyncPayload BuildSyncPayload()
        {
            PhrasePlanSnapshot confirmed = protectedState.Confirmed;
            if (confirmed == null || string.IsNullOrWhiteSpace(currentJson)) return null;
            return new SyncPayload(currentJson, confirmed);
        }

        public string[] GetTrimmedPhrases()
        {
            string[] result = new string[PhraseCount];
            for (int i = 0; i < PhraseCount; i++) result[i] = (CurrentPhrases[i] ?? string.Empty).Trim();
            return result;
        }

        public static string GetBody(string phrase)
        {
            string value = (phrase ?? string.Empty).Trim();
            return Patcher.IsAllAudienceForTesting(value) ? value.Substring(4).TrimStart() : value;
        }

        private static string[] ClonePhrases(string[] src)
        {
            string[] copy = new string[PhraseCount];
            for (int i = 0; i < PhraseCount; i++) copy[i] = i < src.Length ? (src[i] ?? string.Empty) : string.Empty;
            return copy;
        }

        private static bool AreEqual(string[] a, string[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
            {
                if (!string.Equals(a[i] ?? string.Empty, b[i] ?? string.Empty, StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private void UpdateProgress(int value, string text, SemanticTone tone)
        {
            ProgressValue = Math.Max(0, Math.Min(100, value));
            ProgressText = text ?? string.Empty;
            ProgressTone = tone;
            if (lastLoggedProgressValue != ProgressValue || !string.Equals(lastLoggedProgressText, text, StringComparison.Ordinal))
            {
                lastLoggedProgressValue = ProgressValue;
                lastLoggedProgressText = text;
                AppendLog("进度", text + "（" + ProgressValue + "%）");
            }
            if (ProgressUpdated != null) ProgressUpdated(ProgressValue, ProgressText, tone);
        }

        private string BuildFailureReport(Exception exception, bool weGameWasClosed, bool weGameRestarted, string restartError)
        {
            StringBuilder report = new StringBuilder();
            report.Append("WeGame 喊话工具诊断报告\r\n生成时间：").Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            report.Append("\r\n工具版本：V").Append(ToolCompatibility.ToolVersion);
            report.Append("\r\nWeGame版本：").Append(WeGameStatus.Version ?? "未知");
            report.Append("\r\n助手版本：").Append(WeGameStatus.AssistantVersion ?? "未知");
            report.Append("\r\n版本校验：").Append(CompatibilityCode == 1 ? "通过" : "未通过或无法确认");
            report.Append("\r\n\r\n");
            report.Append(exception is CompatibilityDiagnosisException ? exception.Message.Trim() : ("应用没有完成，原因：" + (exception == null ? "未知错误" : exception.Message)));
            report.Append("\r\n\r\nWeGame恢复状态：").Append(!weGameWasClosed ? "未关闭" : (weGameRestarted ? "已自动重启" : ("重启失败：" + restartError)));
            report.Append("\r\n日志位置：").Append(logger.LogPath);
            return report.ToString();
        }

        private string BuildCurrentStatusReport()
        {
            PhrasePlanSnapshot confirmed = protectedState.Confirmed;
            return "WeGame 喊话工具当前状态报告\r\n"
                + "生成时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n"
                + "工具版本：V" + ToolCompatibility.ToolVersion + "\r\n"
                + "WeGame版本：" + (WeGameStatus.Version ?? "未知") + "\r\n"
                + "助手版本：" + (WeGameStatus.AssistantVersion ?? "未知") + "\r\n"
                + "版本校验：" + (CompatibilityCode == 1 ? "通过" : "未通过或无法确认") + "\r\n"
                + "WeGame状态：" + (WeGameStatus.IsRunning ? "运行中" : "未运行") + "\r\n"
                + "WeGame程序位置：" + (WeGameStatus.ExecutablePath ?? "未知") + "\r\n"
                + "本地服务：" + (server != null && server.IsRunning ? "运行中" : "未运行") + "\r\n"
                + "页面连接：" + (server != null && server.IsPageConnected ? "已连接" : "未确认或已中断") + "\r\n"
                + "受保护方案：" + (confirmed == null ? "尚未确认" : "版本 " + confirmed.ContentVersion + "，摘要 " + confirmed.ContentHash) + "\r\n"
                + "运行日志：" + logger.LogPath + "\r\n";
        }

        private static string BuildInspectionEvidence(CacheInspectionResult inspection)
        {
            if (inspection == null) return "\r\n检查证据：未知。";
            return "\r\n检查证据：候选数量=" + inspection.CandidateCount
                + "，目标文件=" + (inspection.CandidatePath ?? "未知")
                + "，补丁=" + (inspection.PatchVersion ?? "未知")
                + "，补丁存在=" + inspection.PatchPresent + "。";
        }

        private void PostToUi(Action action)
        {
            if (closing || uiDispatcher == null || action == null) return;
            if (uiDispatcher.HasShutdownStarted || uiDispatcher.HasShutdownFinished) return;
            try
            {
                uiDispatcher.BeginInvoke(action);
            }
            catch
            {
            }
        }

        public void AppendLog(string level, string text)
        {
            PushUiLog(level, text);
            if (logger != null) logger.Write(level, text);
        }

        private void AppendException(string operation, Exception ex)
        {
            PushUiLog("失败", operation + "：" + (ex == null ? "未知错误" : ex.Message));
            if (logger != null) logger.WriteException(operation, ex);
        }

        private void PushUiLog(string level, string text)
        {
            SemanticTone tone = SemanticTone.Neutral;
            if (level == "成功" || level == "生效") tone = SemanticTone.Success;
            else if (level == "警告" || level == "等待" || level == "提示" || level == "拦截") tone = SemanticTone.Warning;
            else if (level == "失败" || level == "错误" || level == "未生效") tone = SemanticTone.Danger;
            else if (level == "同步" || level == "同步诊断" || level == "更新" || level == "进度" || level == "拉取" || level == "回执" || level == "读取" || level == "调用") tone = SemanticTone.Accent;

            LogEntry entry = new LogEntry
            {
                Timestamp = DateTime.Now,
                Level = level ?? "信息",
                Message = text ?? string.Empty,
                Tone = tone
            };
            Logs.Add(entry);
            if (Logs.Count > 600) Logs.RemoveAt(0);
            if (LogAppended != null) LogAppended(entry);
        }

        // ---- 5-Slot Quick Preset Switching & Auto-Sync ----

        public const int PresetCount = 5;

        private void LoadOrInitializePresets()
        {
            try
            {
                if (File.Exists(presetsFile))
                {
                    string raw = File.ReadAllText(presetsFile, Encoding.UTF8);
                    ShoutPresetStore loaded = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }
                        .Deserialize<ShoutPresetStore>(raw);
                    if (loaded != null && loaded.presets != null && loaded.presets.Count > 0)
                    {
                        NormalizePresetStore(loaded);
                        presetStore = loaded;
                        AppendLog("读取", "已加载 5 个快速预设方案（当前：" + presetStore.presets[presetStore.activeIndex].name + "）。");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                AppendLog("警告", "预设方案文件读取失败，已备份原文件并重新初始化：" + ex.Message);
                try
                {
                    if (File.Exists(presetsFile))
                    {
                        string bak = presetsFile + "." + DateTime.Now.ToString("yyyyMMddHHmmss") + ".bak";
                        File.Copy(presetsFile, bak, true);
                    }
                }
                catch { }
            }

            ShoutPresetStore fresh = new ShoutPresetStore
            {
                activeIndex = 0,
                presets = new List<ShoutPresetSlot>(PresetCount)
            };

            string[] p0 = ClonePhrases(CurrentPhrases);
            fresh.presets.Add(new ShoutPresetSlot
            {
                index = 0,
                name = "预设 1",
                sourceLabel = SelectedTemplateLabel ?? string.Empty,
                phrases = p0,
                lastSynced = HasConfirmedContent && PendingChangeCount == 0
            });

            string[][] defaults = BuildDefaultExtraPresets();
            string[] defaultNames = new string[] { "峡谷调侃", "乱斗开炮", "成语输出", "短句暴击" };
            string[] defaultLabels = new string[] { "峡谷 · 默认预设", "极地大乱斗 · 默认预设", "成语模板 · 精选预设", "极地大乱斗 · 短句预设" };

            for (int i = 1; i < PresetCount; i++)
            {
                fresh.presets.Add(new ShoutPresetSlot
                {
                    index = i,
                    name = defaultNames[i - 1],
                    sourceLabel = defaultLabels[i - 1],
                    phrases = defaults[i - 1],
                    lastSynced = false
                });
            }

            NormalizePresetStore(fresh);
            presetStore = fresh;
            PersistPresetStore();
            AppendLog("保存", "已首次初始化 5 个快速切换预设，预设 1 已完整保留你当前的内容。");
        }

        private string[][] BuildDefaultExtraPresets()
        {
            string[][] result = new string[4][];
            result[0] = PickPresetLinesFromTheme(0, 0, true);
            result[1] = PickPresetLinesFromTheme(1, 0, true);
            result[2] = PickIdiomPresetLines();
            result[3] = PickPresetLinesFromTheme(1, 1, false);
            return result;
        }

        private string[] PickPresetLinesFromTheme(int themeIdx, int packIdx, bool useAllPrefix)
        {
            string[] lines = new string[PhraseCount];
            if (Library != null && Library.ThemeCount > themeIdx)
            {
                string[] packNames = Library.GetPackNames(themeIdx);
                if (packNames != null && packNames.Length > 0)
                {
                    int safePack = Math.Max(0, Math.Min(packIdx, packNames.Length - 1));
                    string[] packLines = Library.GetPack(themeIdx, safePack);
                    if (packLines != null && packLines.Length > 0)
                    {
                        for (int i = 0; i < PhraseCount; i++)
                        {
                            string body = i < packLines.Length ? (packLines[i] ?? string.Empty).Trim() : string.Empty;
                            lines[i] = FormatPresetLine(body, useAllPrefix);
                        }
                        return lines;
                    }
                }
            }
            string[] fallback = new string[] { "稳住能赢", "先清兵线", "注意站位", "别上头呀", "等我技能", "这波可以", "集合推进", "看准时机", "打完撤退", "下波再来" };
            for (int i = 0; i < PhraseCount; i++) lines[i] = FormatPresetLine(fallback[i], useAllPrefix);
            return lines;
        }

        private string[] PickIdiomPresetLines()
        {
            if (Idioms != null)
            {
                try
                {
                    string[] bodies = Idioms.BuildRandomTenBodies(0, new Random(20261221));
                    if (bodies != null && bodies.Length >= PhraseCount)
                    {
                        string[] lines = new string[PhraseCount];
                        for (int i = 0; i < PhraseCount; i++)
                        {
                            lines[i] = FormatPresetLine(bodies[i], true);
                        }
                        return lines;
                    }
                }
                catch { }
            }
            return PickPresetLinesFromTheme(1, 2, true);
        }

        private static string FormatPresetLine(string rawBody, bool preferAll)
        {
            string body = (rawBody ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(body)) return string.Empty;
            if (preferAll)
            {
                string withAll = "/all " + body;
                if (withAll.Length <= Patcher.WeGameMaxPhraseLength) return withAll;
            }
            return body.Length <= Patcher.WeGameMaxPhraseLength ? body : body.Substring(0, Patcher.WeGameMaxPhraseLength);
        }

        private static void NormalizePresetStore(ShoutPresetStore store)
        {
            if (store.presets == null) store.presets = new List<ShoutPresetSlot>();
            while (store.presets.Count < PresetCount)
            {
                int idx = store.presets.Count;
                store.presets.Add(new ShoutPresetSlot
                {
                    index = idx,
                    name = "预设 " + (idx + 1),
                    sourceLabel = string.Empty,
                    phrases = CreateEmptyPhrases(),
                    lastSynced = false
                });
            }
            if (store.presets.Count > PresetCount)
            {
                store.presets.RemoveRange(PresetCount, store.presets.Count - PresetCount);
            }
            for (int i = 0; i < PresetCount; i++)
            {
                ShoutPresetSlot s = store.presets[i] ?? new ShoutPresetSlot();
                s.index = i;
                if (string.IsNullOrWhiteSpace(s.name)) s.name = "预设 " + (i + 1);
                if (s.name.Length > 10) s.name = s.name.Substring(0, 10);
                s.sourceLabel = s.sourceLabel ?? string.Empty;
                string[] fixedPhrases = new string[PhraseCount];
                for (int r = 0; r < PhraseCount; r++)
                {
                    fixedPhrases[r] = (s.phrases != null && r < s.phrases.Length) ? (s.phrases[r] ?? string.Empty) : string.Empty;
                }
                s.phrases = fixedPhrases;
                store.presets[i] = s;
            }
            if (store.activeIndex < 0 || store.activeIndex >= PresetCount) store.activeIndex = 0;
        }

        private static string[] CreateEmptyPhrases()
        {
            string[] arr = new string[PhraseCount];
            for (int i = 0; i < PhraseCount; i++) arr[i] = string.Empty;
            return arr;
        }

        private readonly object presetDiskIoLock = new object();

        private void PersistPresetStore(bool asyncDisk = true)
        {
            if (presetStore == null) return;
            string jsonSnapshot;
            try
            {
                jsonSnapshot = new JavaScriptSerializer { MaxJsonLength = 4 * 1024 * 1024 }.Serialize(presetStore);
            }
            catch (Exception ex)
            {
                AppendLog("警告", "序列化预设方案失败：" + ex.Message);
                return;
            }

            if (asyncDisk && !Closing)
            {
                Task.Run(delegate { WritePresetJsonToDisk(jsonSnapshot); });
            }
            else
            {
                WritePresetJsonToDisk(jsonSnapshot);
            }
        }

        private void WritePresetJsonToDisk(string jsonSnapshot)
        {
            lock (presetDiskIoLock)
            {
                string tmp = presetsFile + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    Directory.CreateDirectory(toolDirectory);
                    File.WriteAllText(tmp, jsonSnapshot, new UTF8Encoding(false));
                    if (File.Exists(presetsFile))
                    {
                        try { File.Replace(tmp, presetsFile, null, true); }
                        catch { File.Copy(tmp, presetsFile, true); }
                    }
                    else
                    {
                        File.Move(tmp, presetsFile);
                    }
                }
                catch
                {
                }
                finally
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                }
            }
        }

        private void SyncCurrentPhrasesIntoActivePreset()
        {
            if (suppressPresetSync || presetStore == null || presetStore.presets == null || presetStore.presets.Count == 0) return;
            int idx = presetStore.activeIndex;
            if (idx < 0 || idx >= presetStore.presets.Count) return;
            ShoutPresetSlot slot = presetStore.presets[idx];
            slot.phrases = ClonePhrases(CurrentPhrases);
            slot.sourceLabel = SelectedTemplateLabel ?? string.Empty;
            slot.lastSynced = HasConfirmedContent && PendingChangeCount == 0;
            PersistPresetStore();
            if (PresetsChanged != null) PresetsChanged();
        }

        private void MarkActivePresetSynced(bool synced)
        {
            if (presetStore == null || presetStore.presets == null) return;
            int idx = presetStore.activeIndex;
            if (idx < 0 || idx >= presetStore.presets.Count) return;
            presetStore.presets[idx].phrases = ClonePhrases(CurrentPhrases);
            presetStore.presets[idx].sourceLabel = SelectedTemplateLabel ?? string.Empty;
            presetStore.presets[idx].lastSynced = synced;
            PersistPresetStore();
            if (PresetsChanged != null) PresetsChanged();
        }

        public object BuildPresetsPayload()
        {
            if (presetStore == null || presetStore.presets == null)
            {
                return new { activeIndex = 0, items = new object[0] };
            }
            List<object> items = new List<object>(PresetCount);
            for (int i = 0; i < presetStore.presets.Count; i++)
            {
                ShoutPresetSlot s = presetStore.presets[i];
                int filled = 0;
                string preview = string.Empty;
                for (int r = 0; r < s.phrases.Length; r++)
                {
                    if (!string.IsNullOrWhiteSpace(s.phrases[r]))
                    {
                        filled++;
                        if (string.IsNullOrEmpty(preview))
                        {
                            string t = s.phrases[r].Trim();
                            if (t.StartsWith("/all ", StringComparison.OrdinalIgnoreCase)) t = t.Substring(5).Trim();
                            preview = t.Length > 10 ? t.Substring(0, 10) + "…" : t;
                        }
                    }
                }
                bool isCurrent = i == presetStore.activeIndex;
                bool valid = filled == PhraseCount
                    && Patcher.ValidatePhrasesForTesting(s.phrases) == null
                    && Patcher.ValidatePhrasesForWeGameForTesting(s.phrases) == null;
                items.Add(new
                {
                    index = i,
                    name = s.name,
                    sourceLabel = s.sourceLabel,
                    filledCount = filled,
                    preview = preview,
                    isCurrent = isCurrent,
                    isValid = valid,
                    lastSynced = s.lastSynced && (!isCurrent || PendingChangeCount == 0)
                });
            }
            return new
            {
                activeIndex = presetStore.activeIndex,
                items = items
            };
        }

        public void SwitchPreset(int targetIndex)
        {
            if (BlockIfPatchBusy("切换预设")) return;
            if (presetStore == null || presetStore.presets == null) return;
            if (targetIndex < 0 || targetIndex >= presetStore.presets.Count) return;

            autoSaveTimer.Stop();
            int prevIndex = presetStore.activeIndex;
            ShoutPresetSlot prevSlot = presetStore.presets[prevIndex];
            string[] prevPhrases = ClonePhrases(CurrentPhrases);
            prevSlot.phrases = prevPhrases;
            prevSlot.sourceLabel = SelectedTemplateLabel ?? string.Empty;
            prevSlot.lastSynced = HasConfirmedContent && protectedState.Confirmed != null
                && string.Equals(protectedState.Confirmed.ContentHash, PhrasePlanSnapshot.ComputeHash(prevPhrases), StringComparison.Ordinal);

            // Isolate Undo/Redo history per preset so Ctrl+Z never overwrites the newly selected preset
            if (targetIndex != prevIndex)
            {
                undoStack.Clear();
                redoStack.Clear();
            }

            presetStore.activeIndex = targetIndex;
            ShoutPresetSlot nextSlot = presetStore.presets[targetIndex];
            string slotName = nextSlot.name;

            suppressPresetSync = true;
            try
            {
                for (int i = 0; i < PhraseCount; i++)
                {
                    CurrentPhrases[i] = nextSlot.phrases[i] ?? string.Empty;
                }
                lastRecordedSnapshot = ClonePhrases(CurrentPhrases);
                SelectedTemplateLabel = nextSlot.sourceLabel ?? string.Empty;

                string[] trimmed = GetTrimmedPhrases();
                SetDraftState(trimmed, "已保存");
                DraftDirty = false;

                string validation = Patcher.ValidatePhrasesForTesting(trimmed);
                string weGameValidation = validation == null ? Patcher.ValidatePhrasesForWeGameForTesting(trimmed) : validation;
                SafetyFinding finding = weGameValidation == null ? SafetyTextPolicy.CheckAllForTesting(trimmed) : null;

                if (weGameValidation != null || finding != null)
                {
                    nextSlot.lastSynced = false;
                    PersistPresetStore(true);
                    UpdateSafetyAndDiff();
                    if (PhrasesChanged != null) PhrasesChanged();
                    if (PresetsChanged != null) PresetsChanged();
                    string reason = weGameValidation ?? ("第 " + finding.LineNumber + " 条未通过本地安全检查");
                    RaiseToast("已切到「" + slotName + "」· " + reason, SemanticTone.Warning, 3200);
                    string[] draftSnapshot = ClonePhrases(trimmed);
                    Task.Run(delegate
                    {
                        lock (presetDiskIoLock)
                        {
                            Patcher.SavePhrasesFileForTesting(phraseFile, draftSnapshot);
                        }
                    });
                    AppendLog("提示", "已切换预设「" + slotName + "」，但暂未同步到 WeGame：" + reason);
                    return;
                }

                string nextHash = PhrasePlanSnapshot.ComputeHash(trimmed);
                if (HasConfirmedContent && protectedState.Confirmed != null
                    && string.Equals(protectedState.Confirmed.ContentHash, nextHash, StringComparison.Ordinal))
                {
                    nextSlot.lastSynced = true;
                    PersistPresetStore(true);
                    UpdateSafetyAndDiff();
                    if (PhrasesChanged != null) PhrasesChanged();
                    if (PresetsChanged != null) PresetsChanged();
                    RaiseToast("当前已在使用「" + slotName + "」（V" + protectedState.Confirmed.ContentVersion + " 已同步）", SemanticTone.Success, 1800);
                    string[] draftSnapshot = ClonePhrases(trimmed);
                    Task.Run(delegate
                    {
                        lock (presetDiskIoLock)
                        {
                            Patcher.SavePhrasesFileForTesting(phraseFile, draftSnapshot);
                        }
                    });
                    return;
                }

                PhrasePlanSnapshot confirmed = protectedState.PrepareConfirmation();
                protectedState.SetConfirmed(confirmed);
                currentJson = Patcher.BuildPhrasesJson(confirmed.Phrases);
                HasConfirmedContent = true;
                if (server != null)
                {
                    server.ResetSyncResult();
                    lastObservedSyncResultCode = int.MinValue;
                    lastObservedInGameGateWarning = null;
                }
                nextSlot.lastSynced = true;
                PersistPresetStore(true);
                UpdateProtectedPlanStatus(confirmed, false);
                UpdateSafetyAndDiff();
                if (PhrasesChanged != null) PhrasesChanged();
                if (PresetsChanged != null) PresetsChanged();

                if (IsPatchReady)
                {
                    RaiseToast("已切到「" + slotName + "」V" + confirmed.ContentVersion + " · 进游戏确认即可（勿看 WeGame 显示）", SemanticTone.Success, 2600);
                }
                else
                {
                    RaiseToast("已切到「" + slotName + "」并保存 V" + confirmed.ContentVersion + " · 装好补丁后生效", SemanticTone.Accent, 2600);
                }

                string[] draftCopy = ClonePhrases(trimmed);
                PhrasePlanSnapshot confirmedCopy = confirmed;
                Task.Run(delegate
                {
                    PhrasePersistenceResult protectedSaved;
                    lock (presetDiskIoLock)
                    {
                        Patcher.SavePhrasesFileForTesting(phraseFile, draftCopy);
                        protectedSaved = PhrasePlanStore.TrySaveConfirmed(protectedPlanFile, confirmedCopy);
                    }
                    if (!protectedSaved.Succeeded)
                    {
                        PostToUi(delegate
                        {
                            AppendLog("失败", "预设切换写入受保护方案失败：" + (protectedSaved.Error ?? "未知错误"));
                            RaiseToast("「" + slotName + "」落盘保存失败：" + (protectedSaved.Error ?? "未知错误"), SemanticTone.Danger, 3200);
                        });
                    }
                });

                AppendLog("调用", "一键切换预设「" + slotName + "」并自动同步受保护方案 V" + confirmed.ContentVersion + "（摘要 " + ShoutViewModel.ShortHash(confirmed.ContentHash) + "）。");
            }
            finally
            {
                suppressPresetSync = false;
            }
        }

        public void RenamePreset(int index, string newName)
        {
            if (presetStore == null || presetStore.presets == null) return;
            if (index < 0 || index >= presetStore.presets.Count) return;
            string cleaned = (newName ?? string.Empty).Replace("\r", string.Empty).Replace("\n", string.Empty).Trim();
            if (string.IsNullOrEmpty(cleaned))
            {
                cleaned = "预设 " + (index + 1);
            }
            if (cleaned.Length > 10) cleaned = cleaned.Substring(0, 10);
            presetStore.presets[index].name = cleaned;
            PersistPresetStore();
            if (PresetsChanged != null) PresetsChanged();
            AppendLog("操作", "预设 " + (index + 1) + " 已重命名为「" + cleaned + "」。");
            RaiseToast("已重命名为「" + cleaned + "」", SemanticTone.Success, 1800);
        }

        private void RaisePhrasesChanged()
        {
            SyncCurrentPhrasesIntoActivePreset();
            if (PhrasesChanged != null) PhrasesChanged();
        }

        private void RaiseStateUpdated()
        {
            if (StateUpdated != null) StateUpdated();
        }

        private void RaiseTemplateChanged()
        {
            if (TemplateLibraryChanged != null) TemplateLibraryChanged();
        }

        private void RaiseToast(string message, SemanticTone tone, double ms = 2600)
        {
            if (ToastRequested != null) ToastRequested(message, tone, ms);
        }

        private void RaiseInfo(string title, string message, SemanticTone tone)
        {
            if (InfoSheetRequested != null) InfoSheetRequested(title, message, tone);
        }

        private void RaiseConfirm(string title, string message, SemanticTone tone, string okText, string cancelText, Action<bool> cb)
        {
            if (ConfirmSheetRequested != null) ConfirmSheetRequested(title, message, tone, okText, cancelText, cb);
        }
    }
}
