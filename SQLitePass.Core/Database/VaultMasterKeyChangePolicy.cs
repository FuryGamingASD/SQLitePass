using SQLitePass.Core.Crypto;

namespace SQLitePass.Core.Database;

public sealed partial class SqliteStorageProvider
{
    public Task SaveMasterKeyChangePolicyAsync(int recommendAfterDays, int forceAfterDays, bool forceOnce,
        CryptoEngine crypto, CancellationToken cancellationToken = default)
    {
        Services.KeePassMasterKeyChangePolicy.ValidateDays(recommendAfterDays, nameof(recommendAfterDays));
        Services.KeePassMasterKeyChangePolicy.ValidateDays(forceAfterDays, nameof(forceAfterDays));
        CheckCrypto(crypto);
        return WriteAsync((_, _, _, metadata) =>
        {
            metadata.KeePassMasterKeyChangeRec = recommendAfterDays == -1 ? null : recommendAfterDays;
            metadata.KeePassMasterKeyChangeForce = forceAfterDays == -1 ? null : forceAfterDays;
            metadata.KeePassMasterKeyChangeForceOnce = forceOnce;
            if ((recommendAfterDays >= 0 || forceAfterDays >= 0 || forceOnce) &&
                metadata.KeePassMasterKeyChanged == null)
                metadata.KeePassMasterKeyChanged = DateTime.UtcNow;
        }, cancellationToken);
    }
}
