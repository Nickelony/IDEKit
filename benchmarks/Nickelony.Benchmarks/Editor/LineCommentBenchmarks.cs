using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.Comments;
using Nickelony.CodeKit.Text;

namespace Nickelony.Benchmarks;

/// <summary>The line-comment toggle over the selection of one line and over the whole document.</summary>
[MemoryDiagnoser]
public class LineCommentBenchmarks
{
	private StringTextSnapshot _snapshot = new(string.Empty);

	private TextRange _wholeDocument;
	private TextRange _oneLine;

	[Params(1_000, 50_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		string text = Workloads.Indented(LineCount, "    ");

		_snapshot = new StringTextSnapshot(text);
		_wholeDocument = new TextRange(0, text.Length);

		ITextLine middle = _snapshot.GetLineByNumber(LineCount / 2);
		_oneLine = new TextRange(middle.Offset, middle.Length);
	}

	[Benchmark]
	public bool ToggleOneLine() => Toggle(_oneLine);

	[Benchmark]
	public bool ToggleWholeDocument() => Toggle(_wholeDocument);

	private bool Toggle(TextRange selection)
	{
		var request = new LineCommentRequest(
			Snapshot: _snapshot,
			selection,
			Syntax: Workloads.CStyleSyntax,
			Action: LineCommentActionKind.Toggle,
			Spacing: LineCommentSpacingStyle.SpaceAfterDelimiter
		);

		return LineCommentPlanner.TryCreateEdit(in request, out _);
	}
}
