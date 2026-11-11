using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

#endif

/// <summary>Creates a <see cref="StickyScrollController"/> that pins header lines over the top of a text area's view.</summary>
/// <remarks>
/// The controller must be created on the thread that owns the text area. The library pins nothing until a host calls <see cref="Create"/>,
/// so sticky scroll is off unless the host turns it on.
/// </remarks>
public static class StickyScrollControllerFactory
{
	/// <summary>Draws the pinned headers of the symbols of <paramref name="symbols"/> in <paramref name="strip"/>, over the text view.</summary>
	/// <param name="textArea">The text area whose view the strip covers and whose scrolling the headers follow.</param>
	/// <param name="symbols">The controller that keeps the symbols of the text area's document; the caller keeps it and disposes it.</param>
	/// <param name="strip">The strip that shows the headers; the factory adds it to the text view as a layer above the text.</param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the strip from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="symbols"/> or <paramref name="strip"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A click on a header scrolls the view so that the header sits right below the headers of the scopes around it. The factory gives the strip
	/// the line height of the text view and, unless the strip has a background of its own, the background of the editor that owns the text area.
	/// </remarks>
	public static StickyScrollController Create(
		TextArea textArea,
		DocumentSymbolController symbols,
		StickyScrollStrip strip,
		StickyScrollControllerOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(textArea);
		ArgumentNullException.ThrowIfNull(symbols);
		ArgumentNullException.ThrowIfNull(strip);

		TextView textView = textArea.TextView;
		var dispatcher = UiDispatcher.From(textArea.Dispatcher);
		StickyScrollController? controller = null;

		void HandleScrolled(object? sender, EventArgs e)
		{
			strip.RowHeight = textView.DefaultLineHeight;
			strip.TabSize = textArea.Options.IndentationSize;

			if (textView.GetDocumentLineByVisualTop(textView.ScrollOffset.Y) is { } line)
				controller?.HandleViewportChanged(line.LineNumber - 1);
		}

		void HandleHeaderClicked(object? sender, HeaderClickedEventArgs e) => controller?.Pick(e.Header);

		void ShowHeaders(IReadOnlyList<StickyScrollHeader> headers)
		{
			var editor = textArea.GetService(typeof(TextEditor)) as TextEditor;

			strip.EditorBackground = editor?.Background;
			strip.EditorForeground = editor?.Foreground;
			strip.EditorFontFamily = editor?.FontFamily;
			strip.EditorFontSize = editor?.FontSize ?? 12.0;

			strip.ShowHeaders(headers);
		}

		void ScrollToLine(int line)
		{
			double top = textView.GetVisualTopByDocumentLine(line + 1);

#if AVALONIAEDIT
			((IScrollable)textView).Offset = new Vector(textView.ScrollOffset.X, top);
#else
			((IScrollInfo)textView).SetVerticalOffset(top);
#endif

			// The text view applies the new offset at its next layout, so the headers are read again once that layout ran.
			dispatcher.Post(() => HandleScrolled(textView, EventArgs.Empty), UiDispatcherPriority.Background);
		}

		void Detach()
		{
			textView.ScrollOffsetChanged -= HandleScrolled;
			textView.VisualLinesChanged -= HandleScrolled;
			strip.HeaderClicked -= HandleHeaderClicked;

			textView.Layers.Remove(strip);
		}

		textView.InsertLayer(strip, KnownLayer.Caret, LayerInsertionPosition.Above);

		textView.ScrollOffsetChanged += HandleScrolled;

		// A scroll that the text view applies at the next layout reports its offset only through the new visual lines.
		textView.VisualLinesChanged += HandleScrolled;
		strip.HeaderClicked += HandleHeaderClicked;

		try
		{
			controller = new StickyScrollController(symbols, hooks: new StickyScrollControllerHooks(ShowHeaders, ScrollToLine, Detach), options, logger);
		}
		catch
		{
			Detach();
			throw;
		}

		HandleScrolled(textView, EventArgs.Empty);

		return controller;
	}
}
