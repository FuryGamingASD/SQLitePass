using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace SQLitePass.Core.Crypto
{
    /// <summary>
    /// Represents the composite master key (Master Password + optional Key File).
    /// </summary>
    public sealed class MasterKey : IDisposable
    {
        private byte[] _compositeKeyHash;
        private bool _disposed;
        public bool UsesKeyFile { get; }

        public MasterKey(string password, byte[]? keyFileBytes = null)
        {
            if (string.IsNullOrEmpty(password) && (keyFileBytes == null || keyFileBytes.Length == 0))
            {
                throw new ArgumentException("A master password or a key file must be provided.");
            }

            UsesKeyFile = keyFileBytes?.Length > 0;
            _compositeKeyHash = ComputeCompositeKey(password.AsSpan(), keyFileBytes);
        }

        /// <summary>Creates a password-only key while allowing callers to clear their input buffer.</summary>
        public MasterKey(ReadOnlySpan<char> password)
        {
            if (password.IsEmpty) throw new ArgumentException("A master password or a key file must be provided.");
            _compositeKeyHash = ComputeCompositeKey(password, null);
        }

        private MasterKey(byte[] compositeHash) { _compositeKeyHash = compositeHash.ToArray(); UsesKeyFile = true; }

        public static MasterKey FromFile(string password, string filePath)
            => FromFile(password.AsSpan(), filePath);

        /// <summary>Creates a password plus key-file key without requiring a password string allocation.</summary>
        public static MasterKey FromFile(ReadOnlySpan<char> password, string filePath)
        {
            byte[]? passwordBytes = null, passwordHash = null, fileHash = null, combined = null;
            try
            {
                using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length == 0) throw new InvalidDataException("Il file chiave è vuoto.");
                fileHash = SHA256.HashData(stream);
                if (password.IsEmpty) return new MasterKey(fileHash);
                passwordBytes = new byte[Encoding.UTF8.GetByteCount(password)];
                Encoding.UTF8.GetBytes(password, passwordBytes); passwordHash = SHA256.HashData(passwordBytes);
                combined = new byte[64]; passwordHash.CopyTo(combined, 0); fileHash.CopyTo(combined, 32);
                byte[] result = SHA256.HashData(combined);
                try { return new MasterKey(result); }
                finally { CryptographicOperations.ZeroMemory(result); }
            }
            finally
            {
                foreach (byte[]? buffer in new[] { passwordBytes, passwordHash, fileHash, combined })
                    if (buffer != null) CryptographicOperations.ZeroMemory(buffer);
            }
        }

        public byte[] GetKeySeed()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var copy = new byte[_compositeKeyHash.Length];
            Array.Copy(_compositeKeyHash, copy, _compositeKeyHash.Length);
            return copy;
        }

        private static byte[] ComputeCompositeKey(ReadOnlySpan<char> password, byte[]? keyFileBytes)
        {
            using var sha = SHA256.Create();

            byte[]? pwHash = null;
            if (!password.IsEmpty)
            {
                byte[] pwBytes = new byte[Encoding.UTF8.GetByteCount(password)];
                try
                {
                    Encoding.UTF8.GetBytes(password, pwBytes);
                    pwHash = sha.ComputeHash(pwBytes);
                }
                finally { CryptographicOperations.ZeroMemory(pwBytes); }
            }

            byte[]? kfHash = null;
            if (keyFileBytes != null && keyFileBytes.Length > 0)
            {
                // If it's a 32-byte binary key file, use directly or hash it
                kfHash = sha.ComputeHash(keyFileBytes);
            }

            // Combine both hashes
            if (pwHash != null && kfHash != null)
            {
                byte[] combined = new byte[pwHash.Length + kfHash.Length];
                try
                {
                    Buffer.BlockCopy(pwHash, 0, combined, 0, pwHash.Length);
                    Buffer.BlockCopy(kfHash, 0, combined, pwHash.Length, kfHash.Length);
                    return sha.ComputeHash(combined);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(pwHash);
                    CryptographicOperations.ZeroMemory(kfHash);
                    CryptographicOperations.ZeroMemory(combined);
                }
            }
            else if (pwHash != null)
            {
                return pwHash;
            }
            else if (kfHash != null)
            {
                return kfHash;
            }

            throw new InvalidOperationException("Failed to generate master key.");
        }

        public void Dispose()
        {
            if (!_disposed)
            {
                if (_compositeKeyHash != null)
                {
                    CryptographicOperations.ZeroMemory(_compositeKeyHash);
                    _compositeKeyHash = Array.Empty<byte>();
                }
                _disposed = true;
            }
        }
    }
}
