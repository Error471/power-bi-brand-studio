using System.Windows.Controls;
using System.Windows.Input;
using BrandStudio.App.ViewModels;

namespace BrandStudio.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        // Ctrl+S guarda la configuración
        InputBindings.Add(new KeyBinding { Key = Key.S, Modifiers = ModifierKeys.Control, Command = new ForwardCommand(() => (DataContext as SettingsViewModel)?.SaveCommand) });
    }

    private sealed class ForwardCommand(Func<ICommand?> target) : ICommand
    {
        public event EventHandler? CanExecuteChanged { add => CommandManager.RequerySuggested += value; remove => CommandManager.RequerySuggested -= value; }
        public bool CanExecute(object? parameter) => target()?.CanExecute(parameter) == true;
        public void Execute(object? parameter) => target()?.Execute(parameter);
    }
}
