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
using System.ComponentModel;
using System.Windows.Controls;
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
	// A caret line whose top lies this close to the bottom of the rows counts as below them.
	private const double CoverTolerance = 0.5;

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
	/// <para>
	/// A click on a header scrolls the view so that the header sits right below the headers of the scopes around it. The factory gives the strip
	/// the line height of the text view and, unless the strip has a background of its own, the background of the editor that owns the text area,
	/// and it gives the strip the new values when the line height, the font or the brushes of the editor change.
	/// </para>
	/// <para>
	/// A caret that moves onto a line under the headers scrolls the view up until the caret line is the first line below them, so the text the user
	/// types is never hidden. A caret above the view stays where it is, because the user scrolled away from it.
	/// </para>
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
		TextEditor? editor = textArea.GetService(typeof(TextEditor)) as TextEditor;
		bool isDetached = false;
		int revealCount = 0;

		// Each step scrolls up past the rows the offset showed, and the rows at the new offset can be more, so the steps are bounded by the most rows.
		int maxRevealSteps = (options ?? StickyScrollControllerOptions.Default).MaxLines + 1;

		// The strip draws with copies of the line height of the text view and of the font and brushes of the editor, so each is read again when it
		// can have changed: after a scroll or a new set of visual lines, which a zoom causes, and when the editor changes its font or brushes.
		void SyncStyle()
		{
			editor ??= textArea.GetService(typeof(TextEditor)) as TextEditor;

			strip.EditorBackground = editor?.Background;
			strip.EditorForeground = editor?.Foreground;
			strip.EditorFontFamily = editor?.FontFamily;
			strip.EditorFontSize = editor?.FontSize ?? 12.0;
			strip.RowHeight = textView.DefaultLineHeight;
			strip.TabSize = textArea.Options.IndentationSize;
		}

		void HandleScrolled(object? sender, EventArgs e)
		{
			if (isDetached)
				return;

			SyncStyle();

			if (textView.GetDocumentLineByVisualTop(textView.ScrollOffset.Y) is { } line)
				controller?.HandleViewportChanged(line.LineNumber - 1);
		}

		void HandleEditorStyleChanged()
		{
			if (isDetached)
				return;

			SyncStyle();

			// A change of the font reaches the line height of the text view at its next layout.
			dispatcher.Post(() => HandleScrolled(textView, EventArgs.Empty), UiDispatcherPriority.Background);
		}

		void HandleHeaderClicked(object? sender, HeaderClickedEventArgs e) => controller?.Pick(e.Header);

		void ShowHeaders(IReadOnlyList<StickyScrollHeader> headers)
		{
			SyncStyle();
			strip.ShowHeaders(headers);
		}

		void SetVerticalOffset(double top)
		{
#if AVALONIAEDIT
			((IScrollable)textView).Offset = new Vector(textView.ScrollOffset.X, top);
#else
			((IScrollInfo)textView).SetVerticalOffset(top);
#endif
		}

		void ScrollToLine(int line)
		{
			SetVerticalOffset(textView.GetVisualTopByDocumentLine(line + 1));

			// The text view applies the new offset at its next layout, so the headers are read again once that layout ran.
			dispatcher.Post(() => HandleScrolled(textView, EventArgs.Empty), UiDispatcherPriority.Background);
		}

		// The strip covers the first rows of the view, so a caret that moved onto one of them is typed into where the user cannot see it. The view
		// scrolls up until the caret line is the first line below the rows, which can take several steps because the rows change with the offset.
		// A caret above the view is left alone, because that is the user scrolling away from it.
		void RevealCaret()
		{
			if (isDetached || strip.Headers.Count == 0 || textArea.Document is null)
				return;

			double coveredHeight = strip.Headers.Count * strip.RowHeight;
			double viewTop = textView.ScrollOffset.Y;
			double caretTop = textView.GetVisualTopByDocumentLine(textArea.Caret.Line);

			bool isCovered = caretTop >= viewTop - CoverTolerance && caretTop < viewTop + coveredHeight - CoverTolerance;

			if (!isCovered || revealCount >= maxRevealSteps)
				return;

			revealCount++;

			SetVerticalOffset(Math.Max(0.0, caretTop - coveredHeight));

			dispatcher.Post(
				() =>
				{
					HandleScrolled(textView, EventArgs.Empty);
					RevealCaret();
				},

				UiDispatcherPriority.Background
			);
		}

		void HandleCaretPositionChanged(object? sender, EventArgs e)
		{
			revealCount = 0;
			dispatcher.Post(RevealCaret, UiDispatcherPriority.Background);
		}

#if AVALONIAEDIT
		void HandleEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (
				e.Property == TemplatedControl.BackgroundProperty
				|| e.Property == TemplatedControl.ForegroundProperty
				|| e.Property == TemplatedControl.FontFamilyProperty
				|| e.Property == TemplatedControl.FontSizeProperty
			)
			{
				HandleEditorStyleChanged();
			}
		}
#else
		void HandleEditorPropertyChanged(object? sender, EventArgs e) => HandleEditorStyleChanged();

		DependencyPropertyDescriptor[] editorStyleProperties =
		[
			DependencyPropertyDescriptor.FromProperty(Control.BackgroundProperty, typeof(TextEditor)),
			DependencyPropertyDescriptor.FromProperty(Control.ForegroundProperty, typeof(TextEditor)),
			DependencyPropertyDescriptor.FromProperty(Control.FontFamilyProperty, typeof(TextEditor)),
			DependencyPropertyDescriptor.FromProperty(Control.FontSizeProperty, typeof(TextEditor)),
		];
#endif // AVALONIAEDIT

		void Detach()
		{
			isDetached = true;

			textView.ScrollOffsetChanged -= HandleScrolled;
			textView.VisualLinesChanged -= HandleScrolled;
			textArea.Caret.PositionChanged -= HandleCaretPositionChanged;
			strip.HeaderClicked -= HandleHeaderClicked;

			if (editor is not null)
			{
#if AVALONIAEDIT
				editor.PropertyChanged -= HandleEditorPropertyChanged;
#else
				foreach (DependencyPropertyDescriptor property in editorStyleProperties)
					property.RemoveValueChanged(editor, HandleEditorPropertyChanged);
#endif
			}

			textView.Layers.Remove(strip);
		}

		textView.InsertLayer(strip, KnownLayer.Caret, LayerInsertionPosition.Above);

		textView.ScrollOffsetChanged += HandleScrolled;

		// A scroll that the text view applies at the next layout reports its offset only through the new visual lines.
		textView.VisualLinesChanged += HandleScrolled;
		textArea.Caret.PositionChanged += HandleCaretPositionChanged;
		strip.HeaderClicked += HandleHeaderClicked;

		if (editor is not null)
		{
#if AVALONIAEDIT
			editor.PropertyChanged += HandleEditorPropertyChanged;
#else
			foreach (DependencyPropertyDescriptor property in editorStyleProperties)
				property.AddValueChanged(editor, HandleEditorPropertyChanged);
#endif
		}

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
