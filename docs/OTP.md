# Time-based one-time passwords

SQLitePass generates RFC 6238 time-based one-time passwords (TOTP) from the KeePass-compatible custom fields documented in the [KeePass placeholders help](https://keepass.info/help/base/placeholders.html). The vault format does not change.

## Configure a TOTP seed

1. Open an entry in the shared entry editor and select **Custom Fields**.
2. Select **OTP Generator Settings...**. This dialog configures time-based OTP. Choose the shared-secret encoding, enter the secret, and set the digit count, period and algorithm. The dialog previews a current code and its remaining validity. The secret is masked by default and can be revealed while the dialog is open.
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

Field names are case-insensitive. Configure one secret field only. SQLitePass rejects missing, duplicate, invalidly encoded or unprotected secrets. The setup and live-code dialogs warn that TOTP depends on the device UTC clock. Keep automatic time synchronization enabled because a wrong UTC time can produce a code the service rejects. SQLitePass does not contact an external time service or calculate a network clock offset.

## Configure from an otpauth URI

Paste an `otpauth://totp/...` or `otpauth://hotp/...` URI into the matching TOTP or HOTP setup dialog and select **Import URI**. The URI is masked while entered. A successful import copies the Base32 secret and supported parameters into the dialog, then clears the URI text. The entry title and issuer are not changed.

Select **Choose QR image** in either setup dialog to decode an image. Supported image types are PNG, JPEG, BMP, GIF and WebP. SQLitePass processes the selected image locally and does not send it to a service or save it in the vault. To bound resource use, the encoded image is limited to 16 MiB, each dimension to 8192 pixels and the image to 8 million pixels. Exactly one QR code must be readable. Its contents then pass through the same strict `otpauth://` parser as pasted text. The scanned URI control is cleared after the import attempt.

The parser rejects duplicate query parameters, unknown options, malformed escaping, invalid secrets and values outside the supported ranges. TOTP supports SHA-1, SHA-256 or SHA-512, one to eight digits and periods from one to `4294967295` seconds. HOTP currently accepts only SHA-1 and six digits and imports the counter, defaulting to zero when it is omitted. Parameters for the other OTP type are rejected rather than ignored.

## Configure HOTP

In the entry editor, select **HOTP Generator Settings...** in **Custom Fields**. Choose an encoding, enter the secret and set the initial counter. The live preview shows the code for that counter without advancing it. Saving replaces the recognized HOTP secret and counter fields and preserves TOTP and unrelated custom fields.

| Field name | Value format |
| --- | --- |
| `HmacOtp-Secret` | Raw text encoded as UTF-8 |
| `HmacOtp-Secret-Hex` | Hexadecimal |
| `HmacOtp-Secret-Base32` | Base32 |
| `HmacOtp-Secret-Base64` | Base64 |

`HmacOtp-Counter` is an optional unprotected custom field containing an unsigned decimal integer. If omitted, its initial value is zero. SQLitePass generates a six-digit RFC 4226 HMAC-SHA-1 code, then atomically increments the counter and the encrypted entry revision. Invalid or duplicate counters and the maximum counter value are rejected. An outdated revision, a read-only vault or an entry in the Recycle Bin cannot generate a code.

## Show, copy or auto-type a code

Select the entry and use **Show Time-Based OTP** from its context menu to open a live code display with a countdown to the next code. The dialog's **Copy** button uses the vault's existing protected clipboard path and schedules clearing at the earlier of the configured clipboard duration and the code's next expiry. Clipboard managers and receiving applications may retain content outside SQLitePass control. The code can still be displayed when the platform clipboard is unavailable.

To auto-type a code, add `{TIMEOTP}` to the entry's Auto-Type sequence. SQLitePass generates the code when execution reaches that placeholder, after any earlier delays. The existing destination confirmation and target-window checks still apply.

For HOTP, use **Show HMAC-Based OTP** or **Copy HMAC-Based OTP** from the entry context menu, or add `{HMACOTP}` to Auto-Type. Every generation consumes the current counter and advances it. The show dialog's Copy button reuses the already generated code and does not advance the counter a second time. HOTP clipboard copies use the configured clipboard duration because the code has no time-based expiry.

## Current limits

- HOTP uses six digits and HMAC-SHA-1, matching KeePass's documented defaults. Other HOTP algorithms and digit counts are not configurable.
- SQLitePass shows a clock-synchronization warning in TOTP setup and live-code dialogs, but it does not contact an external time service or calculate device clock drift. Check that the device clock is correct because a wrong UTC time can produce a code the service rejects.
- Copying the password and keeping the TOTP seed in the same vault reduces the independence of the two authentication factors.

The implementation is covered by RFC 4226 and RFC 6238 vectors, KeePass secret encoding tests, Auto-Type tests, SQLite projection, revision and atomic-counter tests, synthetic TOTP/HOTP QR decode tests, rejection of zero or multiple QR codes, and Avalonia headless tests for setup, preview, live display, copying and dialog cleanup. The status and remaining parity work are tracked in the [KeePass feature catalog](audit/KEEPASS_FEATURE_CATALOG.md) and [development roadmap](audit/KEEPASS_PARITY.md).

## Check the clock offset

Open **Tools → Check OTP clock offset** in either desktop client. At the instant you press **Capture local time**, record the time on an independent, trusted UTC reference. Enter that timestamp as `YYYY-MM-DDTHH:mm:ss[.fff]Z` and the reference uncertainty in milliseconds, including reading and reaction time. Press **Compare**.

The result is reference minus captured local UTC. A positive value means the reference was ahead. The uncertainty includes the supplied bound, timestamp resolution and local capture duration. A seconds-only timestamp contributes one second of uncertainty. Capture again after five minutes, after a detected wall-clock change of more than one second, or if capture was too slow. The measurement is only as trustworthy as the independent reference and the uncertainty you provide.

The check makes no network requests, reads no vault or OTP secrets, stores no measurements and never changes the device clock or the TOTP/HOTP settings. Normal TOTP generation continues to use the device UTC clock. The test suite uses an injected clock to cover positive and negative offsets, timestamp precision, invalid input, clock changes, expiry and TOTP period boundaries.
