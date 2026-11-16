using System.Text.RegularExpressions;
using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.FindReplace;

namespace Nickelony.Benchmarks;

/// <summary>Find and replace over a document.</summary>
[MemoryDiagnoser]
public class FindReplaceBenchmarks
{
	private string _text = string.Empty;
	private RegexFindQuery _query;

	[Params(1_000, 50_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		_text = Workloads.Plain(LineCount);
		_query = new RegexFindQuery("offset", RegexOptions.CultureInvariant);
	}

	[Benchmark]
	public int CountMatches() => FindReplaceOperations.CountMatches(_text, _query);

	[Benchmark]
	public int FindAllMatches() => FindReplaceOperations.FindAllMatches(_text, _query).Count;

	[Benchmark]
	public bool FindNextMatchFromTheMiddle() => FindReplaceOperations.FindNextMatch(_text, _text.Length / 2, _query) is not null;

	[Benchmark]
	public bool FindPreviousMatchFromTheEnd() => FindReplaceOperations.FindPreviousMatch(_text, _text.Length, _query) is not null;

	[Benchmark]
	public string ReplaceAll() => FindReplaceOperations.ReplaceAll(_text, _query, "shift");
}
