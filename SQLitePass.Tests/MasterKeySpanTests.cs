using System.Security.Cryptography;
using SQLitePass.Core.Crypto;

namespace SQLitePass.Tests;

public sealed class MasterKeySpanTests
{
    [Fact]
    public void SpanCredentialDerivesTheSameKeyAndAllowsInputBufferClearing()
    {
        char[] input = "synthetic-span-master-key".ToCharArray();
        using var fromSpan = new MasterKey(input.AsSpan());
        using var fromString = new MasterKey("synthetic-span-master-key");
        byte[] spanSeed = fromSpan.GetKeySeed();
        byte[] stringSeed = fromString.GetKeySeed();
        try { Assert.Equal(stringSeed, spanSeed); }
        finally
        {
            CryptographicOperations.ZeroMemory(System.Runtime.InteropServices.MemoryMarshal.AsBytes(input.AsSpan()));
            CryptographicOperations.ZeroMemory(spanSeed);
            CryptographicOperations.ZeroMemory(stringSeed);
        }

        Assert.All(input, character => Assert.Equal('\0', character));
    }
}
