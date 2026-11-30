using System.Reflection;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Themes.Fluent;
using Nickelony.CodeKit.Editor.Avalonia;

namespace Nickelony.CodeKit.Testing;

/// <summary>
/// The Avalonia <see cref="Application"/> the headless test host runs, carrying the Fluent theme,
/// the AvaloniaEdit control themes and the theme of the editor package.
/// </summary>
/// <remarks>
/// The headless session constructs this type for the tests it dispatches, so the themes apply to every hosted
/// control without the suite touching a global application instance. Without the AvaloniaEdit theme, which is loaded
/// from the engine assembly's resource, a hosted <c>TextEditor</c> never realizes its template and its text
/// view never validates visual lines. <see cref="BuildAvaloniaApp"/> enables the Skia renderer on the headless platform
/// (<see cref="AvaloniaHeadlessPlatformOptions.UseHeadlessDrawing"/> is <see langword="false"/>), so mounted frames
/// carry real pixels.
/// </remarks>
public sealed class AvaloniaTestApp : Application
{
	private const string AvaloniaEditThemeUri = "avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml";

	/// <summary>
	/// Builds the app builder the headless session uses: Skia rendering over the headless platform, so mounted frames
	/// carry pixels.
	/// </summary>
	public static AppBuilder BuildAvaloniaApp() =>
		AppBuilder.Configure<AvaloniaTestApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

	/// <inheritdoc/>
	public override void Initialize()
	{
		Styles.Add(new FluentTheme());

		var editorThemeUri = new Uri(AvaloniaEditThemeUri);
		Styles.Add(new StyleInclude(editorThemeUri) { Source = editorThemeUri });

		// The theme of the editor package styles the find bar and the editors that ask for the surface style.
		Uri nickelonyEditorThemeUri = EditorResourceKeys.ThemeUri;
		Styles.Add(new StyleInclude(nickelonyEditorThemeUri) { Source = nickelonyEditorThemeUri });

		// The themes of the language-feature, Markdown, chat and document-view bindings join when the test project references them.
		IncludeIfReferenced("avares://Nickelony.CodeKit.LanguageFeatures.Avalonia/Themes/Generic.axaml");
		IncludeIfReferenced("avares://Nickelony.CodeKit.Markdown.Avalonia/Themes/Generic.axaml");
		IncludeIfReferenced("avares://Nickelony.CodeKit.Chat.Avalonia/Themes/Generic.axaml");
		IncludeIfReferenced("avares://Nickelony.CodeKit.Documents.Views.Avalonia/Themes/Generic.axaml");
	}

	private void IncludeIfReferenced(string themeAddress)
	{
		var themeUri = new Uri(themeAddress);

		try
		{
			// The asset loader finds the resources of an assembly that the process has loaded, and a reference of the project loads on first use.
			Assembly.Load(themeUri.Host);
			Styles.Add(new StyleInclude(themeUri) { Source = themeUri });
		}
		catch (FileNotFoundException)
		{
			// The assembly of the theme is not a reference of this test project.
		}
	}
}
