using Mystats.Core.Config;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Mystats.App.ViewModels;

/// <summary>
/// A secret in the Settings form. It shows only whether the secret is configured and where from; the value never
/// comes back from the store, and what the user types is cleared as soon as it is saved.
/// </summary>
public sealed partial class SecretFieldViewModel : ObservableObject
{
    private readonly Func<SecretSource?> _find;
    private readonly Action<string> _store;
    private readonly Action _delete;
    private readonly Action _changed;
    private readonly Func<string, Task<string?>>? _check;

    /// <summary>Creates the field of one of the fixed secrets.</summary>
    public SecretFieldViewModel(SecretKey key, string label, ISecretStore secrets, Action<SecretKey> changed)
        : this(label, () => secrets.GetSource(key), value => secrets.Set(key, value), () => secrets.Delete(key), () => changed(key))
    {
        Key = key;
        EnvironmentVariable = SecretCatalog.EnvironmentVariable(key);
    }

    /// <summary>
    /// Creates a field over any secret of the vault. <paramref name="check"/> looks at what was typed before it is stored and
    /// says what is wrong with it, or <c>null</c>.
    /// </summary>
    public SecretFieldViewModel(
        string label, Func<SecretSource?> find, Action<string> store, Action delete, Action changed, Func<string, Task<string?>>? check = null)
    {
        Label = label;
        _find = find;
        _store = store;
        _delete = delete;
        _changed = changed;
        _check = check;
        Refresh();
    }

    /// <summary>Which of the fixed secrets, or <c>null</c> for another one.</summary>
    public SecretKey? Key { get; }

    /// <summary>The display name, inside the section of the service it belongs to.</summary>
    public string Label { get; }

    /// <summary>The environment variable that can supply the secret, if any.</summary>
    public string? EnvironmentVariable { get; }

    /// <summary>"configurado (cofre)", "configurado (variável de ambiente)" or "não configurado".</summary>
    [ObservableProperty]
    private string _statusText = string.Empty;

    /// <summary>Whether the secret is configured, in the vault or by the environment variable.</summary>
    [ObservableProperty]
    private bool _isConfigured;

    /// <summary>Whether the box to type a value is on screen: always without a value, and after "Trocar" with one.</summary>
    [ObservableProperty]
    private bool _isEditing;

    /// <summary>Whether the field is asking if the value should really be deleted.</summary>
    [ObservableProperty]
    private bool _isConfirmingRemoval;

    /// <summary>Whether the secret is stored in the vault (so "Remover" applies).</summary>
    [ObservableProperty]
    private bool _canRemove;

    /// <summary>What the user typed. Cleared on save; never filled from the store.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _newValue = string.Empty;

    /// <summary>What went wrong with the last save or removal; empty when it went well (the status says it).</summary>
    [ObservableProperty]
    private string _message = string.Empty;

    /// <summary>What the field is waiting for before it stores the value; empty when it is not waiting.</summary>
    [ObservableProperty]
    private string _progress = string.Empty;

    /// <summary>Re-reads where the secret comes from and closes what was open.</summary>
    public void Refresh()
    {
        SecretSource? source = _find();
        StatusText = source switch
        {
            SecretSource.Vault => "configurado (cofre)",
            SecretSource.Environment => "configurado (variável de ambiente)",
            _ => "não configurado",
        };
        CanRemove = source == SecretSource.Vault;
        IsConfigured = source is not null;
        IsEditing = !IsConfigured;
        IsConfirmingRemoval = false;
    }

    /// <summary>Opens the box to type another value.</summary>
    [RelayCommand]
    private void Edit()
    {
        Message = string.Empty;
        IsConfirmingRemoval = false;
        IsEditing = true;
    }

    /// <summary>Closes the box, or the question about deleting, and changes nothing.</summary>
    [RelayCommand]
    private void Cancel()
    {
        NewValue = string.Empty;
        IsConfirmingRemoval = false;
        IsEditing = !IsConfigured;
    }

    /// <summary>Asks before deleting: a value deleted from the vault has to be copied from the service again.</summary>
    [RelayCommand]
    private void AskRemoval()
    {
        Message = string.Empty;
        IsConfirmingRemoval = true;
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        string value = NewValue.Trim();
        if (value.Length > 0 && _check is not null)
        {
            Message = string.Empty;
            Progress = "Conferindo…";
            string? problem = await _check(value);
            Progress = string.Empty;
            if (problem is not null)
            {
                // What was typed stays, to try again once the problem is solved on the other side.
                Message = problem;
                return;
            }
        }

        NewValue = string.Empty;
        if (value.Length == 0)
        {
            return;
        }

        try
        {
            _store(value);
        }
        catch (Exception ex) when (ex is MystatsConfigurationException or PlatformNotSupportedException)
        {
            Message = "Não foi possível gravar no cofre do Windows.";
            Refresh();
            return;
        }

        Message = string.Empty;
        Refresh();
        _changed();
    }

    private bool CanSave() => !string.IsNullOrWhiteSpace(NewValue);

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove()
    {
        NewValue = string.Empty;
        try
        {
            _delete();
        }
        catch (MystatsConfigurationException)
        {
            Message = "Não foi possível remover do cofre do Windows.";
            Refresh();
            return;
        }

        Message = string.Empty;
        Refresh();
        _changed();
    }

    partial void OnCanRemoveChanged(bool value) => RemoveCommand.NotifyCanExecuteChanged();
}
