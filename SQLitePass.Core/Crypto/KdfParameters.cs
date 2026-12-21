namespace SQLitePass.Core.Crypto;

public sealed record KdfParameters(int Iterations = 3, int MemoryKb = 64 * 1024, int Parallelism = 2)
{
    private static readonly byte[] ValidationSalt = new byte[16];

    public void Validate() => CryptoEngine.ValidateKdf(ValidationSalt, Iterations, MemoryKb, Parallelism);
}
