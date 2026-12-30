# Trigger automation

SQLitePass offers one bounded, local trigger flow in both desktop clients. The event, condition and action are allow-listed.

| Type | Supported value | Data used |
| --- | --- | --- |
| Event | Authenticated vault opened | Vault identity, local file scope and in-process session identity |
| Condition | Active entry count is at least a user-entered threshold | Authenticated aggregate count from the Core read API |
| Action | Show a generic local notice | No vault name, path, entry field or secret |

Rules and audit records are saved in the local application settings. A rule is bound to the VaultId and a path-derived local scope, so another copy of the same vault at another path does not inherit it. Rules are not part of SQLite Format 2 and are not imported, exported or copied with the vault. New rules are disabled until the user explicitly enables them.

The Tools menu in WPF and Avalonia provides creation, threshold editing, enable/disable, deletion, condition preview and recent audit review. Preview performs an authenticated aggregate read and does not dispatch the action or write an audit event. The notification is the same generic status text in both clients.

## Runtime limits

- At most 16 rules per local vault scope and 512 rules in the local settings store.
- At most 256 recent audit records are retained across local scopes.
- The authenticated count operation has a two-second deadline. Dispatch gates are scoped to the local path identity and VaultId, so two copies of the same VaultId in distinct local scopes can dispatch independently. There is no trigger queue within one scope. A repeated event is deduplicated only after that event acquires its scope gate, so a busy result does not consume a later retry.
- Only VaultOpened, ActiveEntryCountAtLeast and ShowGenericNotice are accepted. Unknown enum values or malformed rules fail closed.
- The action does not invoke a shell or process, access a network, open a document, use the clipboard or Auto-Type, or interpolate any record data.
- The session, file identity and enabled rule are checked again before the action. Locking or replacing the vault cancels the pending count and prevents a stale session from showing the notice.

## Audit and failure behavior

The audit shows an opaque record identifier, opaque rule identifier, UTC time and a localized outcome. It stores no path, title, URL, payload, field values or exception text. The local settings file is outside the encrypted vault and follows the operating system account's local access controls.

An audit record is written as ActionPending before the notice. If that required write fails, the action is not run. After the action, the record is changed to its final outcome. If that final write fails, the UI reports that the notice may have been shown and the audit remains pending if the earlier write is still present. Count errors, timeout, cancellation, rule changes, disabled or malformed rules, false conditions and action failures have distinct audit outcomes. The bounded retention may remove the oldest record.

## Verification

VaultTriggerAutomationTests covers local scope, disabled-by-default rules, authenticated count, true and false conditions, preview, malformed and disabled rules, duplicate events, concurrent copies sharing a VaultId, isolation when one session locks during another dispatch, timeout, audit failure, action failure and persistence across a new settings-store instance. AvaloniaTriggerRulesWindowTests checks accessible names and explicit create/edit/enable actions. The WPF UI verifier checks accessible names, invalid threshold rejection, create/update/toggle/preview/delete, persistence after settings reopen and audit retention after rule deletion. The full Debug and Release suite count is recorded in scripts/Verify-ReleaseArtifacts.ps1 and the Phase 5 plan.

This feature does not alter SQLite Format 2, the vault schema, KDBX/XML boundaries, merge history or WebDAV behavior.

The [independent review of #277](audit/KEEPASS_PHASE_5_REVIEW.md) verified one notification and one audit record per local scope for concurrent copies sharing a VaultId. Repeating the second event did not add another notification or record.
