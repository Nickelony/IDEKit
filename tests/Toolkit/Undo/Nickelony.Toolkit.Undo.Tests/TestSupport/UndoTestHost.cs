namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// A level of two rooms that several authors write on, so a test sees whether an undo leaves the state that the remaining
/// changes made.
/// </summary>
/// <remarks>
/// The level has the cells <c>r1/a</c>, <c>r1/b</c> and <c>r2/a</c>. Each entry holds the values before and after its
/// change and restores them without a look at what is there now, so only the rules of the history keep the level right,
/// unless a test asks for one that looks.
/// </remarks>
internal sealed class UndoTestHost
{
	private static readonly string[] s_cells = ["r1/a", "r1/b", "r2/a"];

	private readonly ExecutionContext _flow = ExecutionContext.Capture() ?? throw new InvalidOperationException("The flow of the test is suppressed.");
	private readonly Dictionary<string, string> _values = s_cells.ToDictionary(cell => cell, _ => "-");
	private readonly Dictionary<UndoGroup, ExecutionContext> _flowsOfGroups = [];
	private readonly HashSet<(string Cell, string Value)> _seen = [.. s_cells.Select(cell => (cell, "-"))];

	public UndoTestHost(UndoHistoryOptions? options = null)
	{
		Level = Tracker.CreateHistory("level", options);
		Tree = Tracker.CreateHistory("tree", options);
	}

	public UndoTracker Tracker { get; } = new();

	public UndoHistory Level { get; }

	/// <summary>A second history, whose entries write on the same cells only when a test lets them.</summary>
	public UndoHistory Tree { get; }

	/// <summary>The values of <c>r1/a</c>, <c>r1/b</c> and <c>r2/a</c>, such as <c>3 - 7</c>.</summary>
	public string Values => string.Join(' ', s_cells.Select(cell => _values[cell]));

	/// <summary>What the file holds, which <see cref="Save"/> writes.</summary>
	public string File { get; set; } = "- - -";

	public string this[string cell] => _values[cell];

	/// <summary>The values that a cell had before the one of now.</summary>
	public IEnumerable<string> PastOf(string cell) => _seen.Where(seen => seen.Cell == cell && seen.Value != _values[cell]).Select(seen => seen.Value);

	/// <summary>Writes the file at once and marks the level as saved.</summary>
	public void Save()
	{
		File = Values;
		Level.MarkSaved();
	}

	/// <summary>Writes a value over a place, or over the whole level, and records it.</summary>
	/// <param name="author">Who makes the change.</param>
	/// <param name="place">The place, or <see langword="null"/> for everything.</param>
	/// <param name="value">The new value, which also names the entry.</param>
	/// <param name="group">The group that takes the entry.</param>
	/// <param name="history">The history, or <see langword="null"/> for <see cref="Level"/>.</param>
	/// <param name="key">The key by which the entry merges.</param>
	/// <param name="fails">Whether the undo throws after it changed something.</param>
	/// <param name="hasRedo">Whether the entry can be done again.</param>
	/// <param name="bytes">What the entry says that it holds.</param>
	/// <param name="onCheck">Runs whenever the entry is asked whether it can run.</param>
	/// <param name="onUndo">Runs at the start of the undo of the entry.</param>
	/// <param name="onRedo">Runs at the start of the redo of the entry.</param>
	/// <param name="checksContent">Whether the checks of the entry look for the values that it left or found.</param>
	public IUndoEntry Write(
		string? author,
		string? place,
		string value,
		UndoGroup? group = null,
		UndoHistory? history = null,
		string? key = null,
		bool fails = false,
		bool hasRedo = true,
		long bytes = 0,
		Action? onCheck = null,
		Action? onUndo = null,
		Action? onRedo = null,
		bool checksContent = false
	)
	{
		UndoPlaces places = place is null ? UndoPlaces.Everything : UndoPlaces.Of(place);
		BoardEntry entry = new(this, value, author, places, key)
		{
			CanRedo = hasRedo,
			Fails = fails,
			EstimatedBytes = bytes,
			OnCheck = onCheck,
			OnUndo = onUndo,
			OnRedo = onRedo,
			ChecksContent = checksContent,
		};

		(history ?? Level).Record(entry, group);
		return entry;
	}

	/// <summary>Writes a value as an entry does that a recorder extends.</summary>
	public void Set(string place, string value)
	{
		_values[place] = value;
		_ = _seen.Add((place, value));
	}

	/// <summary>
	/// Opens a group in a flow of its own, so only what names the group or goes on in its flow joins it.
	/// </summary>
	public UndoGroup Open(string description, string author) => InOwnFlow(() =>
	{
		UndoGroup group = Tracker.BeginGroup(description, author);
		_flowsOfGroups[group] = ExecutionContext.Capture() ?? _flow;

		return group;
	});

	/// <summary>Goes on in the flow of a group that <see cref="Open"/> opened.</summary>
	public T InFlowOf<T>(UndoGroup group, Func<T> call) => InFlow(_flowsOfGroups[group], call);

	/// <summary>
	/// Makes a call in a flow of its own, which sees no group of the test and leaves none open in it.
	/// </summary>
	public T InOwnFlow<T>(Func<T> call) => InFlow(_flow, call);

	private static T InFlow<T>(ExecutionContext flow, Func<T> call)
	{
		T? result = default;

		ExecutionContext.Run(flow, _ => result = call(), state: null);
		return result!;
	}

	/// <summary>Begins a capture of a place, or of the whole level, which holds its values of now.</summary>
	public UndoCaptureHandle<string[]> Capture(string description, string? author, string? place) =>
		Level.BeginCapture(CreateRequest(description, author, place));

	/// <summary>Creates the request of a capture of a place, or of the whole level.</summary>
	public UndoCaptureRequest<string[]> CreateRequest(string description, string? author, string? place)
	{
		UndoPlaces places = place is null ? UndoPlaces.Everything : UndoPlaces.Of(place);
		string[] cells = [.. s_cells.Where(cell => places.Overlaps(UndoPlaces.Of(cell)))];

		return new UndoCaptureRequest<string[]>
		{
			Description = description,
			Author = author,
			Places = places,
			Comparer = EqualityComparer<string[]>.Create((x, y) => x.AsSpan().SequenceEqual(y)),
			CaptureState = () => [.. cells.Select(cell => _values[cell])],

			ApplyState = state =>
			{
				foreach ((string cell, string value) in cells.Zip(state))
					Set(cell, value);
			},
		};
	}

	/// <summary>The texts of the steps, the next one first.</summary>
	public static string Show(IEnumerable<UndoStep> steps) => string.Join(" | ", steps.Select(step => step.Description));

	private sealed class BoardEntry : IUndoEntry
	{
		private readonly UndoTestHost _host;
		private readonly string? _key;
		private readonly Dictionary<string, string> _before;
		private readonly Dictionary<string, string> _after;

		public BoardEntry(UndoTestHost host, string value, string? author, UndoPlaces places, string? key)
		{
			_host = host;
			_key = key;
			_before = host._values.Where(cell => places.Overlaps(UndoPlaces.Of(cell.Key))).ToDictionary();
			_after = _before.ToDictionary(cell => cell.Key, _ => value);

			Description = value;
			Author = author;
			Places = places;

			Restore(_after);
		}

		public string Description { get; }

		public string? Author { get; }

		public UndoPlaces Places { get; }

		public bool CanRedo { get; init; }

		public bool Fails { get; init; }

		public long EstimatedBytes { get; init; }

		public Action? OnCheck { get; init; }

		public Action? OnUndo { get; init; }

		public Action? OnRedo { get; init; }

		public bool ChecksContent { get; init; }

		public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => Check(_after);

		public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => Check(_before);

		public ValueTask UndoAsync(CancellationToken cancellationToken)
		{
			OnUndo?.Invoke();

			if (Fails)
			{
				Restore(_before.ToDictionary(cell => cell.Key, _ => "broken"));
				throw new IOException("The disk is full.");
			}

			Restore(_before);
			return ValueTask.CompletedTask;
		}

		public ValueTask RedoAsync(CancellationToken cancellationToken)
		{
			OnRedo?.Invoke();

			Restore(_after);
			return ValueTask.CompletedTask;
		}

		public bool TryMerge(IUndoEntry newer)
		{
			if (_key is null || newer is not BoardEntry other || other._key != _key)
				return false;

			foreach ((string cell, string value) in other._before)
				_ = _before.TryAdd(cell, value);

			foreach ((string cell, string value) in other._after)
				_after[cell] = value;

			return true;
		}

		private ValueTask<UndoReadiness> Check(Dictionary<string, string> expected)
		{
			OnCheck?.Invoke();

			bool isReady = !ChecksContent || expected.All(cell => _host._values[cell.Key] == cell.Value);
			return new ValueTask<UndoReadiness>(isReady ? UndoReadiness.Ready : UndoReadiness.Blocked("The place holds something else."));
		}

		private void Restore(Dictionary<string, string> values)
		{
			foreach ((string cell, string value) in values)
				_host.Set(cell, value);
		}
	}
}
