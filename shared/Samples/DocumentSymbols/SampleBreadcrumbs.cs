using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
#endif

namespace Nickelony.Samples;

/// <summary>Shows the symbol path of one editor's caret in a bar above the editor, over the symbols that the editor's outline shares.</summary>
internal sealed class SampleBreadcrumbs : IDisposable
{
	private readonly BreadcrumbBar _bar;
	private readonly BreadcrumbsController _controller;

	/// <param name="editor">The editor whose caret the path follows.</param>
	/// <param name="bar">The bar that shows the path; it outlives the language session, which hides it on disposal.</param>
	/// <param name="symbols">Keeps the symbols of the editor's document.</param>
	/// <param name="theme">The colors of the bar.</param>
	/// <param name="logger">Receives the controller's contained failures, or <see langword="null"/> to log nothing.</param>
	internal SampleBreadcrumbs(TextEditor editor, BreadcrumbBar bar, DocumentSymbolController symbols, SampleTheme theme, ILogger? logger = null)
	{
		_bar = bar;

		ApplyTheme(theme);
		SetShown(bar, true);

		_controller = BreadcrumbsControllerFactory.Create(textArea: editor.TextArea, symbols, bar, logger);
	}

	internal void ApplyTheme(SampleTheme theme)
	{
		_bar.Background = theme.Background.ToBrush();
		_bar.Foreground = theme.Foreground.ToBrush();

		// The segments take the colors when they are built, so the path on show is built again.
		_bar.ShowPath(_bar.Path);
	}

	public void Dispose()
	{
		_controller.Dispose();
		_bar.ShowPath([]);
		SetShown(_bar, false);
	}

	/// <summary>Shows or hides a bar, which an editor without symbols leaves hidden.</summary>
	internal static void SetShown(BreadcrumbBar bar, bool isShown)
	{
#if AVALONIAEDIT
		bar.IsVisible = isShown;
#else
		bar.Visibility = isShown ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
#endif
	}
}
