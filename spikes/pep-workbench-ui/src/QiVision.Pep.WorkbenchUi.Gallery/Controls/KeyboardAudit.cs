using System.Windows;

namespace QiVision.Pep.WorkbenchUi.Gallery.Controls;

/// <summary>
/// Declarative keyboard-audit contract for the render self-test (RV-PEPUIVIS-P1-01).
///
/// The keyboard gate must not derive its expectations from the very properties it is auditing:
/// an expected set computed from Focusable/IsTabStop silently shrinks when a control regresses,
/// and the gate proves itself. These attached properties are the independent declaration instead —
/// XAML states which controls are the page's REQUIRED keyboard actions, and the probe then asserts,
/// for each visible marked control, that IsEnabled holds and that its keyboard entry is real:
/// either the control is its own tab stop (Focusable + IsTabStop) and a real TraversalRequest walk
/// visits it, or — for item-hosting controls whose WPF framework metadata deliberately defaults
/// IsTabStop=false (ListBox, DataGrid: one tab group, the focused item is the entry) — a visited
/// stop lies strictly inside it.
///
/// A genuinely read-only page declares that fact explicitly with <see cref="DeclaresNoActionsProperty"/>
/// on its template root; an empty runtime set is never treated as an implicit exemption.
/// </summary>
public static class KeyboardAudit
{
    /// <summary>Marks a control as one of the page's required keyboard actions.</summary>
    public static readonly DependencyProperty IsRequiredProperty =
        DependencyProperty.RegisterAttached(
            "IsRequired",
            typeof(bool),
            typeof(KeyboardAudit),
            new PropertyMetadata(false));

    /// <summary>
    /// Explicit declaration, on a page's template root, that the page intentionally has zero
    /// required keyboard actions (read-only listings, or actions deliberately disabled in the
    /// spike). Without this, a page with no marked controls fails the gate.
    /// </summary>
    public static readonly DependencyProperty DeclaresNoActionsProperty =
        DependencyProperty.RegisterAttached(
            "DeclaresNoActions",
            typeof(bool),
            typeof(KeyboardAudit),
            new PropertyMetadata(false));

    public static bool GetIsRequired(DependencyObject element) => (bool)element.GetValue(IsRequiredProperty);

    public static void SetIsRequired(DependencyObject element, bool value) => element.SetValue(IsRequiredProperty, value);

    public static bool GetDeclaresNoActions(DependencyObject element) => (bool)element.GetValue(DeclaresNoActionsProperty);

    public static void SetDeclaresNoActions(DependencyObject element, bool value) => element.SetValue(DeclaresNoActionsProperty, value);
}
