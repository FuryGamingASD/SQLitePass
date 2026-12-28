using System.Collections.Generic;
using System.Security.Cryptography;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Generators;

namespace DgNet.Keepass;

public enum Argon2Type { D, Id }
public enum Argon2Version : uint { Version10 = 0x10, Version13 = 0x13 }

public class Argon2Kdf : IKdf, System.IDisposable {

	public static readonly System.Guid Argon2dUuid  = new("ef636ddf-8c29-444b-91f7-a9a403e30a0c");
	public static readonly System.Guid Argon2idUuid = new("9e298b19-56db-4773-b23d-fc3ec6f0a1e6");

	public byte[]     Salt        { get; }
	public int        Parallelism { get; }
	public int        MemoryKib   { get; }
	public int        Iterations  { get; }
	public Argon2Type Type        { get; }
	public Argon2Version Version  { get; }

	public Argon2Kdf(byte[] salt, int parallelism, int memoryKib, int iterations,
		Argon2Type type = Argon2Type.Id, Argon2Version version = Argon2Version.Version13) {
		if (!Enum.IsDefined(version)) throw new ArgumentOutOfRangeException(nameof(version));
		Salt        = salt;
		Parallelism = parallelism;
		MemoryKib   = memoryKib;
		Iterations  = iterations;
		Type        = type;
		Version     = version;
	}

	public byte[] Transform(byte[] rawKey) {
		int bcType = Type == Argon2Type.Id
			? Argon2Parameters.Argon2id
			: Argon2Parameters.Argon2d;

		var parameters = new Argon2Parameters.Builder(bcType)
			.WithSalt(Salt)
			.WithParallelism(Parallelism)
			.WithMemoryAsKB(MemoryKib)
			.WithIterations(Iterations)
			.WithVersion((int)Version)
			.Build();

		var gen = new Argon2BytesGenerator();
		gen.Init(parameters);

		byte[] result = new byte[32];
		try {
			gen.GenerateBytes(rawKey, result);
			return result;
		} catch {
			System.Security.Cryptography.CryptographicOperations.ZeroMemory(result);
			throw;
		}
	}

	public void Dispose() => CryptographicOperations.ZeroMemory(Salt);

	public VariantMap Parameters() => new(new Dictionary<string, object> {
		["$UUID"] = GuidRfc4122.ToBytes(Type == Argon2Type.Id ? Argon2idUuid : Argon2dUuid),
		["S"]     = (byte[])Salt.Clone(),
		["P"]     = (uint)Parallelism,
		["M"]     = (ulong)(MemoryKib * 1024L), // stored as bytes in KDBX
		["I"]     = (ulong)Iterations,
		["V"]     = (uint)Version,
	});
}
