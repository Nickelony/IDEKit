using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.LanguageFeatures.Controllers.SemanticTokens;
using Nickelony.CodeKit.LanguageFeatures.SemanticTokens;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Lsp.Provider.Abstractions;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SemanticTokens;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.SemanticTokens;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Colors the tokens a semantic-tokens source publishes for one editor's document over the TextMate highlighting.
/// </summary>
/// <remarks>
/// <para>
/// A source states the version of the text a set describes, so a set that arrives after more typing
/// is carried through the edits since. The in-process source states the version of the change tracker of the editor,
/// and a language-server provider states the version the store gave the text. The sample records the tracker version
/// beside each store version that the server receives, and the controller looks it up.
/// </para>
/// <para>
/// A language server answers the request for the lines on show before it refreshes the whole document.
/// </para>
/// </remarks>
internal sealed class SampleSemanticTokens : IDisposable
{
	// The changes the in-process tokenizer keeps for a set that arrives after more typing.
	private const int RetainedChangeCount = 64;

	private readonly TextEditor _editor;
	private readonly FunctionSemanticTokensSource? _tokenizer;
	private readonly EditorChangeTracker? _changes;
	private readonly IDisposable? _serverWatch;
	private readonly DocumentUri _documentUri;
	private readonly FunctionTokenStyleResolver _styles;
	private readonly SemanticTokensController _controller;

	/// <param name="editor">The editor whose text the tokens color.</param>
	/// <param name="source">Publishes the tokens.</param>
	/// <param name="documentUri">The URI of the edited document, which every publication names.</param>
	/// <param name="theme">The colors of the token types.</param>
	/// <param name="serverVersions">
	/// Tells the editor which texts a language server received, or <see langword="null"/> when the source
	/// is no language server.
	/// </param>
	internal SampleSemanticTokens(
		TextEditor editor,
		ISemanticTokensSource source,
		DocumentUri documentUri,
		SampleTheme theme,
		SampleServerVersions? serverVersions = null
	)
	{
		_editor = editor;
		_documentUri = documentUri;

		_styles = new FunctionTokenStyleResolver(theme);

		var hooks = new SemanticTokensControllerHooks();

		// A language server publishes for the text it was told about; the in-process source tokenizes the text it is given.
		if (source is FunctionSemanticTokensSource tokenizer)
		{
			_tokenizer = tokenizer;
			_changes = new EditorChangeTracker(editor.GetCodeEditor());

			hooks = new SemanticTokensControllerHooks
			{
				Changes = _changes.ChangeTracker,
				RequestRangeAsync = (range, cancellationToken) => tokenizer.RequestRangeAsync(documentUri, range, cancellationToken),
			};
		}
		else if (source is ISemanticTokensRangeTarget rangeTarget)
		{
			hooks = new SemanticTokensControllerHooks
			{
				RequestRangeAsync = (range, cancellationToken) => rangeTarget.RequestSemanticTokensForRangeAsync(documentUri, range, cancellationToken),
			};

			if (serverVersions is not null)
			{
				_changes = new EditorChangeTracker(editor.GetCodeEditor());

				var versions = new SampleEditorVersions(editor, _changes.ChangeTracker);
				_serverWatch = serverVersions.Watch(documentUri, versions.Note);

				hooks = new SemanticTokensControllerHooks
				{
					Changes = _changes.ChangeTracker,
					GetChangesVersion = versions.Resolve,
					RequestRangeAsync = hooks.RequestRangeAsync,
				};
			}
		}

		// A second view of a document colors the tokens the source published before it opened.
		_controller = SemanticTokensControllerFactory.Create(
			textArea: editor.TextArea,
			documentUri,
			identityPolicy: SampleDocuments.IdentityPolicy,
			source,
			styleResolver: _styles,
			hooks
		);

		if (_tokenizer is not null)
		{
			editor.TextChanged += HandleTextChanged;
			_tokenizer.Update(documentUri, editor.Text, VersionOfText());
		}
	}

	/// <summary>The tracker of the editor's changes, or <see langword="null"/> when the source needs none.</summary>
	internal ChangeTracker? Changes => _changes?.ChangeTracker;

	internal void ApplyTheme(SampleTheme theme)
	{
		_styles.ApplyTheme(theme);
		_editor.TextArea.TextView.Redraw();
	}

	public void Dispose()
	{
		_editor.TextChanged -= HandleTextChanged;

		_serverWatch?.Dispose();
		_controller.Dispose();
		_changes?.Dispose();
	}

	// The version of the text is the number of the changes recorded so far, which is the number that the controller carries a set by.
	private long VersionOfText() => _changes?.ChangeTracker.Version ?? 0;

	private void HandleTextChanged(object? sender, EventArgs e)
	{
		_tokenizer?.Update(_documentUri, _editor.Text, VersionOfText());

		// A set that describes a text older than the retained changes is superseded, so the tracker forgets the changes before them.
		_changes?.ChangeTracker.DiscardBefore(_changes.ChangeTracker.Version - RetainedChangeCount);
	}
}
