using System.Text;

namespace SQLitePass.Tests;

internal static class TestOtpData
{
    private const string Base32Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    private static readonly byte[] KeyBytes = Enumerable.Range('A', 20).Select(value => (byte)value).ToArray();

    public static string Utf8Secret => Encoding.UTF8.GetString(KeyBytes);
    public static string Base32Secret => EncodeBase32(KeyBytes);

    private static string EncodeBase32(ReadOnlySpan<byte> bytes)
    {
        var result = new StringBuilder((bytes.Length * 8 + 4) / 5);
        int buffer = 0;
        int bits = 0;
        foreach (byte value in bytes)
        {
            buffer = (buffer << 8) | value;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                result.Append(Base32Alphabet[(buffer >> bits) & 31]);
            }
            buffer &= (1 << bits) - 1;
        }
        if (bits > 0) result.Append(Base32Alphabet[(buffer << (5 - bits)) & 31]);
        return result.ToString();
    }
}
