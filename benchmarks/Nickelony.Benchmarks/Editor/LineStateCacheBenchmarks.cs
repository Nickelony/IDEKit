using BenchmarkDotNet.Attributes;
using Nickelony.CodeKit.Editor.Scanning;
using Nickelony.CodeKit.Text;

namespace Nickelony.Benchmarks;

/// <summary>
/// The incremental line-state cache: a first scan through every line, which materializes one string per line
/// for the transition, and the rescan of the second half after an edit in the middle.
/// </summary>
[MemoryDiagnoser]
public class LineStateCacheBenchmarks
{
	private StringTextSnapshot _original = new(string.Empty);
	private StringTextSnapshot _edited = new(string.Empty);

	private IncrementalLineStateCache<int> _warmCache = null!;
	private int _editOffset;
	private bool _showsOriginal;

	[Params(1_000, 100_000)]
	public int LineCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		string text = Workloads.Plain(LineCount);

		_original = new StringTextSnapshot(text);
		_editOffset = text.Length / 2;
		_edited = new StringTextSnapshot(text.Insert(_editOffset, "{"));

		_ = _original.GetLineByOffset(0);
		_ = _edited.GetLineByOffset(0);

		_warmCache = CreateCache(_original);
		_showsOriginal = true;

		_ = _warmCache.GetLineStartState(LineCount);
	}

	[Benchmark]
	public int FullScan() => CreateCache(_original).GetLineStartState(LineCount);

	/// <summary>
	/// Each call swaps the document between its two versions, so every call edits the middle and rescans what follows.
	/// </summary>
	[Benchmark]
	public int RescanAfterAnEditInTheMiddle()
	{
		_showsOriginal = !_showsOriginal;
		_warmCache.HandleTextChanged(_showsOriginal ? _original : _edited, _editOffset);

		return _warmCache.GetLineStartState(LineCount);
	}

	private static IncrementalLineStateCache<int> CreateCache(ITextSnapshot snapshot) =>
		new(snapshot, static (lineText, state) => state + lineText.Length);
}
