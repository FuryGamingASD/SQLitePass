import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import test from "node:test";
import vm from "node:vm";

const source = readFileSync(new URL("../secure-fill.js", import.meta.url), "utf8");
const manifest = JSON.parse(readFileSync(new URL("../manifest.json", import.meta.url), "utf8"));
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

test("manifest keeps a deterministic Chromium ID and only temporary page access", () => {
  const hash = createHash("sha256").update(Buffer.from(manifest.key, "base64")).digest().subarray(0, 16);
  const extensionId = [...hash].map(byte => String.fromCharCode(97 + (byte >> 4), 97 + (byte & 15))).join("");
  assert.equal(manifest.manifest_version, 3);
  assert.equal(extensionId, "ahopbmjjdohbgmkgicjllehiiklajlkg");
  assert.deepEqual(manifest.permissions, ["activeTab", "scripting", "nativeMessaging"]);
  assert.equal(Object.hasOwn(manifest, "host_permissions"), false);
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
