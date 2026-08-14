using System.Windows;
using System.Windows.Input;
using QiVision.Pep.WorkbenchUi.Core.ViewModels;

namespace QiVision.Pep.WorkbenchUi.Gallery;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is ShellViewModel shell)
        {
            shell.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ShellViewModel.Theme))
                {
                    ThemeManager.Apply(shell.Theme);
                }
            };

            ThemeManager.Apply(shell.Theme);
        }
    }

    /// <summary>
    /// Ctrl+1..9 jumps directly to a navigation entry.
    ///
    /// Handled here rather than as nine KeyBindings so the mapping stays a single loop over the
    /// live page list — nine hard-coded bindings would silently mis-target the moment a page is
    /// inserted. Marking the event handled stops the digit reaching a focused text field.
    /// </summary>
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not ShellViewModel shell)
        {
            return;
        }

        if ((Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.Control)
        {
            return;
        }

        var index = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 0,
            Key.D2 or Key.NumPad2 => 1,
            Key.D3 or Key.NumPad3 => 2,
            Key.D4 or Key.NumPad4 => 3,
            Key.D5 or Key.NumPad5 => 4,
            Key.D6 or Key.NumPad6 => 5,
            Key.D7 or Key.NumPad7 => 6,
            Key.D8 or Key.NumPad8 => 7,
            Key.D9 or Key.NumPad9 => 8,
            _ => -1
        };

        if (index < 0 || index >= shell.Pages.Count)
        {
            return;
        }

        shell.CurrentPage = shell.Pages[index];
        e.Handled = true;
    }
}
