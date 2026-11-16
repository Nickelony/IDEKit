using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.Scanning;

namespace Nickelony.Benchmarks;

/// <summary>
/// The comment scanner over one long run of quotes, which opens a raw string. Each size is four times
/// the one before, so a linear scan shows a mean four times larger per step and a quadratic rescan shows one sixteen
/// times larger.
/// </summary>
[MemoryDiagnoser]
public class QuoteRunBenchmarks
{
	private string _quoteRun = string.Empty;

	[Params(50_000, 200_000, 800_000)]
	public int QuoteCount { get; set; }

	[GlobalSetup]
	public void Setup() => _quoteRun = new string('"', QuoteCount) + "x; // not a comment";

	[Benchmark]
	public CommentSpan? FindCommentAfterTheRun() => CommentOperations.FindComment(_quoteRun, Workloads.CStyleSyntax);
}
