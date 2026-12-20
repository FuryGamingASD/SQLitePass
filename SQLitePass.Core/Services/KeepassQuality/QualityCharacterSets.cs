namespace SQLitePass.Core.Services.KeepassQuality;

internal static class QualityCharacterSets
{
    public const string LowerCase = "abcdefghijklmnopqrstuvwxyz";
    public const string UpperCase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
    public const string Digits = "0123456789";
    public const string PrintableAsciiSpecial = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";

    public static readonly string Latin1S = string.Concat(Enumerable.Range(0x00A1, 0x00FF - 0x00A1 + 1)
        .Where(value => value != 0x00AD).Select(value => ((char)value).ToString()));
}
