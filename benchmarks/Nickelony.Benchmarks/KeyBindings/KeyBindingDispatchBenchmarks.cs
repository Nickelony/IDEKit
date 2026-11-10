using BenchmarkDotNet.Attributes;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Benchmarks;

/// <summary>The per-stroke cost and allocation of <see cref="KeyBindingDispatcher.Dispatch"/>, which runs on every key press.</summary>
[MemoryDiagnoser]
public class KeyBindingDispatchBenchmarks
{
	private KeyBindingDispatcher _dispatcher = null!;

	private KeyStroke _boundStroke;
	private KeyStroke _unboundStroke;
	private KeyStroke _chordFirstStroke;
	private KeyStroke _chordSecondStroke;

	[Params(100, 2_000)]
	public int CommandCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		KeyBindingService service = KeyBindingWorkloads.CreateService(CommandCount);

		_dispatcher = new KeyBindingDispatcher(service, new KeyBindingDispatcherHooks(CanRunCommand: static _ => true, RunCommand: static _ => { }));

		_boundStroke = KeyBindingWorkloads.DefaultChord(0).Strokes[0];
		_unboundStroke = KeyBindingWorkloads.UnboundChord(0).Strokes[0];

		KeyChord chord = KeyBindingWorkloads.DefaultChord(CommandCount - 1);

		_chordFirstStroke = chord.Strokes[0];
		_chordSecondStroke = chord.Strokes.Length > 1 ? chord.Strokes[1] : chord.Strokes[0];
	}

	[Benchmark]
	public KeyStrokeDispatchOutcome DispatchBoundStroke() => _dispatcher.Dispatch(_boundStroke, context: null);

	[Benchmark]
	public KeyStrokeDispatchOutcome DispatchUnboundStroke() => _dispatcher.Dispatch(_unboundStroke, context: null);

	[Benchmark]
	public KeyStrokeDispatchOutcome DispatchTwoStrokeChord()
	{
		_ = _dispatcher.Dispatch(_chordFirstStroke, context: null);
		return _dispatcher.Dispatch(_chordSecondStroke, context: null);
	}
}
