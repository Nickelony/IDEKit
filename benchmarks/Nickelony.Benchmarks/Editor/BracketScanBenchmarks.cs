using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.Brackets;

namespace Nickelony.Benchmarks;

/// <summary>
/// The bracket scan that the bracket colorizer repeats for each keystroke, over a small document, one at the default
/// bound of the colorizer, and one of a megabyte.
/// </summary>
[MemoryDiagnoser]
public class BracketScanBenchmarks
{
	private string _text = string.Empty;

	[Params(1_000, 4_800, 25_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup() => _text = Workloads.Plain(LineCount);

	[Benchmark]
	public int ScanTheWholeText() => BracketOperations.Scan(_text, Workloads.CStyleSyntax).Count;
}
