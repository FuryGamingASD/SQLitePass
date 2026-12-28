using System.Security.Cryptography;
using System.Text;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class KeePassImportProfiles
{
    internal static List<PwEntry> ImportPasswordPrompter(byte[] data, string password, Guid destination, CancellationToken token)
    {
        var entries = new List<PwEntry>(); byte[]? passwordBytes = null, key = null, valid = null;
        static void Decode(byte[] bytes, byte[] key)
        {
            if (key.Length == 0) throw new InvalidDataException("Chiave Password Prompter vuota.");
            int k = 0, direction = 1;
            for (int i = 0; i < bytes.Length; i++)
            {
                if (k >= key.Length) { k = key.Length - 1; direction = -1; }
                else if (k < 0) { k = 0; direction = 1; }
                bytes[i] ^= key[k]; k += direction;
            }
        }
        try
        {
            var encoding = LegacyWindowsEncoding();
            passwordBytes = encoding.GetBytes(password);
            using var stream = new MemoryStream(data, writable: false); using var reader = new BinaryReader(stream);
            if (reader.ReadUInt16() != 0x0100) throw new InvalidDataException("Versione Password Prompter non supportata.");
            uint count = reader.ReadUInt32(), keySize = reader.ReadUInt32();
            if (count > 100_000 || keySize != 50) throw new InvalidDataException("Intestazione Password Prompter non valida.");
            byte[] Read(int length)
            {
                byte[] b = reader.ReadBytes(length);
                if (b.Length != length) { CryptographicOperations.ZeroMemory(b); throw new InvalidDataException("File Password Prompter incompleto."); }
                return b;
            }
            key = Read(reader.ReadByte()); valid = Read(reader.ReadByte());
            if (key.Length != 50 || valid.Length != 50) throw new InvalidDataException("Chiave Password Prompter non valida.");
            if (passwordBytes.Length > 0) Decode(key, passwordBytes);
            Decode(valid, key);
            byte[] expected = Encoding.ASCII.GetBytes("aacaaaadaaeabaacyuioqaqqaaaaaertaaajkadaadaaxywqea");
            try
            {
                if (!CryptographicOperations.FixedTimeEquals(valid, expected))
                    throw new CryptographicException("Password Password Prompter errata o file danneggiato.");
            }
            finally { CryptographicOperations.ZeroMemory(expected); }
            string Field()
            {
                byte[] field = Read(reader.ReadByte());
                try { Decode(field, key); return encoding.GetString(field); }
                finally { CryptographicOperations.ZeroMemory(field); }
            }
            for (uint i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                var e = NewEntry(destination, []); entries.Add(e);
                SetField(e, "Title", Field()); SetField(e, "UserName", Field()); SetField(e, "Password", Field());
                AddCustom(e, "Hint", Field()); SetField(e, "Notes", Field()); SetField(e, "Url", Field());
            }
            if (stream.Position != stream.Length) throw new InvalidDataException("Dati aggiuntivi Password Prompter non riconosciuti.");
            return entries;
        }
        catch (EndOfStreamException ex)
        {
            foreach (var e in entries) e.ClearSecrets();
            throw new InvalidDataException("File Password Prompter incompleto.", ex);
        }
        catch
        {
            foreach (var e in entries) e.ClearSecrets(); throw;
        }
        finally
        {
            if (passwordBytes != null) CryptographicOperations.ZeroMemory(passwordBytes);
            if (key != null) CryptographicOperations.ZeroMemory(key);
            if (valid != null) CryptographicOperations.ZeroMemory(valid);
        }
    }
}
