using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Roslyn;

/// <summary>
/// Answers the characters a host types in a C# or Visual Basic document with the edit that the Roslyn server writes
/// for them.
/// </summary>
/// <remarks>
/// <para>
/// The Roslyn server lists no on-type formatting.
/// It answers the request <c>textDocument/_vs_onAutoInsert</c> instead, which writes the documentation
/// comment skeleton after <c>///</c>, and answers nothing where it has no edit for the character. This provider sends
/// that request for a character of <see cref="AutoInsertTriggerCharacters"/> and hands every other request
/// to the provider it wraps, so a host that attaches this provider in place of the wrapped one gets the server's edits
/// and no other change.
/// </para>
/// <para>
/// The server answers a snippet when the edit places the caret, as it does for the skeleton, where <c>$0</c> marks
/// the inside of the summary. The provider writes the text of the snippet without its tab stops, because the language
/// packages reach no snippet expander, so the caret stays where the host's apply step leaves it.
/// </para>
/// </remarks>
public sealed class RoslynOnTypeFormattingProvider : IOnTypeFormattingProvider, IOnTypeFormattingTriggerCharacters
{
	private const string AutoInsertMethod = "textDocument/_vs_onAutoInsert";

	private readonly LanguageServerFeatureProvider _provider;

	/// <summary>Creates a provider that wraps the provider of a Roslyn profile.</summary>
	/// <param name="provider">
	/// The provider of the Roslyn profile, which sends the request and answers every other on-type request.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	public RoslynOnTypeFormattingProvider(LanguageServerFeatureProvider provider)
	{
		ArgumentNullException.ThrowIfNull(provider);
		_provider = provider;
	}

	/// <summary>
	/// The characters that the Roslyn server lists in its <c>_vs_onAutoInsertProvider</c> capability.
	/// </summary>
	/// <remarks>
	/// A live test against the server keeps the list equal to the capability, and a request for a character
	/// that the server does not handle answers nothing.
	/// </remarks>
	public static IReadOnlyList<string> AutoInsertTriggerCharacters { get; } = ["'", "/", "\n", "\""];

	/// <inheritdoc/>
	/// <remarks>
	/// The characters of <see cref="AutoInsertTriggerCharacters"/> and those that the wrapped provider names
	/// for the server's own on-type formatting.
	/// </remarks>
	public IReadOnlyList<string> TriggerCharacters =>
		[
			.. AutoInsertTriggerCharacters,
			.. ((IOnTypeFormattingTriggerCharacters)_provider).TriggerCharacters.Except(AutoInsertTriggerCharacters, StringComparer.Ordinal),
		];

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An answer that is no edit, one that names a range outside the text, and a server that does not know the request
	/// all answer <see langword="null"/>.
	/// </remarks>
	public Task<WorkspaceEdit?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!AutoInsertTriggerCharacters.Contains(request.TriggerCharacter, StringComparer.Ordinal))
			return _provider.GetOnTypeFormattingEditsAsync(request, cancellationToken);

		var autoInsert = new DocumentRequest<WorkspaceEdit?>(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,
			method: AutoInsertMethod,
			buildParameters: (document, position) => BuildParameters(document, position, request),
			parseResponse: (answer, document) => ToWorkspaceEdit(answer, document, request),
			fallbackValue: null
		)
		{
			Offset = request.CaretOffset,
		};

		return _provider.SendDocumentRequestAsync(autoInsert, cancellationToken);
	}

	private static Dictionary<string, object?> BuildParameters(RequestedDocument document, TextPosition position, OnTypeFormattingRequest request)
	{
		return new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["_vs_textDocument"] = new { uri = document.DocumentUri.ToString() },
			["_vs_position"] = new { line = position.Line, character = position.Character },
			["_vs_ch"] = request.TriggerCharacter,
			["_vs_options"] = new { tabSize = request.Options.TabSize, insertSpaces = request.Options.InsertSpaces },
		};
	}

	private static WorkspaceEdit? ToWorkspaceEdit(JsonElement answer, RequestedDocument document, OnTypeFormattingRequest request)
	{
		if (AutoInsertAnswerParser.Parse(answer) is not { } edit || !document.LineMap.TryGetOffsets(edit.Range, out TextRange range))
			return null;

		// The server counts lines its own way, so the range goes through offsets into the line numbering of the host.
		TextPositionRange hostRange = TextLineMap.Build(request.DocumentText).GetPositionRange(range);
		string text = edit.IsSnippet ? SnippetPlainText.Reduce(edit.NewText) : edit.NewText;

		return new WorkspaceEdit([new TextDocumentEdit(request.DocumentUri, [new TextEdit(hostRange, text)])]);
	}
}
