using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
#else
using ICSharpCode.AvalonEdit;
#endif

namespace Nickelony.Samples;

/// <summary>Asks a rename provider for the edits that rename the symbol at the caret of one editor.</summary>
/// <remarks>
/// The edits can name several documents, so they go to the document store,
/// which applies them through the view coordinator; see <see cref="SampleDocuments.ApplyEditAsync"/>.
/// </remarks>
internal sealed class SampleRename
{
	private readonly TextEditor _editor;
	private readonly IRenameProvider? _provider;
	private readonly DocumentUri _documentUri;

	/// <param name="editor">The editor whose caret names the symbol.</param>
	/// <param name="provider">
	/// Answers the rename requests, or <see langword="null"/> when the document cannot rename.
	/// </param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	internal SampleRename(TextEditor editor, IRenameProvider? provider, DocumentUri documentUri)
	{
		_editor = editor;
		_provider = provider;
		_documentUri = documentUri;
	}

	/// <summary>Asks whether the symbol at the caret can be renamed.</summary>
	/// <returns>
	/// The range and the name of the symbol, or the reason there is none; a document without a provider cannot prepare
	/// a rename.
	/// </returns>
	internal Task<RenamePreparationResult> PrepareAsync()
	{
		if (_provider is not { } provider)
			return Task.FromResult(RenamePreparationResult.Unsupported());

		return provider.PrepareRenameAsync(
			new RenamePreparationRequest(documentUri: _documentUri, documentText: _editor.Text, symbolOffset: _editor.CaretOffset)
		);
	}

	/// <summary>Asks for the edits that rename the symbol at the caret.</summary>
	/// <param name="newName">The name the symbol takes.</param>
	/// <returns>
	/// The edits, or <see langword="null"/> when no provider is configured or the caret is not on a symbol.
	/// </returns>
	internal Task<WorkspaceEdit?> RequestEditsAsync(string newName)
	{
		if (_provider is not { } provider)
			return Task.FromResult<WorkspaceEdit?>(null);

		return provider.GetRenameEditsAsync(
			new RenameRequest(documentUri: _documentUri, documentText: _editor.Text, symbolOffset: _editor.CaretOffset, newName)
		);
	}
}
