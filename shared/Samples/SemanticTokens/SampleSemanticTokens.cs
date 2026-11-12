using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;
#endif

namespace Nickelony.Samples;

/// <summary>Colors the tokens a semantic-tokens source publishes for one editor's document over the TextMate highlighting.</summary>
/// <remarks>
/// The in-process source states the version of each text it tokenizes, so a set that arrives after more typing is carried through the edits
/// since. A language-server provider numbers its documents in its own way, so its sets apply as the text is when they arrive; it answers
/// the request for the lines on show before it refreshes the whole document.
/// </remarks>
internal sealed class SampleSemanticTokens : IDisposable
{
	private readonly TextEditor _editor;
	private readonly FunctionSemanticTokensSource? _tokenizer;
	private readonly TextEditorChangeTracker? _changes;
	private readonly DocumentUri _documentUri;
	private readonly FunctionTokenStyleResolver _styles;
	private readonly SemanticTokensController _controller;

	/// <param name="editor">The editor whose text the tokens color.</param>
	/// <param name="source">Publishes the tokens.</param>
	/// <param name="documentUri">The URI of the edited document, which every publication names.</param>
	/// <param name="theme">The colors of the token types.</param>
	internal SampleSemanticTokens(TextEditor editor, ISemanticTokensSource source, DocumentUri documentUri, SampleTheme theme)
	{
		_editor = editor;
		_documentUri = documentUri;

		_styles = new FunctionTokenStyleResolver(theme);

		SemanticTokensControllerOptions options = SemanticTokensControllerOptions.Default;

		// A language server publishes for the text it was told about; the in-process source tokenizes the text it is given.
		if (source is FunctionSemanticTokensSource tokenizer)
		{
			_tokenizer = tokenizer;
			_changes = new TextEditorChangeTracker(editor);

			options = options with
			{
				Changes = _changes.Tracker,
				RequestRangeAsync = (range, cancellationToken) => tokenizer.RequestRangeAsync(documentUri, range, cancellationToken),
			};
		}
		else if (source is ISemanticTokenRangeTarget rangeTarget)
		{
			options = options with
			{
				RequestRangeAsync = (range, cancellationToken) =>
					rangeTarget.RequestSemanticTokensForRangeAsync(documentUri, startOffset: range.Offset, endOffset: range.EndOffset, cancellationToken),
			};
		}

		// A second view of a document colors the tokens the source published before it opened.
		_controller = SemanticTokensControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			source,
			styleResolver: _styles,
			options,
			documentUriComparer: SampleDocuments.UriComparer
		);

		if (_tokenizer is not null)
		{
			editor.TextChanged += HandleTextChanged;
			_tokenizer.Update(documentUri, editor.Text, StampOfText());
		}
	}

	internal void ApplyTheme(SampleTheme theme)
	{
		_styles.ApplyTheme(theme);
		_editor.TextArea.TextView.Redraw();
	}

	public void Dispose()
	{
		_editor.TextChanged -= HandleTextChanged;

		_controller.Dispose();
		_changes?.Dispose();
	}

	// The version of the text is one past the changes recorded so far, because 0 stands for a source that numbers no document.
	private int StampOfText() => (int)((_changes?.Tracker.Version ?? 0) + 1);

	private void HandleTextChanged(object? sender, EventArgs e) => _tokenizer?.Update(_documentUri, _editor.Text, StampOfText());
}
