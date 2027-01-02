// Compile against the pinned KeePass.exe with the Windows .NET Framework compiler.
// Only KeePassLib file APIs are used. No desktop application is launched.
using System;
using System.IO;
using System.Linq;
using KeePassLib;
using KeePassLib.Keys;
using KeePassLib.Serialization;

internal static class KeePassOrderedOverrideProbe
{
    private static int Main(string[] args)
    {
        if (args.Length != 3 || typeof(PwDatabase).Assembly.GetName().Version.ToString() != args[0])
            return 2;
        string password = Console.ReadLine();
        if (string.IsNullOrEmpty(password)) return 2;

        var db = new PwDatabase();
        try
        {
            var key = new CompositeKey();
            key.AddUserKey(new KcpPassword(password));
            db.Open(IOConnectionInfo.FromPath(args[1]), key, null);
            var entries = db.RootGroup.Groups.Single(g => g.Name == "General").Entries.ToArray();
            if (entries.Length != 3 ||
                entries[0].Strings.ReadSafe("Title") != "Synthetic first sibling" ||
                entries[1].Strings.ReadSafe("Title") != "SQLitePass interop fixture" ||
                entries[2].Strings.ReadSafe("Title") != "Synthetic last sibling" ||
                entries[1].OverrideUrl != "https://example.invalid/synthetic/{URL:HOST}" ||
                entries[1].Strings.ReadSafe("URL") != "https://example.invalid/sqlitepass-interop")
                throw new InvalidDataException("Unexpected order or override in KeePassLib.");

            using (var stream = File.Open(args[2], FileMode.CreateNew, FileAccess.Write, FileShare.None))
                new KdbxFile(db).Save(stream, null, KdbxFormat.Default, null);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("KeePassLib probe failed: " + error.GetType().Name);
            return 1;
        }
        finally { db.Close(); }
    }
}
