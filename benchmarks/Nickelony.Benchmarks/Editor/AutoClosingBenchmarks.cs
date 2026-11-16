using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Text;

namespace Nickelony.Benchmarks;

/// <summary>
/// The auto-closing resolver on the typing path, at the start and the end of a small and a large document.
/// </summary>
[MemoryDiagnoser]
public class AutoClosingBenchmarks
{
	private StringTextSnapshot _snapshot = new(string.Empty);
	private AutoClosingOptions _options = AutoClosingOptions.Default;

	private int _insideEmptyPair;
	private int _atEnd;

	[Params(100, 100_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		string text = Workloads.Plain(LineCount) + "\nresult = call()";

		_snapshot = new StringTextSnapshot(text);
		_atEnd = text.Length;
		_insideEmptyPair = text.Length - 1;
		_options = AutoClosingOptions.Default with { ClosingTextSkipTracking = AutoClosingTrackingMode.Always };

		_ = _snapshot.GetLineByOffset(0);
	}

	[Benchmark]
	public bool OpenBracketAtTheStart() => Plan(caretOffset: 0, "(");

	[Benchmark]
	public bool OpenBracketAtTheEnd() => Plan(_atEnd, "(");

	[Benchmark]
	public bool QuoteAtTheEnd() => Plan(_atEnd, "\"");

	[Benchmark]
	public bool ClosingBracketSkipsOverAnExistingOne() => Plan(_insideEmptyPair, ")");

	[Benchmark]
	public bool PlainLetterAtTheEnd() => Plan(_atEnd, "a");

	private bool Plan(int caretOffset, string input)
	{
		var request = new AutoClosingRequest(Snapshot: _snapshot, caretOffset, InputText: input, Options: _options);
		return AutoClosingPlanner.TryPlanAction(in request, out _);
	}
}
