import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";

const source = readFileSync(new URL("../secure-fill.js", import.meta.url), "utf8");
const manifest = JSON.parse(readFileSync(new URL("../manifest.json", import.meta.url), "utf8"));
const firefoxManifest = JSON.parse(readFileSync(new URL("../manifest.firefox.json", import.meta.url), "utf8"));
const serviceWorker = readFileSync(new URL("../service-worker.js", import.meta.url), "utf8");
const windowsInstaller = readFileSync(new URL("../../Install-BrowserNativeHost.ps1", import.meta.url), "utf8");
const linuxInstaller = readFileSync(new URL("../../install-browser-native-host.sh", import.meta.url), "utf8");
const syntheticPage = readFileSync(new URL("../../e2e/synthetic-login.html", import.meta.url), "utf8");

class FakeInput {
  constructor(type, options = {}) {
    this.type = type;
    this.disabled = options.disabled ?? false;
    this.readOnly = options.readOnly ?? false;
    this.autocomplete = options.autocomplete ?? "";
    this.form = options.form ?? null;
    this._value = "";
    this.events = [];
  }
  get value() { return this._value; }
  set value(value) { this._value = value; }
  getClientRects() { return this.hidden ? [] : [{}]; }
  dispatchEvent(event) { this.events.push(event.type); }
}

function createPage(inputs, origin = "https://example.com") {
  const context = {
    HTMLInputElement: FakeInput,
    document: { querySelectorAll: selector => selector === "input" ? inputs : [] },
    getComputedStyle: input => ({ display: input.hidden ? "none" : "block", visibility: "visible" }),
    Event: class { constructor(type) { this.type = type; } },
    TextDecoder,
    Uint8Array,
    atob,
    location: { origin }
  };
  vm.runInNewContext(source, context, { filename: "secure-fill.js" });
  return { api: context.SQLitePassSecureFill, context };
}

test("fills one visible username and password without submitting the form", () => {
  const form = { submit() { throw new Error("must not submit"); } };
  const user = Object.assign(new (createPage([]).context.HTMLInputElement)("text", { form }), { autocomplete: "username" });
  const password = new (createPage([]).context.HTMLInputElement)("password", { form });
  const { api } = createPage([user, password]);

  assert.equal(api.fillVisibleLoginFields("synthetic-user", "synthetic-password", "https://example.com"), "filled");
  assert.equal(user.value, "synthetic-user");
  assert.equal(password.value, "synthetic-password");
  assert.deepEqual(user.events, ["input", "change"]);
  assert.deepEqual(password.events, ["input", "change"]);
});

test("refuses ambiguous password fields without modifying inputs", () => {
  const { context } = createPage([]);
  const first = new context.HTMLInputElement("password");
  const second = new context.HTMLInputElement("password");
  const { api } = createPage([first, second]);
  assert.equal(api.fillVisibleLoginFields("u", "p", "https://example.com"), "password-field-ambiguous");
  assert.equal(first.value, "");
  assert.equal(second.value, "");
});

test("refuses multiple explicit username fields without modifying inputs", () => {
  const { context } = createPage([]);
  const first = new context.HTMLInputElement("text", { autocomplete: "username" });
  const second = new context.HTMLInputElement("email", { autocomplete: "username" });
  const password = new context.HTMLInputElement("password");
  const { api } = createPage([first, second, password]);
  assert.equal(api.fillVisibleLoginFields("u", "p", "https://example.com"), "username-field-ambiguous");
  assert.equal(first.value, "");
  assert.equal(second.value, "");
  assert.equal(password.value, "");
});

test("refuses a username field outside the password form", () => {
  const { context } = createPage([]);
  const user = new context.HTMLInputElement("text", { autocomplete: "username", form: {} });
  const password = new context.HTMLInputElement("password", { form: {} });
  const { api } = createPage([user, password]);
  assert.equal(api.fillVisibleLoginFields("u", "p", "https://example.com"), "username-field-ambiguous");
  assert.equal(user.value, "");
  assert.equal(password.value, "");
});

test("does not put a stored password into a new-password field", () => {
  const { context } = createPage([]);
  const user = new context.HTMLInputElement("text", { autocomplete: "username", form: {} });
  const password = new context.HTMLInputElement("password", { autocomplete: "new-password", form: user.form });
  const { api } = createPage([user, password]);
  assert.equal(api.fillVisibleLoginFields("u", "p", "https://example.com"), "new-password-field");
  assert.equal(user.value, "");
  assert.equal(password.value, "");
});

test("ignores hidden inputs and rejects an origin change before filling", () => {
  const { context } = createPage([]);
  const hiddenPassword = new context.HTMLInputElement("password");
  hiddenPassword.hidden = true;
  const visiblePassword = new context.HTMLInputElement("password");
  const page = createPage([hiddenPassword, visiblePassword]);
  page.context.location.origin = "https://changed.example";
  assert.equal(page.api.fillVisibleLoginFields("u", "p", "https://example.com"), "page-changed");
  assert.equal(hiddenPassword.value, "");
  assert.equal(visiblePassword.value, "");
});

test("decodes strict UTF-8 and rejects malformed bytes", () => {
  const { api } = createPage([]);
  assert.equal(api.decodeBase64Utf8(Buffer.from("utente €", "utf8").toString("base64")), "utente €");
  assert.throws(() => api.decodeBase64Utf8("/w=="));
});

test("Chromium and Firefox use compatible Manifest V3 background declarations", () => {
  const hash = createHash("sha256").update(Buffer.from(manifest.key, "base64")).digest().subarray(0, 16);
  const extensionId = [...hash].map(byte => String.fromCharCode(97 + (byte >> 4), 97 + (byte & 15))).join("");
  assert.equal(manifest.manifest_version, 3);
  assert.equal(extensionId, "ahopbmjjdohbgmkgicjllehiiklajlkg");
  assert.equal(manifest.background.service_worker, "service-worker.js");
  assert.equal(Object.hasOwn(manifest.background, "scripts"), false);
  assert.equal(firefoxManifest.manifest_version, 3);
  assert.deepEqual(firefoxManifest.background.scripts, ["secure-fill.js", "service-worker.js"]);
  assert.equal(Object.hasOwn(firefoxManifest.background, "service_worker"), false);
  assert.equal(firefoxManifest.browser_specific_settings.gecko.id, "sqlitepass-browser@sqlitepass.local");
  assert.equal(firefoxManifest.browser_specific_settings.gecko.strict_min_version, "121.0");
  assert.equal(manifest.minimum_chrome_version, "121");
  assert.deepEqual(manifest.permissions, ["activeTab", "scripting", "nativeMessaging"]);
  assert.equal(Object.hasOwn(manifest, "host_permissions"), false);
  assert.deepEqual(firefoxManifest.permissions, manifest.permissions);
  assert.equal(Object.hasOwn(firefoxManifest, "host_permissions"), false);
  assert.match(serviceWorker, /globalThis\.browser \?\? globalThis\.chrome/);
  assert.match(serviceWorker, /browserApi\.runtime\.getBrowserInfo/);
  assert.match(windowsInstaller, /Software\\Mozilla\\NativeMessagingHosts/);
  assert.match(windowsInstaller, /allowed_extensions/);
  assert.match(windowsInstaller, /\$hostName\.firefox\.json/);
  assert.match(windowsInstaller, /manifest\.firefox\.json/);
  assert.match(windowsInstaller, /chromiumExtensionInstall/);
  assert.match(windowsInstaller, /firefoxExtensionInstall/);
  assert.match(windowsInstaller, /Copy-BrowserExtensionPackage/);
  assert.match(windowsInstaller, /Firefox/);
  assert.match(linuxInstaller, /\.mozilla\/native-messaging-hosts/);
  assert.match(linuxInstaller, /allowed_extensions/);
  assert.match(linuxInstaller, /cat > "\$firefox_dir\/\$host_id\.json"/);
  assert.match(linuxInstaller, /manifest\.firefox\.json/);
  assert.match(linuxInstaller, /chromium_extension_install/);
  assert.match(linuxInstaller, /firefox_extension_install/);
});

function createWorkerContext(browserName, { browserNamespace = false } = {}) {
  const extensionId = browserName === "firefox"
    ? "sqlitepass-browser@sqlitepass.local"
    : "ahopbmjjdohbgmkgicjllehiiklajlkg";
  const nativeListeners = [];
  let onMessage;
  let authorization;
  let contextRequest;
  let disconnected = false;
  const tab = { id: 86, windowId: 5, active: true, url: "https://synthetic.example/login" };
  const port = {
    onMessage: { addListener: listener => nativeListeners.push(listener) },
    onDisconnect: { addListener() {} },
    postMessage(message) {
      if (message.type === "authorize") {
        authorization = message;
        queueMicrotask(() => nativeListeners.forEach(listener => listener({
          version: 1, type: "context-check", requestId: message.requestId
        })));
      } else if (message.type === "context") {
        contextRequest = message;
        queueMicrotask(() => nativeListeners.forEach(listener => listener({
          version: 1,
          type: "credentials",
          requestId: message.requestId,
          payload: {
            userName: Buffer.from("synthetic-user", "utf8").toString("base64"),
            password: Buffer.from("synthetic-password", "utf8").toString("base64")
          }
        })));
      }
    },
    disconnect() { disconnected = true; }
  };
  const api = {
    runtime: {
      id: extensionId,
      onMessage: { addListener: listener => { onMessage = listener; } },
      ...(browserName === "firefox" ? { getBrowserInfo: async () => ({ name: "Firefox" }) } : {}),
      connectNative: name => {
        assert.equal(name, "org.sqlitepass.browser");
        return port;
      }
    },
    tabs: {
      query: async () => [tab],
      get: async tabId => tabId === tab.id ? tab : null
    },
    scripting: {
      executeScript: async details => {
        assert.equal(details.target.tabId, tab.id);
        assert.equal(details.target.frameIds[0], 0);
        assert.deepEqual(Array.from(details.args), ["synthetic-user", "synthetic-password", "https://synthetic.example"]);
        assert.equal(typeof details.func, "function");
        return [{ result: "filled" }];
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
    ...(browserName === "firefox" || browserNamespace ? { browser: api } : {}),
    ...(browserName === "firefox" ? {} : { chrome: api })
  };
  if (browserName === "chromium") {
    context.importScripts = path => {
      assert.equal(path, "secure-fill.js");
      vm.runInNewContext(source, context, { filename: path });
    };
  } else {
    vm.runInNewContext(source, context, { filename: "secure-fill.js" });
  }
  vm.runInNewContext(serviceWorker, context, { filename: "service-worker.js" });
  return {
    async fill() {
      const result = await new Promise((resolve, reject) => {
        try {
          assert.equal(onMessage({ type: "sqlitepass-fill-current-tab" }, {}, resolve), true);
        } catch (error) { reject(error); }
      });
      return result;
    },
    get authorization() { return authorization; },
    get contextRequest() { return contextRequest; },
    get disconnected() { return disconnected; }
  };
}

for (const browserName of ["chromium", "firefox"]) {
  test(`${browserName} worker completes the confirmed two-step synthetic fill`, async () => {
    const worker = createWorkerContext(browserName);
    const result = await worker.fill();
    assert.equal(result.ok, true);
    assert.equal(result.code, "filled-review-and-submit-manually");
    assert.equal(worker.authorization.payload.browser, browserName);
    assert.equal(worker.authorization.payload.extensionId, browserName === "firefox"
      ? "sqlitepass-browser@sqlitepass.local"
      : "ahopbmjjdohbgmkgicjllehiiklajlkg");
    assert.equal(worker.contextRequest.payload.pageUrl, "https://synthetic.example/login");
    assert.equal(worker.disconnected, true);
  });
}

test("Chrome with both browser and chrome namespaces identifies as Chromium", async () => {
  const worker = createWorkerContext("chromium", { browserNamespace: true });
  const result = await worker.fill();
  assert.equal(result.ok, true);
  assert.equal(worker.authorization.payload.browser, "chromium");
  assert.equal(worker.authorization.payload.extensionId, "ahopbmjjdohbgmkgicjllehiiklajlkg");
});

test("installed-browser fixture has one synthetic form and blocks submission", () => {
  assert.match(syntheticPage, /<form id="synthetic-login">/);
  assert.match(syntheticPage, /name="username" type="text" autocomplete="username"/);
  assert.match(syntheticPage, /name="password" type="password" autocomplete="current-password"/);
  assert.match(syntheticPage, /event\.preventDefault\(\)/);
  assert.match(syntheticPage, /submitAttempts/);
  assert.doesNotMatch(syntheticPage, /<form[^>]+\baction=/i);
  assert.doesNotMatch(syntheticPage, /fetch\(|XMLHttpRequest|navigator\.sendBeacon/);
});
