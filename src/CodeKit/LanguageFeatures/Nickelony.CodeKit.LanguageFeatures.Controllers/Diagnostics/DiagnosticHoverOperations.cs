using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;

/// <summary>
/// Writes the Markdown of a diagnostic hover, with its code as a link and its related places as links that a host
/// routes back to the diagnostic.
/// </summary>
/// <remarks>
/// <para>
/// A host renders the Markdown into its hover popup and lets the link scheme <see cref="RelatedInformationScheme"/>
/// reach its hyperlink callback, which reads the link with <see cref="TryGetRelatedInformation"/>
/// and navigates with <see cref="CodeEditorDiagnosticExtensions"/>. A code link is an ordinary absolute link,
/// so the host opens it as it opens any other link of the content.
/// </para>
/// <para>
/// The Markdown escapes the diagnostic text, so a message with an asterisk, a bracket or an angle bracket shows
/// as the producer wrote it.
/// </para>
/// </remarks>
public static class DiagnosticHoverOperations
{
	// The characters that start emphasis, code, a link or markup in Markdown; a backslash before each one shows it as text.
	private const string MarkdownSpecialCharacters = "\\`*_[]<>";

	/// <summary>The scheme of the link that stands for one related place of a diagnostic.</summary>
	public static string RelatedInformationScheme { get; } = "diagnostic-related";

	/// <summary>Writes the Markdown of the hover of a diagnostic.</summary>
	/// <param name="diagnostic">The diagnostic to describe.</param>
	/// <param name="describeLocation">
	/// Names a related place in a link, or <see langword="null"/> to use the file name with the one-based
	/// line and column, such as <c>Program.cs:12:5</c>.
	/// </param>
	/// <returns>
	/// The Markdown: the severity and the message, then the source and the code
	/// when the diagnostic has either, then one list item for each related place.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="diagnostic"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The code
	/// is a link when <see cref="Diagnostic.CodeLink"/> is set and plain text otherwise. The link of the related
	/// place at index <c>n</c> of <see cref="Diagnostic.RelatedInformation"/> is <c>diagnostic-related:n</c>,
	/// which <see cref="TryGetRelatedInformation"/> reads back.
	/// </remarks>
	public static string BuildMarkdown(Diagnostic diagnostic, Func<DiagnosticRelatedInformation, string>? describeLocation = null)
	{
		ArgumentNullException.ThrowIfNull(diagnostic);

		var markdown = new StringBuilder();

		markdown.Append("**").Append(diagnostic.Severity).Append("**: ").Append(Escape(diagnostic.Message));

		string? origin = DescribeOrigin(diagnostic);

		if (origin is not null)
			markdown.Append("\n\n").Append(origin);

		if (diagnostic.RelatedInformation.Count > 0)
			markdown.Append('\n');

		for (int index = 0; index < diagnostic.RelatedInformation.Count; index++)
		{
			DiagnosticRelatedInformation related = diagnostic.RelatedInformation[index];
			string label = describeLocation?.Invoke(related) ?? DescribeLocation(related);

			markdown
				.Append("\n- [")
				.Append(Escape(label))
				.Append("](")
				.Append(RelatedInformationScheme)
				.Append(':')
				.Append(index.ToString(CultureInfo.InvariantCulture))
				.Append(')');

			if (related.Message.Length > 0)
				markdown.Append(' ').Append(Escape(related.Message));
		}

		return markdown.ToString();
	}

	/// <summary>Reads the related place that a link of <see cref="BuildMarkdown"/> stands for.</summary>
	/// <param name="diagnostic">The diagnostic whose Markdown holds the link.</param>
	/// <param name="link">The link that the host's hyperlink callback received.</param>
	/// <param name="relatedInformation">Receives the related place.</param>
	/// <returns>
	/// <see langword="true"/> when the link uses <see cref="RelatedInformationScheme"/> and names a place
	/// of the diagnostic; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="diagnostic"/> or <paramref name="link"/> is <see langword="null"/>.
	/// </exception>
	public static bool TryGetRelatedInformation(
		Diagnostic diagnostic,
		Uri link,
		[NotNullWhen(true)] out DiagnosticRelatedInformation? relatedInformation
	)
	{
		ArgumentNullException.ThrowIfNull(diagnostic);
		ArgumentNullException.ThrowIfNull(link);

		relatedInformation = null;

		if (
			!link.IsAbsoluteUri
			|| !string.Equals(link.Scheme, RelatedInformationScheme, StringComparison.OrdinalIgnoreCase)
			|| !int.TryParse(s: link.AbsolutePath, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int index)
			|| index >= diagnostic.RelatedInformation.Count
		)
		{
			return false;
		}

		relatedInformation = diagnostic.RelatedInformation[index];
		return true;
	}

	private static string? DescribeOrigin(Diagnostic diagnostic)
	{
		if (diagnostic.Source is null && diagnostic.Code is null)
			return null;

		var origin = new StringBuilder();

		if (diagnostic.Source is not null)
			origin.Append(Escape(diagnostic.Source));

		if (diagnostic.Code is not null)
		{
			if (origin.Length > 0)
				origin.Append(' ');

			string code = Escape(diagnostic.Code);

			if (diagnostic.CodeLink is { } link)
				origin.Append('[').Append(code).Append("](<").Append(link.AbsoluteUri).Append(">)");
			else
				origin.Append(code);
		}

		return origin.ToString();
	}

	private static string DescribeLocation(DiagnosticRelatedInformation related)
	{
		string document = related.DocumentUri.LocalPath is { } path ? Path.GetFileName(path) : related.DocumentUri.ToString();
		return string.Create(CultureInfo.InvariantCulture, $"{document}:{related.Range.Start.Line + 1}:{related.Range.Start.Character + 1}");
	}

	private static string Escape(string text)
	{
		if (text.AsSpan().IndexOfAny(MarkdownSpecialCharacters) < 0)
			return text;

		var escaped = new StringBuilder(text.Length + 4);

		foreach (char character in text)
		{
			if (MarkdownSpecialCharacters.Contains(character, StringComparison.Ordinal))
				escaped.Append('\\');

			escaped.Append(character);
		}

		return escaped.ToString();
	}
}
