(function (root) {
  "use strict";

  function decodeBase64Utf8(value) {
    if (typeof value !== "string" || value.length > 262144) throw new Error("Credential payload is invalid.");
    const binary = atob(value);
    const bytes = Uint8Array.from(binary, character => character.charCodeAt(0));
    try { return new TextDecoder("utf-8", { fatal: true }).decode(bytes); }
    finally { bytes.fill(0); }
  }

  function fillVisibleLoginFields(userName, password, expectedOrigin) {
    if (typeof expectedOrigin !== "string" || globalThis.location?.origin !== expectedOrigin) return "page-changed";
    const visible = element => {
      if (!(element instanceof HTMLInputElement) || element.disabled || element.readOnly || element.type === "hidden") return false;
      const style = getComputedStyle(element);
      return style.display !== "none" && style.visibility !== "hidden" && element.getClientRects().length > 0;
    };
    const inputs = Array.from(document.querySelectorAll("input")).filter(visible);
    const passwords = inputs.filter(element => element.type.toLowerCase() === "password");
    if (passwords.length !== 1) return "password-field-ambiguous";

    const passwordInput = passwords[0];
    const passwordAutocomplete = (passwordInput.autocomplete || "").toLowerCase().split(/\s+/);
    if (passwordAutocomplete.includes("new-password")) return "new-password-field";
    const eligibleUserNames = inputs.filter(element =>
      element !== passwordInput && ["text", "email", "tel"].includes(element.type.toLowerCase()));
    const sameForm = passwordInput.form
      ? eligibleUserNames.filter(element => element.form === passwordInput.form)
      : [];
    if (!passwordInput.form && eligibleUserNames.length > 0) return "username-field-ambiguous";
    const explicit = sameForm.filter(element =>
      (element.autocomplete || "").toLowerCase().split(/\s+/).includes("username"));
    let userNameInput = null;
    if (explicit.length > 1) return "username-field-ambiguous";
    if (explicit.length === 1) userNameInput = explicit[0];
    else {
      if (sameForm.length > 1) return "username-field-ambiguous";
      if (sameForm.length === 1) userNameInput = sameForm[0];
    }

    if (passwordInput.form && eligibleUserNames.length > 0 && sameForm.length === 0)
      return "username-field-ambiguous";
    if (globalThis.location?.origin !== expectedOrigin) return "page-changed";
    const setValue = (element, value) => {
      const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value").set;
      setter.call(element, value);
      element.dispatchEvent(new Event("input", { bubbles: true, composed: true }));
      element.dispatchEvent(new Event("change", { bubbles: true }));
    };
    if (userNameInput && userName.length > 0) setValue(userNameInput, userName);
    if (globalThis.location?.origin !== expectedOrigin) return "page-changed";
    setValue(passwordInput, password);
    return "filled";
  }

  root.SQLitePassSecureFill = Object.freeze({ decodeBase64Utf8, fillVisibleLoginFields });
})(globalThis);
