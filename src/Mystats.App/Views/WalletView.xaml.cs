using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Mystats.App.ViewModels;

namespace Mystats.App.Views;

/// <summary>The wallet of the Finance page: the credit cards and their bills in a wallet that opens.</summary>
public partial class WalletView : UserControl
{
    private WalletViewModel? _wallet;

    /// <summary>Creates the wallet.</summary>
    public WalletView()
    {
        InitializeComponent();

        // The view model outlives the view, so it is only listened to while the view is on screen.
        Loaded += (_, _) => Listen(DataContext as WalletViewModel);
        Unloaded += (_, _) => Listen(null);
        DataContextChanged += (_, e) => Listen(IsLoaded ? e.NewValue as WalletViewModel : null);
    }

    private void Listen(WalletViewModel? wallet)
    {
        if (_wallet is not null)
        {
            _wallet.Paid -= OnPaid;
            if (_wallet.Sheet is { } old)
            {
                old.PropertyChanged -= OnSheetChanged;
            }
        }

        _wallet = wallet;
        if (_wallet is not null)
        {
            _wallet.Paid += OnPaid;
            if (_wallet.Sheet is { } sheet)
            {
                sheet.PropertyChanged += OnSheetChanged;
            }
        }
    }

    // The sheet asks for a code, so the keyboard goes there when it opens and returns to the wallet when it closes.
    private void OnSheetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is PaymentSheetViewModel sheet && e.PropertyName is nameof(PaymentSheetViewModel.IsOpen) or nameof(PaymentSheetViewModel.Step))
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _ = !sheet.IsOpen ? Focus() : sheet.Step == PaymentStep.Code && CodeInput.Focus());
        }
    }

    private void OnShadeClick(object sender, MouseButtonEventArgs e) => _wallet?.Sheet?.CloseCommand.Execute(null);

    private void OnPaid(object? sender, EventArgs e) => Paper.Burst();
}
