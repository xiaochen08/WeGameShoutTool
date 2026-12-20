"use strict";

const fs = require("fs");
const vm = require("vm");

function fail(message) {
  throw new Error(message);
}

function check(value, message) {
  if (!value) {
    fail(message);
  }
}

function extractMount(source) {
  const variants = [
    {
      startMarker: "ct(()=>{const s=async()=>{",
      endMarker: 'no("setting"),U(),o()});'
    },
    {
      startMarker: "dt(()=>{const s=async()=>{",
      endMarker: 'no("setting"),U(),o()});'
    },
    {
      startMarker: "je(()=>{const s=async()=>{",
      endMarker: 'er("setting"),v("mounted"),window.addEventListener("popstate",F),window.addEventListener("hashchange",F),y(),x()})'
    }
  ];
  for (const variant of variants) {
    const start = source.indexOf(variant.startMarker);
    if (start < 0) {
      continue;
    }
    const end = source.indexOf(variant.endMarker, start);
    if (end < 0) {
      fail("final mount script terminator is missing");
    }
    return source.slice(start, end + variant.endMarker.length);
  }
  fail("final generated patch does not contain a supported mount script");
}

function extractSaveHandler(source) {
  let start = source.indexOf("I=async()=>{");
  if (start < 0) {
    start = source.indexOf("H=async()=>{");
  }
  if (start < 0) {
    fail("patched manual save handler is missing");
  }
  const bodyStart = source.indexOf("{", start);
  let depth = 0;
  let quote = "";
  let escaped = false;
  for (let index = bodyStart; index < source.length; index++) {
    const character = source[index];
    if (quote) {
      if (escaped) {
        escaped = false;
      } else if (character === "\\") {
        escaped = true;
      } else if (character === quote) {
        quote = "";
      }
      continue;
    }
    if (character === "\"" || character === "'" || character === "`") {
      quote = character;
    } else if (character === "{") {
      depth++;
    } else if (character === "}" && --depth === 0) {
      return source.slice(start + 2, index + 1);
    }
  }
  fail("patched manual save handler is unterminated");
}

function payload(lines) {
  const result = { title: "当前", key: 1 };
  lines.forEach((line, index) => { result[String(index)] = line; });
  return result;
}

async function runCase(mountScript, options) {
  const calls = [];
  const results = [];
  const pageLines = options.pageLines || ["page-1", "page-2", "page-3", "page-4", "page-5", "page-6", "page-7", "page-8", "page-9", "page-10"];
  let currentPayload = options.initialPayload || payload(["old-1", "old-2", "old-3", "old-4", "old-5", "old-6", "old-7", "old-8", "old-9", "old-10"]);
  let mountCallback;
  let intervalCallback;
  let nextTimer = 1;
  let now = 1000;
  let queryCount = 0;
  let readCount = 0;
  const timers = new Map();
  const queryGate = options.queryPending ? deferred() : null;
  const saveGate = options.savePending ? deferred() : null;
  const fakeDate = { now: () => now };

  function deferred() {
    let resolve;
    const promise = new Promise(done => { resolve = done; });
    return { promise, resolve };
  }

  async function flushMicrotasks() {
    for (let i = 0; i < 30; i++) {
      await Promise.resolve();
    }
  }

  function advanceTime(milliseconds) {
    now += milliseconds;
    for (;;) {
      const due = Array.from(timers.entries()).filter(([, timer]) => timer.at <= now).sort((a, b) => a[1].at - b[1].at)[0];
      if (!due) {
        return;
      }
      timers.delete(due[0]);
      due[1].callback();
    }
  }

  function pageResponse() {
    const responseTitle = options.responseTitle || "通用告警";
    return {
      ok: true,
      status: 200,
      json: async () => Object.assign({}, pageLines.reduce((acc, line, index) => {
        acc[String(index)] = line;
        return acc;
      }, {}), { title: responseTitle, key: 1 }, {
        __wgst: {
          operationId: "operation-1",
          sessionId: "session-1",
          pageId: "page-1",
          contentVersion: 1,
          contentHash: "hash-1",
          protocol: "5",
          resultUrl: "http://127.0.0.1:29991/sync-result?operation=operation-1&session=session-1&page=page-1&version=1&hash=hash-1&code="
        }
      })
    };
  }

  const context = {
    console: { error: (...args) => calls.push("error:" + args.join(" ")), log: () => {} },
    Math,
    Date: fakeDate,
    JSON,
    Error,
    Promise,
    encodeURIComponent,
    setTimeout: (callback, delay) => {
      const id = nextTimer++;
      timers.set(id, { at: now + delay, callback });
      return id;
    },
    clearTimeout: id => timers.delete(id),
    setInterval: callback => { intervalCallback = callback; return nextTimer++; },
    clearInterval: () => {},
    ct: callback => { mountCallback = callback; },
    dt: callback => { mountCallback = callback; },
    je: callback => { mountCallback = callback; },
    no: () => {},
    er: () => {},
    v: () => {},
    F: () => {},
    y: () => {},
    x: () => {},
    window: { addEventListener: () => {}, removeEventListener: () => {} },
    U: () => {},
    o: () => {},
    qe: { info: value => calls.push("info:" + JSON.stringify(value)) },
    Ut: { info: value => calls.push("info:" + JSON.stringify(value)) },
    WgAuth: async () => {
      calls.push("auth");
      if (options.authPending) {
        return new Promise(() => {});
      }
      if (options.authError) {
        throw new Error("auth failed");
      }
      if (options.authNull) {
        return null;
      }
      return true;
    },
    m: async () => { calls.push("refresh"); },
    u: async () => { calls.push("refresh"); },
    r: options.pureMode === undefined ? undefined : { value: options.pureMode },
    o: options.announceEnabled === undefined ? (() => {}) : { value: { announce: options.announceEnabled } },
    zt: async () => {
      readCount++;
      calls.push("read");
      if (options.readPending || (options.readbackPending && readCount > 1)) {
        return new Promise(() => {});
      }
      if (options.readError) {
        throw new Error("read failed");
      }
      if (options.readNull) {
        return null;
      }
      if (options.readErrorCode !== undefined) {
        return { result: { error_code: options.readErrorCode } };
      }
      if (options.readbackError && readCount > 1) {
        throw new Error("readback failed");
      }
      return { result: { error_code: 0 }, shout_message: "encoded" };
    },
    ft: async request => {
      calls.push("save:" + JSON.stringify(request));
      if (options.savePending) {
        return saveGate.promise.then(result => {
          const code = result && result.result && result.result.error_code;
          if (code === 0 && !options.readbackMismatch) {
            currentPayload = request;
          }
          return result;
        });
      }
      if (options.saveError) {
        throw new Error("save failed");
      }
      const code = options.saveCode === undefined ? 0 : options.saveCode;
      if (code === 0 && !options.readbackMismatch) {
        currentPayload = request;
      }
      return { result: { error_code: code } };
    },
    Gt: {
      decode: () => {
        if (options.decodeDurationMs) {
          now += options.decodeDurationMs;
        }
        if (options.parseError) {
          return "not-json";
        }
        return JSON.stringify(currentPayload);
      }
    }
  };
  context.fs = context.zt;
  context.In = context.ft;
  context.On = context.Gt;
  context.globalThis = context;
  context.fetch = async url => {
    const value = String(url);
    if (value.indexOf("/phrases") >= 0) {
      queryCount++;
      calls.push("phrases");
      if (options.queryPending && queryCount === 1) {
        return queryGate.promise;
      }
      if ((options.queryPending || options.authPending || options.readPending || options.readbackPending || options.savePending) && queryCount > 1) {
        return { ok: false, status: 409, json: async () => ({}) };
      }
      if (options.queryStatus) {
        return { ok: false, status: options.queryStatus, json: async () => ({}) };
      }
      return pageResponse();
    }
    if (value.indexOf("/sync-result") >= 0) {
      const match = /[?&]code=([^&]+)/.exec(value);
      const stage = /[?&]stage=([^&]+)/.exec(value);
      const timeout = /[?&]timeout=1(?:&|$)/.test(value);
      const late = /[?&]late=1(?:&|$)/.test(value);
      results.push({
        code: match ? Number(decodeURIComponent(match[1])) : NaN,
        stage: stage ? decodeURIComponent(stage[1]) : "",
        timeout,
        late,
        url: value
      });
      calls.push("result");
      return { ok: true, status: 204, json: async () => ({}) };
    }
    fail("unexpected fetch URL: " + value);
  };

  vm.createContext(context);
  vm.runInContext(mountScript, context, { timeout: 1000 });
  check(typeof mountCallback === "function", "mount callback was not registered");
  mountCallback();
  await flushMicrotasks();
  return {
    context,
    calls,
    results,
    mountCallback,
    currentPayload,
    advanceTime,
    runInterval: () => intervalCallback && intervalCallback(),
    resolveQuery: value => queryGate && queryGate.resolve(value || pageResponse()),
    resolveSave: value => saveGate && saveGate.resolve(value || { result: { error_code: 0 } }),
    flush: flushMicrotasks
  };
}

async function main() {
  if (process.argv.length !== 3) {
    fail("usage: node FinalPatchScriptTests.js <patched-source.js>");
  }
  const source = fs.readFileSync(process.argv[2], "utf8");
  const mountScript = extractMount(source);
  const saveHandler = extractSaveHandler(source);
  const saveEvents = [];
  let manualSaveRequest = null;
  const saveContext = {
    c: { value: { title: "WeGame title", key: 7, contents: ["m1", "m2", "m3", "m4", "m5", "m6", "m7", "m8", "m9", "m10"] } },
    d: { value: { title: "WeGame title", key: 7, contents: ["m1", "m2", "m3", "m4", "m5", "m6", "m7", "m8", "m9", "m10"] } },
    WgAuth: async () => saveEvents.push("login"),
    ft: async request => { saveEvents.push("save"); manualSaveRequest = request; return { result: { error_code: 0 } }; },
    In: async request => { saveEvents.push("save"); manualSaveRequest = request; return { result: { error_code: 0 } }; },
    qe: { info: value => saveEvents.push("feedback:" + value.description) },
    Ut: { info: value => saveEvents.push("feedback:" + value.description) }
  };
  vm.createContext(saveContext);
  await vm.runInContext("(" + saveHandler + ")()", saveContext);
  check(saveEvents[0] === "login" && saveEvents[1] === "save"
    && manualSaveRequest.title === "WeGame title" && manualSaveRequest.key === 7
    && manualSaveRequest["0"] === "m1" && manualSaveRequest["9"] === "m10"
    && Object.keys(manualSaveRequest).length === 12,
    "final generated manual-save handler authenticates and sends only title, key and ten phrases");
  const queryTimeout = await runCase(mountScript, { queryPending: true });
  queryTimeout.advanceTime(15000);
  await queryTimeout.flush();
  check(queryTimeout.results.length === 0, "query timeout does not send a receipt before the desktop has returned its operation metadata");
  queryTimeout.resolveQuery();
  await queryTimeout.flush();
  check(queryTimeout.calls.indexOf("auth") < 0 && !queryTimeout.calls.some(call => call.indexOf("save:") === 0), "a query that returns after timeout cannot continue into a write");
  check(queryTimeout.results.length === 1 && queryTimeout.results[0].code === -4
    && queryTimeout.results[0].stage === "query" && !queryTimeout.results[0].timeout
    && queryTimeout.results[0].url.indexOf("operation=operation-1&session=session-1&page=page-1&version=1&hash=hash-1&code=-4&stage=query") >= 0,
    "late pre-save completion sends one terminal receipt bound to the current operation");
  check(!mountScript.includes("__WG_SHOUT_FORCE_V1__"),
    "the page patch leaves configuration success to the correlated desktop receipt instead of an unobserved page flag");

  const identical = await runCase(mountScript, { pageLines: ["old-1", "old-2", "old-3", "old-4", "old-5", "old-6", "old-7", "old-8", "old-9", "old-10"] });
  check(!identical.calls.some(call => call.indexOf("save:") === 0), "identical content must not call save");
  check(identical.results.length === 1 && identical.results[0].code === -2 && identical.results[0].stage === "compare", "identical content reports a correlated no-save result");
  check(identical.results[0].url.indexOf("http://127.0.0.1:29991/sync-result?operation=operation-1&session=session-1&page=page-1&version=1&hash=hash-1&code=-2&stage=compare") === 0,
    "the desktop-provided receipt URL retains the exact operation, session, page, version and content hash");

  const existingCustomTitle = payload(["old-1", "old-2", "old-3", "old-4", "old-5", "old-6", "old-7", "old-8", "old-9", "old-10"]);
  existingCustomTitle.title = "WeGame title";
  existingCustomTitle.key = 7;
  const phrasesOnly = await runCase(mountScript, {
    pageLines: ["old-1", "old-2", "old-3", "old-4", "old-5", "old-6", "old-7", "old-8", "old-9", "old-10"],
    initialPayload: existingCustomTitle
  });
  check(!phrasesOnly.calls.some(call => call.indexOf("save:") === 0)
    && phrasesOnly.results.length === 1 && phrasesOnly.results[0].code === -2,
    "only the ten phrases are compared; WeGame title and key do not trigger redundant writes");

  const changed = await runCase(mountScript, {});
  check(changed.calls.filter(call => call.indexOf("save:") === 0).length === 1, "changed content calls save once");
  const saveCall = changed.calls.find(call => call.indexOf("save:") === 0);
  const savedPayload = JSON.parse(saveCall.slice("save:".length));
  check(savedPayload.title === "当前" && savedPayload.key === 1 && savedPayload["0"] === "page-1"
    && !Object.prototype.hasOwnProperty.call(savedPayload, "__wgst"),
    "compact save request retains the current title, key and phrases without protocol metadata");
  check(changed.calls.filter(call => call === "read").length === 2, "successful save performs one readback");
  check(changed.results.length === 1 && changed.results[0].code === 0 && changed.results[0].stage === "verified", "successful save reports a correlated readback result");

  const mismatch = await runCase(mountScript, { readbackMismatch: true });
  check(mismatch.results.length === 1 && mismatch.results[0].code === -3 && mismatch.results[0].stage === "readback", "readback mismatch reports its stage and dedicated result code");

  const saveFailed = await runCase(mountScript, { saveCode: 17 });
  check(saveFailed.calls.filter(call => call.indexOf("save:") === 0).length === 1, "save error still has one save attempt");
  check(saveFailed.calls.filter(call => call === "read").length === 1, "save error does not perform a misleading readback");
  check(saveFailed.results.length === 1 && saveFailed.results[0].code === 17 && saveFailed.results[0].stage === "save", "save error preserves its stage and original error code");

  for (const [name, options, expectedStage] of [
    ["login", { authError: true }, "login"],
    ["query", { queryStatus: 500 }, "query"],
    ["read", { readError: true }, "read"],
    ["parse", { parseError: true }, "decode"],
    ["save", { saveError: true }, "save"],
    ["readback", { readbackError: true }, "readback"]
  ]) {
    const failed = await runCase(mountScript, options);
    if (name === "query") {
      check(failed.results.length === 0, "query failure without operation metadata does not send an unassociated receipt");
    } else {
      check(failed.results.length === 1 && failed.results[0].code === -1 && failed.results[0].stage === expectedStage, name + " failure reports its exact stage");
    }
  }

  const paused = await runCase(mountScript, { queryStatus: 423 });
  check(paused.calls.indexOf("auth") < 0 && paused.calls.filter(call => call.indexOf("save:") === 0).length === 0, "paused page does not authenticate or write");
  check(paused.results.length === 0, "paused page does not report a false save failure");
  const pausedQueries = paused.calls.filter(call => call === "phrases").length;
  paused.advanceTime(10000);
  paused.runInterval();
  await paused.flush();
  check(paused.calls.filter(call => call === "phrases").length === pausedQueries + 1
    && paused.calls.indexOf("auth") < 0 && paused.calls.filter(call => call.indexOf("save:") === 0).length === 0,
    "a 423 pause is rechecked only on the normal poll and never continues into restore");

  const pending = await runCase(mountScript, { queryPending: true });
  const phraseReadsBeforeSecondMount = pending.calls.filter(call => call === "phrases").length;
  pending.mountCallback();
  await pending.flush();
  check(pending.calls.filter(call => call === "phrases").length === phraseReadsBeforeSecondMount + 1
    && pending.results.length === 0 && !pending.calls.some(call => call.indexOf("save:") === 0),
    "the desktop 409 write fence rejects a repeated page poll without releasing or duplicating the pending write");

  const saveTimeout = await runCase(mountScript, { savePending: true });
  saveTimeout.advanceTime(15000);
  await saveTimeout.flush();
  check(saveTimeout.results.length === 1 && saveTimeout.results[0].code === -4 && saveTimeout.results[0].stage === "save" && saveTimeout.results[0].timeout, "save timeout is reported as unknown while the request remains in flight");
  saveTimeout.mountCallback();
  await saveTimeout.flush();
  check(saveTimeout.calls.filter(call => call.indexOf("save:") === 0).length === 1, "a timed-out save cannot overlap with a second save");
  saveTimeout.resolveSave();
  await saveTimeout.flush();
  check(saveTimeout.results.length === 2 && saveTimeout.results[1].code === 0 && saveTimeout.results[1].stage === "verified"
    && !saveTimeout.results[1].timeout && !saveTimeout.results[1].late,
    "late save completion reports a terminal readback result without declaring success locally");

  for (const [name, options, expectedStage] of [
    ["login", { authPending: true }, "login"],
    ["read", { readPending: true }, "read"],
    ["readback", { readbackPending: true }, "readback"]
  ]) {
    const stageTimeout = await runCase(mountScript, options);
    stageTimeout.advanceTime(15000);
    await stageTimeout.flush();
    check(stageTimeout.results.length === 1 && stageTimeout.results[0].code === -4
      && stageTimeout.results[0].stage === expectedStage && stageTimeout.results[0].timeout,
      name + " timeout reports its active phase");
    const beforeRejectedPoll = stageTimeout.calls.filter(call => call === "phrases").length;
    const beforeReads = stageTimeout.calls.filter(call => call === "read").length;
    const beforeAuth = stageTimeout.calls.filter(call => call === "auth").length;
    const beforeSaves = stageTimeout.calls.filter(call => call.indexOf("save:") === 0).length;
    stageTimeout.runInterval();
    await stageTimeout.flush();
    check(stageTimeout.calls.filter(call => call === "phrases").length === beforeRejectedPoll + 1
      && stageTimeout.calls.filter(call => call === "read").length === beforeReads
      && stageTimeout.calls.filter(call => call === "auth").length === beforeAuth
      && stageTimeout.calls.filter(call => call.indexOf("save:") === 0).length === beforeSaves,
      name + " timeout stays fenced by the desktop while an unresolved phase promise remains pending");
  }

  const decodeTimeout = await runCase(mountScript, { decodeDurationMs: 15001 });
  check(decodeTimeout.results.length === 1 && decodeTimeout.results[0].code === -4
    && decodeTimeout.results[0].stage === "decode" && decodeTimeout.results[0].timeout,
    "synchronous decode over the deadline reports decode timeout before starting a save");
  check(!decodeTimeout.calls.some(call => call.indexOf("save:") === 0),
    "expired decode does not continue into a save");

  const swallowedReadNull = await runCase(mountScript, {
    readNull: true,
    initialPayload: Object.assign(payload(["old-1", "old-2", "old-3", "old-4", "old-5", "old-6", "old-7", "old-8", "old-9", "old-10"]), { key: 2 })
  });
  check(!swallowedReadNull.calls.some(call => call.indexOf("save:") === 0)
    && swallowedReadNull.results.length === 1 && swallowedReadNull.results[0].code === -1 && swallowedReadNull.results[0].stage === "read",
    "swallowed null response from fs()/zt() aborts at read stage and never blind-writes over user Ctrl hotkey");

  const readApiError = await runCase(mountScript, { readErrorCode: 5001 });
  check(!readApiError.calls.some(call => call.indexOf("save:") === 0)
    && readApiError.results.length === 1 && readApiError.results[0].code === -1 && readApiError.results[0].stage === "read",
    "non-zero error_code on GetShoutMessage aborts at read stage instead of overwriting settings");

  const missingAuthUin = await runCase(mountScript, { authNull: true });
  check(missingAuthUin.calls.indexOf("read") < 0 && !missingAuthUin.calls.some(call => call.indexOf("save:") === 0)
    && missingAuthUin.results.length === 1 && missingAuthUin.results[0].code === -1 && missingAuthUin.results[0].stage === "login",
    "missing WgAuth uin aborts at login stage before issuing unauthenticated requests");

  const residualCustomTitle = Object.assign(payload(["old-1", "old-2", "old-3", "old-4", "old-5", "old-6", "old-7", "old-8", "old-9", "old-10"]), {
    title: "自定义",
    key: 2
  });
  const sanitizedSave = await runCase(mountScript, { initialPayload: residualCustomTitle });
  const sanitizedCall = sanitizedSave.calls.find(call => call.indexOf("save:") === 0);
  check(Boolean(sanitizedCall), "residual 自定义 title triggers save with new phrases");
  const sanitizedPayload = JSON.parse(sanitizedCall.slice("save:".length));
  check(sanitizedPayload.title === "通用告警" && sanitizedPayload.key === 2,
    "residual 自定义 title is sanitized to 通用告警 while preserving user's Ctrl hotkey (key=2)");
  check(sanitizedSave.calls.indexOf("refresh") >= 0,
    "verified save triggers outer executeCurAnnounce state refresh so Vue global state stays synchronized");

  if (mountScript.indexOf("je(()=>{") === 0) {
    const withTelemetry = await runCase(mountScript, { pureMode: true, announceEnabled: false });
    check(withTelemetry.results.length === 1
      && withTelemetry.results[0].url.indexOf("&pure=1") >= 0
      && withTelemetry.results[0].url.indexOf("&ann=0") >= 0,
      "WeGame 6.7.5 receipt reports pureMode and announce switch telemetry back to the desktop UI");
  }

  console.log("FINAL PATCH SCRIPT TESTS PASSED");
}

main().catch(error => {
  console.error("FINAL PATCH SCRIPT TESTS FAILED: " + error.message);
  process.exitCode = 1;
});
