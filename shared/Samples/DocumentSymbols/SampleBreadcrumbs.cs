using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Shows the symbol path of one editor's caret in a bar above the editor, over the symbols that the editor's
/// outline shares.
/// </summary>
internal sealed class SampleBreadcrumbs : IDisposable
{
	private readonly BreadcrumbBar _bar;
	private readonly BreadcrumbsController _controller;

	/// <param name="editor">The editor whose caret the path follows.</param>
	/// <param name="bar">
	/// The bar that shows the path; it outlives the language session, which hides it on disposal.
	/// </param>
	/// <param name="symbols">Keeps the symbols of the editor's document.</param>
	/// <param name="logger">
	/// Receives the controller's contained failures, or <see langword="null"/> to log nothing.
	/// </param>
	internal SampleBreadcrumbs(TextEditor editor, BreadcrumbBar bar, DocumentSymbolController symbols, ILogger? logger = null)
	{
		_bar = bar;

		SetShown(bar, true);

		_controller = BreadcrumbsControllerFactory.Create(editor: editor.GetCodeEditor(), symbols, bar, logger);
	}

	public void Dispose()
	{
		_controller.Dispose();
		_bar.SetSegments([]);
		SetShown(_bar, false);
	}

	/// <summary>Shows or hides a bar, which an editor without symbols leaves hidden.</summary>
	internal static void SetShown(BreadcrumbBar bar, bool isShown)
	{
#if AVALONIA
		bar.IsVisible = isShown;
#else
		bar.Visibility = isShown ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed;
#endif
	}
}
