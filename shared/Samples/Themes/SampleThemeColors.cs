#if AVALONIA
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using AvaloniaApplication = Avalonia.Application;
#else
using System.Windows;
using Nickelony.CodeKit.Editor.Wpf.Themes;
#endif // AVALONIA

namespace Nickelony.Samples;

/// <summary>
/// Writes the editor colors of the current theme into the resources of the application, and puts the theme files
/// back when the theme has none.
/// </summary>
/// <remarks>
/// The colors of an imported theme override the Light and Dark entries of the theme files for every editor
/// of the application, so the editors, their find matches, squiggles, margins and scroll bars take the imported look
/// without a restyle by the sample.
/// </remarks>
internal sealed class SampleThemeColors : IDisposable
{
	private IDisposable? _applied;

	/// <summary>
	/// Replaces the colors of the previous theme with those of a theme, or with none when the theme
	/// has no editor colors.
	/// </summary>
	/// <param name="theme">The theme that the editors show next.</param>
	internal void Apply(SampleTheme theme)
	{
		_applied?.Dispose();
		_applied = null;

		if (theme.EditorColors is not { } colors)
			return;

		// A host that runs the workbench without an application, such as a test, has no resources to write into.
#if AVALONIA
		if (AvaloniaApplication.Current is { } application)
			_applied = EditorThemeColorApplier.Apply(application.Resources, colors);
#else
		if (Application.Current is { } application)
			_applied = EditorThemeColorApplier.Apply(application.Resources, colors);
#endif // AVALONIA
	}

	public void Dispose()
	{
		_applied?.Dispose();
		_applied = null;
	}
}
