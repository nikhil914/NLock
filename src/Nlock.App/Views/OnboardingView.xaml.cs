using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Nlock.App.ViewModels;

namespace Nlock.App.Views;

public partial class OnboardingView : UserControl
{
    public OnboardingView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private OnboardingViewModel? ViewModel => DataContext as OnboardingViewModel;

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is OnboardingViewModel oldVm)
        {
            oldVm.PropertyChanged -= ViewModelOnPropertyChanged;
        }

        if (e.NewValue is OnboardingViewModel newVm)
        {
            newVm.PropertyChanged += ViewModelOnPropertyChanged;
            ShowStep(newVm.Step);
        }
    }

    private void ViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(OnboardingViewModel.Step) && ViewModel is not null)
        {
            ShowStep(ViewModel.Step);
        }
    }

    private void ShowStep(int step)
    {
        Step1Panel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        Step2Panel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        Step3Panel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void PasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.Password = PasswordBox.Password;
        }
    }

    private void ConfirmPasswordBox_PasswordChanged(object sender, RoutedEventArgs e)
    {
        if (ViewModel is not null)
        {
            ViewModel.ConfirmPassword = ConfirmPasswordBox.Password;
        }
    }
}
