using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Web.Script.Serialization;
using WeGameShoutTool;

internal static class ReliabilityTests
{
    private static int failures;

    private static void Check(bool condition, string name)
    {
        if (condition)
        {
            Console.WriteLine("PASS " + name);
            return;
        }
        failures++;
        Console.WriteLine("FAIL " + name);
    }

    private static string[] Phrases(string prefix)
    {
        string[] result = new string[10];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = prefix + (i + 1).ToString();
        }
        return result;
    }

    private static int GetFreePort()
    {
        TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private static string Get(string url)
    {
        HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
        request.Proxy = null;
        request.Timeout = 3000;
        using (WebResponse response = request.GetResponse())
        using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
        {
            return reader.ReadToEnd();
        }
    }

    private static string GetStatusBody(string url, out int statusCode)
    {
        statusCode = 200;
        try
        {
            return Get(url);
        }
        catch (WebException exception)
        {
            HttpWebResponse response = exception.Response as HttpWebResponse;
            statusCode = response == null ? 0 : (int)response.StatusCode;
            if (response == null)
            {
                throw;
            }
            using (response)
            using (StreamReader reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }
    }

    private static Dictionary<string, object> GetSyncMetadata(string json)
    {
        Dictionary<string, object> envelope = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
        return envelope == null ? null : envelope["__wgst"] as Dictionary<string, object>;
    }

    private static string ReceiptUrl(int port, Dictionary<string, object> metadata, int code, string stage, bool timeout, bool late = false)
    {
        return "http://127.0.0.1:" + port + "/sync-result?code=" + code
            + "&operation=" + Uri.EscapeDataString(Convert.ToString(metadata["operationId"]))
            + "&session=" + Uri.EscapeDataString(Convert.ToString(metadata["sessionId"]))
            + "&page=" + Uri.EscapeDataString(Convert.ToString(metadata["pageId"]))
            + "&version=" + Uri.EscapeDataString(Convert.ToString(metadata["contentVersion"]))
            + "&hash=" + Uri.EscapeDataString(Convert.ToString(metadata["contentHash"]))
            + "&stage=" + Uri.EscapeDataString(stage)
            + (timeout ? "&timeout=1" : string.Empty)
            + (late ? "&late=1" : string.Empty);
    }

    private static void RunPhraseServerChecks()
    {
        Type serverType = typeof(PhrasePlanSnapshot).Assembly.GetType("WeGameShoutTool.PhraseServer", true);
        int port = GetFreePort();
        PhrasePlanSnapshot snapshot = PhrasePlanSnapshot.Create(Phrases("server-"), 7);
        SyncPayload payload = new SyncPayload(Patcher.BuildPhrasesJson(snapshot.Phrases), snapshot);
        Func<SyncPayload> provider = delegate { return payload; };
        object server = Activator.CreateInstance(
            serverType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new object[] { port, provider },
            null);
        MethodInfo start = serverType.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo stop = serverType.GetMethod("Stop", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo pause = serverType.GetMethod("SetProtectionPaused", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo reset = serverType.GetMethod("ResetSyncResult", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo verifiedCode = serverType.GetProperty("LastVerifiedSyncResultCode", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo connected = serverType.GetProperty("IsPageConnected", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo setHeartbeat = serverType.GetMethod("SetPageHeartbeatForTesting", BindingFlags.Instance | BindingFlags.Public);
        start.Invoke(server, null);
        try
        {
            string phraseJson = Get("http://127.0.0.1:" + port + "/phrases?page=test-page");
            Dictionary<string, object> envelope = new JavaScriptSerializer().DeserializeObject(phraseJson) as Dictionary<string, object>;
            Dictionary<string, object> metadata = envelope == null ? null : envelope["__wgst"] as Dictionary<string, object>;
            Check(metadata != null, "page response carries operation metadata");
            string operation = metadata == null ? string.Empty : Convert.ToString(metadata["operationId"]);
            string session = metadata == null ? string.Empty : Convert.ToString(metadata["sessionId"]);
            string receiptBase = metadata == null || !metadata.ContainsKey("resultUrl") ? string.Empty : Convert.ToString(metadata["resultUrl"]);
            string expectedReceiptBase = "http://127.0.0.1:" + port + "/sync-result?operation=" + Uri.EscapeDataString(operation)
                + "&session=" + Uri.EscapeDataString(session) + "&page=test-page&version=7&hash="
                + Uri.EscapeDataString(snapshot.ContentHash) + "&code=";
            Check(string.Equals(receiptBase, expectedReceiptBase, StringComparison.Ordinal),
                "page response supplies a receipt URL bound to the exact operation snapshot");
            string mismatchedUrl = "http://127.0.0.1:" + port + "/sync-result?code=0&operation=" + Uri.EscapeDataString(operation)
                + "&session=" + Uri.EscapeDataString(session) + "&page=test-page&version=999&hash=" + snapshot.ContentHash;
            Get(mismatchedUrl);
            Check((int)verifiedCode.GetValue(server, null) == int.MinValue, "mismatched receipt does not poison the active operation");
            setHeartbeat.Invoke(server, new object[] { DateTime.UtcNow - TimeSpan.FromSeconds(30) });
            int repeatedPollStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=test-page", out repeatedPollStatus);
            Check(repeatedPollStatus == 409 && (bool)connected.GetValue(server, null),
                "same-page polling refreshes only the page heartbeat while the original write remains fenced");
            setHeartbeat.Invoke(server, new object[] { DateTime.UtcNow });
            string resultUrl = "http://127.0.0.1:" + port + "/sync-result?code=0&operation=" + Uri.EscapeDataString(operation)
                + "&session=" + Uri.EscapeDataString(session) + "&page=test-page&version=7&hash=" + snapshot.ContentHash;
            Get(string.IsNullOrWhiteSpace(receiptBase) ? resultUrl : receiptBase + "0&stage=verified");
            Check((int)verifiedCode.GetValue(server, null) == 0, "matching page receipt updates verified result");
            Check((bool)connected.GetValue(server, null), "page heartbeat is connected after a request");
            pause.Invoke(server, new object[] { true });
            Check((int)verifiedCode.GetValue(server, null) == int.MinValue, "pausing protection clears the displayed verified result");
            pause.Invoke(server, new object[] { false });
            setHeartbeat.Invoke(server, new object[] { DateTime.UtcNow - TimeSpan.FromSeconds(30) });
            Check(!(bool)connected.GetValue(server, null), "expired page heartbeat revokes the live connection");

            pause.Invoke(server, new object[] { true });
            int pausedStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=test-page", out pausedStatus);
            Check(pausedStatus == 423, "paused protection blocks new page writes");
            pause.Invoke(server, new object[] { false });
            reset.Invoke(server, null);
            Get("http://127.0.0.1:" + port + "/sync-result?code=0");
            Check((int)verifiedCode.GetValue(server, null) == int.MinValue, "unassociated legacy receipt does not replace the current verified result");
        }
        finally
        {
            stop.Invoke(server, null);
        }
        start.Invoke(server, null);
        try
        {
            Check(!(bool)connected.GetValue(server, null), "server restart clears the previous page heartbeat");
            string pageOneJson = Get("http://127.0.0.1:" + port + "/phrases?page=page-one");
            Dictionary<string, object> pageOneEnvelope = new JavaScriptSerializer().DeserializeObject(pageOneJson) as Dictionary<string, object>;
            Dictionary<string, object> pageOneMeta = pageOneEnvelope == null ? null : pageOneEnvelope["__wgst"] as Dictionary<string, object>;
            int pageTwoStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=page-two", out pageTwoStatus);
            Check(pageTwoStatus == 409, "a new page cannot take over while the previous page write is unresolved");
            if (pageOneMeta != null)
            {
                string releaseUrl = "http://127.0.0.1:" + port + "/sync-result?code=0&operation=" + Uri.EscapeDataString(Convert.ToString(pageOneMeta["operationId"]))
                    + "&session=" + Uri.EscapeDataString(Convert.ToString(pageOneMeta["sessionId"]))
                    + "&page=page-one&version=7&hash=" + snapshot.ContentHash;
                Get(releaseUrl);
            }
            int pageTwoReadyStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=page-two", out pageTwoReadyStatus);
            Check(pageTwoReadyStatus == 200, "a new page can take over after the previous result is acknowledged");
        }
        finally
        {
            stop.Invoke(server, null);
        }

        object firstServer = Activator.CreateInstance(
            serverType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new object[] { port, provider },
            null);
        object secondServer = Activator.CreateInstance(
            serverType,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new object[] { port, provider },
            null);
        start.Invoke(firstServer, null);
        try
        {
            bool portRejected = false;
            try
            {
                start.Invoke(secondServer, null);
            }
            catch (TargetInvocationException exception)
            {
                portRejected = exception.InnerException is InvalidOperationException;
            }
            Check(portRejected, "port collision is reported without taking down the first server");
        }
        finally
        {
            stop.Invoke(secondServer, null);
            stop.Invoke(firstServer, null);
        }
    }

    private static void RunInFlightReceiptChecks()
    {
        Type serverType = typeof(PhrasePlanSnapshot).Assembly.GetType("WeGameShoutTool.PhraseServer", true);
        ConstructorInfo clockedConstructor = serverType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new Type[] { typeof(int), typeof(Func<SyncPayload>), typeof(Func<DateTime>) },
            null);
        Check(clockedConstructor != null, "phrase server accepts a controllable clock for deterministic timeout tests");
        if (clockedConstructor == null)
        {
            return;
        }

        MethodInfo start = serverType.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo stop = serverType.GetMethod("Stop", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo pause = serverType.GetMethod("SetProtectionPaused", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo reset = serverType.GetMethod("ResetSyncResult", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo setHeartbeat = serverType.GetMethod("SetPageHeartbeatForTesting", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo verifiedCode = serverType.GetProperty("LastVerifiedSyncResultCode", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo rawStage = serverType.GetProperty("LastSyncResultStage", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo unknown = serverType.GetProperty("HasUnknownSyncResult", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo lastPageId = serverType.GetProperty("LastPageId", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo pageConnected = serverType.GetProperty("IsPageConnected", BindingFlags.Instance | BindingFlags.Public);

        DateTime now = new DateTime(2026, 9, 29, 12, 0, 0, DateTimeKind.Utc);
        PhrasePlanSnapshot planA = PhrasePlanSnapshot.Create(Phrases("A-"), 1);
        PhrasePlanSnapshot planB = PhrasePlanSnapshot.Create(Phrases("B-"), 2);
        SyncPayload payloadA = new SyncPayload(Patcher.BuildPhrasesJson(planA.Phrases), planA);
        SyncPayload payloadB = new SyncPayload(Patcher.BuildPhrasesJson(planB.Phrases), planB);
        SyncPayload currentPayload = payloadA;
        Func<SyncPayload> provider = delegate { return currentPayload; };
        Func<DateTime> clock = delegate { return now; };

        int port = GetFreePort();
        object server = clockedConstructor.Invoke(new object[] { port, provider, clock });
        start.Invoke(server, null);
        try
        {
            Dictionary<string, object> pageOne = GetSyncMetadata(Get("http://127.0.0.1:" + port + "/phrases?page=page-one"));
            setHeartbeat.Invoke(server, new object[] { DateTime.UtcNow - TimeSpan.FromSeconds(30) });
            now = now.Add(SyncOperationTimeoutForTests());
            Check(unknown != null && (bool)unknown.GetValue(server, null), "operation timeout becomes visible without a real wait");
            Get(ReceiptUrl(port, pageOne, -4, "save", true));
            Check((string)serverType.GetProperty("PendingSyncStage").GetValue(server, null) == "save",
                "a matching stage timeout notice updates the unknown result stage without releasing the operation");

            int takeoverStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=page-two", out takeoverStatus);
            Check(takeoverStatus == 409, "expired page lease does not release an unresolved write for page two");
            Check(lastPageId != null && (string)lastPageId.GetValue(server, null) == "page-one"
                && pageConnected != null && !(bool)pageConnected.GetValue(server, null),
                "rejected page takeover does not refresh the active page heartbeat");
            Get(ReceiptUrl(port, pageOne, 0, "save", false));
            Check(verifiedCode != null && (int)verifiedCode.GetValue(server, null) == int.MinValue,
                "late success after timeout releases the fence without becoming verified");
            Check(rawStage != null && (string)rawStage.GetValue(server, null) == "save",
                "late terminal result retains its execution stage for diagnostics");
            int retryStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=page-two", out retryStatus);
            Check(retryStatus == 200, "page two can start only after page one's terminal result arrives");
            Check((string)lastPageId.GetValue(server, null) == "page-two" && (bool)pageConnected.GetValue(server, null),
                "accepted page takeover becomes the current heartbeat only after it can write");
        }
        finally
        {
            stop.Invoke(server, null);
        }

        port = GetFreePort();
        server = clockedConstructor.Invoke(new object[] { port, provider, clock });
        start.Invoke(server, null);
        try
        {
            Dictionary<string, object> pageA = GetSyncMetadata(Get("http://127.0.0.1:" + port + "/phrases?page=plan-a"));
            currentPayload = payloadB;
            reset.Invoke(server, null);
            int blockedStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=plan-b", out blockedStatus);
            Check(blockedStatus == 409, "confirming plan B cannot overlap the still-pending plan A request");
            Get(ReceiptUrl(port, pageA, 0, "verified", false, true));
            Check((int)verifiedCode.GetValue(server, null) == int.MinValue,
                "plan A's late success cannot restore a verified state after plan B is confirmed");
            string planBResponse = Get("http://127.0.0.1:" + port + "/phrases?page=plan-b");
            Check(planBResponse.Contains("B-1") && !planBResponse.Contains("A-1"),
                "the next accepted operation carries the fixed plan B snapshot");
        }
        finally
        {
            stop.Invoke(server, null);
        }

        currentPayload = payloadA;
        port = GetFreePort();
        server = clockedConstructor.Invoke(new object[] { port, provider, clock });
        start.Invoke(server, null);
        try
        {
            Dictionary<string, object> pending = GetSyncMetadata(Get("http://127.0.0.1:" + port + "/phrases?page=pause-page"));
            pause.Invoke(server, new object[] { true });
            Get(ReceiptUrl(port, pending, 0, "readback", false));
            Check((bool)serverType.GetProperty("ProtectionPaused").GetValue(server, null),
                "pause remains active after an in-flight result arrives");
            Check((int)verifiedCode.GetValue(server, null) == int.MinValue,
                "in-flight result after pause is recorded but not promoted to current success");
            pause.Invoke(server, new object[] { false });
            int resumedStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=resumed-page", out resumedStatus);
            Check(resumedStatus == 200, "the terminal result clears the old write fence after pause");
        }
        finally
        {
            stop.Invoke(server, null);
        }
    }

    private static void RunRestartFenceChecks()
    {
        Type serverType = typeof(PhrasePlanSnapshot).Assembly.GetType("WeGameShoutTool.PhraseServer", true);
        ConstructorInfo constructor = serverType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new Type[] { typeof(int), typeof(Func<SyncPayload>), typeof(Func<DateTime>), typeof(string) },
            null);
        Check(constructor != null, "phrase server persists an unresolved operation across process sessions");
        if (constructor == null)
        {
            return;
        }

        MethodInfo start = serverType.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo stop = serverType.GetMethod("Stop", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo session = serverType.GetProperty("SessionId", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo unknown = serverType.GetProperty("HasUnknownSyncResult", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo verifiedCode = serverType.GetProperty("LastVerifiedSyncResultCode", BindingFlags.Instance | BindingFlags.Public);
        int port = GetFreePort();
        string fencePath = Path.Combine(Path.GetTempPath(), "WeGameShoutTool-sync-fence-" + Guid.NewGuid().ToString("N") + ".json");
        DateTime now = new DateTime(2026, 9, 29, 13, 0, 0, DateTimeKind.Utc);
        PhrasePlanSnapshot snapshot = PhrasePlanSnapshot.Create(Phrases("restart-"), 3);
        SyncPayload payload = new SyncPayload(Patcher.BuildPhrasesJson(snapshot.Phrases), snapshot);
        Func<SyncPayload> provider = delegate { return payload; };
        Func<DateTime> clock = delegate { return now; };

        object firstServer = constructor.Invoke(new object[] { port, provider, clock, fencePath });
        start.Invoke(firstServer, null);
        Dictionary<string, object> oldOperation;
        try
        {
            oldOperation = GetSyncMetadata(Get("http://127.0.0.1:" + port + "/phrases?page=old-page"));
        }
        finally
        {
            stop.Invoke(firstServer, null);
        }

        object restartedServer = constructor.Invoke(new object[] { port, provider, clock, fencePath });
        start.Invoke(restartedServer, null);
        try
        {
            Check((bool)unknown.GetValue(restartedServer, null), "restart restores the old unknown state instead of clearing its fence");
            int blockedStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=new-page", out blockedStatus);
            Check(blockedStatus == 409, "new process blocks page writes while a prior-session operation is unresolved");
            string oldSession = Convert.ToString(oldOperation["sessionId"]);
            Check(!string.Equals(oldSession, (string)session.GetValue(restartedServer, null), StringComparison.Ordinal),
                "restart uses a new server session while retaining the old operation correlation");
            string mismatched = ReceiptUrl(port, oldOperation, 0, "verified", false).Replace(
                "operation=" + Uri.EscapeDataString(Convert.ToString(oldOperation["operationId"])), "operation=wrong-operation");
            Get(mismatched);
            Check((bool)unknown.GetValue(restartedServer, null), "unmatched old receipt cannot clear the persisted fence");
            Get(ReceiptUrl(port, oldOperation, 0, "verified", false, true));
            Check(!(bool)unknown.GetValue(restartedServer, null)
                && (int)verifiedCode.GetValue(restartedServer, null) == int.MinValue,
                "matching old terminal result clears the persisted fence without restoring old success");
            string newPage = Get("http://127.0.0.1:" + port + "/phrases?page=new-page");
            Dictionary<string, object> newOperation = GetSyncMetadata(newPage);
            Check(newOperation != null && Convert.ToString(newOperation["sessionId"]) == (string)session.GetValue(restartedServer, null),
                "new writes resume under the new session only after old completion is confirmed");
            Get(ReceiptUrl(port, newOperation, 0, "verified", false));
            SyncFenceRecord savedFence;
            string loadError;
            Check(SyncFenceStore.TryLoad(fencePath, out savedFence, out loadError) && savedFence == null,
                "terminal current result leaves a cleared local fence record");
        }
        finally
        {
            stop.Invoke(restartedServer, null);
        }
    }

    private static void RunConfirmedSessionRebuildChecks()
    {
        Type serverType = typeof(PhrasePlanSnapshot).Assembly.GetType("WeGameShoutTool.PhraseServer", true);
        Type byRefString = typeof(string).MakeByRefType();
        MethodInfo resolve = serverType.GetMethod("ResolveAfterConfirmedSessionRebuild", BindingFlags.Instance | BindingFlags.Public,
            null, new Type[] { typeof(bool), byRefString }, null);
        Check(resolve != null, "phrase server exposes an explicit confirmed-session rebuild recovery path");
        if (resolve == null)
        {
            return;
        }

        ConstructorInfo constructor = serverType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new Type[] { typeof(int), typeof(Func<SyncPayload>), typeof(Func<DateTime>), typeof(string) },
            null);
        MethodInfo start = serverType.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo stop = serverType.GetMethod("Stop", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo pause = serverType.GetMethod("SetProtectionPaused", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo unknown = serverType.GetProperty("HasUnknownSyncResult", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo verifiedCode = serverType.GetProperty("LastVerifiedSyncResultCode", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo connected = serverType.GetProperty("IsPageConnected", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo heartbeat = serverType.GetProperty("LastPageHeartbeatUtc", BindingFlags.Instance | BindingFlags.Public);
        int port = GetFreePort();
        string fencePath = Path.Combine(Path.GetTempPath(), "WeGameShoutTool-confirmed-rebuild-" + Guid.NewGuid().ToString("N") + ".json");
        DateTime now = new DateTime(2026, 9, 29, 14, 0, 0, DateTimeKind.Utc);
        PhrasePlanSnapshot snapshot = PhrasePlanSnapshot.Create(Phrases("rebuild-"), 4);
        SyncPayload payload = new SyncPayload(Patcher.BuildPhrasesJson(snapshot.Phrases), snapshot);
        Func<SyncPayload> provider = delegate { return payload; };
        Func<DateTime> clock = delegate { return now; };
        object server = constructor.Invoke(new object[] { port, provider, clock, fencePath });
        start.Invoke(server, null);
        try
        {
            Get("http://127.0.0.1:" + port + "/phrases?page=old-page");
            now = now.AddSeconds(16);
            Check((bool)unknown.GetValue(server, null), "unresolved write is still fenced before user recovery");

            object[] arguments = new object[] { false, null };
            bool resolved = (bool)resolve.Invoke(server, arguments);
            Check(!resolved && !string.IsNullOrWhiteSpace(Convert.ToString(arguments[1]))
                && (bool)unknown.GetValue(server, null), "recovery is rejected without explicit user confirmation");

            pause.Invoke(server, new object[] { false });
            arguments = new object[] { true, null };
            resolved = (bool)resolve.Invoke(server, arguments);
            Check(!resolved && (bool)unknown.GetValue(server, null), "confirmed recovery is rejected unless protection is paused");

            pause.Invoke(server, new object[] { true });
            arguments = new object[] { false, null };
            resolved = (bool)resolve.Invoke(server, arguments);
            Check(!resolved && (bool)unknown.GetValue(server, null), "paused recovery still requires explicit confirmation");

            arguments = new object[] { true, null };
            resolved = (bool)resolve.Invoke(server, arguments);
            Check(resolved && string.IsNullOrEmpty(Convert.ToString(arguments[1]))
                && !(bool)unknown.GetValue(server, null), "confirmed restart clears the unresolved fence");
            Check((int)verifiedCode.GetValue(server, null) == int.MinValue,
                "confirmed restart clears the old request without treating it as verified success");
            Check(!(bool)connected.GetValue(server, null) && (DateTime)heartbeat.GetValue(server, null) == DateTime.MinValue,
                "confirmed restart invalidates the old page heartbeat");

            SyncFenceRecord savedFence;
            string loadError;
            Check(SyncFenceStore.TryLoad(fencePath, out savedFence, out loadError) && savedFence == null,
                "confirmed restart durably clears the persisted fence");
            int stillPausedStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=still-paused", out stillPausedStatus);
            Check(stillPausedStatus == 423, "confirmed recovery does not resume protection implicitly");

            pause.Invoke(server, new object[] { false });
            int resumedStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=new-page", out resumedStatus);
            Check(resumedStatus == 200, "a new page can write only after recovery and explicit resume");
        }
        finally
        {
            stop.Invoke(server, null);
        }
    }

    private static void RunStaleFenceLeaseAndTelemetryChecks()
    {
        Type serverType = typeof(PhrasePlanSnapshot).Assembly.GetType("WeGameShoutTool.PhraseServer", true);
        Type byRefString = typeof(string).MakeByRefType();
        ConstructorInfo constructor = serverType.GetConstructor(
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
            null,
            new Type[] { typeof(int), typeof(Func<SyncPayload>), typeof(Func<DateTime>), typeof(string) },
            null);
        MethodInfo start = serverType.GetMethod("Start", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo stop = serverType.GetMethod("Stop", BindingFlags.Instance | BindingFlags.Public);
        MethodInfo clearOnExit = serverType.GetMethod("ClearFenceOnVerifiedWeGameExit", BindingFlags.Instance | BindingFlags.Public,
            null, new Type[] { byRefString }, null);
        PropertyInfo autoExpired = serverType.GetProperty("AutoExpiredStaleFenceOnLoad", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo unknown = serverType.GetProperty("HasUnknownSyncResult", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo pureProp = serverType.GetProperty("LastPagePureMode", BindingFlags.Instance | BindingFlags.Public);
        PropertyInfo annProp = serverType.GetProperty("LastPageAnnounceEnabled", BindingFlags.Instance | BindingFlags.Public);

        Check(clearOnExit != null && autoExpired != null && pureProp != null && annProp != null,
            "phrase server exposes stale fence lease auto-expiry, verified-exit unlock, and in-game gate telemetry");
        if (constructor == null || clearOnExit == null || autoExpired == null)
        {
            return;
        }

        int port = GetFreePort();
        string staleFencePath = Path.Combine(Path.GetTempPath(), "WeGameShoutTool-stale-fence-" + Guid.NewGuid().ToString("N") + ".json");
        DateTime now = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
        PhrasePlanSnapshot snapshot = PhrasePlanSnapshot.Create(Phrases("lease-"), 9);
        SyncPayload payload = new SyncPayload(Patcher.BuildPhrasesJson(snapshot.Phrases), snapshot);
        Func<SyncPayload> provider = delegate { return payload; };
        Func<DateTime> clock = delegate { return now; };

        // 1. Legacy unbound / expired cross-session fence (> 90s old) must auto-expire on startup
        SyncFenceRecord expiredRecord = new SyncFenceRecord
        {
            Version = 1,
            Active = true,
            OperationId = "stale-op",
            SessionId = "stale-session",
            PageId = "old-page",
            ContentVersion = 1,
            ContentHash = "old-hash",
            Stage = "query",
            StartedUtcTicks = now.AddMinutes(-5).Ticks
        };
        PhrasePlanStore.WriteJsonAtomic(staleFencePath, new JavaScriptSerializer().Serialize(expiredRecord));
        object server = constructor.Invoke(new object[] { port, provider, clock, staleFencePath });
        start.Invoke(server, null);
        try
        {
            Check((bool)autoExpired.GetValue(server, null) && !(bool)unknown.GetValue(server, null),
                "cross-session sync fence older than 90s lease auto-expires on server load instead of deadlocking forever");
            int firstStatus = 0;
            string body = GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=live-page", out firstStatus);
            Check(firstStatus == 200, "fresh page request succeeds immediately after stale cross-session fence auto-expiry");

            // 2. Verify pureMode & announce telemetry parsing on matching receipt
            Dictionary<string, object> meta = GetSyncMetadata(body);
            string telemetryReceipt = ReceiptUrl(port, meta, -2, "compare", false) + "&pure=1&ann=0";
            Get(telemetryReceipt);
            Check((int)pureProp.GetValue(server, null) == 1 && (int)annProp.GetValue(server, null) == 0,
                "matching receipt parses pureMode=1 and announce=0 telemetry flags");

            // 3. Verify ClearFenceOnVerifiedWeGameExit releases an unresolved fence cleanly
            Get("http://127.0.0.1:" + port + "/phrases?page=exiting-page");
            now = now.AddSeconds(20);
            Check((bool)unknown.GetValue(server, null), "timed-out operation enters unknown fenced state");
            object[] clearArgs = new object[] { null };
            bool cleared = (bool)clearOnExit.Invoke(server, clearArgs);
            Check(cleared && !(bool)unknown.GetValue(server, null),
                "verified WeGame exit automatically clears the unresolved sync fence");
            int afterExitStatus = 0;
            GetStatusBody("http://127.0.0.1:" + port + "/phrases?page=reopened-page", out afterExitStatus);
            Check(afterExitStatus == 200, "new WeGame session can sync immediately after verified-exit fence release");
        }
        finally
        {
            stop.Invoke(server, null);
        }
    }

    private static TimeSpan SyncOperationTimeoutForTests()
    {
        return TimeSpan.FromSeconds(16);
    }

    private static string FinalPatchFixtureSource()
    {
        return "import{j as je,k as Kt,l as zt,m as Gt,n as ft}from\"./_plugin-vue_export-helper.D4x_7wIb.js\";"
            + "const S=()=>{const a=je(()=>Kt(),[]),b=je(()=>zt(),null,{});return[a,b]},Ln=!1;"
            + "function setup(){const A={value:[]},e=p=>!0,c={value:{title:'x',key:1,contents:['a']}},qe={info:x=>x};"
            + "const I=()=>{const p={},x={title:c.value.title,key:c.value.key,...c.value.contents.reduce((W,ee,we)=>({...W,[we]:ee}),p)};ft(x)};return[e,I]}"
            + "ct(()=>{no(\"setting\"),U(),o()});";
    }

    private static string V675FinalPatchFixtureSource()
    {
        return "import{service as ve,tgp as it,loadjs as el,baseRequest as ut,report as tl}from\"@tencent/wegame-web-sdk\";"
            + "const fs=async()=>null,In=e=>ut({url:\"SetShoutMessage\",data:e}),Hn=at(()=>{const{state:t}=Xe(()=>fs(),null,{});const o=a=>On.decode(a);return{originalAnnounce:o}}),Ls=!1;"
            + "const Os=M({__name:\"others\",setup(){const l=b=>!0,f={value:[]},d={value:{title:\"x\",key:1,contents:[\"a\"]}},Ut={info:x=>x};"
            + "const H=()=>{const b={},L={title:d.value.title,key:d.value.key,...d.value.contents.reduce((V,ae,$e)=>({...V,[$e]:ae}),b)};In(L)};return[l,H]}});"
            + "/* GetShoutMessage shout_message 一键喊话 */"
            + "je(()=>{er(\"setting\"),v(\"mounted\"),window.addEventListener(\"popstate\",F),window.addEventListener(\"hashchange\",F),y(),x()}),Xn(()=>{});";
    }

    private static void RunLegacyV4UpgradeChecks()
    {
        Type patcherType = typeof(Patcher);
        FieldInfo currentMountField = patcherType.GetField("StrongMount", BindingFlags.Static | BindingFlags.NonPublic);
        FieldInfo legacyMountField = patcherType.GetField("LegacyStrongMountV4", BindingFlags.Static | BindingFlags.NonPublic);
        Check(currentMountField != null && legacyMountField != null,
            "patcher retains a recognizer for the previous V4 mount when the page script changes");
        if (currentMountField == null || legacyMountField == null)
        {
            return;
        }

        string currentMount = (string)currentMountField.GetValue(null);
        string legacyMount = (string)legacyMountField.GetValue(null);
        string current = Patcher.PatchSourceForTesting(FinalPatchFixtureSource());
        Check(current.Contains(currentMount), "generated test page contains the current V4 mount");
        string previousV4 = current.Replace(currentMount, legacyMount);
        Check(previousV4 != current && previousV4.Contains("__WG_SHOUT_PAYLOAD_V4__"),
            "simulated prior V4 page fixture is distinct and retains its historical marker");
        string upgraded = Patcher.PatchSourceForTesting(previousV4);
        Check(upgraded.Contains("Date.now()-start>=") && upgraded.Contains("r(-4,true);return"),
            "previous V4 mount upgrades to include an accurate synchronous decode deadline");
        Check(Patcher.PatchSourceForTesting(upgraded) == upgraded,
            "upgraded V4 page is idempotent");
    }

    private static void RunFinalPatchScriptChecks()
    {
        string runner = Path.Combine(Directory.GetCurrentDirectory(), "tests", "FinalPatchScriptTests.js");
        if (!File.Exists(runner))
        {
            Check(false, "final generated page script runner is present");
            return;
        }
        string root = Path.Combine(Path.GetTempPath(), "WeGameShoutTool-final-script-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Tuple<string, string>[] fixtures = new Tuple<string, string>[]
        {
            Tuple.Create("legacy", FinalPatchFixtureSource()),
            Tuple.Create("v675", V675FinalPatchFixtureSource())
        };
        foreach (Tuple<string, string> fixture in fixtures)
        {
            string patchedPath = Path.Combine(root, "patched-page-" + fixture.Item1 + ".js");
            string patched;
            try
            {
                patched = Patcher.PatchSourceForTesting(fixture.Item2);
            }
            catch (Exception ex)
            {
                Check(false, "final generated page script (" + fixture.Item1 + ") is produced: " + ex.GetType().Name + " - " + ex.Message);
                continue;
            }
            File.WriteAllText(patchedPath, patched, new UTF8Encoding(false));
            ProcessStartInfo start = new ProcessStartInfo
            {
                FileName = "node",
                Arguments = "\"" + runner.Replace("\"", "\\\"") + "\" \"" + patchedPath.Replace("\"", "\\\"") + "\"",
                WorkingDirectory = Path.GetDirectoryName(runner),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (Process process = Process.Start(start))
            {
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                process.WaitForExit();
                Console.Write(output);
                if (!string.IsNullOrWhiteSpace(error))
                {
                    Console.Write(error);
                }
                Check(process.ExitCode == 0, "final generated page script (" + fixture.Item1 + ") executes in the controlled JavaScript environment");
            }
        }
    }

    public static int Main(string[] args)
    {
        string root = Path.Combine(Path.GetTempPath(), "WeGameShoutTool-reliability-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        string draftPath = Path.Combine(root, "draft.txt");
        PhrasePersistenceResult saved;
        Check(PhrasePlanStore.TrySaveDraft(draftPath, Phrases("draft-"), out saved) && saved.Succeeded, "draft save reports a successful disk write");
        string blockedPath = Path.Combine(root, "blocked");
        Directory.CreateDirectory(blockedPath);
        Check(!PhrasePlanStore.TrySaveDraft(blockedPath, Phrases("draft-"), out saved) && !saved.Succeeded, "draft disk failure reaches the caller");

        ProtectedPhraseState protectedState = new ProtectedPhraseState();
        PhrasePlanSnapshot firstDraft = PhrasePlanSnapshot.Create(Phrases("A-"), 0);
        protectedState.SetDraft(firstDraft);
        PhrasePlanSnapshot firstConfirmed = protectedState.ConfirmDraft();
        protectedState.SetDraft(PhrasePlanSnapshot.Create(Phrases("B-"), firstConfirmed.ContentVersion));
        Check(protectedState.Confirmed.ContentHash == firstConfirmed.ContentHash, "editing a draft does not change the protected plan");
        Check(firstConfirmed.ContentVersion == 1 && protectedState.Draft.ContentVersion == 1, "confirmation uses a monotonic content version");
        string protectedPath = Path.Combine(root, "protected-plan.json");
        PhrasePlanSnapshot loadedProtected;
        Check(PhrasePlanStore.TrySaveConfirmed(protectedPath, firstConfirmed).Succeeded
            && PhrasePlanStore.TryLoadConfirmed(protectedPath, out loadedProtected)
            && loadedProtected.ContentVersion == firstConfirmed.ContentVersion
            && loadedProtected.ContentHash == firstConfirmed.ContentHash, "protected plan persists with a verifiable version and hash");

        SyncCoordinator coordinator = new SyncCoordinator(TimeSpan.FromSeconds(10));
        SyncOperation operationA = coordinator.Begin(firstConfirmed, "session-1", "page-1");
        Check(operationA != null, "first page operation starts");
        Check(coordinator.Begin(firstConfirmed, "session-1", "page-2") == null, "second page cannot start a concurrent write");
        Check(!coordinator.AcceptReceipt(new SyncReceipt(operationA.OperationId, "session-1", "page-1", firstConfirmed.ContentVersion, firstConfirmed.ContentHash, 0)), "unknown receipt is not accepted before the operation completes");
        coordinator.Complete(operationA, 0, true);
        Check(coordinator.AcceptReceipt(new SyncReceipt(operationA.OperationId, "session-1", "page-1", firstConfirmed.ContentVersion, firstConfirmed.ContentHash, 0)), "matching receipt is accepted");
        PhrasePlanSnapshot secondConfirmed = PhrasePlanSnapshot.Create(Phrases("B-"), firstConfirmed.ContentVersion + 1);
        SyncOperation operationB = coordinator.Begin(secondConfirmed, "session-1", "page-1");
        Check(operationB != null && !coordinator.AcceptReceipt(new SyncReceipt(operationA.OperationId, "session-1", "page-1", firstConfirmed.ContentVersion, firstConfirmed.ContentHash, 0)), "late receipt for plan A cannot mark plan B successful");
        coordinator.MarkTimedOut(operationB);
        Check(coordinator.Begin(secondConfirmed, "session-1", "page-1") == null, "timed out request blocks overlapping writes");
        coordinator.ResolveUnknown(operationB);
        Check(coordinator.Begin(secondConfirmed, "session-1", "page-1") == null, "clearing a timed out marker does not release an unresolved write fence");
        coordinator.Complete(operationB, 0, true);
        Check(!coordinator.AcceptReceipt(new SyncReceipt(operationB.OperationId, "session-1", "page-1", secondConfirmed.ContentVersion, secondConfirmed.ContentHash, 0))
            && coordinator.Active == null, "matching late result releases an unknown write fence without becoming a current success");
        Check(coordinator.Begin(secondConfirmed, "session-1", "page-1") != null, "a new write starts after the timed out request reaches a terminal result");

        SyncCoordinator handoverCoordinator = new SyncCoordinator(TimeSpan.FromSeconds(10));
        SyncOperation pageOneOperation = handoverCoordinator.Begin(firstConfirmed, "session-1", "page-1");
        Check(pageOneOperation != null, "page one starts a protected operation");
        Check(!handoverCoordinator.ResolveAfterPageCycle("session-1", "page-1"), "page handover is blocked while the old operation is still in flight");
        Check(handoverCoordinator.Begin(secondConfirmed, "session-1", "page-2") == null, "page two cannot overlap page one while its result is unknown");
        handoverCoordinator.Complete(pageOneOperation, 0, true);
        Check(handoverCoordinator.AcceptReceipt(new SyncReceipt(pageOneOperation.OperationId, "session-1", "page-1", firstConfirmed.ContentVersion, firstConfirmed.ContentHash, 0)), "page one completion releases its write fence");
        Check(handoverCoordinator.Begin(secondConfirmed, "session-1", "page-2") != null, "page two starts after page one is fully acknowledged");

        SyncCoordinator planSwitchCoordinator = new SyncCoordinator(TimeSpan.FromSeconds(10));
        SyncOperation oldPlanOperation = planSwitchCoordinator.Begin(firstConfirmed, "session-1", "page-1");
        planSwitchCoordinator.Invalidate();
        Check(planSwitchCoordinator.Begin(secondConfirmed, "session-1", "page-1") == null, "confirming a new plan does not clear an old in-flight write");
        planSwitchCoordinator.Complete(oldPlanOperation, 0, true);
        Check(!planSwitchCoordinator.AcceptReceipt(new SyncReceipt(oldPlanOperation.OperationId, "session-1", "page-1", firstConfirmed.ContentVersion, firstConfirmed.ContentHash, 0))
            && planSwitchCoordinator.Active == null, "old plan terminal result releases the fence without becoming verified state");
        Check(planSwitchCoordinator.Begin(secondConfirmed, "session-1", "page-1") != null, "new plan starts only after the old write is acknowledged");

        string target = Path.Combine(root, "target.bin");
        string candidate = Path.Combine(root, "candidate.bin");
        File.WriteAllText(target, "old", Encoding.UTF8);
        File.WriteAllText(candidate, "new", Encoding.UTF8);
        CacheRecoveryResult stopped = CacheRecovery.ReplaceWithVerification(target, candidate, Path.Combine(root, "backup-stopped.bak"), CacheRecovery.ComputeSha256(target), false, delegate(string path) { return File.ReadAllText(path, Encoding.UTF8).Contains("new"); });
        Check(stopped.Outcome == CacheRecoveryOutcome.WriteStopped && File.ReadAllText(target, Encoding.UTF8).Contains("old"), "cache write requires explicit confirmation");
        CacheRecoveryResult written = CacheRecovery.ReplaceWithVerification(target, candidate, Path.Combine(root, "backup-written.bak"), CacheRecovery.ComputeSha256(target), true, delegate(string path) { return File.ReadAllText(path, Encoding.UTF8).Contains("new"); });
        Check(written.Outcome == CacheRecoveryOutcome.WrittenAndVerified, "cache write and verification are reported separately");
        File.WriteAllText(target, "old-readback", Encoding.UTF8);
        CacheRecoveryResult mismatch = CacheRecovery.ReplaceWithVerification(target, candidate, Path.Combine(root, "backup-mismatch.bak"), CacheRecovery.ComputeSha256(target), true, delegate(string path) { return false; });
        Check(mismatch.Outcome == CacheRecoveryOutcome.WriteFailedRestored && mismatch.OriginalError != null && File.ReadAllText(target, Encoding.UTF8).Contains("old-readback"), "save success without matching readback is restored and reported as failure");
        File.WriteAllText(target, "old-again", Encoding.UTF8);
        CacheRecoveryResult failed = CacheRecovery.ReplaceWithVerification(target, Path.Combine(root, "missing.bin"), Path.Combine(root, "backup-failed.bak"), CacheRecovery.ComputeSha256(target), true, delegate(string path) { return File.ReadAllText(path, Encoding.UTF8).Contains("new"); });
        Check(failed.Outcome == CacheRecoveryOutcome.WriteFailedRestored && failed.OriginalError != null && failed.RecoveryError == null && File.ReadAllText(target, Encoding.UTF8).Contains("old-again"), "failed cache write restores and verifies the original");

        DiagnosticReportLedger ledger = new DiagnosticReportLedger();
        DiagnosticReport firstReport = ledger.Begin("op-A");
        ledger.Complete(firstReport, "失败", "旧操作");
        DiagnosticReport currentReport = ledger.Begin("op-B");
        ledger.Complete(currentReport, "成功", "当前操作");
        Check(ledger.ExportCurrent().Contains("op-B") && !ledger.ExportCurrent().Contains("旧操作"), "exported diagnostics refer to the current operation");

        UpdateSnapshot before = new UpdateSnapshot("6.22.0.0", "6.6.0.9080", "5.15.1.1018", "game-a", "page-a", "patch-a", true);
        MethodInfo withVerifiedPageEvidence = typeof(UpdateSnapshot).GetMethod(
            "WithVerifiedPatchEvidence",
            BindingFlags.Instance | BindingFlags.Public,
            null,
            new Type[] { typeof(CacheInspectionResult) },
            null);
        Check(withVerifiedPageEvidence != null, "post-write page baseline requires verified inspection evidence");
        if (withVerifiedPageEvidence != null)
        {
            CacheInspectionResult verifiedPatchInspection = new CacheInspectionResult
            {
                Completed = true,
                CompatibilityKnown = true,
                CandidateFound = true,
                PatchPresent = true,
                PageResourceId = "page-after-own-patch",
                PatchVersion = "协议V4"
            };
            UpdateSnapshot ownPatchBaseline = (UpdateSnapshot)withVerifiedPageEvidence.Invoke(before,
                new object[] { verifiedPatchInspection });
            string verifiedSnapshotPath = Path.Combine(root, "verified-patch-snapshot.json");
            PhrasePersistenceResult verifiedSave = UpdateSnapshotStore.Save(verifiedSnapshotPath, ownPatchBaseline);
            UpdateSnapshot reloadedOwnPatchBaseline = UpdateSnapshotStore.Load(verifiedSnapshotPath);
            UpdateCheckResult unchangedAfterOwnPatch = UpdateDetector.Compare(reloadedOwnPatchBaseline,
                new UpdateSnapshot("6.22.0.0", "6.6.0.9080", "5.15.1.1018", "game-a", "page-after-own-patch", "协议V4", true));
            Check(verifiedSave.Succeeded && reloadedOwnPatchBaseline != null
                && !unchangedAfterOwnPatch.PageChanged && !unchangedAfterOwnPatch.PatchMissing,
                "a verified tool-written patch baseline persists and does not trigger an external-update notice");

            UpdateSnapshot laterExternalPage = new UpdateSnapshot(
                reloadedOwnPatchBaseline.ToolVersion,
                reloadedOwnPatchBaseline.WeGameVersion,
                reloadedOwnPatchBaseline.AssistantVersion,
                reloadedOwnPatchBaseline.GameVersion,
                "page-after-external-update",
                "缺失",
                false);
            UpdateCheckResult externalChangeAfterOwnPatch = UpdateDetector.Compare(reloadedOwnPatchBaseline, laterExternalPage);
            Check(externalChangeAfterOwnPatch.PageChanged && externalChangeAfterOwnPatch.PatchMissing,
                "a later external page replacement remains detectable after the verified tool baseline");

            UpdateSnapshot incompleteEvidence = (UpdateSnapshot)withVerifiedPageEvidence.Invoke(reloadedOwnPatchBaseline,
                new object[] { new CacheInspectionResult { Completed = false, PatchPresent = true, PageResourceId = "unverified-page", PatchVersion = "协议V4" } });
            UpdateSnapshot missingPatchEvidence = (UpdateSnapshot)withVerifiedPageEvidence.Invoke(reloadedOwnPatchBaseline,
                new object[] { new CacheInspectionResult { Completed = true, PatchPresent = false, PageResourceId = "page-without-patch", PatchVersion = "缺失" } });
            UpdateSnapshot unknownEvidence = (UpdateSnapshot)withVerifiedPageEvidence.Invoke(reloadedOwnPatchBaseline,
                new object[] { new CacheInspectionResult { Completed = true, PatchPresent = true, PageResourceId = "未知", PatchVersion = "协议V4" } });
            Check(incompleteEvidence == null && missingPatchEvidence == null && unknownEvidence == null,
                "failed, incomplete or unknown inspections cannot replace the saved page baseline");
        }

        MethodInfo withPageEvidence = typeof(UpdateSnapshot).GetMethod("WithPageEvidence", BindingFlags.Instance | BindingFlags.Public);
        Check(withPageEvidence != null, "verified tool-written page evidence can become the new update baseline");
        if (withPageEvidence != null)
        {
            UpdateSnapshot ownPatchBaseline = (UpdateSnapshot)withPageEvidence.Invoke(before,
                new object[] { "page-after-own-patch", "协议V4", true });
            UpdateCheckResult unchangedAfterOwnPatch = UpdateDetector.Compare(ownPatchBaseline,
                new UpdateSnapshot("6.22.0.0", "6.6.0.9080", "5.15.1.1018", "game-a", "page-after-own-patch", "协议V4", true));
            Check(!unchangedAfterOwnPatch.PageChanged && !unchangedAfterOwnPatch.PatchMissing,
                "a tool-written patch digest does not trigger a repeated external-update notice");
            UpdateSnapshot laterExternalPage = (UpdateSnapshot)withPageEvidence.Invoke(ownPatchBaseline,
                new object[] { "page-after-external-update", "缺失", false });
            UpdateCheckResult externalChangeAfterOwnPatch = UpdateDetector.Compare(ownPatchBaseline, laterExternalPage);
            Check(externalChangeAfterOwnPatch.PageChanged && externalChangeAfterOwnPatch.PatchMissing,
                "a later external page replacement remains detectable after the tool-patch baseline is saved");
        }
        Type phraseServerType = typeof(PhrasePlanSnapshot).Assembly.GetType("WeGameShoutTool.PhraseServer", true);
        FieldInfo heartbeatTimeout = phraseServerType.GetField("PageHeartbeatTimeout", BindingFlags.Static | BindingFlags.Public);
        Check(Patcher.PagePollIntervalMilliseconds < Patcher.PageOperationTimeoutMilliseconds
            && Patcher.PageOperationTimeoutMilliseconds < Patcher.PageHeartbeatTimeoutMilliseconds
            && heartbeatTimeout != null && ((TimeSpan)heartbeatTimeout.GetValue(null)).TotalMilliseconds == Patcher.PageHeartbeatTimeoutMilliseconds,
            "10-second page polling precedes the 15-second operation timeout and 25-second heartbeat expiry");
        UpdateSnapshot after = new UpdateSnapshot("6.22.0.0", "6.6.1.9201", "5.15.1.1018", "game-b", "page-b", "patch-missing", false);
        UpdateCheckResult update = UpdateDetector.Compare(before, after);
        Check(update.WeGameUpdated && update.GameUpdated && update.PageChanged && update.PatchMissing, "update detection distinguishes client, game, page and patch changes");
        Check(UpdateDetector.Compare(before, new UpdateSnapshot("6.23.0.0", before.WeGameVersion, before.AssistantVersion, before.GameVersion, before.PageResourceId, before.PatchVersion, before.PatchPresent)).ToolUpdated, "update detection records tool updates");
        Check(UpdateRepairPlanner.Plan(update, true).Action == UpdateRepairAction.PauseForAdaptation, "unknown page compatibility pauses writes");
        Check(UpdateRepairPlanner.Plan(new UpdateCheckResult(), true).Action == UpdateRepairAction.VerifyGameEffect, "consistent configuration enters game-effect verification instead of claiming success");
        UpdateCheckResult unknownPage = UpdateDetector.Compare(before, new UpdateSnapshot("6.22.0.0", "6.6.0.9080", "5.15.1.1018", "未知", "未知", "未知", false));
        Check(!unknownPage.PatchMissing && !unknownPage.PageCompatibilityKnown, "unknown page evidence is not treated as a missing patch");
        Check(unknownPage.HasRelevantChange, "known-to-unknown page evidence triggers a recheck instead of being ignored");
        Check(UpdateRepairPlanner.Plan(unknownPage, true).Action == UpdateRepairAction.PauseForAdaptation, "unknown page evidence pauses writes instead of guessing a repair");
        MethodInfo withClientVersions = typeof(UpdateSnapshot).GetMethod("WithClientVersions", BindingFlags.Instance | BindingFlags.Public);
        Check(withClientVersions != null, "update snapshot can preserve page evidence during process-only refresh");
        if (withClientVersions != null)
        {
            UpdateSnapshot processObservation = (UpdateSnapshot)withClientVersions.Invoke(before,
                new object[] { "6.22.0.0", "6.6.1.9201", "5.15.1.1018" });
            Check(processObservation.PageResourceId == before.PageResourceId && processObservation.PatchVersion == before.PatchVersion
                && processObservation.PatchPresent == before.PatchPresent,
                "process-only refresh preserves the last known page evidence rather than overwriting it with unknown");
            UpdateCheckResult sameVersionPageUpdate = UpdateDetector.Compare(processObservation,
                new UpdateSnapshot("6.22.0.0", "6.6.1.9201", "5.15.1.1018", "未知", "page-new", "patch-new", true));
            Check(sameVersionPageUpdate.PageChanged && sameVersionPageUpdate.HasRelevantChange,
                "same-version page resource changes remain detectable after a process-only refresh");
        }

        string snapshotPath = Path.Combine(root, "update-snapshot.json");
        Check(UpdateSnapshotStore.Save(snapshotPath, before).Succeeded && UpdateSnapshotStore.Load(snapshotPath) != null, "update snapshot persists locally for later comparison");

        RunFinalPatchScriptChecks();
        RunLegacyV4UpgradeChecks();
        RunPhraseServerChecks();
        RunInFlightReceiptChecks();
        RunRestartFenceChecks();
        RunConfirmedSessionRebuildChecks();
        RunStaleFenceLeaseAndTelemetryChecks();

        Console.WriteLine(failures == 0 ? "ALL RELIABILITY TESTS PASSED" : failures + " RELIABILITY TEST(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
