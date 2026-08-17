using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace QiVision.Pep.Workbench.Mvvm;

/// <summary>
/// Minimal INotifyPropertyChanged base. Hand-written on purpose: the production Workbench carries
/// no third-party MVVM toolkit and no source-generator dependency.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        RaisePropertyChanged(propertyName);
        return true;
    }

    protected void RaisePropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
