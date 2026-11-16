using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>
/// Lists the symbols that regular expressions of a host find in a document, which a host with no language server uses
/// for the outline.
/// </summary>
/// <remarks>
/// <para>
/// Each <see cref="RegexSymbolRule"/> finds the declarations of one kind. The symbols of all the rules
/// come in text order. A symbol of a deeper level or indentation than the symbol before it is its child, and the range
/// of a symbol runs from the start of the line that holds its name to the start of the next symbol that is not deeper,
/// so the breadcrumbs and the sticky scroll can tell which symbol holds the caret.
/// </para>
/// <para>
/// A match with an empty name lists nothing, and two rules that find the same name
/// list it once, for the rule that comes first. A rule whose pattern runs past its match timeout lists the symbols
/// found before it. The provider keeps no state, so one instance serves every editor.
/// </para>
/// </remarks>
public sealed class RegexDocumentSymbolProvider : IDocumentSymbolProvider
{
	private const int TabWidth = 4;

	private readonly RegexSymbolRule[] _rules;
	private readonly bool _nestByIndentation;

	/// <param name="rules">The rules, in the order in which a rule wins a name that another rule finds too.</param>
	/// <param name="nestByIndentation">
	/// Whether a symbol with no <c>level</c> group is a child of the closest symbol
	/// above it that is indented less, which suits code; defaults to <see langword="false"/>, so such symbols form
	/// a flat list.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="rules"/> contains a <see langword="null"/> entry.
	/// </exception>
	public RegexDocumentSymbolProvider(IReadOnlyList<RegexSymbolRule> rules, bool nestByIndentation = false)
	{
		ArgumentNullException.ThrowIfNull(rules);

		_rules = [.. rules];

		if (_rules.Any(static rule => rule is null))
			throw new ArgumentException("The rules must not contain a null entry.", nameof(rules));

		_nestByIndentation = nestByIndentation;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		string text = request.DocumentText;
		List<Entry> entries = FindEntries(text, cancellationToken);

		List<Node> roots = [];
		Stack<Node> open = [];

		for (int index = 0; index < entries.Count; index++)
		{
			Entry entry = entries[index];

			// The symbol ends where the next symbol that is not deeper starts, so a deeper symbol in between does not end it.
			int end = text.Length;

			for (int next = index + 1; next < entries.Count; next++)
			{
				if (entries[next].Depth <= entry.Depth)
				{
					end = entries[next].LineStart;
					break;
				}
			}

			while (end > entry.Name.EndOffset && char.IsWhiteSpace(text[end - 1]))
				end--;

			while (open.Count > 0 && open.Peek().Entry.Depth >= entry.Depth)
				open.Pop();

			var node = new Node(entry, TextRange.FromBounds(entry.LineStart, Math.Max(end, entry.Name.EndOffset)));

			if (open.Count > 0)
				open.Peek().Children.Add(node);
			else
				roots.Add(node);

			open.Push(node);
		}

		IReadOnlyList<DocumentSymbol> symbols = [.. roots.Select(ToSymbol)];

		return Task.FromResult(DocumentSymbolFilter.FilterByName(symbols, request.FilterText));
	}

	private List<Entry> FindEntries(string text, CancellationToken cancellationToken)
	{
		List<Entry> entries = [];
		HashSet<int> named = [];

		foreach (RegexSymbolRule rule in _rules)
		{
			try
			{
				foreach (Match match in rule.Pattern.Matches(text))
				{
					cancellationToken.ThrowIfCancellationRequested();

					Group name = match.Groups["name"];

					if (!name.Success || name.Length == 0 || !named.Add(name.Index))
						continue;

					int lineStart = name.Index;

					while (lineStart > 0 && text[lineStart - 1] is not ('\n' or '\r'))
						lineStart--;

					Group detail = match.Groups["detail"];
					Group level = match.Groups["level"];

					entries.Add(
						new Entry(
							Kind: rule.Kind,
							lineStart,
							Name: new TextRange(name.Index, name.Length),
							NameText: name.Value.Trim(),
							Detail: detail.Success && detail.Length > 0 ? detail.Value : null,

							Depth: level.Success ? level.Length
								: _nestByIndentation ? MeasureIndentation(text, lineStart)
								: 0
						)
					);
				}
			}
			catch (RegexMatchTimeoutException)
			{
				// The symbols found before the timeout stand.
			}
		}

		return [.. entries.Where(static entry => entry.NameText.Length > 0).OrderBy(static entry => entry.Name.Offset)];
	}

	private static int MeasureIndentation(string text, int lineStart)
	{
		int width = 0;

		for (int index = lineStart; index < text.Length; index++)
		{
			if (text[index] == ' ')
				width++;
			else if (text[index] == '\t')
				width += TabWidth;
			else
				break;
		}

		return width;
	}

	private static DocumentSymbol ToSymbol(Node node)
	{
		return new DocumentSymbol(name: node.Entry.NameText, kind: node.Entry.Kind, range: node.Range, selectionRange: node.Entry.Name)
		{
			Detail = node.Entry.Detail,
			Children = [.. node.Children.Select(ToSymbol)],
		};
	}

	private sealed record Entry(DocumentSymbolKind Kind, int LineStart, TextRange Name, string NameText, string? Detail, int Depth);

	private sealed class Node(Entry entry, TextRange range)
	{
		internal Entry Entry { get; } = entry;

		internal TextRange Range { get; } = range;

		internal List<Node> Children { get; } = [];
	}
}
