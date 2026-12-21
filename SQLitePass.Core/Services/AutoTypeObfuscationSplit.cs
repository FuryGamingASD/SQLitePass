using System.Buffers.Binary;
using System.Security.Cryptography;

namespace SQLitePass.Core.Services;

internal sealed class AutoTypeObfuscationSplit : IDisposable
{
    private bool[]? _clipboardMask;
    private char[]? _clipboardText;

    private AutoTypeObfuscationSplit(bool[] clipboardMask, char[] clipboardText)
    {
        _clipboardMask = clipboardMask;
        _clipboardText = clipboardText;
    }

    internal bool[] ClipboardMask => _clipboardMask ?? throw new ObjectDisposedException(nameof(AutoTypeObfuscationSplit));
    internal char[] ClipboardText => _clipboardText ?? throw new ObjectDisposedException(nameof(AutoTypeObfuscationSplit));

    internal static AutoTypeObfuscationSplit? Create(ReadOnlySpan<char> text)
    {
        if (text.Length < 2) return null;

        byte[] source = new byte[checked(text.Length * sizeof(char))];
        byte[]? seed = null;
        bool[]? mask = null;
        char[]? clipboardText = null;
        try
        {
            for (int index = 0; index < text.Length; index++)
                BinaryPrimitives.WriteUInt16LittleEndian(source.AsSpan(index * sizeof(char)), text[index]);
            seed = SHA256.HashData(source);
            mask = new bool[text.Length];
            int clipboardCount = 0;
            byte[] counter = new byte[sizeof(int)];
            byte[]? randomBlock = null;
            try
            {
                int previousBlock = -1;
                for (int index = 0; index < text.Length; index++)
                {
                    int block = index / 256;
                    if (block != previousBlock)
                    {
                        if (randomBlock != null) CryptographicOperations.ZeroMemory(randomBlock);
                        BinaryPrimitives.WriteInt32LittleEndian(counter, block);
                        randomBlock = HMACSHA256.HashData(seed, counter);
                        previousBlock = block;
                    }

                    bool chooseClipboard = ((randomBlock![(index % 256) / 8] >> (index % 8)) & 1) != 0;
                    mask[index] = chooseClipboard;
                    if (chooseClipboard) clipboardCount++;
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(counter);
                if (randomBlock != null) CryptographicOperations.ZeroMemory(randomBlock);
            }

            if (clipboardCount == 0) { mask[0] = true; clipboardCount = 1; }
            if (clipboardCount == text.Length) { mask[^1] = false; clipboardCount--; }
            clipboardText = new char[clipboardCount];
            for (int sourceIndex = 0, targetIndex = 0; sourceIndex < text.Length; sourceIndex++)
                if (mask[sourceIndex]) clipboardText[targetIndex++] = text[sourceIndex];

            AutoTypeObfuscationSplit result = new(mask, clipboardText);
            mask = null;
            clipboardText = null;
            return result;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(source);
            if (seed != null) CryptographicOperations.ZeroMemory(seed);
            if (mask != null) Array.Clear(mask);
            if (clipboardText != null) Array.Clear(clipboardText);
        }
    }

    public void Dispose()
    {
        bool[]? mask = Interlocked.Exchange(ref _clipboardMask, null);
        char[]? text = Interlocked.Exchange(ref _clipboardText, null);
        if (mask != null) Array.Clear(mask);
        if (text != null) Array.Clear(text);
    }
}
