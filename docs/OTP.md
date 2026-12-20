# Time-based one-time passwords

SQLitePass generates RFC 6238 time-based one-time passwords (TOTP) from the KeePass-compatible custom fields documented in the [KeePass placeholders help](https://keepass.info/help/base/placeholders.html). The vault format does not change.

## Configure a TOTP seed

1. Open an entry in the shared entry editor and select **Custom Fields**.
2. Select **OTP Generator Settings...**. Choose the shared-secret encoding, enter the secret, and set the digit count, period and algorithm. The dialog previews a current code and its remaining validity. The secret is masked by default and can be revealed while the dialog is open.
3. Confirm the settings. SQLitePass replaces the recognized `TimeOtp-*` settings in the entry draft and preserves other custom fields. Save the entry to persist them. The secret is saved as a protected custom field.

The dialog writes one of these secret fields and the three configuration fields below.

| Field name | Value format |
| --- | --- |
| `TimeOtp-Secret` | Raw text encoded as UTF-8 |
| `TimeOtp-Secret-Hex` | Hexadecimal |
| `TimeOtp-Secret-Base32` | Base32, commonly used by services |
| `TimeOtp-Secret-Base64` | Base64 |

| Field name | Default | Supported value |
| --- | --- | --- |
| `TimeOtp-Length` | `6` | Integer from 1 to 8 |
| `TimeOtp-Period` | `30` | Integer from 1 to 4294967295 seconds |
| `TimeOtp-Algorithm` | `HMAC-SHA-1` | `HMAC-SHA-1`, `HMAC-SHA-256` or `HMAC-SHA-512` |

Field names are case-insensitive. Configure one secret field only. SQLitePass rejects missing, duplicate, invalidly encoded or unprotected secrets. Check that the device clock is correct because a wrong UTC time can produce a code the service rejects.

## Show, copy or auto-type a code

Select the entry and use **Show Time-Based OTP** from its context menu to open a live code display with a countdown to the next code. The dialog's **Copy** button uses the vault's existing protected clipboard path and schedules clearing at the earlier of the configured clipboard duration and the code's next expiry. Clipboard managers and receiving applications may retain content outside SQLitePass control. The code can still be displayed when the platform clipboard is unavailable.

To auto-type a code, add `{TIMEOTP}` to the entry's Auto-Type sequence. SQLitePass generates the code when execution reaches that placeholder, after any earlier delays. The existing destination confirmation and target-window checks still apply.

## Current limits

- HOTP and its mutable counter are not implemented.
- QR-code import and `otpauth://` URI parsing are not implemented.
- SQLitePass does not warn about device clock drift. Check that the device clock is correct because a wrong UTC time can produce a code the service rejects.
- Copying the password and keeping the TOTP seed in the same vault reduces the independence of the two authentication factors.

The implementation is covered by RFC 6238 SHA-1, SHA-256 and SHA-512 test vectors, KeePass secret encoding tests, Auto-Type tests, a SQLite projection test and Avalonia headless tests for setup, preview, live display, copying and dialog cleanup. The status and remaining parity work are tracked in the [KeePass feature catalog](audit/KEEPASS_FEATURE_CATALOG.md) and [development roadmap](audit/KEEPASS_PARITY.md).
