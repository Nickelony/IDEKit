using System.Text.RegularExpressions;
using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.FindReplace;

namespace Nickelony.Benchmarks;

/// <summary>
/// The regex cache behind the find helpers, searched with a set of distinct patterns in turn. The cache holds a fixed number of
/// entries, so the smaller set stays cached and the larger set evicts each pattern before it is searched again.
/// </summary>
[MemoryDiagnoser]
public class RegexCacheBenchmarks
{
	private const string Line = "a short line with a value";

	private SearchQuery[] _queries = [];

	[Params(16, 256)]
	public int PatternCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		_queries =
		[
			.. Enumerable.Range(0, PatternCount).Select(index => new SearchQuery($"offset{index}|value", RegexOptions.CultureInvariant)),
		];
	}

	[Benchmark]
	public int FindNextOverEveryPattern()
	{
		int found = 0;

		foreach (SearchQuery query in _queries)
		{
			if (FindReplaceOperations.FindNextMatch(Line, 0, query) is not null)
				found++;
		}

		return found;
	}
}
