using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.Formatting;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;

namespace Nickelony.Benchmarks;

/// <summary>Indentation conversion, tab expansion and trailing-whitespace trimming over a whole document.</summary>
[MemoryDiagnoser]
public class WhitespaceBenchmarks
{
	private const int TabSize = 4;

	private string _tabIndented = string.Empty;
	private string _spaceIndented = string.Empty;

	private StringTextSnapshot _tabSnapshot = new(string.Empty);
	private StringTextSnapshot _spaceSnapshot = new(string.Empty);

	[Params(1_000, 50_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		_tabIndented = Workloads.Indented(LineCount, "\t");
		_spaceIndented = Workloads.Indented(LineCount, new string(' ', TabSize));
		_tabSnapshot = new StringTextSnapshot(_tabIndented);
		_spaceSnapshot = new StringTextSnapshot(_spaceIndented);

		_ = _tabSnapshot.GetLineByOffset(0);
		_ = _spaceSnapshot.GetLineByOffset(0);
	}

	[Benchmark]
	public string ConvertIndentationToSpaces() => WhitespaceOperations.ConvertIndentationToSpaces(_tabIndented, TabSize);

	[Benchmark]
	public string ConvertIndentationToTabs() => WhitespaceOperations.ConvertIndentationToTabs(_spaceIndented, TabSize);

	[Benchmark]
	public string ConvertIndentationToTabsWhenAlreadyTabs() => WhitespaceOperations.ConvertIndentationToTabs(_tabIndented, TabSize);

	[Benchmark]
	public string ExpandTabs() => WhitespaceOperations.ExpandTabs(_tabIndented, TabSize);

	[Benchmark]
	public string ResizeIndentation() => WhitespaceOperations.ResizeIndentation(_spaceIndented, TabSize, 2);

	[Benchmark]
	public int PlanToSpaces() => IndentationConversionPlanner.PlanToSpaces(_tabSnapshot, TabSize, IndentationConversionOptions.Default).Edits.Count;

	[Benchmark]
	public int PlanToTabs() => IndentationConversionPlanner.PlanToTabs(_spaceSnapshot, TabSize, IndentationConversionOptions.Default).Edits.Count;

	[Benchmark]
	public string TrimTrailingWhitespace() => TrimTrailingWhitespaceFormatter.Instance.FormatDocument(_spaceIndented);
}
