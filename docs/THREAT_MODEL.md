# Threat Model

## Purpose

This document describes the threat model used by SQLitePass.

The goal of a threat model is to clearly define:

- What SQLitePass attempts to protect.
- Which threats are mitigated.
- Which threats are partially mitigated.
- Which threats are explicitly out of scope.

A threat model is not a guarantee of security.

It defines the security assumptions under which the application is expected to operate.

---

# Security Objectives

SQLitePass is designed to protect:

1. Vault Confidentiality
2. Credential Integrity
3. Vault Availability
4. Recovery Capability

The architecture prioritizes preventing silent credential loss while maintaining strong confidentiality protections.

---

# Protected Assets

The following assets are considered security-sensitive.

## Credentials

Including:

- Usernames
- Passwords
- API Keys
- Recovery Codes
- SSH Credentials
- VPN Credentials
- Service Accounts

---

## Protected Fields

Including:

- Notes
- Custom Fields
- Auto-Type Data
- Historical Revisions

---

## Attachments

Including:

- Configuration Files
- Certificates
- License Files
- Documents
- Secure Notes

---

## Cryptographic Material

Including:

- Master Password
- Key File
- Derived Encryption Key
- Authentication Data

---

## Backup Data

Including:

- Active Vault
- Backup Vaults
- Recovery Snapshots
- Migration Snapshots

---

# Architectural Assumptions

SQLitePass assumes:

✅ The user controls the endpoint.

✅ The user controls vault storage.

✅ The user controls available backups.

✅ The user can maintain password secrecy.

✅ The operating system functions correctly.

SQLitePass does not assume:

❌ Network connectivity.

❌ Cloud services.

❌ Server-side trust.

❌ Vendor-hosted infrastructure.

---

# Attacker Models

## A1 – Opportunistic File Thief

### Capabilities

The attacker can obtain:

- Vault file
- Backup files
- Archived vault copies

The attacker cannot obtain:

- Master Password
- Key File

### Examples

- Lost USB stick
- Stolen laptop drive
- Backup theft
- Cloud storage compromise

---

### Security Goal

Prevent vault decryption.

---

### Mitigations

- Argon2id key derivation
- AES-256-GCM encryption
- Authentication canary validation

---

### Residual Risk

Depends primarily on:

- Password strength
- Key-file usage

---

# A2 – Database Tamperer

### Capabilities

The attacker can modify:

- SQLite files
- Metadata
- Records
- Revisions

The attacker cannot derive encryption keys.

---

### Examples

- Local file corruption
- Malicious database editing
- Recovery manipulation attempts

---

### Security Goal

Detect unauthorized modification.

---

### Mitigations

- AES-GCM authentication
- Additional Authenticated Data (AAD)
- Manifest validation
- Record verification
- Metadata verification

---

### Expected Outcome

Vault opening fails.

---

# A3 – Accidental Corruption

### Capabilities

No malicious intent.

Examples include:

- Power loss
- Disk failure
- Operating-system crashes
- Filesystem corruption
- Application termination

---

### Security Goal

Preserve recoverability.

---

### Mitigations

- SQLite WAL
- Synchronous commits
- Automatic backups
- Backup validation
- Recovery validation
- Backup rotation

---

### Expected Outcome

Recovery remains possible.

---

# A4 – Casual Workstation Observer

### Capabilities

The attacker can view the screen while the user is present.

Examples:

- Shoulder surfing
- Shared office environment
- Remote screen sharing

---

### Security Goal

Reduce accidental exposure.

---

### Mitigations

- Password masking
- Timed reveal controls
- Auto lock
- Screen capture protection

---

### Residual Risk

Screen observation remains possible.

---

# A5 – Clipboard Observer

### Capabilities

The attacker can access clipboard contents.

Examples:

- Shared workstation
- User error
- Clipboard history
- Cloud clipboard synchronization

---

### Security Goal

Reduce clipboard persistence.

---

### Mitigations

- Timed clipboard clearing
- Clipboard ownership tracking
- Clipboard history exclusion
- Cloud clipboard exclusion
- On Linux X11, reject copies when a clipboard-manager selection owner or the detected Xfce Clipman D-Bus service is active

---

### Residual Risk

Clipboard data remains exposed while present. SQLitePass blocks copies whenever Windows clipboard roaming is enabled. On build 26300 it also blocks while Windows reports Clipboard History enabled or cannot confirm its state; if both history and roaming are disabled, SQLitePass requests per-item exclusions and permits copying. The API's roaming state alone was insufficient in paired-device testing, so the two settings are checked independently. On Linux X11, third-party manager detection covers the standard manager selection and Xfce Clipman; a configured session bus that cannot be queried also blocks copying. An unknown manager or one that starts after the check may still retain a copy.

---

# A6 – Auto-Type Interference

### Capabilities

The attacker attempts to capture credentials during Auto-Type by manipulating window focus or destination windows.

Examples:

- Focus hijacking
- Fake login windows
- Application switching

---

### Security Goal

Prevent accidental credential delivery.

---

### Mitigations

- Explicit target selection
- Confirmation dialog
- Process verification
- Window-title verification
- Foreground, process and title checks before and after injected events

---

### Residual Risk

Windows `SendInput` uses a global keyboard stream and the target can change between a check and an event. This remains a P1 risk. Linux Auto-Type uses the shared X11 display and requires a trusted local session. SQLitePass cancels on detected focus changes, session lock and vault minimization. The user must confirm the destination. Process identity and window title provide context for this decision. [Platform behavior](CROSS_PLATFORM.md#auto-type-in-the-shared-app) · [KeePass Auto-Type](https://keepass.info/help/base/autotype.html)

### Browser form filling (partial)

Direct fill is a separate, partial feature for the primary Avalonia desktop app and Chrome/Edge. The user invokes the extension popup, SQLitePass displays the exact HTTP(S) origin and matching entries, and a second local confirmation is required. The app binds a one-use request to the selected entry revision and rechecks the same tab/origin before reading credentials in an authenticated storage transaction. Templates and recycled groups are excluded. The extension fills a single unambiguous visible main-frame login form and does not submit it. See [Browser form filling](BROWSER_FORM_FILL.md) and the [origin contract](BROWSER_ORIGIN_CONTRACT.md).

The extension uses temporary `activeTab`, `scripting` and `nativeMessaging` permissions. The local host and app pipe use bounded frames and the pipe is restricted to the current OS user. These controls do not authenticate one process from another within the same OS user. The static extension ID and browser-supplied host argument are identifiers, not cryptographic proof against a local process or a recreated unpacked extension. A user who confirms an unexpected request can disclose the chosen credentials. The approved page can read credentials after they are filled, and browser JavaScript strings cannot be reliably zeroed.

Real Chrome/Edge interoperability and host installation/upgrade behavior, the legacy WPF client, Firefox/Safari and browser-store distribution remain open. No automatic submit, remote listener, credential logging or persistent extension storage is implemented. Do not treat automated protocol/DOM tests as evidence of real-browser interoperability. See [Chrome `activeTab`](https://developer.chrome.com/docs/extensions/develop/concepts/activeTab), [Chrome native messaging](https://developer.chrome.com/docs/extensions/develop/concepts/native-messaging) and [scripting API](https://developer.chrome.com/docs/extensions/reference/api/scripting).

## Phase 5 extension API

The v1 extension API is a separate, local, read-only contract. The Avalonia desktop flow asks the user to select a package, shows its SHA-256 digest and launches the exact staged copy. Registration and consent last only for that launch. The package digest is checked before and after staging, then checked against the selected identity immediately before launch. A process ID, executable name, manifest field or protocol claim is never treated as identity. SHA-256 identifies the selected bytes and does not authenticate a publisher. Users must independently trust the package source. This check does not defend against an attacker who already controls the same OS account and can inspect or replace per-user application data.

The client communicates over bounded, versioned standard-input and standard-output frames inherited for that launch. SQLitePass does not listen for arbitrary extension clients. Only the launched process receives the protocol handles. Host authorization and authenticated storage reads remain inside Core. The v1 example can request protocol information or a generic aggregate entry count. It receives no entry IDs, titles, URLs, custom fields, credentials, OTP values, database handles, keys or vault paths. Local consent is required for each operation and bound to the exact package digest, open vault session and operation. It expires promptly. Cancellation, lock, close, session replacement, credential change, physical-file replacement and application shutdown prevent a pending result from being returned. Unsupported versions, operations and permissions are denied by default.

The Windows backend uses an AppContainer without network capabilities, an explicit inherited-handle allowlist and a job object limited to one process with kill-on-close. The Linux backend uses Bubblewrap with private user, mount, PID, IPC, UTS and network namespaces, a read-only runtime and client view, a bounded private temporary filesystem and no home or vault mount. The Linux PID namespace hides host processes, while a client may still create a child inside its isolated namespace. The launcher fails closed if the operating system, AppContainer setup, Bubblewrap executable or namespace policy cannot enforce the required restrictions. An ordinary unsandboxed process is not a supported fallback. The sample is synthetic and does not provide KeePass plugin compatibility.

Windows local integration evidence verifies denial of a synthetic vault marker, host environment marker, parent-process access and loopback access, plus identity-change rejection and cleanup after a crash. Linux Bubblewrap evidence is separate and passed in CI run [52541656874](https://github.com/FuryGamingASD/SQLitePass/actions/runs/52541656874). The Ubuntu 24.04 job installs and loads the packaged `bwrap-userns-restrict` AppArmor profile for Bubblewrap while retaining the host-wide unprivileged user-namespace restriction. Neither platform claim implies a physical KeePass plugin audit. This boundary does not defend against a compromised desktop process, kernel, administrator/root or another process with the same user's ability to debug and inject into the desktop or modify its per-user installation. User consent can disclose the approved aggregate to the selected client. The browser broker and browser credential filling keep their existing separate contracts and permissions.

---

# A7 – Malicious Local User

### Capabilities

The attacker has local account access but does not possess vault credentials.

Examples:

- Shared workstation
- Unauthorized user profile access

---

### Security Goal

Prevent vault access.

---

### Mitigations

- Encryption
- Authentication validation
- Key-file support

---

### Residual Risk

Depends on password quality and endpoint configuration.

---

# A8 – Backup Theft

### Capabilities

The attacker obtains:

- Current backups
- Historical backups
- Archived recovery copies

---

### Security Goal

Prevent credential exposure.

---

### Mitigations

- Encrypted backup contents
- Authentication validation
- Same cryptographic protections as active vaults

---

### Residual Risk

Older backups may contain older formats or policies.

---

# A9 – Insider Administrator

### Capabilities

The attacker possesses:

- Administrative permissions
- Process access
- Debugging capability
- Memory inspection tools

Examples:

- Local Administrator
- Domain Administrator
- Incident responder
- Malware running as administrator

---

### Security Goal

Reduce exposure where practical.

---

### Mitigations

- Session locking
- Key disposal
- Secret cleanup
- Clipboard cleanup

---

### Residual Risk

HIGH

Administrative compromise is considered outside the application's primary protection boundary.

---

# A10 – Malware

### Capabilities

The attacker can execute code locally.

Examples:

- Trojan
- Infostealer
- RAT
- Banking malware

---

### Security Goal

Reduce accidental exposure.

---

### Mitigations

Limited.

SQLitePass assumes endpoint trust.

---

### Residual Risk

HIGH

Malware can potentially observe:

- Keystrokes
- Clipboard contents
- Screen contents
- Memory contents

depending on privileges.

---

# A11 – Kernel-Level Adversary

### Capabilities

The attacker controls:

- Kernel drivers
- Hypervisor access
- Advanced monitoring

---

### Examples

- Rootkits
- Malicious signed drivers
- Forensic acquisition

---

### Security Goal

None.

---

### Status

Out of Scope.

SQLitePass cannot reasonably defend against a compromised operating-system kernel.

---

# A12 – Physical Observation

### Capabilities

The attacker can physically observe the user.

Examples:

- Cameras
- Shoulder surfing
- Screen photography

---

### Security Goal

Reduce visible exposure.

---

### Mitigations

- Password masking
- Timed reveals
- Locking controls

---

### Residual Risk

Physical observation remains possible.

---

# Availability Threats

SQLitePass treats availability as a security concern.

---

## Threat: Accidental Deletion

Mitigations:

- Recycle Bin
- Backup Rotation
- Recovery Snapshots

---

## Threat: Failed Migration

Mitigations:

- Pre-v2 snapshots
- Validation before migration

---

## Threat: Failed Rekey

Mitigations:

- Pre-rekey snapshots
- Recovery preservation

---

## Threat: Database Corruption

Mitigations:

- WAL
- Integrity verification
- Validated backups

---

# Trust Boundaries

## Inside Trust Boundary

Components trusted by SQLitePass:

- Local application process
- Authenticated vault session
- Operating-system cryptographic providers
- SQLite storage engine

---

## Outside Trust Boundary

Components not trusted:

- Other processes
- Browsers
- Extensions
- Cloud services
- Removable storage
- Network services

The [Phase 5 plan](audit/KEEPASS_PHASE_5_PLAN.md) keeps extension clients, automation inputs and CLI callers outside the trust boundary. The first extension client is launched from the Avalonia UI only after package selection and local confirmation. It has no standing permission, no persisted installation registration and no access to the vault file. Each operation has an explicit local consent step and returns only its bounded, non-secret result. A matching vault identifier or an open desktop window grants no extension authority. After a valid acknowledgement the host enforces the five-second process deadline on Windows with cancellable waits; timeout cleanup closes the kill-on-close Job Object and staged package directory.

The Phase 5.2 trigger is a fixed local automation path in WPF and Avalonia. Rules start disabled and are stored with redacted audit data in local application settings, scoped by both the vault identity and a path-derived local identifier. Dispatch gates use that same scope and VaultId, so concurrent copies cannot consume one another's open events. A session is deduplicated only after acquiring its gate. The only event is a successfully authenticated vault open; the only condition is an authenticated aggregate active-entry count; the only action is a generic status notice. No record payload, path, title, URL or secret is passed to the action. The service rechecks the rule and session before dispatch, has no queue within one scope and uses a bounded count deadline. Lock or file replacement cancels pending work for that session without cancelling another scope. A required audit write must succeed before the notice, otherwise the action is denied. A failed final audit update can leave a visible pending record. These settings are outside Format 2 and are not copied with a vault.

The Phase 5.3 CLI is a separate process and opens a newly selected local SQLitePass vault after explicit authentication and the administrative machine-policy check. A present invalid or unreadable policy denies the operation before credential or vault access; help and version do not open a vault. It does not attach to desktop sessions or consult extension consent. Its only vault operation returns an authenticated aggregate count. Passwords are read without terminal echo or from an opted-in redirected stdin pipe, never from arguments or environment variables. Windows and Linux poll redirected pipes so a configured deadline also covers an idle credential read. Error output is redacted, operation time is bounded, temporary credential buffers are cleared, and a physical-file lease prevents opening a vault already held elsewhere. The self-contained package remains separate from desktop installers. Same-account processes may still inspect or interfere with same-user data and pipes, so this boundary does not defend against compromise of the user's OS account. See [CLI automation](CLI_AUTOMATION.md).

---

# A13 – Update Feed Tampering

### Capabilities

The attacker can replace an update feed and its package on the configured release host, for example after compromise of the repository or release-upload credentials. This does not assume ordinary HTTPS transport interception.

### Security Goal

Ensure that an update package was authorized by the SQLitePass publisher independently of the host that serves it.

### Current Checks

The Avalonia updater verifies a detached RSA/SHA-256 signature against a public key pinned in the client. The signed manifest binds the package identity, channel, version, source commit, filename, byte length and SHA-256 digest. The client verifies downloaded packages and cached packages before Velopack can extract or apply them, uses fixed HTTPS GitHub release URLs, rejects redirects outside approved hosts, disables delta packages and requires user confirmation. A release with a missing or mismatched signing key fails closed. Synthetic tests cover package tampering, invalid signatures, cache substitution and replay/rollback behavior.

### Residual Risk

The signature prevents a party with release-feed or asset-upload access from substituting an unsigned update for a client with an installed pin. The private key stays with the signing operator outside GitHub. The operator must independently verify the source and candidate before signing. An administrator who controls the repository or builds can still submit misleading provenance or tamper with an initial download, so the first manual installation requires independently verified hashes and a pin. The offline-signed latest-release checkpoint limits replay to its validity period of up to 30 days. GitHub can withhold the latest checkpoint or replay an older one while it is valid. [Signing and transition](UPDATE_SIGNING.md) · [Velopack feed hash discussion](https://github.com/velopack/velopack/issues/105)

---

# Security Features by Threat

| Threat | Primary Mitigation |
|----------|----------|
| Stolen Vault | AES-256-GCM + Argon2id |
| Backup Theft | Vault Encryption |
| Tampering | Authenticated Manifest |
| Corruption | WAL + Recovery |
| Clipboard Exposure | Timed Clipboard Cleanup |
| Window Capture | Screen Capture Protection |
| Auto-Type Hijack | Per-event Validation; Residual Global-Input Race |
| Update Feed Tampering | Pinned publisher signature, signed freshness checkpoint and package hash verification |
| User Error | Recovery Snapshots |
| Failed Rekey | Pre-Rekey Backup |
| Failed Migration | Migration Backup |

---

# Explicit Non-Goals

SQLitePass does not attempt to:

- Prevent kernel compromise
- Prevent administrative memory acquisition
- Prevent hardware keylogging
- Prevent physical observation
- Replace endpoint protection software
- Replace operating-system security controls
- Guarantee memory erasure of immutable .NET strings

Those threats require controls outside the password manager itself.

---

# Recommended Complementary Controls

For high-value deployments:

## Endpoint Security

- Microsoft Defender for Endpoint
- Microsoft Defender Antivirus
- Microsoft Defender Credential Guard
- Microsoft Defender SmartScreen

---

## Disk Protection

- BitLocker
- TPM-backed encryption
- Secure Boot

---

## Backup Protection

- Offline backups
- Immutable backups
- Versioned backups

---

## Access Protection

- Strong master password
- Key-file usage
- Least privilege

---

# Threat Model Limitations

Threat models evolve.

New attack techniques emerge continuously.

This document represents the security assumptions and architectural protections currently implemented in SQLitePass and should be reviewed whenever significant security-sensitive changes are introduced.

---

# Conclusion

SQLitePass is primarily designed to protect against:

- Vault theft
- Offline analysis
- Database tampering
- Corruption
- Accidental disclosure
- Recovery failures

The architecture deliberately prioritizes:

- Authenticated encryption
- Integrity verification
- Recoverability

while recognizing that no local password manager can fully protect against a compromised operating system or a sufficiently privileged attacker.

The security of a deployment ultimately depends on both the protections implemented in SQLitePass and the security of the environment in which it operates.
