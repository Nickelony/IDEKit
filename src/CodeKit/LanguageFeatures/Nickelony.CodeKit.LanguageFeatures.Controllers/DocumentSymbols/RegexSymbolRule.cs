using System.Text.RegularExpressions;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;

/// <summary>
/// Tells <see cref="RegexDocumentSymbolProvider"/> which text declares a symbol, and what kind of symbol it is.
/// </summary>
/// <remarks>
/// <para>
/// Every match of <see cref="Pattern"/> is a symbol. The group <c>name</c> holds its name and its selection range.
/// The group <c>detail</c> is optional and holds the text beside the name in the outline, such as a parameter list.
/// The group <c>level</c> is optional too, and its length is the depth of the symbol, so a pattern
/// such as <c>^(?&lt;level&gt;#{1,6})\s+(?&lt;name&gt;.+)$</c> lists the headings of a Markdown file as a tree.
/// </para>
/// <para>
/// The pattern reads the whole text, so a host that anchors it to the start of a line
/// sets <see cref="RegexOptions.Multiline"/>.
/// </para>
/// </remarks>
public sealed record RegexSymbolRule
{
	/// <param name="pattern">The pattern of a declaration, with a group named <c>name</c>.</param>
	/// <param name="kind">The kind of the symbols that the pattern finds.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="pattern"/> or <paramref name="kind"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="pattern"/> has no group named <c>name</c>.</exception>
	public RegexSymbolRule(Regex pattern, DocumentSymbolKind kind)
	{
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(kind);

		if (!pattern.GetGroupNames().Contains("name", StringComparer.Ordinal))
			throw new ArgumentException("The pattern must have a group named name.", nameof(pattern));

		Pattern = pattern;
		Kind = kind;
	}

	/// <summary>The pattern of a declaration.</summary>
	public Regex Pattern { get; }

	/// <summary>The kind of the symbols that the pattern finds.</summary>
	public DocumentSymbolKind Kind { get; }
}
