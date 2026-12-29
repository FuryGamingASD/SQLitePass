namespace SQLitePass.Core.Database;

internal enum VaultIoStage
{
    BeforeCommit,
    BackupCopied,
    BeforeBackupReplacement,
    SecondaryBackupCopied,
    BeforeSecondaryBackupReplacement,
    RecoveryValidated,
    BeforeRecoveryReplacement,
    RecoveryCopyValidated,
    BeforeRecoveryCopyPublication
}
