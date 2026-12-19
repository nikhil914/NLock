using CommunityToolkit.Mvvm.ComponentModel;
using Nlock.Journal.Schema;

namespace Nlock.App.ViewModels;

public sealed partial class FolderItemViewModel : ObservableObject
{
    public FolderItemViewModel(RecoverySnapshot snapshot)
    {
        Apply(snapshot);
    }

    public string ItemId { get; private set; } = string.Empty;
    public string Path { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public LockMode Mode { get; private set; }
    public QuickLockAction Action { get; private set; }
    public ItemState State { get; private set; }
    public DateTimeOffset UpdatedUtc { get; private set; }

    [ObservableProperty]
    private bool _isLocked;

    [ObservableProperty]
    private bool _isBusy;

    public string ModeLabel => Mode == LockMode.Deep ? "Deep Lock" : "Quick Lock";

    public string ActionLabel => Action switch
    {
        QuickLockAction.Hide => "Hide",
        QuickLockAction.Lock => "Lock",
        _ => "Hide & Lock"
    };

    public string StateLabel => State switch
    {
        ItemState.Locked => "Locked",
        ItemState.Unlocked => "Unlocked",
        ItemState.LockIntent => "Locking",
        ItemState.UnlockIntent => "Unlocking",
        ItemState.FailedNeedsRepair => "Needs repair",
        ItemState.Orphaned => "Missing",
        _ => State.ToString()
    };

    public bool CanToggle => State is ItemState.Locked
        or ItemState.Unlocked
        or ItemState.FailedNeedsRepair
        or ItemState.LockIntent
        or ItemState.UnlockIntent
        && !IsBusy;

    public bool NeedsRepair => State is ItemState.FailedNeedsRepair
        or ItemState.LockIntent
        or ItemState.UnlockIntent;

    public void Apply(RecoverySnapshot snapshot)
    {
        ItemId = snapshot.ItemId;
        Path = snapshot.Path;
        Name = GetDisplayName(snapshot.Path);
        Mode = snapshot.Mode;
        Action = snapshot.Action;
        State = snapshot.State;
        UpdatedUtc = snapshot.UpdatedUtc == default ? snapshot.CreatedUtc : snapshot.UpdatedUtc;
        IsLocked = snapshot.State is ItemState.Locked
            or ItemState.FailedNeedsRepair
            or ItemState.LockIntent
            or ItemState.UnlockIntent;
        OnPropertyChanged(nameof(ModeLabel));
        OnPropertyChanged(nameof(ActionLabel));
        OnPropertyChanged(nameof(StateLabel));
        OnPropertyChanged(nameof(CanToggle));
        OnPropertyChanged(nameof(NeedsRepair));
        OnPropertyChanged(nameof(Name));
        OnPropertyChanged(nameof(Path));
    }

    public bool Matches(string query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }

        return Name.Contains(query, StringComparison.OrdinalIgnoreCase)
            || Path.Contains(query, StringComparison.OrdinalIgnoreCase)
            || ModeLabel.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetDisplayName(string path)
    {
        var trimmed = path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        var name = System.IO.Path.GetFileName(trimmed);
        return string.IsNullOrWhiteSpace(name) ? path : name;
    }
}
