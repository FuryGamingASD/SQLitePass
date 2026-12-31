const button = document.getElementById("fill");
const status = document.getElementById("status");
const browserApi = globalThis.browser ?? globalThis.chrome;

button.addEventListener("click", async () => {
  button.disabled = true;
  status.textContent = "Waiting for SQLitePass confirmation…";
  try {
    const result = await browserApi.runtime.sendMessage({ type: "sqlitepass-fill-current-tab" });
    if (result?.ok) status.textContent = "Fields filled. Review them and submit the form yourself.";
    else status.textContent = result?.code === "unsupported-page"
      ? "Use this on an HTTP or HTTPS page."
      : result?.code === "page-changed"
        ? "The page changed. No fields were filled."
        : result?.code === "new-password-field"
          ? "This page has a new-password field. SQLitePass will not fill a stored password there."
        : result?.code === "password-field-ambiguous" || result?.code === "username-field-ambiguous"
          ? "The form fields are ambiguous. No fields were filled."
          : "SQLitePass did not authorize this request or the native host is unavailable.";
  } catch {
    status.textContent = "The browser fill request failed. No form was submitted.";
  } finally { button.disabled = false; }
});
