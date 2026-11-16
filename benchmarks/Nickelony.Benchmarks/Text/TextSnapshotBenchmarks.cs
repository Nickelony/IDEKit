using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Text;

namespace Nickelony.Benchmarks;

/// <summary>
/// The cost of a snapshot's line table and of the offset and line lookups that every editor feature performs.
/// </summary>
[MemoryDiagnoser]
public class TextSnapshotBenchmarks
{
	private string _text = string.Empty;
	private StringTextSnapshot _snapshot = new(string.Empty);

	[Params(1_000, 100_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		_text = Workloads.Plain(LineCount);
		_snapshot = new StringTextSnapshot(_text);

		_ = _snapshot.GetLineByOffset(0);
	}

	[Benchmark]
	public int BuildLineTable()
	{
		var snapshot = new StringTextSnapshot(_text);
		return snapshot.GetLineByOffset(_text.Length).LineNumber;
	}

	[Benchmark]
	public int GetLineByOffsetInTheMiddle() => _snapshot.GetLineByOffset(_text.Length / 2).LineNumber;

	[Benchmark]
	public int GetLineByNumberInTheMiddle() => _snapshot.GetLineByNumber(LineCount / 2).Length;

	[Benchmark]
	public string GetTextOfTheMiddleLine()
	{
		ITextLine line = _snapshot.GetLineByNumber(LineCount / 2);
		return _snapshot.GetText(line.Offset, line.Length);
	}
}
