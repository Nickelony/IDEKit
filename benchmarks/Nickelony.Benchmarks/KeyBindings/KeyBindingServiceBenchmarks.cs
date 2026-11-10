using BenchmarkDotNet.Attributes;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Benchmarks;

/// <summary>
/// The cost of the service operations that rebuild the published maps: construction, the <c>Validate</c> dry run and the <c>Apply</c>
/// publish, over a small and a large catalog.
/// </summary>
[MemoryDiagnoser]
public class KeyBindingServiceBenchmarks
{
	private KeyBindingCatalog _catalog = null!;
	private KeyBindingService _service = null!;

	private KeyChord[] _freeChord = [];
	private KeyChord[] _ownedChord = [];
	private KeyChord[] _prefixOfOtherChords = [];

	private KeyChord[][] _alternatingBindings = [];
	private bool _useSecondBinding;

	[Params(100, 2_000)]
	public int CommandCount { get; set; }

	[GlobalSetup]
	public void Setup()
	{
		_catalog = KeyBindingWorkloads.CreateCatalog(CommandCount);
		_service = new KeyBindingService(_catalog, new MemoryKeyBindingOverrideStore());

		_freeChord = [KeyBindingWorkloads.UnboundChord(0)];
		_ownedChord = [KeyBindingWorkloads.DefaultChord(1)];
		_alternatingBindings = [[KeyBindingWorkloads.UnboundChord(0)], [KeyBindingWorkloads.UnboundChord(1)]];

		// The first stroke of a two-stroke chord, which is a prefix of every chord that starts with it.
		_prefixOfOtherChords = [new KeyChord(KeyBindingWorkloads.DefaultChord(CommandCount - 1).Strokes[0])];
	}

	[Benchmark]
	public KeyBindingService Construct() => new(_catalog, new MemoryKeyBindingOverrideStore());

	[Benchmark]
	public KeyBindingOutcome ValidateFreeChord() => _service.Validate(KeyBindingWorkloads.CommandId(0), _freeChord);

	[Benchmark]
	public KeyBindingOutcome ValidateChordOwnedByAnotherCommand() => _service.Validate(KeyBindingWorkloads.CommandId(0), _ownedChord);

	[Benchmark]
	public KeyBindingOutcome ValidateChordThatIsAPrefix() => _service.Validate(KeyBindingWorkloads.CommandId(0), _prefixOfOtherChords);

	/// <summary>Each call moves the command between two free chords, so every call changes the bindings and publishes new maps.</summary>
	[Benchmark]
	public KeyBindingOutcome ApplyAndPublish()
	{
		_useSecondBinding = !_useSecondBinding;
		return _service.Apply(KeyBindingWorkloads.CommandId(0), _alternatingBindings[_useSecondBinding ? 1 : 0]);
	}
}
