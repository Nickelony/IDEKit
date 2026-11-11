using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;
#endif

namespace Nickelony.Samples;

/// <summary>Pins the header lines of the scopes that one editor's view is inside to the top of the view, over the symbols that the editor shares.</summary>
internal sealed class SampleStickyScroll : IDisposable
{
	private readonly StickyScrollStrip _strip = new();
	private readonly StickyScrollController _controller;

	/// <param name="editor">The editor whose view the strip covers.</param>
	/// <param name="symbols">Keeps the symbols of the editor's document.</param>
	/// <param name="theme">The colors of the strip.</param>
	/// <param name="logger">Receives the controller's contained failures, or <see langword="null"/> to log nothing.</param>
	internal SampleStickyScroll(TextEditor editor, DocumentSymbolController symbols, SampleTheme theme, ILogger? logger = null)
	{
		ApplyTheme(theme);
		_controller = StickyScrollControllerFactory.Create(textArea: editor.TextArea, symbols, strip: _strip, logger: logger);
	}

	internal void ApplyTheme(SampleTheme theme)
	{
		_strip.Background = theme.Surface.ToBrush();
		_strip.Foreground = theme.Foreground.ToBrush();

		// The rows take the background when they are built, so the headers on show are built again.
		_strip.ShowHeaders(_strip.Headers);
	}

	public void Dispose() => _controller.Dispose();
}
