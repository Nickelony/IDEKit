using Avalonia;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Dock.Avalonia.Themes.Fluent;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia.Tests;

/// <summary>
/// The application of the headless session: the Fluent theme and the theme of Dock, which the controls of the dock need
/// to build their templates.
/// </summary>
public sealed class TestDockApplication : Application
{
	/// <summary>Builds the app builder the headless session uses.</summary>
	public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestDockApplication>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

	/// <inheritdoc/>
	public override void Initialize()
	{
		Styles.Add(new FluentTheme());
		Styles.Add(new DockFluentTheme());
	}
}
