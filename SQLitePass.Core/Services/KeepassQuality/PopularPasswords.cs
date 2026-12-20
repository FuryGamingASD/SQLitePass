using System.IO.Compression;
using System.Text;

namespace SQLitePass.Core.Services.KeepassQuality;

internal static class PopularPasswords
{
    private static readonly Lazy<Dictionary<int, HashSet<char[]>>> PasswordsByLength = new(
        LoadPasswords, LazyThreadSafetyMode.ExecutionAndPublication);

    internal static int MaxLength => PasswordsByLength.Value.Keys.DefaultIfEmpty(0).Max();

    internal static bool ContainsLength(int length) => PasswordsByLength.Value.ContainsKey(length);

    internal static bool IsPopularPassword(char[] password, out ulong dictionarySize)
    {
        ArgumentNullException.ThrowIfNull(password);
        if (!PasswordsByLength.Value.TryGetValue(password.Length, out HashSet<char[]>? passwords))
        {
            dictionarySize = 0;
            return false;
        }

        dictionarySize = (ulong)passwords.Count;
        return passwords.Contains(password);
    }

    private static Dictionary<int, HashSet<char[]>> LoadPasswords()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Resources", "MostPopularPasswords.txt.gz");
        if (!File.Exists(path))
            throw new FileNotFoundException("The KeePass popular-password dataset is missing from the application package.", path);

        var result = new Dictionary<int, HashSet<char[]>>();
        using FileStream file = File.OpenRead(path);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new StreamReader(gzip, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        var word = new StringBuilder();

        while (true)
        {
            int next = reader.Read();
            if (next < 0 || char.IsWhiteSpace((char)next))
            {
                if (word.Length > 0)
                {
                    char[] characters = new char[word.Length];
                    for (int index = 0; index < characters.Length; index++)
                        characters[index] = char.ToLower(word[index]);

                    if (!result.TryGetValue(characters.Length, out HashSet<char[]>? words))
                    {
                        words = new HashSet<char[]>(CharacterArrayComparer.Instance);
                        result.Add(characters.Length, words);
                    }
                    words.Add(characters);
                    word.Clear();
                }

                if (next < 0) break;
            }
            else word.Append((char)next);
        }

        return result;
    }

    private sealed class CharacterArrayComparer : IEqualityComparer<char[]>
    {
        internal static readonly CharacterArrayComparer Instance = new();

        public bool Equals(char[]? left, char[]? right) => ReferenceEquals(left, right) ||
            left is not null && right is not null && left.AsSpan().SequenceEqual(right);

        public int GetHashCode(char[] value)
        {
            var hash = new HashCode();
            foreach (char character in value) hash.Add(character);
            return hash.ToHashCode();
        }
    }
}
