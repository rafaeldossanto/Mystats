using System.Windows;
using System.Windows.Controls;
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
        }

        _wallet = wallet;
        if (_wallet is not null)
        {
            _wallet.Paid += OnPaid;
        }
    }

    private void OnPaid(object? sender, EventArgs e) => Paper.Burst();
}
