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
/// to the provider it wraps, so attaching this provider in place of the wrapped one changes nothing else.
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

	private readonly IOnTypeFormattingProvider _provider;
	private readonly IDocumentRequestTarget _target;

	/// <summary>Creates a provider that wraps the provider of a Roslyn profile.</summary>
	/// <param name="provider">
	/// The provider of the Roslyn profile, which sends the request and answers every other on-type request.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
	public RoslynOnTypeFormattingProvider(LanguageServerFeatureProvider provider)
		: this(provider, provider) { }

	/// <summary>Creates a provider that wraps an on-type formatting provider and sends the request through a target.</summary>
	/// <param name="provider">
	/// The provider that answers every on-type request except the characters of <see cref="AutoInsertTriggerCharacters"/>.
	/// The trigger characters stay an optional sibling of the provider: when it also implements
	/// <see cref="IOnTypeFormattingTriggerCharacters"/>, its characters join the list of this provider, and a provider that
	/// does not adds none.
	/// </param>
	/// <param name="target">
	/// The target that sends <c>textDocument/_vs_onAutoInsert</c> to the Roslyn server, usually the provider of the Roslyn
	/// profile, which is both arguments of the other constructor.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="provider"/> or <paramref name="target"/> is <see langword="null"/>.
	/// </exception>
	public RoslynOnTypeFormattingProvider(IOnTypeFormattingProvider provider, IDocumentRequestTarget target)
	{
		ArgumentNullException.ThrowIfNull(provider);
		ArgumentNullException.ThrowIfNull(target);

		_provider = provider;
		_target = target;
	}

	/// <summary>
	/// The characters that the Roslyn server lists in its <c>_vs_onAutoInsertProvider</c> capability.
	/// </summary>
	/// <remarks>
	/// A live test against the server keeps the list equal to the capability, and a request for a character
	/// that the server does not handle answers nothing.
	/// </remarks>
	public static IReadOnlyList<char> AutoInsertTriggerCharacters { get; } = ['\'', '/', '\n', '"'];

	/// <inheritdoc/>
	/// <remarks>
	/// The characters of <see cref="AutoInsertTriggerCharacters"/> and those that the wrapped provider names
	/// for the server's own on-type formatting.
	/// </remarks>
	public IReadOnlyList<char> TriggerCharacters =>
		[
			.. AutoInsertTriggerCharacters,
			.. (_provider as IOnTypeFormattingTriggerCharacters)?.TriggerCharacters.Except(AutoInsertTriggerCharacters) ?? [],
		];

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An answer that holds no edit answers an empty list. A JSON <c>null</c>, an answer whose range ends before it
	/// starts and a server that does not know the request are no usable answer, which is <see langword="null"/>.
	/// </remarks>
	public Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (!AutoInsertTriggerCharacters.Contains(request.TriggerCharacter))
			return _provider.GetOnTypeFormattingEditsAsync(request, cancellationToken);

		var autoInsert = new DocumentRequest<IReadOnlyList<TextEdit>?>(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,
			method: AutoInsertMethod,
			buildParameters: (document, position) => BuildParameters(document, position, request),
			parseResponse: (answer, document) => ToTextEdits(answer, document, request),
			fallbackValue: null
		)
		{
			Offset = request.CaretOffset,
		};

		return _target.SendDocumentRequestAsync(autoInsert, cancellationToken);
	}

	private static Dictionary<string, object?> BuildParameters(RequestedDocument document, TextPosition position, OnTypeFormattingRequest request)
	{
		return new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["_vs_textDocument"] = new { uri = document.DocumentUri.ToString() },
			["_vs_position"] = new { line = position.Line, character = position.Character },
			["_vs_ch"] = request.TriggerCharacter.ToString(),
			["_vs_options"] = new { tabSize = request.Options.TabSize, insertSpaces = request.Options.InsertSpaces },
		};
	}

	private static IReadOnlyList<TextEdit>? ToTextEdits(JsonElement answer, RequestedDocument document, OnTypeFormattingRequest request)
	{
		if (AutoInsertAnswerParser.Parse(answer) is not { } edit)
			return [];

		if (!document.LineMap.TryGetOffsetRange(edit.Range, out TextRange range))
			return null;

		// The server counts lines its own way, so the range goes through offsets into the line numbering of the host.
		TextPositionRange hostRange = TextLineMap.Build(request.DocumentText).GetPositionRange(range);
		string text = edit.IsSnippet ? SnippetPlainText.Reduce(edit.NewText) : edit.NewText;

		return [new TextEdit(hostRange, text)];
	}
}
