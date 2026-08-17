using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
// Unqualified `Application` in this assembly resolves to the QiVision.Pep.Application NAMESPACE.
using WpfApplication = System.Windows.Application;
using QiVision.Pep.Domain.Operations;
using QiVision.Pep.Workbench.Presentation;
using QiVision.Pep.Workbench.UiModels;

namespace QiVision.Pep.Workbench.Controls;

/// <summary>true → Visible, false → Collapsed.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is Visibility.Visible;
}

public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;
}

/// <summary>Non-null / non-empty → Visible.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        null => Visibility.Collapsed,
        string text => string.IsNullOrWhiteSpace(text) ? Visibility.Collapsed : Visibility.Visible,
        System.Collections.ICollection collection => collection.Count == 0 ? Visibility.Collapsed : Visibility.Visible,
        _ => Visibility.Visible
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

public sealed class IsSameReferenceConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values.Length == 2 && ReferenceEquals(values[0], values[1]);

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Maps a presentation value to a <see cref="BadgeTone"/>.
///
/// Every branch here is over a CLOSED enum defined by this project or by the contract; an
/// unrecognised value degrades to Neutral rather than guessing. No branch inspects message text.
/// </summary>
public sealed class ToneConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        WorkbenchSurfaceState state => state switch
        {
            WorkbenchSurfaceState.Ready => BadgeTone.Success,
            WorkbenchSurfaceState.Loading => BadgeTone.Info,
            WorkbenchSurfaceState.Empty => BadgeTone.Neutral,
            WorkbenchSurfaceState.ValidationError => BadgeTone.Error,
            WorkbenchSurfaceState.Conflict => BadgeTone.Warning,
            WorkbenchSurfaceState.ExecutionError => BadgeTone.Error,
            WorkbenchSurfaceState.Offline => BadgeTone.Offline,
            WorkbenchSurfaceState.Stale => BadgeTone.Warning,
            _ => BadgeTone.Neutral
        },
        UiSeverity severity => severity switch
        {
            UiSeverity.Error => BadgeTone.Error,
            UiSeverity.Warning => BadgeTone.Warning,
            UiSeverity.Info => BadgeTone.Info,
            _ => BadgeTone.Neutral
        },
        StageRowOutcome outcome => outcome switch
        {
            StageRowOutcome.Passed => BadgeTone.Success,
            StageRowOutcome.Running => BadgeTone.Info,
            StageRowOutcome.Failed => BadgeTone.Error,
            StageRowOutcome.Canceled => BadgeTone.Canceled,
            StageRowOutcome.NotRun => BadgeTone.Neutral,
            _ => BadgeTone.Neutral
        },
        DerivationState state => state switch
        {
            DerivationState.Succeeded => BadgeTone.Success,
            DerivationState.Failed => BadgeTone.Error,
            DerivationState.Canceled => BadgeTone.Canceled,
            DerivationState.CancelRequested => BadgeTone.Warning,
            DerivationState.Running or DerivationState.Queued or DerivationState.Initializing => BadgeTone.Info,
            _ => BadgeTone.Neutral
        },
        PublishState state => state switch
        {
            PublishState.Succeeded => BadgeTone.Success,
            PublishState.Failed => BadgeTone.Error,
            _ => BadgeTone.Info
        },
        CandidateStorageState state => state switch
        {
            CandidateStorageState.Sealed => BadgeTone.Success,
            CandidateStorageState.Quarantined => BadgeTone.Error,
            CandidateStorageState.Staging => BadgeTone.Info,
            _ => BadgeTone.Neutral
        },
        bool flag => flag ? BadgeTone.Warning : BadgeTone.Neutral,
        _ => BadgeTone.Neutral
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Resolves a tone (or a value the ToneConverter understands) to its status brush.
/// ConverterParameter "bg" selects the subtle background half of the token pair.
/// Colour is never the only carrier of meaning — badges also render a per-tone glyph.
/// </summary>
public sealed class ToneToBrushConverter : IValueConverter
{
    private static readonly ToneConverter Tones = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var tone = value as BadgeTone? ?? (BadgeTone)Tones.Convert(value, typeof(BadgeTone), null, culture);
        var wantsBackground = string.Equals(parameter as string, "bg", StringComparison.OrdinalIgnoreCase);
        var key = tone switch
        {
            BadgeTone.Success => wantsBackground ? "Brush.Status.SuccessSubtle" : "Brush.Status.Success",
            BadgeTone.Warning => wantsBackground ? "Brush.Status.WarningSubtle" : "Brush.Status.Warning",
            BadgeTone.Error => wantsBackground ? "Brush.Status.ErrorSubtle" : "Brush.Status.Error",
            BadgeTone.Info => wantsBackground ? "Brush.Status.InfoSubtle" : "Brush.Status.Info",
            BadgeTone.Accent => wantsBackground ? "Brush.Accent.Subtle" : "Brush.Accent.Default",
            BadgeTone.Canceled => wantsBackground ? "Brush.Status.CanceledSubtle" : "Brush.Status.Canceled",
            BadgeTone.Offline => wantsBackground ? "Brush.Status.OfflineSubtle" : "Brush.Status.Offline",
            _ => wantsBackground ? "Brush.Status.NeutralSubtle" : "Brush.Status.Neutral"
        };

        return WpfApplication.Current?.TryFindResource(key) as Brush ?? Brushes.Transparent;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Shape channel for a pipeline stage row, so outcome survives grayscale.</summary>
public sealed class StageGlyphConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is StageRowOutcome outcome
            ? outcome switch
            {
                StageRowOutcome.Passed => "✓",
                StageRowOutcome.Running => "◐",
                StageRowOutcome.Failed => "✕",
                StageRowOutcome.Canceled => "⊘",
                _ => "○"
            }
            : "○";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Elides a tagged digest for a narrow column; the full value stays in the tooltip.</summary>
public sealed class DigestConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var text = value?.ToString() ?? string.Empty;
        return text.Length <= 20 ? text : text[..14] + "…" + text[^4..];
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Prints the discoverable Ctrl+N chord for the first nine navigation entries.</summary>
public sealed class NavShortcutConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int index && index is >= 0 and < 9 ? $"Ctrl+{index + 1}" : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
