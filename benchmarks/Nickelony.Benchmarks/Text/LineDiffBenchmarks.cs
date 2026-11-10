using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Text.Diffing;

namespace Nickelony.Benchmarks;

/// <summary>The line diff behind the change markers, for one edited line and for a document where every line changed.</summary>
[MemoryDiagnoser]
public class LineDiffBenchmarks
{
	private string[] _baseline = [];
	private string[] _oneLineEdited = [];
	private string[] _everyLineEdited = [];

	[Params(1_000, 20_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		_baseline = Workloads.Lines(Workloads.Plain(LineCount));
		_oneLineEdited = Workloads.WithLineChanged(_baseline, LineCount / 2);
		_everyLineEdited = [.. _baseline.Select(line => line + " -- edited")];
	}

	[Benchmark]
	public int ChangedLineNumbersForOneEditedLine() => LineDiffer.GetChangedLineNumbers(_baseline, _oneLineEdited).ChangedLineNumbers.Count;

	[Benchmark]
	public int HunksForOneEditedLine() => LineDiffer.GetHunks(_baseline, _oneLineEdited).Count;

	[Benchmark]
	public int ChangedLineNumbersForEveryLineEdited() => LineDiffer.GetChangedLineNumbers(_baseline, _everyLineEdited).ChangedLineNumbers.Count;

	[Benchmark]
	public int HunksForEveryLineEdited() => LineDiffer.GetHunks(_baseline, _everyLineEdited).Count;
}
