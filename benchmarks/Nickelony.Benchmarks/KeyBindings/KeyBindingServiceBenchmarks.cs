using BenchmarkDotNet.Attributes;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Benchmarks;

/// <summary>
/// The cost of the service operations that rebuild the published maps: construction, the <c>Validate</c> dry run
/// and the <c>Apply</c> publish, over a small and a large catalog.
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
		_service = KeyBindingService.CreateAsync(_catalog, new InMemoryKeyBindingOverrideStore()).GetAwaiter().GetResult();

		_freeChord = [KeyBindingWorkloads.UnboundChord(0)];
		_ownedChord = [KeyBindingWorkloads.DefaultChord(1)];

		_alternatingBindings =
		[
			[KeyBindingWorkloads.UnboundChord(0)],
			[KeyBindingWorkloads.UnboundChord(1)],
		];

		// The first stroke of a two-stroke chord, which is a prefix of every chord that starts with it.
		_prefixOfOtherChords = [new KeyChord(KeyBindingWorkloads.DefaultChord(KeyBindingWorkloads.TwoStrokeCommandIndex).Strokes[0])];

		string command = KeyBindingWorkloads.CommandId(0);

		KeyBindingWorkloads.Require(_service.Validate(command, _freeChord) == KeyBindingOutcome.Succeeded, "a free chord validates");
		KeyBindingWorkloads.Require(_service.Validate(command, _ownedChord) == KeyBindingOutcome.Conflict, "an owned chord conflicts");

		KeyBindingWorkloads.Require(
			_service.Validate(command, _prefixOfOtherChords) == KeyBindingOutcome.PrefixConflict,
			"a prefix chord conflicts as a prefix"
		);
	}

	[Benchmark]
	public Task<KeyBindingService> Construct() => KeyBindingService.CreateAsync(_catalog, new InMemoryKeyBindingOverrideStore());

	[Benchmark]
	public KeyBindingOutcome ValidateFreeChord() => _service.Validate(KeyBindingWorkloads.CommandId(0), _freeChord);

	[Benchmark]
	public KeyBindingOutcome ValidateChordOwnedByAnotherCommand() => _service.Validate(KeyBindingWorkloads.CommandId(0), _ownedChord);

	[Benchmark]
	public KeyBindingOutcome ValidateChordThatIsAPrefix() => _service.Validate(KeyBindingWorkloads.CommandId(0), _prefixOfOtherChords);

	/// <summary>
	/// Each call moves the command between two free chords, so every call changes the bindings and publishes new maps.
	/// </summary>
	[Benchmark]
	public Task<KeyBindingOutcome> ApplyAndPublish()
	{
		_useSecondBinding = !_useSecondBinding;
		return _service.ApplyAsync(KeyBindingWorkloads.CommandId(0), _alternatingBindings[_useSecondBinding ? 1 : 0]);
	}
}
