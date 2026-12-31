if (typeof importScripts === "function" && !globalThis.SQLitePassSecureFill)
  importScripts("secure-fill.js");

const HOST_NAME = "org.sqlitepass.browser";
const PROTOCOL_VERSION = 1;
const browserApi = globalThis.browser ?? globalThis.chrome;

browserApi.runtime.onMessage.addListener((message, _sender, sendResponse) => {
  if (message?.type !== "sqlitepass-fill-current-tab") return false;
  fillCurrentTab().then(sendResponse, () => sendResponse({ ok: false, code: "unavailable" }));
  return true;
});

async function fillCurrentTab() {
  const [tab] = await browserApi.tabs.query({ active: true, lastFocusedWindow: true });
  if (!tab || !Number.isInteger(tab.id) || !tab.url || !isHttpUrl(tab.url))
    return { ok: false, code: "unsupported-page" };

  const requestId = crypto.randomUUID();
  const initialOrigin = new URL(tab.url).origin;
  const browserInfo = typeof browserApi.runtime.getBrowserInfo === "function"
    ? await browserApi.runtime.getBrowserInfo()
    : null;
  const browser = browserInfo?.name?.toLowerCase() === "firefox" ? "firefox" : "chromium";
  const port = browserApi.runtime.connectNative(HOST_NAME);
  let credentialResponse = null;
  let userName = "";
  let password = "";
  try {
    const response = await new Promise((resolve, reject) => {
      let contextRequested = false;
      port.onMessage.addListener(async messageFromHost => {
        if (messageFromHost?.version !== PROTOCOL_VERSION || messageFromHost.requestId !== requestId) {
          reject(new Error("Protocol mismatch."));
          return;
        }
        if (messageFromHost.type === "context-check" && !contextRequested) {
          contextRequested = true;
          const current = await readTab(tab.id);
          const currentUrl = current && isHttpUrl(current.url) ? current.url : "https://invalid.invalid/";
          port.postMessage({ version: PROTOCOL_VERSION, type: "context", requestId,
            payload: { tabId: current?.id ?? tab.id, pageUrl: currentUrl } });
          return;
        }
        resolve(messageFromHost);
      });
      port.onDisconnect.addListener(() => reject(new Error("Native host disconnected.")));
      port.postMessage({ version: PROTOCOL_VERSION, type: "authorize", requestId,
        payload: { tabId: tab.id, pageUrl: tab.url,
          browser, extensionId: browserApi.runtime.id } });
    });

    if (response.type === "denied") return { ok: false, code: "not-authorized" };
    if (response.type !== "credentials" || typeof response.payload?.userName !== "string" ||
        typeof response.payload?.password !== "string") return { ok: false, code: "invalid-response" };
    credentialResponse = response;

    const current = await readTab(tab.id);
    if (!current || !isHttpUrl(current.url) || new URL(current.url).origin !== initialOrigin)
      return { ok: false, code: "page-changed" };

    userName = SQLitePassSecureFill.decodeBase64Utf8(response.payload.userName);
    password = SQLitePassSecureFill.decodeBase64Utf8(response.payload.password);
    const results = await browserApi.scripting.executeScript({
      target: { tabId: tab.id, frameIds: [0] },
      func: SQLitePassSecureFill.fillVisibleLoginFields,
      args: [userName, password, initialOrigin]
    });
    const outcome = results?.[0]?.result;
    if (outcome !== "filled") return { ok: false, code: outcome || "field-ambiguous" };
    return { ok: true, code: "filled-review-and-submit-manually" };
  } finally {
    userName = "";
    password = "";
    if (credentialResponse?.payload) {
      credentialResponse.payload.userName = "";
      credentialResponse.payload.password = "";
    }
    port.disconnect();
  }
}

async function readTab(tabId) {
  try { return await browserApi.tabs.get(tabId); }
  catch { return null; }
}

function isHttpUrl(value) {
  try { const url = new URL(value); return url.protocol === "http:" || url.protocol === "https:"; }
  catch { return false; }
}
