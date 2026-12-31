if (typeof importScripts === "function" && !globalThis.SQLitePassSecureFill)
  importScripts("secure-fill.js");

const HOST_NAME = "org.sqlitepass.browser";
const PROTOCOL_VERSION = 1;
const browserApi = globalThis.browser ?? globalThis.chrome;

browserApi.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if (message?.type !== "sqlitepass-fill-current-tab") return false;
  fillCurrentTab().then(sendResponse, error => sendResponse({
    ok: false,
    code: error?.code === "page-changed" ? "page-changed" : "unavailable"
  }));
  return true;
});

async function fillCurrentTab() {
  let port = null;
  let credentialResponse = null;
  let userName = "";
  let password = "";

  try {
    const [tab] = await browserApi.tabs.query({ active: true, lastFocusedWindow: true });
    if (!isUsableTab(tab)) return { ok: false, code: "unsupported-page" };

    const expectedContext = Object.freeze({
      id: tab.id,
      windowId: tab.windowId,
      url: tab.url,
      origin: new URL(tab.url).origin
    });
    const requestId = crypto.randomUUID();
    const browserInfo = typeof browserApi.runtime.getBrowserInfo === "function"
      ? await browserApi.runtime.getBrowserInfo()
      : null;
    const browser = browserInfo?.name?.toLowerCase() === "firefox" ? "firefox" : "chromium";

    // Firefox browser identity lookup is asynchronous. Establish the native
    // channel first, then bind the authorization to the active tab immediately
    // before sending the authorization request.
    port = browserApi.runtime.connectNative(HOST_NAME);
    await requireSameActiveContext(expectedContext);

    const response = await new Promise((resolve, reject) => {
      let contextRequested = false;
      let settled = false;
      const finish = (callback, value) => {
        if (settled) return;
        settled = true;
        callback(value);
      };
      const fail = error => finish(reject, error);

      port.onMessage.addListener(messageFromHost => {
        void handleHostMessage(messageFromHost).catch(fail);
      });
      port.onDisconnect.addListener(() => fail(new Error("Native host disconnected.")));

      async function handleHostMessage(messageFromHost) {
        if (settled) {
          clearCredentialPayload(messageFromHost);
          return;
        }
        if (messageFromHost?.version !== PROTOCOL_VERSION || messageFromHost.requestId !== requestId) {
          clearCredentialPayload(messageFromHost);
          throw new Error("Protocol mismatch.");
        }

        if (messageFromHost.type === "context-check") {
          if (contextRequested) throw new Error("Duplicate context check.");
          contextRequested = true;
          const current = await requireSameActiveContext(expectedContext);
          port.postMessage({ version: PROTOCOL_VERSION, type: "context", requestId,
            payload: { tabId: current.id, pageUrl: current.url } });
          return;
        }

        if (messageFromHost.type === "credentials" && !contextRequested) {
          clearCredentialPayload(messageFromHost);
          throw new Error("Credentials arrived before the active-page context check.");
        }

        finish(resolve, messageFromHost);
      }

      port.postMessage({ version: PROTOCOL_VERSION, type: "authorize", requestId,
        payload: { tabId: expectedContext.id, pageUrl: expectedContext.url,
          browser, extensionId: browserApi.runtime.id } });
    });

    credentialResponse = response;
    if (response.type === "denied") return { ok: false, code: "not-authorized" };
    if (response.type !== "credentials" || typeof response.payload?.userName !== "string" ||
        typeof response.payload?.password !== "string")
      return { ok: false, code: "invalid-response" };

    // Reject a switch that occurs while the desktop is waiting for confirmation
    // before decoding any credentials in the extension worker.
    await requireSameActiveContext(expectedContext);
    userName = SQLitePassSecureFill.decodeBase64Utf8(response.payload.userName);
    password = SQLitePassSecureFill.decodeBase64Utf8(response.payload.password);

    // Decoding yields between browser API calls. Verify again at the last
    // asynchronous boundary before asking the browser to compile the page script.
    await requireSameActiveContext(expectedContext);
    const results = await browserApi.scripting.executeScript({
      target: { tabId: expectedContext.id, frameIds: [0] },
      func: SQLitePassSecureFill.fillVisibleLoginFields,
      args: [userName, password, expectedContext.origin]
    });
    const outcome = results?.[0]?.result;
    if (outcome !== "filled") return { ok: false, code: outcome || "field-ambiguous" };
    return { ok: true, code: "filled-review-and-submit-manually" };
  } catch (error) {
    return { ok: false, code: error?.code === "page-changed" ? "page-changed" : "unavailable" };
  } finally {
    userName = "";
    password = "";
    clearCredentialPayload(credentialResponse);
    try { port?.disconnect(); } catch { }
  }
}

function clearCredentialPayload(message) {
  if (!message?.payload || typeof message.payload !== "object") return;
  if (typeof message.payload.userName === "string") message.payload.userName = "";
  if (typeof message.payload.password === "string") message.payload.password = "";
}

async function requireSameActiveContext(expected) {
  const activeTabs = await browserApi.tabs.query({ active: true, lastFocusedWindow: true });
  const current = activeTabs?.[0];
  const original = await browserApi.tabs.get(expected.id);
  if (!isUsableTab(current) || current.id !== expected.id ||
      current.windowId !== expected.windowId || current.url !== expected.url ||
      !isUsableTab(original) || original.id !== expected.id ||
      original.windowId !== expected.windowId || original.url !== expected.url ||
      new URL(current.url).origin !== expected.origin) {
    const error = new Error("The active browser context changed.");
    error.code = "page-changed";
    throw error;
  }
  return current;
}

function isUsableTab(tab) {
  return Number.isInteger(tab?.id) && tab.active === true &&
    typeof tab.url === "string" && isHttpUrl(tab.url);
}

function isHttpUrl(value) {
  try { const url = new URL(value); return url.protocol === "http:" || url.protocol === "https:"; }
  catch { return false; }
}
