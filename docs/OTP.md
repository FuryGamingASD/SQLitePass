# Time-based one-time passwords

SQLitePass generates RFC 6238 time-based one-time passwords (TOTP) from the KeePass-compatible custom fields documented in the [KeePass placeholders help](https://keepass.info/help/base/placeholders.html). The vault format does not change.

## Configure a TOTP seed

1. Open an entry in the shared entry editor and select **Custom Fields**.
2. Add exactly one of the following field names and set its value to the shared secret in the corresponding encoding.

   | Field name | Value format |
   | --- | --- |
   | `TimeOtp-Secret` | Raw text encoded as UTF-8 |
   | `TimeOtp-Secret-Hex` | Hexadecimal |
   | `TimeOtp-Secret-Base32` | Base32, commonly used by services |
   | `TimeOtp-Secret-Base64` | Base64 |

3. Keep **Protected** enabled for the secret field, then save the entry.
4. Optionally add the following configuration fields.

   | Field name | Default | Supported value |
   | --- | --- | --- |
   | `TimeOtp-Length` | `6` | Integer from 1 to 8 |
   | `TimeOtp-Period` | `30` | Integer from 1 to 4294967295 seconds |
   | `TimeOtp-Algorithm` | `HMAC-SHA-1` | `HMAC-SHA-1`, `HMAC-SHA-256` or `HMAC-SHA-512` |

Field names are case-insensitive. Configure one secret field only. SQLitePass rejects missing, duplicate, invalidly encoded or unprotected secrets. Check that the device clock is correct because a wrong UTC time can produce a code the service rejects.

## Copy or auto-type a code

Select the entry and use **Copy Time-Based OTP** from its context menu. SQLitePass uses the vault's existing protected clipboard path and schedules clearing at the earlier of the configured clipboard duration and the code's next expiry. Clipboard managers and receiving applications may retain content outside SQLitePass control.

To auto-type a code, add `{TIMEOTP}` to the entry's Auto-Type sequence. SQLitePass generates the code when execution reaches that placeholder, after any earlier delays. The existing destination confirmation and target-window checks still apply.

## Current limits

- HOTP and its mutable counter are not implemented.
- There is no OTP setup wizard, secret preview, QR-code import or `otpauth://` URI parser.
- There is no dedicated display with a countdown or clock-drift warning.
- Copying the password and keeping the TOTP seed in the same vault reduces the independence of the two authentication factors.

The implementation is covered by RFC 6238 SHA-1, SHA-256 and SHA-512 test vectors, KeePass secret encoding tests, Auto-Type tests and a SQLite projection test. The status and remaining parity work are tracked in the [KeePass feature catalog](audit/KEEPASS_FEATURE_CATALOG.md) and [development roadmap](audit/KEEPASS_PARITY.md).
