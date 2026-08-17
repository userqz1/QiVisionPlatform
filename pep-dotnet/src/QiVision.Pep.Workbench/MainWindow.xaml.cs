using System.Windows;
using System.Windows.Input;
using QiVision.Pep.Workbench.ViewModels;

namespace QiVision.Pep.Workbench;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // Ctrl+1..9 jump to a navigation entry. Registered in code because the target page is an
        // index into a runtime collection, which XAML KeyBinding cannot express directly.
        for (var index = 0; index < 9; index++)
        {
            var ordinal = index;
            InputBindings.Add(new KeyBinding(
                new RelayNavigate(() =>
                {
                    if (DataContext is ShellViewModel shell && ordinal < shell.Pages.Count)
                    {
                        shell.CurrentPage = shell.Pages[ordinal];
                    }
                }),
                Key.D1 + index,
                ModifierKeys.Control));
        }
    }

    /// <summary>Minimal always-executable command for the shell's navigation chords.</summary>
    private sealed class RelayNavigate(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();
    }
}
