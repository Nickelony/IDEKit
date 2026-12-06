using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Navigation;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Navigation;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Navigation;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Moves the caret of one editor to the definition, type definition, declaration or implementation of the symbol
/// at the caret on a command, or to the definition under a Ctrl+click.
/// </summary>
/// <remarks>
/// The binding sends the name and the offset, so the in-process provider answers by name and a language
/// server by position. A location in this document moves the caret here, and a location in another document goes
/// to the host's callback.
/// </remarks>
internal sealed class SampleDefinitionNavigation : IDisposable
{
	private readonly TextEditor _editor;
	private readonly IDefinitionProvider? _provider;
	private readonly ITypeDefinitionProvider? _typeDefinitions;
	private readonly IDeclarationProvider? _declarations;
	private readonly IImplementationProvider? _implementations;
	private readonly DocumentUri _documentUri;
	private readonly Func<DefinitionLocation, CancellationToken, Task<bool>>? _tryNavigateToOtherDocumentAsync;
	private readonly IDisposable? _goToDefinitionOnClick;

	/// <param name="editor">The editor whose caret moves.</param>
	/// <param name="provider">
	/// Answers the definition requests, or <see langword="null"/> when the document has none.
	/// </param>
	/// <param name="typeDefinitions">
	/// Answers the type definition requests, or <see langword="null"/> when the document has none.
	/// </param>
	/// <param name="declarations">
	/// Answers the declaration requests, or <see langword="null"/> when the document has none.
	/// </param>
	/// <param name="implementations">
	/// Answers the implementation requests, or <see langword="null"/> when the document has none.
	/// </param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	/// <param name="tryNavigateToOtherDocumentAsync">
	/// Shows a location in another document and reports whether it did, or <see langword="null"/> to report
	/// such a location as not navigated.
	/// </param>
	/// <param name="logger">Receives a failed Ctrl+click navigation, or <see langword="null"/> to log nothing.</param>
	internal SampleDefinitionNavigation(
		TextEditor editor,
		IDefinitionProvider? provider,
		ITypeDefinitionProvider? typeDefinitions,
		IDeclarationProvider? declarations,
		IImplementationProvider? implementations,
		DocumentUri documentUri,
		Func<DefinitionLocation, CancellationToken, Task<bool>>? tryNavigateToOtherDocumentAsync,
		ILogger? logger
	)
	{
		_editor = editor;
		_provider = provider;
		_typeDefinitions = typeDefinitions;
		_declarations = declarations;
		_implementations = implementations;
		_documentUri = documentUri;
		_tryNavigateToOtherDocumentAsync = tryNavigateToOtherDocumentAsync;

		_goToDefinitionOnClick = provider is null
			? null
			: editor.TextArea.AttachGoToDefinitionOnClick(
				documentUri,
				provider,
				tryNavigateToOtherDocumentAsync: tryNavigateToOtherDocumentAsync,
				logger: logger
			);
	}

	/// <summary>Moves the caret to the definition of the symbol at the caret.</summary>
	/// <returns>
	/// <see langword="true"/> when the provider answered a location and the caret
	/// moved to it; otherwise, <see langword="false"/>.
	/// </returns>
	internal Task<bool> GoToDefinitionAsync()
	{
		return _provider is { } provider
			? _editor
				.GetCodeEditor()
				.GoToDefinitionAsync(
					documentUri: _documentUri,
					provider,
					offset: _editor.CaretOffset,
					tryNavigateToOtherDocumentAsync: _tryNavigateToOtherDocumentAsync
				)
			: Task.FromResult(false);
	}

	/// <summary>Moves the caret to the type of the symbol at the caret.</summary>
	/// <returns>
	/// <see langword="true"/> when the provider answered a location and the caret
	/// moved to it; otherwise, <see langword="false"/>.
	/// </returns>
	internal Task<bool> GoToTypeDefinitionAsync()
	{
		return _typeDefinitions is { } provider
			? _editor
				.GetCodeEditor()
				.GoToTypeDefinitionAsync(
					documentUri: _documentUri,
					provider,
					offset: _editor.CaretOffset,
					tryNavigateToOtherDocumentAsync: _tryNavigateToOtherDocumentAsync
				)
			: Task.FromResult(false);
	}

	/// <summary>Moves the caret to the declaration of the symbol at the caret.</summary>
	/// <returns>
	/// <see langword="true"/> when the provider answered a location and the caret
	/// moved to it; otherwise, <see langword="false"/>.
	/// </returns>
	internal Task<bool> GoToDeclarationAsync()
	{
		return _declarations is { } provider
			? _editor
				.GetCodeEditor()
				.GoToDeclarationAsync(
					documentUri: _documentUri,
					provider,
					offset: _editor.CaretOffset,
					tryNavigateToOtherDocumentAsync: _tryNavigateToOtherDocumentAsync
				)
			: Task.FromResult(false);
	}

	/// <summary>
	/// Asks for the implementations of the symbol at the caret, and moves the caret to the one there is.
	/// </summary>
	/// <returns>
	/// The implementation locations and whether the editor navigated, which it does only for a single location, or
	/// <see langword="null"/> when the document has no provider.
	/// </returns>
	internal async Task<ImplementationNavigationResult?> GoToImplementationAsync()
	{
		if (_implementations is not { } provider)
			return null;

		return await _editor
			.GetCodeEditor()
			.GoToImplementationAsync(
				documentUri: _documentUri,
				provider,
				offset: _editor.CaretOffset,
				tryNavigateToOtherDocumentAsync: _tryNavigateToOtherDocumentAsync
			)
			.ConfigureAwait(true);
	}

	public void Dispose() => _goToDefinitionOnClick?.Dispose();
}
