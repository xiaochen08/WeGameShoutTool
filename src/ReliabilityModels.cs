using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace WeGameShoutTool
{
    public sealed class PhrasePersistenceResult
    {
        public bool Succeeded { get; private set; }
        public string Path { get; private set; }
        public string Error { get; private set; }
        public long BytesWritten { get; private set; }
        public DateTime CompletedUtc { get; private set; }

        private PhrasePersistenceResult()
        {
        }

        public static PhrasePersistenceResult Success(string path, long bytes)
        {
            return new PhrasePersistenceResult
            {
                Succeeded = true,
                Path = path,
                BytesWritten = bytes,
                CompletedUtc = DateTime.UtcNow
            };
        }

        public static PhrasePersistenceResult Failure(string path, Exception exception)
        {
            return new PhrasePersistenceResult
            {
                Succeeded = false,
                Path = path,
                Error = exception == null ? "未知保存错误" : exception.Message,
                CompletedUtc = DateTime.UtcNow
            };
        }
    }

    public sealed class PhrasePlanSnapshot
    {
        public string[] Phrases { get; private set; }
        public long ContentVersion { get; private set; }
        public string ContentHash { get; private set; }
        public DateTime CreatedUtc { get; private set; }

        private PhrasePlanSnapshot()
        {
        }

        public static PhrasePlanSnapshot Create(string[] phrases, long contentVersion)
        {
            if (phrases == null || phrases.Length != 10)
            {
                throw new InvalidOperationException("方案必须正好包含 10 条喊话。 ");
            }
            string[] copy = new string[phrases.Length];
            for (int i = 0; i < phrases.Length; i++)
            {
                copy[i] = (phrases[i] ?? string.Empty).Trim();
            }
            long version = contentVersion <= 0 ? 1 : contentVersion;
            return new PhrasePlanSnapshot
            {
                Phrases = copy,
                ContentVersion = version,
                ContentHash = ComputeHash(copy),
                CreatedUtc = DateTime.UtcNow
            };
        }

        public static string ComputeHash(string[] phrases)
        {
            if (phrases == null)
            {
                return string.Empty;
            }
            StringBuilder canonical = new StringBuilder();
            for (int i = 0; i < phrases.Length; i++)
            {
                if (i > 0)
                {
                    canonical.Append('\n');
                }
                canonical.Append(phrases[i] ?? string.Empty);
            }
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical.ToString()));
                StringBuilder result = new StringBuilder(digest.Length * 2);
                for (int i = 0; i < digest.Length; i++)
                {
                    result.Append(digest[i].ToString("x2"));
                }
                return result.ToString();
            }
        }

        public bool SameContent(PhrasePlanSnapshot other)
        {
            return other != null
                && string.Equals(ContentHash, other.ContentHash, StringComparison.Ordinal)
                && ContentVersion == other.ContentVersion;
        }
    }

    public sealed class ProtectedPhraseState
    {
        private readonly object syncRoot = new object();
        private PhrasePlanSnapshot draft;
        private PhrasePlanSnapshot confirmed;
        private PhrasePlanSnapshot verified;

        public PhrasePlanSnapshot Draft
        {
            get { lock (syncRoot) { return draft; } }
        }

        public PhrasePlanSnapshot Confirmed
        {
            get { lock (syncRoot) { return confirmed; } }
        }

        public PhrasePlanSnapshot Verified
        {
            get { lock (syncRoot) { return verified; } }
        }

        public void SetDraft(PhrasePlanSnapshot value)
        {
            if (value == null)
            {
                throw new ArgumentNullException("value");
            }
            lock (syncRoot)
            {
                draft = value;
            }
        }

        public void SetConfirmed(PhrasePlanSnapshot value)
        {
            if (value == null)
            {
                throw new ArgumentNullException("value");
            }
            lock (syncRoot)
            {
                confirmed = value;
                verified = null;
            }
        }

        public PhrasePlanSnapshot ConfirmDraft()
        {
            lock (syncRoot)
            {
                confirmed = PrepareConfirmationLocked();
                verified = null;
                return confirmed;
            }
        }

        public PhrasePlanSnapshot PrepareConfirmation()
        {
            lock (syncRoot)
            {
                return PrepareConfirmationLocked();
            }
        }

        private PhrasePlanSnapshot PrepareConfirmationLocked()
        {
            if (draft == null)
            {
                throw new InvalidOperationException("当前没有可确认的草稿。 ");
            }
            long nextVersion = confirmed == null ? 1 : confirmed.ContentVersion + 1;
            return PhrasePlanSnapshot.Create(draft.Phrases, nextVersion);
        }

        public bool MarkVerified(long contentVersion, string contentHash)
        {
            lock (syncRoot)
            {
                if (confirmed == null
                    || confirmed.ContentVersion != contentVersion
                    || !string.Equals(confirmed.ContentHash, contentHash, StringComparison.Ordinal))
                {
                    return false;
                }
                verified = confirmed;
                return true;
            }
        }

        public void ClearVerified()
        {
            lock (syncRoot)
            {
                verified = null;
            }
        }

        public bool DraftMatchesConfirmed
        {
            get
            {
                lock (syncRoot)
                {
                    return draft != null && confirmed != null && draft.SameContent(confirmed);
                }
            }
        }
    }

    internal sealed class PhrasePlanFile
    {
        public string Format;
        public int Version;
        public long ContentVersion;
        public string ContentHash;
        public string[] Phrases;
    }

    public static class PhrasePlanStore
    {
        internal static PhrasePersistenceResult WriteJsonAtomic(string path, string json)
        {
            return WriteAtomic(path, json, new UTF8Encoding(false));
        }

        public static PhrasePersistenceResult TrySaveDraft(string path, string[] phrases)
        {
            return TrySaveLines(path, phrases);
        }

        public static bool TrySaveDraft(string path, string[] phrases, out PhrasePersistenceResult result)
        {
            result = TrySaveDraft(path, phrases);
            return result.Succeeded;
        }

        public static PhrasePersistenceResult TrySaveConfirmed(string path, PhrasePlanSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return PhrasePersistenceResult.Failure(path, new ArgumentNullException("snapshot"));
            }
            try
            {
                string json = new JavaScriptSerializer().Serialize(new PhrasePlanFile
                {
                    Format = "WeGameShoutTool.ProtectedPhrasePlan",
                    Version = 1,
                    ContentVersion = snapshot.ContentVersion,
                    ContentHash = snapshot.ContentHash,
                    Phrases = snapshot.Phrases
                });
                return WriteAtomic(path, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                return PhrasePersistenceResult.Failure(path, ex);
            }
        }

        public static bool TryLoadConfirmed(string path, out PhrasePlanSnapshot snapshot)
        {
            snapshot = null;
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    return false;
                }
                PhrasePlanFile file = new JavaScriptSerializer().Deserialize<PhrasePlanFile>(File.ReadAllText(path, Encoding.UTF8));
                if (file == null || file.Phrases == null || file.Phrases.Length != 10)
                {
                    return false;
                }
                PhrasePlanSnapshot loaded = PhrasePlanSnapshot.Create(file.Phrases, file.ContentVersion);
                if (!string.Equals(loaded.ContentHash, file.ContentHash, StringComparison.Ordinal))
                {
                    return false;
                }
                snapshot = loaded;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static PhrasePersistenceResult TrySaveLines(string path, string[] phrases)
        {
            if (phrases == null || phrases.Length != 10)
            {
                return PhrasePersistenceResult.Failure(path, new InvalidOperationException("必须正好提供 10 条喊话才能保存。 "));
            }
            try
            {
                StringBuilder text = new StringBuilder();
                for (int i = 0; i < phrases.Length; i++)
                {
                    if (i > 0)
                    {
                        text.Append(Environment.NewLine);
                    }
                    text.Append(phrases[i] ?? string.Empty);
                }
                return WriteAtomic(path, text.ToString(), new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                return PhrasePersistenceResult.Failure(path, ex);
            }
        }

        private static PhrasePersistenceResult WriteAtomic(string path, string content, Encoding encoding)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return PhrasePersistenceResult.Failure(path, new ArgumentException("保存路径不能为空。", "path"));
            }
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            string temporary = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(temporary, content ?? string.Empty, encoding);
                using (FileStream stream = new FileStream(temporary, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    stream.Flush(true);
                }
                if (File.Exists(fullPath))
                {
                    try
                    {
                        File.Replace(temporary, fullPath, null, true);
                    }
                    catch
                    {
                        File.Copy(temporary, fullPath, true);
                    }
                }
                else
                {
                    File.Move(temporary, fullPath);
                }
                return PhrasePersistenceResult.Success(fullPath, new FileInfo(fullPath).Length);
            }
            catch (Exception ex)
            {
                return PhrasePersistenceResult.Failure(fullPath, ex);
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
            }
        }
    }

    public sealed class SyncReceipt
    {
        public string OperationId { get; private set; }
        public string SessionId { get; private set; }
        public string PageId { get; private set; }
        public long ContentVersion { get; private set; }
        public string ContentHash { get; private set; }
        public int ResultCode { get; private set; }

        public SyncReceipt(string operationId, string sessionId, string pageId, long contentVersion, string contentHash, int resultCode)
        {
            OperationId = operationId;
            SessionId = sessionId;
            PageId = pageId;
            ContentVersion = contentVersion;
            ContentHash = contentHash;
            ResultCode = resultCode;
        }
    }

    public sealed class SyncOperation
    {
        internal SyncOperation(string operationId, PhrasePlanSnapshot snapshot, string sessionId, string pageId, DateTime startedUtc)
        {
            OperationId = operationId;
            Snapshot = snapshot;
            SessionId = sessionId;
            PageId = pageId;
            StartedUtc = startedUtc;
            Stage = "query";
        }

        public string OperationId { get; private set; }
        public PhrasePlanSnapshot Snapshot { get; private set; }
        public string SessionId { get; private set; }
        public string PageId { get; private set; }
        public DateTime StartedUtc { get; private set; }
        public DateTime CompletedUtc { get; internal set; }
        public int ResultCode { get; internal set; }
        public bool SaveReturned { get; internal set; }
        public bool TimedOut { get; internal set; }
        public bool VerificationInvalidated { get; internal set; }
        public bool ReceiptAccepted { get; internal set; }
        public string Stage { get; internal set; }
    }

    public sealed class SyncCoordinator
    {
        private readonly object syncRoot = new object();
        private readonly TimeSpan operationTimeout;
        private readonly Func<DateTime> utcNow;
        private SyncOperation active;
        private SyncOperation lastAccepted;

        public SyncCoordinator(TimeSpan operationTimeout)
            : this(operationTimeout, delegate { return DateTime.UtcNow; })
        {
        }

        public SyncCoordinator(TimeSpan operationTimeout, Func<DateTime> utcNow)
        {
            this.operationTimeout = operationTimeout <= TimeSpan.Zero ? TimeSpan.FromSeconds(15) : operationTimeout;
            this.utcNow = utcNow ?? delegate { return DateTime.UtcNow; };
        }

        public SyncOperation Active
        {
            get
            {
                lock (syncRoot)
                {
                    UpdateTimeoutUnderLock();
                    return active;
                }
            }
        }

        public SyncOperation LastAccepted
        {
            get { lock (syncRoot) { return lastAccepted; } }
        }

        public SyncOperation Begin(PhrasePlanSnapshot snapshot, string sessionId, string pageId)
        {
            if (snapshot == null || string.IsNullOrWhiteSpace(sessionId) || string.IsNullOrWhiteSpace(pageId))
            {
                return null;
            }
            lock (syncRoot)
            {
                UpdateTimeoutUnderLock();
                if (active != null)
                {
                    if (active.TimedOut)
                    {
                        return null;
                    }
                    return null;
                }
                active = new SyncOperation(Guid.NewGuid().ToString("N"), snapshot, sessionId, pageId, utcNow());
                return active;
            }
        }

        public void Complete(SyncOperation operation, int resultCode, bool saveReturned)
        {
            Complete(operation, resultCode, saveReturned, null);
        }

        public void Complete(SyncOperation operation, int resultCode, bool saveReturned, string stage)
        {
            lock (syncRoot)
            {
                if (operation == null || active == null || !string.Equals(operation.OperationId, active.OperationId, StringComparison.Ordinal))
                {
                    return;
                }
                active.ResultCode = resultCode;
                active.SaveReturned = saveReturned;
                active.Stage = stage;
                active.CompletedUtc = utcNow();
            }
        }

        public bool AcceptReceipt(SyncReceipt receipt)
        {
            if (receipt == null)
            {
                return false;
            }
            lock (syncRoot)
            {
                if (active == null || active.CompletedUtc == DateTime.MinValue)
                {
                    return false;
                }
                if (!string.Equals(active.OperationId, receipt.OperationId, StringComparison.Ordinal)
                    || !string.Equals(active.SessionId, receipt.SessionId, StringComparison.Ordinal)
                    || !string.Equals(active.PageId, receipt.PageId, StringComparison.Ordinal)
                    || active.Snapshot.ContentVersion != receipt.ContentVersion
                    || !string.Equals(active.Snapshot.ContentHash, receipt.ContentHash, StringComparison.Ordinal)
                    || active.ResultCode != receipt.ResultCode)
                {
                    return false;
                }
                if (active.TimedOut || active.VerificationInvalidated)
                {
                    // Late or invalidated receipts release the write fence, but
                    // must not become current verified state.
                    active.ReceiptAccepted = true;
                    active = null;
                    return false;
                }
                active.ReceiptAccepted = true;
                lastAccepted = active;
                active = null;
                return true;
            }
        }

        public void MarkTimedOut(SyncOperation operation)
        {
            MarkTimedOut(operation, "unknown");
        }

        public void MarkTimedOut(SyncOperation operation, string stage)
        {
            lock (syncRoot)
            {
                if (active != null && operation != null && string.Equals(active.OperationId, operation.OperationId, StringComparison.Ordinal))
                {
                    active.TimedOut = true;
                    active.Stage = stage;
                }
            }
        }

        public void ResolveUnknown(SyncOperation operation)
        {
            lock (syncRoot)
            {
                // A timeout or a page reset is not proof that the underlying
                // request stopped. Keep the fence until its matching terminal
                // receipt arrives; the application restart is the safe escape
                // hatch when the page never responds.
            }
        }

        public bool ResolveAfterPageCycle(string sessionId, string pageId)
        {
            lock (syncRoot)
            {
                UpdateTimeoutUnderLock();
                // A new page cannot take over while any previous write is
                // unresolved. AcceptReceipt is the only normal release point.
                return active == null;
            }
        }

        public bool AbandonUnsent(SyncOperation operation)
        {
            lock (syncRoot)
            {
                if (active == null || operation == null
                    || !string.Equals(active.OperationId, operation.OperationId, StringComparison.Ordinal)
                    || active.CompletedUtc != DateTime.MinValue)
                {
                    return false;
                }
                active = null;
                return true;
            }
        }

        public void ResolveAfterConfirmedSessionRebuild()
        {
            lock (syncRoot)
            {
                active = null;
                lastAccepted = null;
            }
        }

        public void Invalidate()
        {
            lock (syncRoot)
            {
                // Clear the last displayed success without discarding an
                // in-flight operation. This is used for plan switches,
                // pause, update detection and shutdown.
                lastAccepted = null;
                if (active != null)
                {
                    active.VerificationInvalidated = true;
                }
            }
        }

        private void UpdateTimeoutUnderLock()
        {
            if (active != null && !active.TimedOut && active.CompletedUtc == DateTime.MinValue
                && utcNow() - active.StartedUtc >= operationTimeout)
            {
                active.TimedOut = true;
                active.Stage = "unknown";
            }
        }
    }

    public sealed class SyncFenceRecord
    {
        public int Version { get; set; }
        public bool Active { get; set; }
        public string OperationId { get; set; }
        public string SessionId { get; set; }
        public string PageId { get; set; }
        public long ContentVersion { get; set; }
        public string ContentHash { get; set; }
        public string Stage { get; set; }
        public bool TimedOut { get; set; }
        public long StartedUtcTicks { get; set; }
    }

    public static class SyncFenceStore
    {
        public static readonly TimeSpan DefaultCrossSessionLease = TimeSpan.FromSeconds(90);

        public static bool TryLoadActiveOrExpireStale(
            string path,
            DateTime nowUtc,
            TimeSpan maxCrossSessionAge,
            out SyncFenceRecord record,
            out bool expiredAndCleared,
            out string error)
        {
            expiredAndCleared = false;
            if (!TryLoad(path, out record, out error))
            {
                return false;
            }
            if (record == null)
            {
                return true;
            }

            TimeSpan lease = maxCrossSessionAge <= TimeSpan.Zero ? DefaultCrossSessionLease : maxCrossSessionAge;
            bool isLegacyUnbound = string.Equals(record.PageId, "legacy", StringComparison.OrdinalIgnoreCase)
                || record.StartedUtcTicks <= 0
                || record.StartedUtcTicks > DateTime.MaxValue.Ticks;
            bool isStaleByAge = false;
            if (!isLegacyUnbound)
            {
                DateTime startedUtc = new DateTime(record.StartedUtcTicks, DateTimeKind.Utc);
                if (nowUtc > startedUtc && (nowUtc - startedUtc) > lease)
                {
                    isStaleByAge = true;
                }
            }
            if (!isLegacyUnbound && !isStaleByAge)
            {
                return true;
            }

            PhrasePersistenceResult cleared = Clear(path);
            if (!cleared.Succeeded)
            {
                error = "陈旧同步在途记录自动清理失败：" + (cleared.Error ?? "未知错误");
                return false;
            }
            record = null;
            expiredAndCleared = true;
            return true;
        }

        public static bool TryLoad(string path, out SyncFenceRecord record, out string error)
        {
            record = null;
            error = null;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return true;
            }
            try
            {
                SyncFenceRecord saved = new JavaScriptSerializer().Deserialize<SyncFenceRecord>(File.ReadAllText(path, Encoding.UTF8));
                if (saved == null || saved.Version != 1)
                {
                    error = "同步在途记录格式无法确认。";
                    return false;
                }
                if (saved.Active)
                {
                    if (string.IsNullOrWhiteSpace(saved.OperationId) || string.IsNullOrWhiteSpace(saved.SessionId)
                        || string.IsNullOrWhiteSpace(saved.PageId) || saved.ContentVersion <= 0
                        || string.IsNullOrWhiteSpace(saved.ContentHash))
                    {
                        error = "同步在途记录缺少关联字段。";
                        return false;
                    }
                    record = saved;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static PhrasePersistenceResult Save(string path, string sessionId, SyncOperation operation)
        {
            if (string.IsNullOrWhiteSpace(path) || operation == null)
            {
                return PhrasePersistenceResult.Failure(path, new ArgumentException("同步在途记录路径或操作无效。"));
            }
            try
            {
                SyncFenceRecord record = new SyncFenceRecord
                {
                    Version = 1,
                    Active = true,
                    OperationId = operation.OperationId,
                    SessionId = sessionId,
                    PageId = operation.PageId,
                    ContentVersion = operation.Snapshot.ContentVersion,
                    ContentHash = operation.Snapshot.ContentHash,
                    Stage = operation.Stage ?? "unknown",
                    TimedOut = operation.TimedOut,
                    StartedUtcTicks = operation.StartedUtc.Ticks
                };
                return Save(path, record);
            }
            catch (Exception ex)
            {
                return PhrasePersistenceResult.Failure(path, ex);
            }
        }

        public static PhrasePersistenceResult Save(string path, SyncFenceRecord record)
        {
            if (string.IsNullOrWhiteSpace(path) || record == null || record.Version != 1 || !record.Active
                || string.IsNullOrWhiteSpace(record.OperationId) || string.IsNullOrWhiteSpace(record.SessionId)
                || string.IsNullOrWhiteSpace(record.PageId) || record.ContentVersion <= 0
                || string.IsNullOrWhiteSpace(record.ContentHash))
            {
                return PhrasePersistenceResult.Failure(path, new ArgumentException("同步在途记录不完整。"));
            }
            try
            {
                return PhrasePlanStore.WriteJsonAtomic(path, new JavaScriptSerializer().Serialize(record));
            }
            catch (Exception ex)
            {
                return PhrasePersistenceResult.Failure(path, ex);
            }
        }

        public static PhrasePersistenceResult Clear(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return PhrasePersistenceResult.Success(path, 0);
            }
            try
            {
                SyncFenceRecord record = new SyncFenceRecord { Version = 1, Active = false };
                return PhrasePlanStore.WriteJsonAtomic(path, new JavaScriptSerializer().Serialize(record));
            }
            catch (Exception ex)
            {
                return PhrasePersistenceResult.Failure(path, ex);
            }
        }
    }

    public enum CacheRecoveryOutcome
    {
        WriteStopped,
        SourceChanged,
        WrittenAndVerified,
        WriteFailedRestored,
        WriteFailedRestoreFailed
    }

    public sealed class CacheRecoveryResult
    {
        public CacheRecoveryOutcome Outcome { get; internal set; }
        public string TargetPath { get; internal set; }
        public string BackupPath { get; internal set; }
        public string OriginalError { get; internal set; }
        public string RecoveryError { get; internal set; }
        public bool VerificationPassed { get; internal set; }
    }

    public sealed class CacheRecoveryException : IOException
    {
        public CacheRecoveryResult Result { get; private set; }

        public CacheRecoveryException(CacheRecoveryResult result)
            : base(BuildMessage(result))
        {
            Result = result;
        }

        private static string BuildMessage(CacheRecoveryResult result)
        {
            if (result == null)
            {
                return "缓存写入结果未知。";
            }
            string message = "缓存写入未完成，阶段：" + result.Outcome
                + "，目标文件：" + (result.TargetPath ?? "未知")
                + "，备份文件：" + (result.BackupPath ?? "未生成");
            if (!string.IsNullOrWhiteSpace(result.OriginalError))
            {
                message += "，原始错误：" + result.OriginalError;
            }
            if (!string.IsNullOrWhiteSpace(result.RecoveryError))
            {
                message += "，恢复错误：" + result.RecoveryError;
            }
            return message;
        }
    }

    public sealed class CacheInspectionResult
    {
        public bool Completed { get; internal set; }
        public bool CompatibilityKnown { get; internal set; }
        public bool ForceCompatible { get; internal set; }
        public bool CandidateFound { get; internal set; }
        public bool PatchPresent { get; internal set; }
        public string Message { get; internal set; }
        public string CandidatePath { get; internal set; }
        public DateTime CandidateWriteTimeUtc { get; internal set; }
        public int CandidateCount { get; internal set; }
        public string PageResourceId { get; internal set; }
        public string PatchVersion { get; internal set; }
        public WeGameStatus WeGame { get; internal set; }
    }

    public static class CacheRecovery
    {
        public static CacheRecoveryResult ReplaceWithVerification(
            string targetPath,
            string candidatePath,
            string backupPath,
            string expectedOriginalHash,
            bool confirmedWrite,
            Func<string, bool> verify)
        {
            CacheRecoveryResult result = new CacheRecoveryResult
            {
                TargetPath = targetPath,
                BackupPath = backupPath
            };
            if (!confirmedWrite)
            {
                result.Outcome = CacheRecoveryOutcome.WriteStopped;
                return result;
            }
            try
            {
                if (!File.Exists(targetPath) || !File.Exists(candidatePath))
                {
                    throw new FileNotFoundException("目标缓存或候选缓存不存在。");
                }
                string beforeHash = ComputeSha256(targetPath);
                if (!string.IsNullOrWhiteSpace(expectedOriginalHash)
                    && !string.Equals(beforeHash, expectedOriginalHash, StringComparison.OrdinalIgnoreCase))
                {
                    result.Outcome = CacheRecoveryOutcome.SourceChanged;
                    result.OriginalError = "写入前目标缓存已发生外部变化。";
                    return result;
                }
                File.Copy(targetPath, backupPath, false);
                // Stamp backup timestamp to now so global retention pruning never deletes a freshly created backup of an old cache file
                try { File.SetLastWriteTimeUtc(backupPath, DateTime.UtcNow); } catch { }
                string tempWritePath = targetPath + "." + Guid.NewGuid().ToString("N") + ".wgsttmp";
                try
                {
                    using (FileStream src = new FileStream(candidatePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (FileStream dst = new FileStream(tempWritePath, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        src.CopyTo(dst);
                        dst.Flush(true);
                    }
                    int[] retryDelaysMs = new int[] { 80, 150, 260, 420, 650 };
                    Exception lastSwapError = null;
                    bool swapped = false;
                    for (int attempt = 0; attempt <= retryDelaysMs.Length; attempt++)
                    {
                        try
                        {
                            try
                            {
                                File.Replace(tempWritePath, targetPath, null, true);
                            }
                            catch
                            {
                                File.Copy(tempWritePath, targetPath, true);
                            }
                            swapped = true;
                            break;
                        }
                        catch (Exception swapEx)
                        {
                            lastSwapError = swapEx;
                            if (attempt < retryDelaysMs.Length && (swapEx is IOException || swapEx is UnauthorizedAccessException))
                            {
                                System.Threading.Thread.Sleep(retryDelaysMs[attempt]);
                                continue;
                            }
                            throw;
                        }
                    }
                    if (!swapped && lastSwapError != null)
                    {
                        throw lastSwapError;
                    }
                    bool verified = verify == null || verify(targetPath);
                    result.VerificationPassed = verified;
                    if (!verified)
                    {
                        throw new InvalidDataException("写入后的缓存回读校验不一致。 ");
                    }
                    result.Outcome = CacheRecoveryOutcome.WrittenAndVerified;
                    return result;
                }
                catch (Exception writeException)
                {
                    result.OriginalError = writeException.Message;
                    try
                    {
                        File.Copy(backupPath, targetPath, true);
                        bool restored = string.IsNullOrWhiteSpace(expectedOriginalHash)
                            || string.Equals(ComputeSha256(targetPath), expectedOriginalHash, StringComparison.OrdinalIgnoreCase);
                        if (!restored)
                        {
                            throw new InvalidDataException("备份恢复后的缓存摘要不一致。 ");
                        }
                        result.Outcome = CacheRecoveryOutcome.WriteFailedRestored;
                        return result;
                    }
                    catch (Exception recoveryException)
                    {
                        result.RecoveryError = recoveryException.Message;
                        result.Outcome = CacheRecoveryOutcome.WriteFailedRestoreFailed;
                        return result;
                    }
                }
                finally
                {
                    try { if (File.Exists(tempWritePath)) File.Delete(tempWritePath); } catch { }
                }
            }
            catch (Exception exception)
            {
                result.OriginalError = exception.Message;
                try
                {
                    bool originalStillIntact = File.Exists(targetPath)
                        && (string.IsNullOrWhiteSpace(expectedOriginalHash)
                            || string.Equals(ComputeSha256(targetPath), expectedOriginalHash, StringComparison.OrdinalIgnoreCase));
                    result.Outcome = originalStillIntact
                        ? CacheRecoveryOutcome.WriteFailedRestored
                        : CacheRecoveryOutcome.WriteFailedRestoreFailed;
                }
                catch (Exception recoveryException)
                {
                    result.RecoveryError = recoveryException.Message;
                    result.Outcome = CacheRecoveryOutcome.WriteFailedRestoreFailed;
                }
                return result;
            }
        }

        public static string ComputeSha256(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(stream);
                StringBuilder result = new StringBuilder(digest.Length * 2);
                for (int i = 0; i < digest.Length; i++)
                {
                    result.Append(digest[i].ToString("x2"));
                }
                return result.ToString();
            }
        }
    }

    public sealed class DiagnosticReport
    {
        internal DiagnosticReport(string operationId)
        {
            OperationId = operationId;
            StartedUtc = DateTime.UtcNow;
        }

        public string OperationId { get; private set; }
        public DateTime StartedUtc { get; private set; }
        public DateTime CompletedUtc { get; internal set; }
        public string Outcome { get; internal set; }
        public string Summary { get; internal set; }
    }

    public sealed class DiagnosticReportLedger
    {
        private readonly object syncRoot = new object();
        private readonly List<DiagnosticReport> history = new List<DiagnosticReport>();
        private DiagnosticReport current;

        public DiagnosticReport Begin(string operationId)
        {
            lock (syncRoot)
            {
                current = new DiagnosticReport(string.IsNullOrWhiteSpace(operationId) ? Guid.NewGuid().ToString("N") : operationId);
                history.Add(current);
                return current;
            }
        }

        public void Complete(DiagnosticReport report, string outcome, string summary)
        {
            lock (syncRoot)
            {
                if (report == null || current == null || !string.Equals(current.OperationId, report.OperationId, StringComparison.Ordinal))
                {
                    return;
                }
                report.Outcome = outcome ?? "未知";
                report.Summary = summary ?? string.Empty;
                report.CompletedUtc = DateTime.UtcNow;
            }
        }

        public string ExportCurrent()
        {
            lock (syncRoot)
            {
                if (current == null)
                {
                    return "当前没有诊断操作。";
                }
                return "操作编号：" + current.OperationId + "\r\n"
                    + "开始时间：" + current.StartedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + "\r\n"
                    + "结束时间：" + (current.CompletedUtc == DateTime.MinValue ? "进行中" : current.CompletedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")) + "\r\n"
                    + "结果：" + (current.Outcome ?? "进行中") + "\r\n"
                    + "摘要：" + (current.Summary ?? string.Empty) + "\r\n";
            }
        }

        public int HistoryCount
        {
            get { lock (syncRoot) { return history.Count; } }
        }
    }

    public sealed class UpdateSnapshot
    {
        public string ToolVersion { get; private set; }
        public string WeGameVersion { get; private set; }
        public string AssistantVersion { get; private set; }
        public string GameVersion { get; private set; }
        public string PageResourceId { get; private set; }
        public string PatchVersion { get; private set; }
        public bool PatchPresent { get; private set; }

        public UpdateSnapshot(string toolVersion, string weGameVersion, string assistantVersion, string gameVersion, string pageResourceId, string patchVersion, bool patchPresent)
        {
            ToolVersion = toolVersion;
            WeGameVersion = weGameVersion;
            AssistantVersion = assistantVersion;
            GameVersion = gameVersion;
            PageResourceId = pageResourceId;
            PatchVersion = patchVersion;
            PatchPresent = patchPresent;
        }

        public UpdateSnapshot WithClientVersions(string toolVersion, string weGameVersion, string assistantVersion)
        {
            return new UpdateSnapshot(toolVersion, weGameVersion, assistantVersion,
                GameVersion, PageResourceId, PatchVersion, PatchPresent);
        }

        public UpdateSnapshot WithPageEvidence(string pageResourceId, string patchVersion, bool patchPresent)
        {
            return new UpdateSnapshot(ToolVersion, WeGameVersion, AssistantVersion, GameVersion,
                pageResourceId, patchVersion, patchPresent);
        }

        public UpdateSnapshot WithVerifiedPatchEvidence(CacheInspectionResult inspection)
        {
            if (inspection == null
                || !inspection.Completed
                || !inspection.CompatibilityKnown
                || !inspection.CandidateFound
                || !inspection.PatchPresent
                || !IsKnownEvidence(inspection.PageResourceId)
                || !IsKnownEvidence(inspection.PatchVersion))
            {
                return null;
            }

            return WithPageEvidence(inspection.PageResourceId, inspection.PatchVersion, true);
        }

        private static bool IsKnownEvidence(string value)
        {
            return !string.IsNullOrWhiteSpace(value)
                && !string.Equals(value, "未知", StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class UpdateCheckResult
    {
        public bool ToolUpdated;
        public bool WeGameUpdated;
        public bool AssistantUpdated;
        public bool GameUpdated;
        public bool PageChanged;
        public bool PatchMissing;
        public bool PageCompatibilityKnown = true;

        public bool HasRelevantChange
        {
            get { return ToolUpdated || WeGameUpdated || AssistantUpdated || GameUpdated || PageChanged || PatchMissing || !PageCompatibilityKnown; }
        }
    }

    public static class UpdateDetector
    {
        public static UpdateCheckResult Compare(UpdateSnapshot before, UpdateSnapshot after)
        {
            UpdateCheckResult result = new UpdateCheckResult();
            if (before == null || after == null)
            {
                return result;
            }
            result.ToolUpdated = ChangedKnown(before.ToolVersion, after.ToolVersion);
            result.WeGameUpdated = ChangedKnown(before.WeGameVersion, after.WeGameVersion);
            result.AssistantUpdated = ChangedKnown(before.AssistantVersion, after.AssistantVersion);
            result.GameUpdated = ChangedKnown(before.GameVersion, after.GameVersion);
            result.PageChanged = ChangedKnown(before.PageResourceId, after.PageResourceId);
            result.PatchMissing = IsKnown(after.PatchVersion)
                && IsKnown(before.PatchVersion)
                && before.PatchPresent
                && !after.PatchPresent;
            result.PageCompatibilityKnown = IsKnown(after.PageResourceId)
                && IsKnown(after.PatchVersion);
            return result;
        }

        private static bool IsKnown(string value)
        {
            return !string.IsNullOrWhiteSpace(value)
                && !string.Equals(value, "未知", StringComparison.OrdinalIgnoreCase);
        }

        private static bool ChangedKnown(string before, string after)
        {
            if (string.IsNullOrWhiteSpace(before) || string.IsNullOrWhiteSpace(after)
                || string.Equals(before, "未知", StringComparison.OrdinalIgnoreCase)
                || string.Equals(after, "未知", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return !string.Equals(before, after, StringComparison.OrdinalIgnoreCase);
        }
    }

    internal sealed class UpdateSnapshotFile
    {
        public string ToolVersion { get; set; }
        public string WeGameVersion { get; set; }
        public string AssistantVersion { get; set; }
        public string GameVersion { get; set; }
        public string PageResourceId { get; set; }
        public string PatchVersion { get; set; }
        public bool PatchPresent { get; set; }
    }

    public static class UpdateSnapshotStore
    {
        public static UpdateSnapshot Load(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                {
                    return null;
                }
                UpdateSnapshotFile file = new JavaScriptSerializer().Deserialize<UpdateSnapshotFile>(File.ReadAllText(path, Encoding.UTF8));
                if (file == null)
                {
                    return null;
                }
                return new UpdateSnapshot(file.ToolVersion, file.WeGameVersion, file.AssistantVersion, file.GameVersion, file.PageResourceId, file.PatchVersion, file.PatchPresent);
            }
            catch
            {
                return null;
            }
        }

        public static PhrasePersistenceResult Save(string path, UpdateSnapshot snapshot)
        {
            if (snapshot == null)
            {
                return PhrasePersistenceResult.Failure(path, new ArgumentNullException("snapshot"));
            }
            try
            {
                string json = new JavaScriptSerializer().Serialize(new UpdateSnapshotFile
                {
                    ToolVersion = snapshot.ToolVersion,
                    WeGameVersion = snapshot.WeGameVersion,
                    AssistantVersion = snapshot.AssistantVersion,
                    GameVersion = snapshot.GameVersion,
                    PageResourceId = snapshot.PageResourceId,
                    PatchVersion = snapshot.PatchVersion,
                    PatchPresent = snapshot.PatchPresent
                });
                return PhrasePlanStore.WriteJsonAtomic(path, json);
            }
            catch (Exception ex)
            {
                return PhrasePersistenceResult.Failure(path, ex);
            }
        }
    }

    public enum UpdateRepairAction
    {
        NoAction,
        VerifyGameEffect,
        RepairCacheAfterConfirmation,
        WaitForPage,
        PauseForAdaptation
    }

    public sealed class UpdateRepairPlan
    {
        public UpdateRepairAction Action { get; internal set; }
        public string Message { get; internal set; }
    }

    public static class UpdateRepairPlanner
    {
        public static UpdateRepairPlan Plan(UpdateCheckResult result, bool hasProtectedPlan)
        {
            if (result == null)
            {
                return new UpdateRepairPlan { Action = UpdateRepairAction.VerifyGameEffect, Message = "先核对当前 WeGame 内容和页面连接。" };
            }
            if (!hasProtectedPlan)
            {
                return new UpdateRepairPlan { Action = UpdateRepairAction.WaitForPage, Message = "尚未确认受保护方案。" };
            }
            if (!result.PageCompatibilityKnown)
            {
                return new UpdateRepairPlan { Action = UpdateRepairAction.PauseForAdaptation, Message = "页面资源或补丁状态未知，已暂停写入并保留适配证据。" };
            }
            if (result.PageChanged && result.PatchMissing)
            {
                return new UpdateRepairPlan { Action = UpdateRepairAction.PauseForAdaptation, Message = "页面资源发生变化且尚未确认兼容，已暂停写入。" };
            }
            if (result.PatchMissing || result.WeGameUpdated || result.AssistantUpdated || result.GameUpdated)
            {
                return new UpdateRepairPlan { Action = UpdateRepairAction.RepairCacheAfterConfirmation, Message = "检测到更新或补丁缺失，先检查再由用户确认修复。" };
            }
            return new UpdateRepairPlan { Action = UpdateRepairAction.VerifyGameEffect, Message = "配置层已一致，游戏内效果仍需实际验证。" };
        }
    }

    public sealed class SyncPayload
    {
        public string Json { get; private set; }
        public PhrasePlanSnapshot Snapshot { get; private set; }

        public SyncPayload(string json, PhrasePlanSnapshot snapshot)
        {
            Json = json;
            Snapshot = snapshot;
        }

        public string BuildProtocolJson(string operationId, string sessionId, string pageId, string resultUrl)
        {
            if (string.IsNullOrWhiteSpace(Json))
            {
                return null;
            }
            Dictionary<string, object> data = new JavaScriptSerializer().DeserializeObject(Json) as Dictionary<string, object>;
            if (data == null)
            {
                return Json;
            }
            data["__wgst"] = new Dictionary<string, object>
            {
                { "operationId", operationId ?? string.Empty },
                { "sessionId", sessionId ?? string.Empty },
                { "pageId", pageId ?? string.Empty },
                { "contentVersion", Snapshot == null ? 0 : Snapshot.ContentVersion },
                { "contentHash", Snapshot == null ? string.Empty : Snapshot.ContentHash },
                { "protocol", "5" },
                { "resultUrl", resultUrl ?? string.Empty }
            };
            return new JavaScriptSerializer().Serialize(data);
        }
    }
}
