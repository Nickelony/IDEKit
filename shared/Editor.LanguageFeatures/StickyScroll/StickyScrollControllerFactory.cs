using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.Controllers.StickyScroll;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;

#else
using System.ComponentModel;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

#endif // AVALONIA

/// <summary>
/// Creates a <see cref="StickyScrollController"/> that pins header lines over the top of a text area's view.
/// </summary>
/// <remarks>
/// The controller must be created on the thread that owns the text area. The library pins
/// nothing until a host calls <see cref="Create"/>, so sticky scroll is off unless the host turns it on.
/// </remarks>
public static class StickyScrollControllerFactory
{
	// A caret line whose top lies this close to the bottom of the rows counts as below them.
	private const double CoverTolerance = 0.5;

	/// <summary>
	/// Draws the pinned headers of the symbols of <paramref name="symbols"/> in <paramref name="strip"/>,
	/// over the text view.
	/// </summary>
	/// <param name="textArea">The text area whose view the strip covers and whose scrolling the headers follow.</param>
	/// <param name="symbols">
	/// The controller that keeps the symbols of the text area's document; the caller keeps it and disposes it.
	/// </param>
	/// <param name="strip">
	/// The strip that shows the headers; the factory adds it to the text view as a layer above the text.
	/// </param>
	/// <param name="options">The controller options, or <see langword="null"/> to use the defaults.</param>
	/// <param name="logger">An optional logger for hook failures.</param>
	/// <returns>The controller, which the caller disposes; disposal removes the strip from the text view.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textArea"/>, <paramref name="symbols"/> or <paramref name="strip"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns <paramref name="textArea"/>.
	/// </exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A click on a header scrolls the view so that the header sits right below the headers of the scopes around it.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The factory gives the strip the line height of the text view and the font of the editor that owns the text area,
	/// and it gives the strip the new values when the line height or the font of the editor change.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The colors of the strip are the keys of its theme, so a host whose editor draws with colors of its own sets
	/// the same colors on the strip.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A caret that moves onto a line under the headers scrolls the view up until the caret line is the first
	/// line below them, so the text the user types is never hidden.
	/// </description>
	/// </item>
	/// <item>
	/// <description>A caret above the view stays where it is, because the user scrolled away from it.</description>
	/// </item>
	/// </list>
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

		var dispatcher = UiDispatcher.From(textArea.Dispatcher);

		// The wiring subscribes to the text area and adds the strip to its view, so the thread check comes first and a call from another thread touches nothing.
		dispatcher.VerifyAccess();

		TextView textView = textArea.TextView;

		StickyScrollController? controller = null;

		var editor = textArea.GetService(typeof(TextEditor)) as TextEditor;

		bool isDetached = false;
		int revealCount = 0;

		// The document whose height tree the text view has built. A swap of the document raises ScrollOffsetChanged and VisualLinesChanged
		// while the view holds the new document but has not built its height tree for it, and a read of a line by visual top throws then.
		TextDocument? readyDocument = textView.Document;

		// Each step scrolls up past the rows the offset showed, and the rows at the new offset can be more, so the steps are bounded by the most rows.
		int maxRevealSteps = (options ?? StickyScrollControllerOptions.Default).MaxLines + 1;

		// The strip draws with copies of the line height of the text view and of the font of the editor. Each is read again when it can have
		// changed: after a scroll or a new set of visual lines, which a zoom causes, and when the editor changes its font.
		void SyncStyle()
		{
			editor ??= textArea.GetService(typeof(TextEditor)) as TextEditor;

			strip.EditorFontFamily = editor?.FontFamily;
			strip.EditorFontSize = editor?.FontSize ?? 12.0;
			strip.RowHeight = textView.DefaultLineHeight;
			strip.TabSize = textArea.Options.IndentationSize;
		}

		void HandleScrolled(object? sender, EventArgs e)
		{
			if (isDetached || textView.Document is null || !ReferenceEquals(textView.Document, readyDocument))
				return;

			SyncStyle();

			if (textView.GetDocumentLineByVisualTop(textView.ScrollOffset.Y) is { } line)
				controller?.HandleViewportChanged(line.LineNumber - 1);
		}

		// The view raises this once its height tree is built for the new document, so the headers are read for the document the view shows.
		void HandleViewDocumentChanged(object? sender, EventArgs e)
		{
			readyDocument = textView.Document;

			// The view applies the scroll offset of the new document at its next layout.
			dispatcher.Post(() => HandleScrolled(textView, EventArgs.Empty), UiDispatcherPriority.Background);
		}

		void HandleEditorStyleChanged()
		{
			if (isDetached)
				return;

			SyncStyle();

			// A change of the font reaches the line height of the text view at its next layout.
			dispatcher.Post(() => HandleScrolled(textView, EventArgs.Empty), UiDispatcherPriority.Background);
		}

		void HandleHeaderActivated(object? sender, HeaderActivatedEventArgs e) => controller?.Pick(e.Header);

		void ShowHeaders(IReadOnlyList<StickyScrollHeader> headers)
		{
			SyncStyle();
			strip.SetHeaders(headers);
		}

		void SetVerticalOffset(double top)
		{
#if AVALONIA
			((IScrollable)textView).Offset = new Vector(textView.ScrollOffset.X, top);
#else
			((IScrollInfo)textView).SetVerticalOffset(top);
#endif
		}

		void ScrollToLineIndex(int lineIndex)
		{
			SetVerticalOffset(textView.GetVisualTopByDocumentLine(lineIndex + 1));

			// The text view applies the new offset at its next layout, so the headers are read again once that layout ran.
			dispatcher.Post(() => HandleScrolled(textView, EventArgs.Empty), UiDispatcherPriority.Background);
		}

		// The strip covers the first rows, so a caret on a row is typed where the user cannot see it. The view scrolls up until the caret line
		// is the first line below the rows, in several steps because the rows change with the offset. A caret above the view is left alone, because the
		// user scrolled away from it.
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

#if AVALONIA
		void HandleEditorPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == TemplatedControl.FontFamilyProperty || e.Property == TemplatedControl.FontSizeProperty)
				HandleEditorStyleChanged();
		}
#else
		void HandleEditorPropertyChanged(object? sender, EventArgs e) => HandleEditorStyleChanged();

		DependencyPropertyDescriptor[] editorStyleProperties =
		[
			DependencyPropertyDescriptor.FromProperty(Control.FontFamilyProperty, typeof(TextEditor)),
			DependencyPropertyDescriptor.FromProperty(Control.FontSizeProperty, typeof(TextEditor)),
		];
#endif // AVALONIA

		void Detach()
		{
			isDetached = true;

			textView.ScrollOffsetChanged -= HandleScrolled;
			textView.VisualLinesChanged -= HandleScrolled;
			textView.DocumentChanged -= HandleViewDocumentChanged;
			textArea.Caret.PositionChanged -= HandleCaretPositionChanged;
			strip.HeaderActivated -= HandleHeaderActivated;

			if (editor is not null)
			{
#if AVALONIA
				editor.PropertyChanged -= HandleEditorPropertyChanged;
#else
				foreach (DependencyPropertyDescriptor property in editorStyleProperties)
					property.RemoveValueChanged(editor, HandleEditorPropertyChanged);
#endif
			}

			textView.Layers.Remove(strip);
#if AVALONIA
			((ISetLogicalParent)strip).SetParent(null);
#endif
		}

		textView.InsertLayer(strip, KnownLayer.Caret, LayerInsertionPosition.Above);

#if AVALONIA
		// A layer of the text view has no logical parent, so it would get no template and take no theme variant until the text view is its parent.
		((ISetLogicalParent)strip).SetParent(textView);
#endif

		textView.ScrollOffsetChanged += HandleScrolled;

		// A scroll that the text view applies at the next layout reports its offset only through the new visual lines.
		textView.VisualLinesChanged += HandleScrolled;
		textView.DocumentChanged += HandleViewDocumentChanged;
		textArea.Caret.PositionChanged += HandleCaretPositionChanged;
		strip.HeaderActivated += HandleHeaderActivated;

		if (editor is not null)
		{
#if AVALONIA
			editor.PropertyChanged += HandleEditorPropertyChanged;
#else
			foreach (DependencyPropertyDescriptor property in editorStyleProperties)
				property.AddValueChanged(editor, HandleEditorPropertyChanged);
#endif
		}

		try
		{
			controller = new StickyScrollController(
				symbols,
				hooks: new StickyScrollControllerHooks(ShowHeaders, ScrollToLineIndex, Detach),
				options,
				logger
			);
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
