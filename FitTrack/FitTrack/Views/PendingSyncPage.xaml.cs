using FitTrack.ViewModels;

namespace FitTrack.Views;

public partial class PendingSyncPage : ContentPage
{
    private readonly PendingSyncViewModel _viewModel;

    public PendingSyncPage(PendingSyncViewModel viewModel)
    {
        _viewModel = viewModel;
        BindingContext = viewModel;
        InitializeComponent();
    }

    // Reload when returning from the login page, so the list is never stale.
    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.LoadCommand.Execute(null);
    }
}
