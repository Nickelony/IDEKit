using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

/// <summary>
/// The Avalonia <see cref="Application"/> the headless test host runs, carrying the Fluent theme and the themes
/// of the tree list and of the drag and drop package, which its lookless controls need to realize their templates.
/// </summary>
/// <remarks>
/// The headless session constructs this type for the tests it dispatches, so the themes apply to every hosted control
/// without the suite touching a global application instance.
/// </remarks>
public sealed class AvaloniaTestApp : Application
{
	/// <summary>Builds the app builder the headless session uses.</summary>
	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<AvaloniaTestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

	/// <inheritdoc/>
	public override void Initialize()
	{
		Styles.Add(new FluentTheme());

		// The view draws its drop indicator with the controls of the drag and drop package, so that theme is included too.
		foreach (Uri theme in new[] { TreeListResourceKeys.ThemeUri, DragAndDropResourceKeys.ThemeUri })
			Styles.Add(new StyleInclude(theme) { Source = theme });
	}
}
