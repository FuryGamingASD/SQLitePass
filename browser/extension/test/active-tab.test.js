import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";

const secureFillSource = readFileSync(new URL("../secure-fill.js", import.meta.url), "utf8");
const workerSource = readFileSync(new URL("../service-worker.js", import.meta.url), "utf8");

class FakeInput {
  constructor(type, options = {}) {
    this.type = type;
    this.disabled = false;
    this.readOnly = false;
    this.autocomplete = options.autocomplete ?? "";
    this.form = options.form ?? null;
    this.value = "";
    this.events = [];
  }
  get value() { return this._value; }
  set value(value) { this._value = value; }
  getClientRects() { return [{}]; }
  dispatchEvent(event) { this.events.push(event.type); }
}

function createPage(url) {
  const form = {};
  const username = new FakeInput("text", { autocomplete: "username", form });
  const password = new FakeInput("password", { autocomplete: "current-password", form });
  const context = {
    HTMLInputElement: FakeInput,
    document: { querySelectorAll: selector => selector === "input" ? [username, password] : [] },
    getComputedStyle: () => ({ display: "block", visibility: "visible" }),
    Event: class { constructor(type) { this.type = type; } },
    TextDecoder,
    Uint8Array,
    atob,
    location: { origin: new URL(url).origin }
  };
  vm.runInNewContext(secureFillSource, context, { filename: "secure-fill.js" });
  return { context, username, password };
}

function createWorker(browserName, options = {}) {
  const extensionId = browserName === "firefox"
    ? "sqlitepass-browser@sqlitepass.local"
    : "ahopbmjjdohbgmkgicjllehiiklajlkg";
  const originalTab = { id: 86, windowId: 5, active: true, url: "https://synthetic.example/login" };
  const secondTab = { id: 87, windowId: 5, active: true, url: "https://second.example/login" };
  let activeTab = { ...originalTab };
  let onRuntimeMessage;
  let onPortMessage;
  let onPortDisconnect;
  let authorization;
  let contextRequest;
  let credentialPayload;
  let hostCredentialResponses = 0;
  let hostDeniedResponses = 0;
  let executeScriptCalls = 0;
  let disconnectCalls = 0;
  let activeQueriesAfterCredentials = 0;
  let browserInfoRead = false;
  const page = createPage(originalTab.url);

  function applyChange(kind) {
    if (kind === "tab") activeTab = { ...secondTab };
    else if (kind === "window") activeTab = { ...originalTab, windowId: 9 };
    else if (kind === "closed") activeTab = null;
    else if (kind === "redirect") activeTab = { ...originalTab, url: "https://redirected.example/login" };
    else if (kind === "inactive") activeTab = { ...secondTab };
    else throw new Error(`Unknown synthetic tab change ${kind}.`);
  }

  function emit(message) {
    onPortMessage?.(message);
  }

  const port = {
    onMessage: { addListener: listener => { onPortMessage = listener; } },
    onDisconnect: { addListener: listener => { onPortDisconnect = listener; } },
    postMessage(message) {
      if (message.type === "authorize") {
        authorization = message;
        if (options.changeAt === "before-context") applyChange(options.changeKind);
        if (options.credentialsBeforeContext) {
          hostCredentialResponses++;
          credentialPayload = {
            userName: Buffer.from("synthetic-user", "utf8").toString("base64"),
            password: Buffer.from("synthetic-password", "utf8").toString("base64")
          };
          queueMicrotask(() => emit({
            version: 1,
            type: "credentials",
            requestId: message.requestId,
            payload: credentialPayload
          }));
          return;
        }
        queueMicrotask(() => emit({
          version: 1,
          type: "context-check",
          requestId: message.requestId,
          payload: { tabId: originalTab.id }
        }));
        return;
      }

      if (message.type === "context") {
        contextRequest = message;
        if (options.changeAt === "after-context") applyChange(options.changeKind);
        if (options.disconnectAt === "after-context") {
          credentialPayload = {
            userName: Buffer.from("synthetic-user", "utf8").toString("base64"),
            password: Buffer.from("synthetic-password", "utf8").toString("base64")
          };
          queueMicrotask(() => {
            onPortDisconnect?.();
            queueMicrotask(() => emit({
              version: 1,
              type: "credentials",
              requestId: message.requestId,
              payload: credentialPayload
            }));
          });
          return;
        }
        if (options.response === "denied") {
          hostDeniedResponses++;
          queueMicrotask(() => emit({ version: 1, type: "denied", requestId: message.requestId }));
          return;
        }

        hostCredentialResponses++;
        credentialPayload = {
          userName: Buffer.from("synthetic-user", "utf8").toString("base64"),
          password: Buffer.from("synthetic-password", "utf8").toString("base64")
        };
        queueMicrotask(() => emit({
          version: 1,
          type: "credentials",
          requestId: message.requestId,
          payload: credentialPayload
        }));
      }
    },
    disconnect() { disconnectCalls++; }
  };

  const api = {
    runtime: {
      id: extensionId,
      onMessage: { addListener: listener => { onRuntimeMessage = listener; } },
      ...(browserName === "firefox" ? {
        getBrowserInfo: async () => {
          browserInfoRead = true;
          if (options.changeAt === "during-browser-info") applyChange(options.changeKind);
          return { name: "Firefox" };
        }
      } : {}),
      connectNative: name => {
        assert.equal(name, "org.sqlitepass.browser");
        return port;
      }
    },
    tabs: {
      query: async query => {
        assert.equal(query.active, true);
        assert.equal(query.lastFocusedWindow, true);
        if (options.failQueryAt === "initial" && !authorization) throw new Error("Synthetic query failure.");
        if (options.failQueryAt === "context" && authorization && !contextRequest) throw new Error("Synthetic query failure.");
        if (options.failQueryAt === "after-response" && hostCredentialResponses > 0) throw new Error("Synthetic query failure.");
        if (options.failQueryAt === "before-compile" && activeQueriesAfterCredentials > 0) throw new Error("Synthetic query failure.");

        const snapshot = activeTab ? [{ ...activeTab }] : [];
        if (hostCredentialResponses > 0) {
          activeQueriesAfterCredentials++;
          if (options.changeAt === "before-compile" && activeQueriesAfterCredentials === 1)
            applyChange(options.changeKind);
        }
        return snapshot;
      },
      get: async tabId => {
        if (options.failGetAt === "context" && authorization && !contextRequest)
          throw new Error("Synthetic original-tab lookup failure.");
        if (options.failGetAt === "after-response" && hostCredentialResponses > 0)
          throw new Error("Synthetic original-tab lookup failure.");
        if (options.failGetAt === "before-compile" && activeQueriesAfterCredentials > 0)
          throw new Error("Synthetic original-tab lookup failure.");
        if (tabId !== originalTab.id || !activeTab) return null;
        return {
          ...originalTab,
          active: activeTab.id === originalTab.id && activeTab.windowId === originalTab.windowId,
          url: activeTab.id === originalTab.id ? activeTab.url : originalTab.url
        };
      }
    },
    scripting: {
      executeScript: async details => {
        executeScriptCalls++;
        assert.equal(details.target.tabId, originalTab.id);
        assert.deepEqual(Array.from(details.target.frameIds), [0]);
        assert.deepEqual(Array.from(details.args), [
          "synthetic-user", "synthetic-password", "https://synthetic.example"
        ]);
        assert.equal(typeof details.func, "function");
        return [{ result: page.context.SQLitePassSecureFill.fillVisibleLoginFields(...details.args) }];
      }
    }
  };

  const context = {
    URL,
    TextDecoder,
    Uint8Array,
    atob,
    crypto: { randomUUID: () => "synthetic-request-id" },
    queueMicrotask,
    setTimeout,
    clearTimeout,
    ...(browserName === "firefox" ? { browser: api } : { chrome: api })
  };
  if (browserName === "chromium") {
    context.importScripts = path => {
      assert.equal(path, "secure-fill.js");
      vm.runInNewContext(secureFillSource, context, { filename: path });
    };
  } else {
    vm.runInNewContext(secureFillSource, context, { filename: "secure-fill.js" });
  }
  if (options.changeAt === "during-decode") {
    if (browserName === "chromium")
      vm.runInNewContext(secureFillSource, context, { filename: "secure-fill.js" });
    const secureFill = context.SQLitePassSecureFill;
    let decodeCalls = 0;
    context.SQLitePassSecureFill = Object.freeze({
      decodeBase64Utf8(value) {
        const decoded = secureFill.decodeBase64Utf8(value);
        if (++decodeCalls === 1) applyChange(options.changeKind);
        return decoded;
      },
      fillVisibleLoginFields: secureFill.fillVisibleLoginFields
    });
  }
  vm.runInNewContext(workerSource, context, { filename: "service-worker.js" });

  return {
    async fill() {
      return await new Promise(resolve => {
        assert.equal(onRuntimeMessage({ type: "sqlitepass-fill-current-tab" }, {}, resolve), true);
      });
    },
    get authorization() { return authorization; },
    get contextRequest() { return contextRequest; },
    get credentialPayload() { return credentialPayload; },
    get hostCredentialResponses() { return hostCredentialResponses; },
    get hostDeniedResponses() { return hostDeniedResponses; },
    get executeScriptCalls() { return executeScriptCalls; },
    get disconnectCalls() { return disconnectCalls; },
    get browserInfoRead() { return browserInfoRead; },
    get inputValues() { return [page.username.value, page.password.value]; },
    disconnectFromHost() { onPortDisconnect?.(); }
  };
}

for (const browserName of ["chromium", "firefox"]) {
  test(`${browserName} active tab remains bound through an authorized fill`, async () => {
    const worker = createWorker(browserName);
    const result = await worker.fill();
    assert.equal(result.ok, true, JSON.stringify(result));
    assert.equal(result.code, "filled-review-and-submit-manually");
    assert.equal(worker.executeScriptCalls, 1);
    assert.deepEqual(worker.inputValues, ["synthetic-user", "synthetic-password"]);
    assert.equal(worker.disconnectCalls, 1);
    assert.deepEqual(worker.credentialPayload, { userName: "", password: "" });
    assert.equal(worker.authorization.payload.tabId, 86);
  });

  for (const [changeName, changeKind] of [
    ["tab switch", "tab"],
    ["window switch", "window"],
    ["tab close", "closed"],
    ["redirect", "redirect"]
  ]) {
    test(`${browserName} denies a ${changeName} before context authorization`, async () => {
      const worker = createWorker(browserName, { changeAt: "before-context", changeKind });
      const result = await worker.fill();
      assert.equal(result.ok, false);
      assert.equal(result.code, "page-changed");
      assert.equal(worker.contextRequest, undefined);
      assert.equal(worker.hostCredentialResponses, 0);
      assert.equal(worker.executeScriptCalls, 0);
      assert.deepEqual(worker.inputValues, ["", ""]);
      assert.equal(worker.disconnectCalls, 1);
    });

    test(`${browserName} denies a ${changeName} after context authorization and before credentials`, async () => {
      const worker = createWorker(browserName, { changeAt: "after-context", changeKind });
      const result = await worker.fill();
      assert.equal(result.ok, false);
      assert.equal(result.code, "page-changed");
      assert.ok(worker.contextRequest);
      assert.equal(worker.hostCredentialResponses, 1);
      assert.equal(worker.executeScriptCalls, 0);
      assert.deepEqual(worker.inputValues, ["", ""]);
      assert.deepEqual(worker.credentialPayload, { userName: "", password: "" });
      assert.equal(worker.disconnectCalls, 1);
    });

    test(`${browserName} blocks a ${changeName} between credential response and page compilation`, async () => {
      const worker = createWorker(browserName, { changeAt: "before-compile", changeKind });
      const result = await worker.fill();
      assert.equal(result.ok, false);
      assert.equal(result.code, "page-changed");
      assert.equal(worker.hostCredentialResponses, 1);
      assert.equal(worker.executeScriptCalls, 0);
      assert.deepEqual(worker.inputValues, ["", ""]);
      assert.deepEqual(worker.credentialPayload, { userName: "", password: "" });
      assert.equal(worker.disconnectCalls, 1);
    });
  }

  test(`${browserName} fails closed when active context cannot be queried`, async () => {
    for (const failQueryAt of ["context", "after-response", "before-compile"]) {
      const worker = createWorker(browserName, { failQueryAt });
      const result = await worker.fill();
      assert.equal(result.ok, false, failQueryAt);
      assert.equal(worker.executeScriptCalls, 0, failQueryAt);
      assert.deepEqual(worker.inputValues, ["", ""], failQueryAt);
      assert.equal(worker.disconnectCalls, 1, failQueryAt);
      if (worker.credentialPayload) assert.deepEqual(worker.credentialPayload, { userName: "", password: "" }, failQueryAt);
    }
  });

  test(`${browserName} fails closed when the original tab cannot be inspected`, async () => {
    for (const failGetAt of ["context", "after-response", "before-compile"]) {
      const worker = createWorker(browserName, { failGetAt });
      const result = await worker.fill();
      assert.equal(result.ok, false, failGetAt);
      assert.equal(result.code, "unavailable", failGetAt);
      assert.equal(worker.executeScriptCalls, 0, failGetAt);
      assert.deepEqual(worker.inputValues, ["", ""], failGetAt);
      assert.equal(worker.disconnectCalls, 1, failGetAt);
      if (worker.credentialPayload)
        assert.deepEqual(worker.credentialPayload, { userName: "", password: "" }, failGetAt);
    }
  });

  test(`${browserName} rejects credentials before the active context handshake`, async () => {
    const worker = createWorker(browserName, { credentialsBeforeContext: true });
    const result = await worker.fill();
    assert.equal(result.ok, false);
    assert.equal(result.code, "unavailable");
    assert.equal(worker.contextRequest, undefined);
    assert.equal(worker.executeScriptCalls, 0);
    assert.deepEqual(worker.inputValues, ["", ""]);
    assert.deepEqual(worker.credentialPayload, { userName: "", password: "" });
    assert.equal(worker.disconnectCalls, 1);
  });

  test(`${browserName} blocks a tab switch during decoding before script compilation`, async () => {
    const worker = createWorker(browserName, { changeAt: "during-decode", changeKind: "tab" });
    const result = await worker.fill();
    assert.equal(result.ok, false);
    assert.equal(result.code, "page-changed");
    assert.equal(worker.hostCredentialResponses, 1);
    assert.equal(worker.executeScriptCalls, 0);
    assert.deepEqual(worker.inputValues, ["", ""]);
    assert.deepEqual(worker.credentialPayload, { userName: "", password: "" });
    assert.equal(worker.disconnectCalls, 1);
  });

  test(`${browserName} treats desktop cancellation as a denial`, async () => {
    const worker = createWorker(browserName, { response: "denied" });
    const result = await worker.fill();
    assert.equal(result.ok, false);
    assert.equal(result.code, "not-authorized");
    assert.equal(worker.hostDeniedResponses, 1);
    assert.equal(worker.executeScriptCalls, 0);
    assert.deepEqual(worker.inputValues, ["", ""]);
    assert.equal(worker.disconnectCalls, 1);
  });

  test(`${browserName} cleans up after a native-host disconnect`, async () => {
    const worker = createWorker(browserName, { disconnectAt: "after-context" });
    const result = await worker.fill();
    assert.equal(result.ok, false);
    assert.equal(worker.executeScriptCalls, 0);
    assert.deepEqual(worker.inputValues, ["", ""]);
    assert.deepEqual(worker.credentialPayload, { userName: "", password: "" });
    assert.equal(worker.disconnectCalls, 1);
  });
}

test("Firefox rechecks the active window after reading browser identity", async () => {
  const worker = createWorker("firefox", { changeAt: "during-browser-info", changeKind: "window" });
  const result = await worker.fill();
  assert.equal(result.ok, false);
  assert.equal(result.code, "page-changed");
  assert.equal(worker.browserInfoRead, true);
  assert.equal(worker.authorization, undefined);
  assert.equal(worker.executeScriptCalls, 0);
  assert.deepEqual(worker.inputValues, ["", ""]);
  assert.equal(worker.disconnectCalls, 1);
});
