using System.Windows;
// Unqualified `Application` in this assembly resolves to the QiVision.Pep.Application NAMESPACE.
using WpfApplication = System.Windows.Application;
using QiVision.Pep.Workbench.ViewModels;

namespace QiVision.Pep.Workbench;

/// <summary>
/// Swaps the colour-token dictionary at runtime. This works only because every consumer references
/// tokens through DynamicResource.
///
/// The swap sets <c>Source</c> on the EXISTING dictionary instance rather than replacing the entry
/// in MergedDictionaries. Replacing the instance looks equivalent and is not: elements that already
/// resolved a token hold a deferred reference into the old dictionary, and removing it from the
/// merge list leaves those references dangling. Reassigning Source reloads content in place, so the
/// references stay valid and simply re-resolve.
///
/// The theme dictionary is pinned at a known index so the swap cannot reorder the rest of the merge
/// list: control styles must continue to resolve after tokens, or a BasedOn chain would break.
/// </summary>
public static class WorkbenchThemeManager
{
    private const int ThemeDictionaryIndex = 0;

    private static readonly Uri DarkTokens =
        new("pack://application:,,,/QiVision.Pep.Workbench;component/Themes/Tokens.Dark.xaml");

    private static readonly Uri LightTokens =
        new("pack://application:,,,/QiVision.Pep.Workbench;component/Themes/Tokens.Light.xaml");

    /// <summary>Matches the dictionary App.xaml merges at index 0.</summary>
    public static AppTheme Current { get; private set; } = AppTheme.Dark;

    public static void Apply(AppTheme theme, ResourceDictionary target)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (theme == Current)
        {
            return;
        }

        if (target.MergedDictionaries.Count <= ThemeDictionaryIndex)
        {
            target.MergedDictionaries.Insert(
                ThemeDictionaryIndex,
                new ResourceDictionary { Source = theme == AppTheme.Dark ? DarkTokens : LightTokens });
        }
        else
        {
            target.MergedDictionaries[ThemeDictionaryIndex].Source =
                theme == AppTheme.Dark ? DarkTokens : LightTokens;
        }

        Current = theme;
    }

    public static void Apply(AppTheme theme)
    {
        if (WpfApplication.Current is { } application)
        {
            Apply(theme, application.Resources);
        }
    }
}
