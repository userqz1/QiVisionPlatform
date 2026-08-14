using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace QiVision.Pep.WorkbenchUi.Core.Mvvm;

/// <summary>
/// Minimal INotifyPropertyChanged base. Hand-written on purpose: this spike must not introduce a
/// third-party MVVM toolkit or a source generator dependency (scope rule 8).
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
