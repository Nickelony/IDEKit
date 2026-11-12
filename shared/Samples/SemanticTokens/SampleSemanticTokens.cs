using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;
#endif

namespace Nickelony.Samples;

/// <summary>Colors the tokens a semantic-tokens source publishes for one editor's document over the TextMate highlighting.</summary>
internal sealed class SampleSemanticTokens : IDisposable
{
	private readonly TextEditor _editor;
	private readonly FunctionSemanticTokensSource? _tokenizer;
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

		// A second view of a document colors the tokens the source published before it opened.
		_controller = SemanticTokensControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			source,
			styleResolver: _styles,
			documentUriComparer: SampleDocuments.UriComparer
		);

		// A language server publishes for the text it was told about; the in-process source tokenizes the text it is given.
		_tokenizer = source as FunctionSemanticTokensSource;

		if (_tokenizer is not null)
		{
			editor.TextChanged += HandleTextChanged;
			_tokenizer.Update(documentUri, editor.Text);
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
	}

	private void HandleTextChanged(object? sender, EventArgs e) => _tokenizer?.Update(_documentUri, _editor.Text);
}
