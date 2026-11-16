using Nickelony.CodeKit.LanguageFeatures.Controllers.Formatting;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Formatting;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Formatting;
#endif

namespace Nickelony.Samples;

/// <summary>
/// Formats the document, the selection or the line around the caret of one editor through formatting providers,
/// which apply their edits as one undo step.
/// </summary>
/// <remarks>
/// A provider that names trigger characters formats while the user types: the editor asks
/// it after each of those characters.
/// </remarks>
internal sealed class SampleFormatting : IDisposable
{
	private readonly TextEditor _editor;
	private readonly IFormattingProvider? _provider;
	private readonly IRangeFormattingProvider? _rangeProvider;
	private readonly DocumentUri _documentUri;
	private readonly FormattingService _service = new();
	private readonly IDisposable? _onTypeFormatting;

	/// <param name="editor">The editor whose document is formatted.</param>
	/// <param name="provider">
	/// Answers the formatting requests, or <see langword="null"/> when no formatter is configured.
	/// </param>
	/// <param name="rangeProvider">
	/// Answers the range formatting requests, or <see langword="null"/> when none is configured.
	/// </param>
	/// <param name="onTypeProvider">
	/// Answers the on-type formatting requests, or <see langword="null"/> when none is configured.
	/// </param>
	/// <param name="documentUri">The URI of the edited document, which every request carries.</param>
	internal SampleFormatting(
		TextEditor editor,
		IFormattingProvider? provider,
		IRangeFormattingProvider? rangeProvider,
		IOnTypeFormattingProvider? onTypeProvider,
		DocumentUri documentUri
	)
	{
		_editor = editor;
		_provider = provider;
		_rangeProvider = rangeProvider;
		_documentUri = documentUri;

		_onTypeFormatting = onTypeProvider is null
			? null
			: _service.AttachOnTypeFormatting(editor, provider: onTypeProvider, documentUri, optionsFactory: CreateOptions);
	}

	/// <summary>Whether a formatting provider is configured, so <see cref="FormatAsync"/> can ask it.</summary>
	internal bool CanFormat => _provider is not null;

	/// <summary>
	/// Whether a range formatting provider is configured, so <see cref="FormatSelectionAsync"/> can ask it.
	/// </summary>
	internal bool CanFormatSelection => _rangeProvider is not null;

	/// <summary>Asks the provider to format the document with the editor's indentation and applies its edits.</summary>
	/// <returns>
	/// How the formatting ended, or <see cref="FormattingOutcome.NothingToApply"/> when no provider is configured.
	/// </returns>
	internal Task<FormattingOutcome> FormatAsync()
	{
		if (_provider is not { } provider)
			return Task.FromResult(FormattingOutcome.NothingToApply);

		return _service.FormatDocumentAsync(editor: _editor.GetCodeEditor(), provider, documentUri: _documentUri, options: CreateOptions());
	}

	/// <summary>Asks the range provider to format the selection of the editor and applies its edits.</summary>
	/// <returns>
	/// How the formatting ended, or <see cref="FormattingOutcome.NothingToApply"/> when no range provider is configured
	/// or nothing is selected.
	/// </returns>
	internal Task<FormattingOutcome> FormatSelectionAsync()
	{
		if (_rangeProvider is not { } provider || _editor.SelectionLength == 0)
			return Task.FromResult(FormattingOutcome.NothingToApply);

		var range = new TextRange(_editor.SelectionStart, _editor.SelectionLength);

		return _service.FormatRangeAsync(editor: _editor.GetCodeEditor(), provider, documentUri: _documentUri, range, options: CreateOptions());
	}

	public void Dispose() => _onTypeFormatting?.Dispose();

	private FormattingOptions CreateOptions() =>
		new() { TabSize = _editor.Options.IndentationSize, InsertSpaces = _editor.Options.ConvertTabsToSpaces };
}
