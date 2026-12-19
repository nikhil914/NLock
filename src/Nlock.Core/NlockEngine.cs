using System.Security.Cryptography;
using Nlock.Core.Auth;
using Nlock.Core.FirstRun;
using Nlock.Core.Gate;
using Nlock.Core.Policy;
using Nlock.Core.SelfHeal;
using Nlock.Crypto.Dpapi;
using Nlock.Crypto.Memory;
using Nlock.Crypto.Password;
using Nlock.Crypto.RecoveryKey;
using Nlock.Journal.Operational;
using Nlock.Journal.Schema;
using Nlock.Journal.Snapshots;
using Nlock.Platform;
using Nlock.Platform.Io;
using Nlock.Platform.Paths;
using Nlock.QuickLock.Locking;
using Nlock.QuickLock.Restore;
using Nlock.Vault;

namespace Nlock.Core;

public sealed class NlockEngine : IDisposable
{
    private NlockPaths _paths;
    private readonly PlatformServices _platform;
    private readonly RecoveryGate _gate;
    private readonly AuthService _auth;
    private PathPolicy _policy = null!;
    private SnapshotStore _snapshots = null!;
    private readonly OperationalJournal _journal;
    private QuickLockEngine _quickLock = null!;
    private CrashSelfHeal _selfHeal = null!;
    private readonly VaultEngine _vault;
    private readonly KdfParameters _kdf;

    public NlockEngine(
        NlockPaths paths,
        PlatformServices? platform = null,
        ISecretProtector? protector = null,
        KdfParameters? kdf = null)
    {
        _paths = paths;
        _platform = platform ?? PlatformServices.CreateDefault();
        _kdf = kdf ?? KdfParameters.Production;
        Directory.CreateDirectory(paths.DataDirectory);
        Directory.CreateDirectory(paths.SettingsDirectory);
        Directory.CreateDirectory(paths.RecoveryFolder);

        var secretProtector = protector ?? PortableSecretProtector.CreateDefault(paths.DataDirectory);
        _gate = new RecoveryGate(paths.ConfigPath);
        _auth = new AuthService(_gate, _kdf);
        _vault = new VaultEngine();
        _journal = new OperationalJournal(paths.DataDirectory, secretProtector);
        BindRecoveryFolder(paths.RecoveryFolder);
        _journal.GetOrCreateRestoreKey();

        var savedFolder = _gate.Load().RecoveryFolder;
        if (!string.IsNullOrWhiteSpace(savedFolder))
        {
            BindRecoveryFolder(savedFolder);
        }
    }

    public bool GateOpen => _gate.Load().GateOpen;

    public EngineConfig LoadConfig() => _gate.Load();

    public SnapshotStore Snapshots => _snapshots;

    public PasswordFreeRestore PasswordFreeRestore => _quickLock.Restore;

    public PlatformServices Platform => _platform;

    /// <summary>
    /// Finishes interrupted steps. Never throws; when another process holds the lock the
    /// report says so and nothing is changed.
    /// </summary>
    public SelfHealReport Start()
    {
        try
        {
            using var busy = OperationLock.AcquireIfWritable(_paths.RecoveryFolder, TimeSpan.FromSeconds(5));
            return _selfHeal.Run();
        }
        catch (NlockBusyException)
        {
            return new SelfHealReport { SkippedBecauseBusy = true };
        }
    }

    /// <param name="keyFilePassword">When set, the recovery key file is encrypted with it.</param>
    public FirstRunResult BeginFirstRun(
        string masterPassword,
        string recoveryKeyFilePath,
        string? recoveryFolder = null,
        string? keyFilePassword = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(masterPassword);
        ArgumentException.ThrowIfNullOrWhiteSpace(recoveryKeyFilePath);
        if (_gate.Load().PasswordWrap is not null)
        {
            throw new InvalidOperationException(
                "Nlock is already set up. Change the password with the current password or the recovery code.");
        }

        var folder = Path.GetFullPath(recoveryFolder ?? _paths.RecoveryFolder);
        Directory.CreateDirectory(folder);

        var recoveryKey = RecoveryKeyFile.Generate();
        var appSecret = RandomNumberGenerator.GetBytes(32);
        try
        {
            var config = new EngineConfig
            {
                RecoveryFolder = folder,
                PasswordWrap = PasswordWrap.Wrap(masterPassword, appSecret, _kdf),
                RecoveryKeyHashHex = Convert.ToHexString(RecoveryKeyFile.Hash(recoveryKey)),
                PasswordResetWrapByRecovery = RecoveryWrap.Wrap(recoveryKey, appSecret),
                RecoveryFileConfirmed = false,
                RecoveryCodeConfirmed = false
            };
            _gate.Save(config);
            BindRecoveryFolder(folder);

            var keyPath = Path.GetFullPath(recoveryKeyFilePath);
            DurableFile.WriteAllText(keyPath, string.IsNullOrEmpty(keyFilePassword)
                ? RecoveryKeyFile.WriteUnprotected(recoveryKey)
                : RecoveryKeyFile.WritePasswordProtected(recoveryKey, keyFilePassword, _kdf));
            WriteRecoveryReadme(folder);
            CopyRecoveryTool(folder);

            return new FirstRunResult
            {
                RecoveryKey = recoveryKey.ToArray(),
                RecoveryCode = RecoveryCode.Format(recoveryKey),
                RecoveryKeyFilePath = keyPath,
                RecoveryFolder = folder,
                Warnings = SetupWarnings(keyPath, folder, string.IsNullOrEmpty(keyFilePassword))
            };
        }
        finally
        {
            SecretBuffer.Zero(appSecret);
            SecretBuffer.Zero(recoveryKey);
        }
    }

    private IReadOnlyList<string> SetupWarnings(string keyPath, string recoveryFolder, bool keyFileUnprotected)
    {
        var warnings = new List<string>();
        var keyRoot = Path.GetPathRoot(keyPath);
        var dataRoot = Path.GetPathRoot(_paths.DataDirectory);
        if (string.Equals(keyRoot, dataRoot, StringComparison.OrdinalIgnoreCase))
        {
            warnings.Add("The recovery key file is on the same drive as Nlock. Copy it to a USB drive or another safe place.");
        }

        if (keyFileUnprotected)
        {
            warnings.Add("The recovery key file is not password-protected. Anyone who finds it can unlock your folders.");
        }

        if (KnownFolders.IsInCloudSync(recoveryFolder))
        {
            warnings.Add("The recovery folder is in a cloud-sync folder. It lists every locked folder; choose a local folder instead.");
        }

        return warnings;
    }

    public void ConfirmRecoveryFile(string recoveryKeyFilePath, string? filePassword = null)
    {
        var config = _gate.Load();
        var contents = DurableFile.ReadAllText(recoveryKeyFilePath);
        var key = RecoveryKeyFile.Read(contents, filePassword, _kdf);
        try
        {
            if (!RecoveryGate.HashMatches(key, config.RecoveryKeyHashHex))
            {
                throw new InvalidOperationException("Saved recovery key file does not match the generated key.");
            }

            config.RecoveryFileConfirmed = true;
            _gate.Save(config);
        }
        finally
        {
            SecretBuffer.Zero(key);
        }
    }

    public void ConfirmRecoveryCode(string typedCode)
    {
        var config = _gate.Load();
        var key = RecoveryCode.Parse(typedCode);
        try
        {
            if (!RecoveryGate.HashMatches(key, config.RecoveryKeyHashHex))
            {
                throw new InvalidOperationException("Recovery code does not match the generated key.");
            }

            config.RecoveryCodeConfirmed = true;
            _gate.Save(config);
        }
        finally
        {
            SecretBuffer.Zero(key);
        }
    }

    public RecoverySnapshot QuickLock(string folderPath, QuickLockAction action = QuickLockAction.HideAndLock)
    {
        _gate.EnsureOpen();
        _policy.EnsureCanQuickLock(folderPath);
        using var busy = OperationLock.Acquire(_paths.RecoveryFolder);
        EnsureNotAlreadyLocked(folderPath);
        return _quickLock.Lock(folderPath, action);
    }

    public void AuthenticatePassword(string password) => _auth.AuthenticatePassword(password);

    public void AuthenticateRecoveryCode(string recoveryCode)
    {
        var secret = _auth.AuthenticateRecoveryCode(recoveryCode);
        SecretBuffer.Zero(secret);
    }

    public void AuthenticateRecoveryKeyFile(string recoveryKeyFilePath, string? filePassword = null)
    {
        var key = RecoveryKeyFile.Read(DurableFile.ReadAllText(recoveryKeyFilePath), filePassword, _kdf);
        try
        {
            var secret = _auth.AuthenticateRecoveryKey(key);
            SecretBuffer.Zero(secret);
        }
        finally
        {
            SecretBuffer.Zero(key);
        }
    }

    public void UnlockWithPassword(string folderPath, string password)
    {
        _auth.AuthenticatePassword(password);
        UnlockCore(folderPath);
    }

    public void UnlockWithRecoveryCode(string folderPath, string recoveryCode)
    {
        var secret = _auth.AuthenticateRecoveryCode(recoveryCode);
        SecretBuffer.Zero(secret);
        UnlockCore(folderPath);
    }

    public void UnlockWithRecoveryKeyFile(string folderPath, string recoveryKeyFilePath, string? filePassword = null)
    {
        var key = RecoveryKeyFile.Read(DurableFile.ReadAllText(recoveryKeyFilePath), filePassword, _kdf);
        try
        {
            var secret = _auth.AuthenticateRecoveryKey(key);
            SecretBuffer.Zero(secret);
            UnlockCore(folderPath);
        }
        finally
        {
            SecretBuffer.Zero(key);
        }
    }

    public void ChangePassword(string currentPassword, string newPassword)
    {
        ArgumentException.ThrowIfNullOrEmpty(newPassword);
        var appSecret = _auth.UnwrapWithPassword(currentPassword);
        try
        {
            var config = _gate.Load();
            config.PasswordWrap = PasswordWrap.Wrap(newPassword, appSecret, _kdf);
            _gate.Save(config);
        }
        finally
        {
            SecretBuffer.Zero(appSecret);
        }
    }

    public void ResetPassword(string recoveryCode, string newPassword)
    {
        ArgumentException.ThrowIfNullOrEmpty(newPassword);
        var key = RecoveryCode.Parse(recoveryCode);
        try
        {
            var appSecret = _auth.AuthenticateRecoveryKey(key);
            try
            {
                var config = _gate.Load();
                config.PasswordWrap = PasswordWrap.Wrap(newPassword, appSecret, _kdf);
                _gate.Save(config);
            }
            finally
            {
                SecretBuffer.Zero(appSecret);
            }
        }
        finally
        {
            SecretBuffer.Zero(key);
        }
    }

    public void DeepLock(string folderPath)
    {
        _gate.EnsureOpen();
        _vault.Refuse();
    }

    public IReadOnlyList<RecoverySnapshot> ListItems()
    {
        IReadOnlyList<RecoverySnapshot> journalItems = [];
        try
        {
            if (_journal.Exists)
            {
                journalItems = _journal.Load().Items;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException or InvalidDataException)
        {
            // Journal unreadable: recovery-folder snapshots remain the source of truth.
        }

        return SnapshotMerge.Merge(_snapshots.ReadAll(), journalItems);
    }

    /// <summary>
    /// Password-free restore of every Quick Lock item that is not already unlocked.
    /// Used before uninstall. If any item fails, the caller must leave Nlock installed.
    /// </summary>
    public RestoreReport RestoreAllForUninstall()
    {
        using var busy = OperationLock.Acquire(_paths.RecoveryFolder);
        var report = _quickLock.Restore.RestoreAllLocked();
        foreach (var snapshot in report.Restored)
        {
            try
            {
                _journal.Upsert(snapshot);
            }
            catch (Exception)
            {
                // Recovery snapshots remain the password-free source of truth.
            }
        }

        return report;
    }

    /// <summary>
    /// Gives a folder stuck in FailedNeedsRepair its original access back. Lock it again afterwards if wanted.
    /// </summary>
    public RecoverySnapshot Repair(string itemId)
    {
        using var busy = OperationLock.Acquire(_paths.RecoveryFolder);
        var snapshot = ListItems().FirstOrDefault(s => s.ItemId == itemId)
            ?? throw new InvalidOperationException("No lock record " + itemId);
        if (snapshot.State is ItemState.Unlocked or ItemState.Orphaned)
        {
            throw new InvalidOperationException($"Item is {snapshot.State}; nothing to repair.");
        }

        _quickLock.Unlock(snapshot);
        return snapshot;
    }

    /// <summary>
    /// Points an orphaned record at the folder's new location.
    /// </summary>
    public RecoverySnapshot Relink(string itemId, string newPath)
    {
        using var busy = OperationLock.Acquire(_paths.RecoveryFolder);
        var snapshot = ListItems().FirstOrDefault(s => s.ItemId == itemId)
            ?? throw new InvalidOperationException("No lock record " + itemId);
        if (snapshot.State != ItemState.Orphaned)
        {
            throw new InvalidOperationException("Only orphaned items can be relinked.");
        }

        var full = Path.GetFullPath(newPath);
        if (!Directory.Exists(full))
        {
            throw new InvalidOperationException("Folder does not exist: " + full);
        }

        var moved = snapshot.WithPath(full);
        var locked = moved.Action is QuickLockAction.Hide
            ? _platform.Attributes.Get(full).HasFlag(FileAttributes.Hidden)
            : _platform.Access.LooksLocked(full);
        moved.State = locked ? ItemState.Locked : ItemState.Unlocked;
        moved.LastError = null;
        _snapshots.Write(moved);
        try
        {
            _journal.Upsert(moved);
        }
        catch (Exception)
        {
            // Recovery snapshots remain the password-free source of truth.
        }

        return moved;
    }

    public void Dispose()
    {
    }

    private void BindRecoveryFolder(string recoveryFolder)
    {
        _paths = new NlockPaths(_paths.DataDirectory, recoveryFolder);
        Directory.CreateDirectory(_paths.RecoveryFolder);
        _policy = new PathPolicy(_platform, _paths);
        _snapshots = new SnapshotStore(_paths.RecoveryFolder);
        _quickLock = new QuickLockEngine(_platform, _snapshots, _journal);
        _selfHeal = new CrashSelfHeal(_platform, _journal, _snapshots, _quickLock, _vault, _paths.DataDirectory);
    }

    private void UnlockCore(string folderPath)
    {
        using var busy = OperationLock.Acquire(_paths.RecoveryFolder);
        var snapshot = FindSnapshot(folderPath)
            ?? throw new InvalidOperationException("No lock snapshot for " + folderPath);
        _quickLock.Unlock(snapshot);
    }

    private void EnsureNotAlreadyLocked(string folderPath)
    {
        var full = Path.GetFullPath(folderPath);
        var identity = TryReadIdentity(full);
        var open = ListItems().FirstOrDefault(s =>
            s.State is not (ItemState.Unlocked or ItemState.Orphaned)
            && (string.Equals(Path.GetFullPath(s.Path), full, StringComparison.OrdinalIgnoreCase)
                || (identity is not null && s.FileId != 0
                    && s.FileId == identity.FileId && s.VolumeSerial == identity.VolumeSerial)));
        if (open is not null)
        {
            throw new InvalidOperationException(
                $"This folder already has a lock record ({open.State}). Unlock or repair it first.");
        }

        if (_platform.Access.LooksLocked(full))
        {
            throw new InvalidOperationException(
                "This folder already looks locked. Unlock it, or restore its permissions, before locking it again.");
        }
    }

    private Platform.Identity.FileIdentity? TryReadIdentity(string full)
    {
        try
        {
            return _platform.Identity.Read(full);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private RecoverySnapshot? FindSnapshot(string folderPath)
    {
        var full = Path.GetFullPath(folderPath);
        return ListItems().FirstOrDefault(s =>
            string.Equals(Path.GetFullPath(s.Path), full, StringComparison.OrdinalIgnoreCase)
            && s.State != ItemState.Unlocked);
    }

    private static void WriteRecoveryReadme(string folder)
    {
        var readme = Path.Combine(folder, "README-recovery.txt");
        if (File.Exists(readme))
        {
            return;
        }

        DurableFile.WriteAllText(readme,
            """
            Nlock recovery
            Quick Lock restore does not need the master password.
            Use Nlock.Recovery.exe to restore from the snapshots folder.
            If a snapshot is missing: restore the DACL first, then attrib -s -h.
            Prefer icacls /restore from the icacls folder over icacls /reset.
            Deep Lock needs the master password or the Master Recovery Key.
            Before uninstalling, run: Nlock.Recovery uninstall-restore --yes
            """);
    }

    private static void CopyRecoveryTool(string folder)
    {
        foreach (var name in new[] { "Nlock.Recovery.exe", "Nlock.Recovery.dll", "Nlock.Recovery" })
        {
            var source = Path.Combine(AppContext.BaseDirectory, name);
            var dest = Path.Combine(folder, name);
            if (!File.Exists(source) || File.Exists(dest))
            {
                continue;
            }

            File.Copy(source, dest);
        }
    }
}
