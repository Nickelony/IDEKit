using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Benchmarks;

/// <summary>
/// Edit preparation, application and offset mapping, and the minimal-edit calculation that runs after a document
/// is replaced.
/// </summary>
[MemoryDiagnoser]
public class TextEditBenchmarks
{
	private string _text = string.Empty;
	private string _typedCharacter = string.Empty;
	private string _linesEdited = string.Empty;
	private string _crlfText = string.Empty;

	private StringTextSnapshot _snapshot = new(string.Empty);
	private StringTextSnapshot _crlfSnapshot = new(string.Empty);

	private TextIncrementalEdit[] _edits = [];
	private PreparedTextEdits _prepared = null!;
	private int[] _offsets = [];

	[Params(1_000, 20_000)]
	public int LineCount { get; set; }

	/// <summary>The number of lines an edit touches: every tenth line.</summary>
	private int EditCount => LineCount / 10;

	[GlobalSetup]
	public void Setup()
	{
		_text = Workloads.Plain(LineCount);
		_snapshot = new StringTextSnapshot(_text);

		int middle = _text.Length / 2;
		_typedCharacter = _text.Insert(middle, "x");

		string[] lines = Workloads.Lines(_text);

		for (int index = 0; index < lines.Length; index += lines.Length / 20)
			lines[index] += " -- edited";

		_linesEdited = string.Join('\n', lines);

		_edits =
		[
			.. Enumerable
				.Range(0, EditCount)
				.Select(index => new TextIncrementalEdit(new TextRange(_snapshot.GetLineByNumber((index * 10) + 1).Offset, 5), "alter")),
		];

		_prepared = TextEditKernel.Prepare(_snapshot, _edits).Edits;
		_offsets = [.. Enumerable.Range(0, 1_000).Select(index => index * (_text.Length / 1_000))];

		_crlfText = Workloads.Plain(LineCount, "\r\n");
		_crlfSnapshot = new StringTextSnapshot(_crlfText);

		_ = _snapshot.GetLineByOffset(0);
		_ = _crlfSnapshot.GetLineByOffset(0);
	}

	[Benchmark]
	public int PrepareEveryTenthLine() => TextEditKernel.Prepare(_snapshot, _edits).Edits.Operations.Count;

	[Benchmark]
	public int PrepareSkippingInvalidEntries() => TextEditKernel.PrepareSkippingInvalidEntries(_snapshot, _edits).Edits.Operations.Count;

	[Benchmark]
	public string ApplyPreparedEdits() => _prepared.ApplyTo(_text);

	[Benchmark]
	public int[] MapThousandOffsets() => _prepared.MapOffsets(_offsets);

	[Benchmark]
	public TextIncrementalEdit ComputeOneTypedCharacter() => TextIncrementalEditCalculator.Compute(_text, _typedCharacter);

	[Benchmark]
	public int ComputeHunkEditsForTwentyEditedLines() => TextIncrementalEditCalculator.ComputeHunkEdits(_text, _linesEdited).Count;

	[Benchmark]
	public int PlanConversionFromCrLfToLf() => LineTerminatorPlanner.PlanConversion(_crlfSnapshot, LineTerminatorStyle.Lf).Count;

	[Benchmark]
	public int PlanConversionWhenNothingChanges() => LineTerminatorPlanner.PlanConversion(_snapshot, LineTerminatorStyle.Lf).Count;
}
