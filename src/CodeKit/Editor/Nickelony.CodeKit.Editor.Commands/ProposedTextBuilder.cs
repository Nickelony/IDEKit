using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>
/// Applies the edits of a proposal to the text of one document, each finding the text it replaces by content
/// and not by offset.
/// </summary>
internal static class ProposedTextBuilder
{
	/// <summary>
	/// Builds the text a document would have if every edit applied, each to the result of the ones before it.
	/// </summary>
	/// <param name="text">The current text of the document.</param>
	/// <param name="edits">The edits of the document, in order.</param>
	/// <param name="name">What a message calls the document.</param>
	/// <returns>The proposed text, with the line terminators of <paramref name="text"/>.</returns>
	/// <exception cref="CommandInvalidArgumentsException">The text to replace is empty.</exception>
	/// <exception cref="CommandUnavailableException">
	/// An old text occurs no time or more than once, so the edit would land nowhere or anywhere.
	/// </exception>
	/// <remarks>
	/// Text with CRLF terminators is edited as LF text and goes back to CRLF, and text with LF
	/// terminators or none takes the old and new text as LF text, so the edit matches whichever style the caller wrote.
	/// Any other text is edited as it is, because a caller cannot guess the terminator of a line there.
	/// </remarks>
	internal static string Build(string text, IEnumerable<ProposedEdit> edits, string name)
	{
		LineTerminatorStyle style = LineTerminatorDetector.Detect(text);

		bool isCrLf = style == LineTerminatorStyle.CrLf;
		bool normalizesEdits = isCrLf || style is LineTerminatorStyle.Lf or LineTerminatorStyle.None;

		string current = isCrLf ? LineTerminatorNormalizer.NormalizeToLineFeeds(text) : text;

		foreach (ProposedEdit edit in edits)
		{
			string oldText = normalizesEdits ? LineTerminatorNormalizer.NormalizeToLineFeeds(edit.OldText) : edit.OldText;
			string newText = normalizesEdits ? LineTerminatorNormalizer.NormalizeToLineFeeds(edit.NewText) : edit.NewText;

			if (oldText.Length == 0)
			{
				throw new CommandInvalidArgumentsException(
					"The text to replace must not be empty. Pass the text to find, with enough of its surroundings to occur once."
				);
			}

			int offset = current.IndexOf(oldText, StringComparison.Ordinal);

			if (offset < 0)
				throw new CommandUnavailableException($"{name} does not contain the text to replace. Read it again.");

			if (current.IndexOf(oldText, offset + 1, StringComparison.Ordinal) >= 0)
				throw new CommandUnavailableException($"{name} contains the text to replace more than once. Include more of its surroundings.");

			current = string.Concat(current.AsSpan(0, offset), newText, current.AsSpan(offset + oldText.Length));
		}

		return isCrLf ? current.Replace("\n", "\r\n", StringComparison.Ordinal) : current;
	}
}
