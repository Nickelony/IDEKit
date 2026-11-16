using BenchmarkDotNet.Attributes;
using Nickelony.Toolkit.TextDiff;

namespace Nickelony.Benchmarks;

/// <summary>
/// The line diff behind the change markers, for one edited line and for a document where every line changed.
/// </summary>
[MemoryDiagnoser]
public class LineDiffBenchmarks
{
	private static readonly DiffOptions s_lineOnly = new() { ComputeInlineChanges = false };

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
	public int HunksForOneEditedLine() => LineDiffer.Compare(_baseline, _oneLineEdited, s_lineOnly).Hunks.Count;

	[Benchmark]
	public int HunksForEveryLineEdited() => LineDiffer.Compare(_baseline, _everyLineEdited, s_lineOnly).Hunks.Count;

	[Benchmark]
	public int InlineChangesForOneEditedLine() => LineDiffer.Compare(_baseline, _oneLineEdited).Hunks.Sum(hunk => hunk.InlineChanges.Count);
}
