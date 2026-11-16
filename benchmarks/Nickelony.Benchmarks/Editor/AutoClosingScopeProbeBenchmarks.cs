using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Text;

namespace Nickelony.Benchmarks;

/// <summary>
/// The scope probe as the typing path uses it: a new probe for the snapshot of each keystroke, asked about the caret
/// and the offset after it.
/// </summary>
[MemoryDiagnoser]
public class AutoClosingScopeProbeBenchmarks
{
	private StringTextSnapshot _snapshot = new(string.Empty);

	private int _middle;
	private int _end;

	[Params(1_000, 25_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		string text = Workloads.Plain(LineCount);

		_snapshot = new StringTextSnapshot(text);
		_middle = text.IndexOf('\n', text.Length / 2);
		_end = text.Length;
	}

	[Benchmark]
	public AutoClosingScopeKinds CaretInTheMiddle() => Ask(_middle);

	[Benchmark]
	public AutoClosingScopeKinds CaretAtTheEnd() => Ask(_end);

	private AutoClosingScopeKinds Ask(int caretOffset)
	{
		var probe = new AutoClosingScopeProbe(_snapshot, Workloads.CStyleSyntax);
		return probe.GetScopeAt(caretOffset) | probe.GetScopeAt(caretOffset + 1);
	}
}
