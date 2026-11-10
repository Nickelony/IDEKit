using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.Benchmarks;

/// <summary>The comment scanner and the operations built on it, over ordinary source code.</summary>
[MemoryDiagnoser]
public class CommentScanBenchmarks
{
	private string _code = string.Empty;

	[Params(1_000, 50_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup() => _code = Workloads.Indented(LineCount, "    ") + "/* closing block */ end";

	[Benchmark]
	public CommentSpan? FindComment() => CommentOperations.FindComment(_code, Workloads.CStyleSyntax);

	[Benchmark]
	public int EnumerateEveryComment()
	{
		int count = 0;

		foreach (CommentSpan _ in CommentOperations.EnumerateComments(_code, Workloads.CStyleSyntax))
			count++;

		return count;
	}

	[Benchmark]
	public string MaskComments() => CommentOperations.MaskComments(_code, Workloads.CStyleSyntax);

	[Benchmark]
	public string RemoveComments() => CommentOperations.RemoveComments(_code, Workloads.CStyleSyntax);
}
