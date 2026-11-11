using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>An editor with lines of given lengths that records the calls the editor commands made.</summary>
internal sealed class FakeEditorNavigationTarget(params int[] lineLengths) : IEditorNavigationTarget
{
	/// <summary>The calls in order: <c>move:</c> with the one-based line and column, <c>select:</c> with the range, or <c>reveal:</c> with the line.</summary>
	public List<string> Log { get; } = [];

	public int LineCount => lineLengths.Length;

	public int CaretLineNumber { get; private set; } = 1;

	public int CaretColumn { get; private set; } = 1;

	public int GetLineLength(int lineNumber) => lineLengths[lineNumber - 1];

	public void MoveCaret(int lineNumber, int column)
	{
		Log.Add($"move:{lineNumber}:{column}");

		CaretLineNumber = lineNumber;
		CaretColumn = column;
	}

	public void SelectRange(TextPositionRange range) =>
		Log.Add($"select:{range.Start.Line}:{range.Start.Character}-{range.End.Line}:{range.End.Character}");

	public void RevealLine(int lineNumber) => Log.Add($"reveal:{lineNumber}");

	public void SaveView() { }

	public void RestoreView() { }
}
