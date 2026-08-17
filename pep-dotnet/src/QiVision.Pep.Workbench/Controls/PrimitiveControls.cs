using System.Windows;
using System.Windows.Controls;
using QiVision.Pep.Workbench.Presentation;

namespace QiVision.Pep.Workbench.Controls;

/// <summary>Visual tone of a badge. Maps to a status token pair (foreground + subtle background).</summary>
public enum BadgeTone
{
    Neutral,
    Accent,
    Success,
    Warning,
    Error,
    Info,

    /// <summary>Deliberate operator intent — neither a warning nor an error.</summary>
    Canceled,

    /// <summary>The host is unreachable; the data on screen may be stale, not wrong.</summary>
    Offline
}

/// <summary>
/// StatusBadge — a small, non-interactive state marker with colour AND shape double coding: every
/// tone carries a default glyph so state survives grayscale rendering and colour-vision
/// deficiency. Lookless; the template lives in the theme dictionary.
/// </summary>
public sealed class StatusBadge : Control
{
    static StatusBadge() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(StatusBadge),
            new FrameworkPropertyMetadata(typeof(StatusBadge)));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(StatusBadge),
            new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ToneProperty =
        DependencyProperty.Register(nameof(Tone), typeof(BadgeTone), typeof(StatusBadge),
            new PropertyMetadata(BadgeTone.Neutral, OnGlyphInputsChanged));

    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(StatusBadge),
            new PropertyMetadata(null, OnGlyphInputsChanged));

    private static readonly DependencyPropertyKey EffectiveGlyphPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(EffectiveGlyph), typeof(string), typeof(StatusBadge),
            new PropertyMetadata("●"));

    public static readonly DependencyProperty EffectiveGlyphProperty = EffectiveGlyphPropertyKey.DependencyProperty;

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public BadgeTone Tone
    {
        get => (BadgeTone)GetValue(ToneProperty);
        set => SetValue(ToneProperty, value);
    }

    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    public string EffectiveGlyph => (string)GetValue(EffectiveGlyphProperty);

    private static void OnGlyphInputsChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var badge = (StatusBadge)sender;
        badge.SetValue(EffectiveGlyphPropertyKey, badge.Glyph ?? DefaultGlyph(badge.Tone));
    }

    /// <summary>One shape per tone family. Text glyphs, not an icon font, so they render everywhere.</summary>
    internal static string DefaultGlyph(BadgeTone tone) => tone switch
    {
        BadgeTone.Success => "✓",
        BadgeTone.Warning => "▲",
        BadgeTone.Error => "✕",
        BadgeTone.Info => "ℹ",
        BadgeTone.Accent => "◆",
        BadgeTone.Canceled => "⊘",
        BadgeTone.Offline => "⏻",
        _ => "●"
    };
}

/// <summary>Card / section container with an optional header, description and action slot.</summary>
public sealed class Card : ContentControl
{
    static Card() =>
        DefaultStyleKeyProperty.OverrideMetadata(typeof(Card), new FrameworkPropertyMetadata(typeof(Card)));

    public static readonly DependencyProperty HeaderProperty =
        DependencyProperty.Register(nameof(Header), typeof(string), typeof(Card), new PropertyMetadata(null));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(Card), new PropertyMetadata(null));

    public static readonly DependencyProperty HeaderActionsProperty =
        DependencyProperty.Register(nameof(HeaderActions), typeof(object), typeof(Card), new PropertyMetadata(null));

    public string? Header
    {
        get => (string?)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public object? HeaderActions
    {
        get => GetValue(HeaderActionsProperty);
        set => SetValue(HeaderActionsProperty, value);
    }
}

/// <summary>PageHeader — title, subtitle, page status badge and the page's command slot.</summary>
public sealed class PageHeader : Control
{
    static PageHeader() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(PageHeader),
            new FrameworkPropertyMetadata(typeof(PageHeader)));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(PageHeader), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SubtitleProperty =
        DependencyProperty.Register(nameof(Subtitle), typeof(string), typeof(PageHeader), new PropertyMetadata(null));

    public static readonly DependencyProperty CommandsProperty =
        DependencyProperty.Register(nameof(Commands), typeof(object), typeof(PageHeader), new PropertyMetadata(null));

    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(SurfaceStatus), typeof(PageHeader), new PropertyMetadata(null));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Subtitle
    {
        get => (string?)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }

    public object? Commands
    {
        get => GetValue(CommandsProperty);
        set => SetValue(CommandsProperty, value);
    }

    public SurfaceStatus? Status
    {
        get => (SurfaceStatus?)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }
}

/// <summary>
/// SurfaceStateHost — the single reusable implementation of the eight-state contract.
///
/// A page hands it a <see cref="SurfaceStatus"/> and its normal content; the host decides what the
/// user sees:
///   Loading                                  → LoadingState, content hidden
///   Empty                                    → EmptyState, content hidden
///   ExecutionError                           → banner + retry affordance, content hidden
///   Ready                                    → content
///   ValidationError / Conflict / Stale /
///   Offline                                  → banner ABOVE the content, content still visible
///
/// Keeping content visible under ValidationError/Conflict/Stale/Offline is deliberate: an
/// operator resolving a conflict needs to see the selections that caused it, and offline data is
/// outdated, not wrong. Hiding content under ExecutionError is equally deliberate: a failed read
/// has nothing trustworthy to show. Read-only and disabled apply on top of whichever of the eight
/// applies — possible only because they are modifiers, not states.
/// </summary>
public sealed class SurfaceStateHost : ContentControl
{
    static SurfaceStateHost() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(SurfaceStateHost),
            new FrameworkPropertyMetadata(typeof(SurfaceStateHost)));

    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(
            nameof(Status),
            typeof(SurfaceStatus),
            typeof(SurfaceStateHost),
            new PropertyMetadata(null, OnStatusChanged));

    public static readonly DependencyProperty EmptyTitleProperty =
        DependencyProperty.Register(nameof(EmptyTitle), typeof(string), typeof(SurfaceStateHost),
            new PropertyMetadata("没有内容"));

    private static readonly DependencyPropertyKey ShowContentPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(ShowContent), typeof(bool), typeof(SurfaceStateHost),
            new PropertyMetadata(false));

    private static readonly DependencyPropertyKey ShowBannerPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(ShowBanner), typeof(bool), typeof(SurfaceStateHost),
            new PropertyMetadata(false));

    private static readonly DependencyPropertyKey ShowLoadingPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(ShowLoading), typeof(bool), typeof(SurfaceStateHost),
            new PropertyMetadata(false));

    private static readonly DependencyPropertyKey ShowEmptyPropertyKey =
        DependencyProperty.RegisterReadOnly(nameof(ShowEmpty), typeof(bool), typeof(SurfaceStateHost),
            new PropertyMetadata(false));

    public static readonly DependencyProperty ShowContentProperty = ShowContentPropertyKey.DependencyProperty;
    public static readonly DependencyProperty ShowBannerProperty = ShowBannerPropertyKey.DependencyProperty;
    public static readonly DependencyProperty ShowLoadingProperty = ShowLoadingPropertyKey.DependencyProperty;
    public static readonly DependencyProperty ShowEmptyProperty = ShowEmptyPropertyKey.DependencyProperty;

    public SurfaceStatus? Status
    {
        get => (SurfaceStatus?)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public string EmptyTitle
    {
        get => (string)GetValue(EmptyTitleProperty);
        set => SetValue(EmptyTitleProperty, value);
    }

    public bool ShowContent => (bool)GetValue(ShowContentProperty);

    public bool ShowBanner => (bool)GetValue(ShowBannerProperty);

    public bool ShowLoading => (bool)GetValue(ShowLoadingProperty);

    public bool ShowEmpty => (bool)GetValue(ShowEmptyProperty);

    private static void OnStatusChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var host = (SurfaceStateHost)sender;
        var status = args.NewValue as SurfaceStatus;
        var state = status?.State ?? WorkbenchSurfaceState.Loading;

        host.SetValue(ShowLoadingPropertyKey, state == WorkbenchSurfaceState.Loading);
        host.SetValue(ShowEmptyPropertyKey, state == WorkbenchSurfaceState.Empty);

        host.SetValue(
            ShowContentPropertyKey,
            state is WorkbenchSurfaceState.Ready
                or WorkbenchSurfaceState.ValidationError
                or WorkbenchSurfaceState.Conflict
                or WorkbenchSurfaceState.Stale
                or WorkbenchSurfaceState.Offline);

        host.SetValue(
            ShowBannerPropertyKey,
            state is WorkbenchSurfaceState.ValidationError
                or WorkbenchSurfaceState.Conflict
                or WorkbenchSurfaceState.Stale
                or WorkbenchSurfaceState.Offline
                or WorkbenchSurfaceState.ExecutionError);
    }
}

/// <summary>ErrorBanner: renders one SurfaceStatus as an inline banner with stable codes verbatim.</summary>
public sealed class ErrorBanner : Control
{
    static ErrorBanner() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(ErrorBanner),
            new FrameworkPropertyMetadata(typeof(ErrorBanner)));

    public static readonly DependencyProperty StatusProperty =
        DependencyProperty.Register(nameof(Status), typeof(SurfaceStatus), typeof(ErrorBanner),
            new PropertyMetadata(null));

    public SurfaceStatus? Status
    {
        get => (SurfaceStatus?)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }
}

/// <summary>EmptyState — an explicit "nothing here, and that is a legitimate answer" surface.</summary>
public sealed class EmptyState : Control
{
    static EmptyState() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(EmptyState),
            new FrameworkPropertyMetadata(typeof(EmptyState)));

    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.Register(nameof(Title), typeof(string), typeof(EmptyState),
            new PropertyMetadata("没有内容"));

    public static readonly DependencyProperty DescriptionProperty =
        DependencyProperty.Register(nameof(Description), typeof(string), typeof(EmptyState),
            new PropertyMetadata(null));

    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(EmptyState),
            new PropertyMetadata("○"));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string? Description
    {
        get => (string?)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public string Glyph
    {
        get => (string)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }
}

/// <summary>LoadingState — indeterminate progress plus the reason, so a spinner is never anonymous.</summary>
public sealed class LoadingState : Control
{
    static LoadingState() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(LoadingState),
            new FrameworkPropertyMetadata(typeof(LoadingState)));

    public static readonly DependencyProperty MessageProperty =
        DependencyProperty.Register(nameof(Message), typeof(string), typeof(LoadingState),
            new PropertyMetadata("加载中…"));

    public string Message
    {
        get => (string)GetValue(MessageProperty);
        set => SetValue(MessageProperty, value);
    }
}

/// <summary>SearchBox — a TextBox with a glyph and placeholder.</summary>
public sealed class SearchBox : Control
{
    static SearchBox() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(SearchBox),
            new FrameworkPropertyMetadata(typeof(SearchBox)));

    public static readonly DependencyProperty TextProperty =
        DependencyProperty.Register(nameof(Text), typeof(string), typeof(SearchBox),
            new FrameworkPropertyMetadata(string.Empty, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty PlaceholderProperty =
        DependencyProperty.Register(nameof(Placeholder), typeof(string), typeof(SearchBox),
            new PropertyMetadata("搜索…"));

    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public string Placeholder
    {
        get => (string)GetValue(PlaceholderProperty);
        set => SetValue(PlaceholderProperty, value);
    }
}

/// <summary>PropertyPanel row: a label / value pair; digests and ids must set IsMonospace.</summary>
public sealed class PropertyRow : Control
{
    static PropertyRow() =>
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(PropertyRow),
            new FrameworkPropertyMetadata(typeof(PropertyRow)));

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(PropertyRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(string), typeof(PropertyRow), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IsMonospaceProperty =
        DependencyProperty.Register(nameof(IsMonospace), typeof(bool), typeof(PropertyRow), new PropertyMetadata(false));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Value
    {
        get => (string)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Digests, ids and paths must be monospace so two similar values stay distinguishable.</summary>
    public bool IsMonospace
    {
        get => (bool)GetValue(IsMonospaceProperty);
        set => SetValue(IsMonospaceProperty, value);
    }
}
