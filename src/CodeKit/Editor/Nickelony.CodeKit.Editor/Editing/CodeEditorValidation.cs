namespace Nickelony.CodeKit.Editor.Editing;

/// <summary>Checks the state of the <see cref="CodeEditor"/> that an editing operation requires.</summary>
internal static class CodeEditorValidation
{
	/// <summary>Checks that the editor shows a document.</summary>
	/// <param name="editor">The editor to check.</param>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	internal static void ValidateDocument(CodeEditor editor)
	{
		if (!editor.HasDocument)
			throw new InvalidOperationException("The editor has no document assigned.");
	}

	/// <summary>Checks that a line number names a line of the document of the editor.</summary>
	/// <param name="editor">The editor whose document holds the line.</param>
	/// <param name="lineNumber">The one-based line number to check.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="lineNumber"/> is not a line of the document.
	/// </exception>
	internal static void ValidateLine(CodeEditor editor, int lineNumber)
	{
		if (lineNumber < 1 || lineNumber > editor.LineCount)
			throw new ArgumentOutOfRangeException(nameof(lineNumber), lineNumber, $"The document has lines 1 to {editor.LineCount}.");
	}
}
