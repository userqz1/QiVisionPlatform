using System.Globalization;
using System.Windows;
using System.Windows.Data;
using QiVision.Pep.WorkbenchUi.Core.Contracts;
using QiVision.Pep.WorkbenchUi.Core.Presentation;
using QiVision.Pep.WorkbenchUi.Core.UiModels;

namespace QiVision.Pep.WorkbenchUi.Gallery.Controls;

/// <summary>bool → Visibility. Inverted via ConverterParameter="invert".</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var flag = value is true;
        if (string.Equals(parameter as string, "invert", StringComparison.Ordinal))
        {
            flag = !flag;
        }

        return flag ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>Logical negation, for binding IsEnabled to an "is read-only / is busy" flag.</summary>
public sealed class InverseBooleanConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not true;
}

/// <summary>null / empty string → Collapsed.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var hasValue = value switch
        {
            null => false,
            string text => !string.IsNullOrWhiteSpace(text),
            System.Collections.ICollection collection => collection.Count > 0,
            _ => true
        };

        if (string.Equals(parameter as string, "invert", StringComparison.Ordinal))
        {
            hasValue = !hasValue;
        }

        return hasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>
/// Maps domain-ish enums to a <see cref="BadgeTone"/>.
///
/// This is the ONE place a tone decision is made, so "quarantined is a warning, not an error" is
/// stated once. A converter is the right home for it because it is a pure presentation mapping with
/// no state; putting it in XAML triggers would scatter it across every screen.
/// </summary>
public sealed class ToneConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        UiSurfaceState state => state switch
        {
            UiSurfaceState.Ready => BadgeTone.Success,
            UiSurfaceState.Warning => BadgeTone.Warning,
            UiSurfaceState.Invalid => BadgeTone.Error,
            UiSurfaceState.Conflict => BadgeTone.Warning,
            UiSurfaceState.Stale => BadgeTone.Warning,
            UiSurfaceState.Failed => BadgeTone.Error,
            UiSurfaceState.Empty => BadgeTone.Neutral,
            _ => BadgeTone.Info
        },

        UiSeverity severity => severity switch
        {
            UiSeverity.Error => BadgeTone.Error,
            UiSeverity.Warning => BadgeTone.Warning,
            _ => BadgeTone.Info
        },

        UiLogLevel level => level switch
        {
            UiLogLevel.Error => BadgeTone.Error,
            UiLogLevel.Warning => BadgeTone.Warning,
            UiLogLevel.Info => BadgeTone.Info,
            _ => BadgeTone.Neutral
        },

        PipelineStageOutcome outcome => outcome switch
        {
            PipelineStageOutcome.Passed => BadgeTone.Success,
            PipelineStageOutcome.Running => BadgeTone.Accent,
            PipelineStageOutcome.Failed => BadgeTone.Error,
            // Canceled is deliberate operator intent, not a degraded warning: it has its own status
            // family so a timeline never confuses "I stopped this" with "something needs attention".
            PipelineStageOutcome.Canceled => BadgeTone.Canceled,
            PipelineStageOutcome.Skipped => BadgeTone.Warning,
            _ => BadgeTone.Neutral
        },

        ConformanceOutcome outcome => outcome switch
        {
            ConformanceOutcome.Pass => BadgeTone.Success,
            ConformanceOutcome.Fail => BadgeTone.Error,
            // SKIPPED must never read as PASS (Application Contract §7, ConformanceProvider).
            ConformanceOutcome.Skipped => BadgeTone.Warning,
            _ => BadgeTone.Neutral
        },

        DashboardTileTone tone => tone switch
        {
            DashboardTileTone.Success => BadgeTone.Success,
            DashboardTileTone.Warning => BadgeTone.Warning,
            DashboardTileTone.Error => BadgeTone.Error,
            _ => BadgeTone.Neutral
        },

        CapabilityOrigin origin => origin switch
        {
            CapabilityOrigin.RootSelected => BadgeTone.Accent,
            CapabilityOrigin.RequiredClosure => BadgeTone.Info,
            _ => BadgeTone.Neutral
        },

        _ => BadgeTone.Neutral
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>
/// Maps a tone — or anything <see cref="ToneConverter"/> can reduce to one — straight to a brush.
///
/// It accepts the source enums directly rather than only <see cref="BadgeTone"/> because XAML cannot
/// chain two value converters in a single binding. Without this, every call site would need a
/// MultiBinding or an intermediate property, and the tone decision would start leaking into views.
/// </summary>
public sealed class ToneToBrushConverter : IValueConverter
{
    private static readonly ToneConverter ToneMapper = new();

    /// <summary>"fg" (default) or "bg".</summary>
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var tone = value is BadgeTone badge
            ? badge
            : (BadgeTone)ToneMapper.Convert(value, typeof(BadgeTone), null, culture);

        var wantsBackground = string.Equals(parameter as string, "bg", StringComparison.Ordinal);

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

        // TryFindResource against the live application keeps the value theme-reactive on the next
        // status change; a hard reference would freeze the badge to the theme active at load.
        return Application.Current?.TryFindResource(key) ?? DependencyProperty.UnsetValue;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>Equality test used by ItemsControl triggers (e.g. "is this the selected page?").</summary>
public sealed class IsEqualConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Equals(value, parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>
/// Reference identity between two bound values — "is this navigation item the current page?".
///
/// Reference equality, not Equals: page ViewModels are mutable objects with identity, and a value
/// comparison would either be wrong or force every page to implement equality it does not want.
/// </summary>
public sealed class IsSameReferenceConverter : IMultiValueConverter
{
    public object Convert(object?[] values, Type targetType, object? parameter, CultureInfo culture) =>
        values is { Length: 2 } && ReferenceEquals(values[0], values[1]);

    public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>Glyph for a pipeline stage outcome. Text, not an icon font, so it renders everywhere.</summary>
public sealed class StageGlyphConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        (value as PipelineStageOutcome?) switch
        {
            PipelineStageOutcome.Passed => "✓",
            PipelineStageOutcome.Running => "▶",
            PipelineStageOutcome.Failed => "✕",
            PipelineStageOutcome.Canceled => "⊘",
            PipelineStageOutcome.Skipped => "–",
            PipelineStageOutcome.NotApplicable => "○",
            _ => "○"
        };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>
/// Maps a navigation entry's alternation index to its visible shortcut hint ("Ctrl+1" … "Ctrl+9").
/// A shortcut a user cannot discover does not exist: the tooltip alone is not discovery, so the
/// hint is rendered directly in the expanded rail. Entries beyond nine get no hint — the window's
/// InputBindings stop at Ctrl+9 and inventing "Ctrl+10" would advertise a dead chord.
/// </summary>
public sealed class NavShortcutConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int index and >= 0 and < 9 ? $"Ctrl+{index + 1}" : string.Empty;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}

/// <summary>Truncates a long digest for inline display while keeping it copyable in a tooltip.</summary>
public sealed class DigestConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string text || text.Length <= 24)
        {
            return value ?? string.Empty;
        }

        return string.Concat(text.AsSpan(0, 21), "…");
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("One-way only.");
}
