namespace Nickelony.Toolkit.Commands.Mcp.Tests;

/// <summary>
/// The commands of the suite and the counters that show which handlers ran, so a refusal is proven by a handler
/// that never started.
/// </summary>
internal sealed class RecordingMcpCommands : IDisposable
{
	private readonly SemaphoreSlim _holdTickets = new(0);

	private int _interactiveRuns;
	private int _rotateRuns;
	private int _holdStarts;
	private int _holdActive;
	private int _holdMaxActive;

	public sealed record RotateArguments(
		[property: System.ComponentModel.Description("Quarter turns. A negative value turns clockwise.")] int QuarterTurns,
		[property: System.ComponentModel.Description("Room ids. Omit to use the selected rooms.")] IReadOnlyList<int>? Rooms = null
	);

	public sealed record RoomList(IReadOnlyList<int> Rooms);

	public sealed record CaptureInfo(int Width, int Height);

	/// <summary>The bytes of the attachment that <c>view.capture</c> returns.</summary>
	public static byte[] Png { get; } = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A];

	public int InteractiveRuns => Volatile.Read(ref _interactiveRuns);

	public int RotateRuns => Volatile.Read(ref _rotateRuns);

	/// <summary>The number of times <c>test.hold</c> has started.</summary>
	public int HoldStarts => Volatile.Read(ref _holdStarts);

	/// <summary>The most runs of <c>test.hold</c> that were inside their handler at the same moment.</summary>
	public int HoldMaxActive => Volatile.Read(ref _holdMaxActive);

	/// <summary>Lets one run of <c>test.hold</c> finish.</summary>
	public void ReleaseHold() => _holdTickets.Release();

	/// <summary>
	/// Completes when <c>test.wait</c> has started, so a test cancels or disconnects while the handler runs.
	/// </summary>
	public TaskCompletionSource WaitStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>
	/// Completes when the token of <c>test.wait</c> was canceled, which a test reads as the cancellation reaching
	/// the handler.
	/// </summary>
	public TaskCompletionSource WaitCanceled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Holds <c>test.block</c> on the thread that runs its handler until a test completes it.</summary>
	public ManualResetEventSlim BlockRelease { get; } = new(false);

	/// <summary>
	/// Completes when <c>test.block</c> has started, with the managed thread identifier that runs it.
	/// </summary>
	public TaskCompletionSource<int> BlockStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>The thread that ran <c>rooms.rotate</c> last, or zero before it ran.</summary>
	public int RotateThread { get; private set; }

	private static void InterlockedMax(ref int target, int value)
	{
		int seen = Volatile.Read(ref target);

		while (value > seen)
		{
			int before = Interlocked.CompareExchange(ref target, value, seen);

			if (before == seen)
				return;

			seen = before;
		}
	}

	public IReadOnlyList<CommandDescriptor> All()
	{
		CommandDescriptor rotate = CommandDescriptor
			.Create<RotateArguments, RoomList>(
				"rooms.rotate",
				CommandKind.Action,

				(arguments, _, _) =>
				{
					Interlocked.Increment(ref _rotateRuns);
					RotateThread = Environment.CurrentManagedThreadId;

					return Task.FromResult(new RoomList(arguments.Rooms ?? [7]));
				}
			)
			.WithTitle("Rotate rooms")
			.WithCategory("Rooms")
			.WithDescription("Turns rooms by quarter turns. Prefer it to editing the sectors.");

		return
		[
			rotate,
			CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new RotateArguments(-1)).WithTitle("Rotate rooms clockwise"),

			CommandDescriptor
				.Create<RoomList>("rooms.list", CommandKind.Query, (_, _) => Task.FromResult(new RoomList([1, 2, 3])))
				.WithTitle("List rooms")
				.WithCategory("Rooms"),

			CommandDescriptor.CreateWithoutResult(
				"window.settings",
				CommandKind.Interactive,

				(_, _) =>
				{
					Interlocked.Increment(ref _interactiveRuns);
					return Task.CompletedTask;
				}
			),

			CommandDescriptor.Create<CaptureInfo>(
				"view.capture",
				CommandKind.Query,

				(context, _) =>
				{
					context.Attach("viewport.png", "image/png", Png);
					return Task.FromResult(new CaptureInfo(640, 480));
				}
			),

			CommandDescriptor.Create<CaptureInfo>(
				"view.export",
				CommandKind.Query,

				(context, _) =>
				{
					context.Attach("scene.txt", "text/plain", "scene"u8.ToArray());
					return Task.FromResult(new CaptureInfo(1, 1));
				}
			),

			CommandDescriptor.CreateWithoutResult("test.nothing", CommandKind.Action, (_, _) => Task.CompletedTask),

			CommandDescriptor.Create<RoomList>(
				"test.throw",
				CommandKind.Action,
				(_, _) => throw new InvalidOperationException("The room table is corrupt.")
			),

			CommandDescriptor.Create<RoomList>(
				"test.unavailable",
				CommandKind.Action,
				(_, _) => throw new CommandUnavailableException("No rooms are selected. Pass 'rooms' or select a room.")
			),

			CommandDescriptor.Create<RoomList>(
				"test.wait",
				CommandKind.Action,

				async (_, cancellationToken) =>
				{
					cancellationToken.Register(() => WaitCanceled.TrySetResult());
					WaitStarted.TrySetResult();

					await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

					return new RoomList([]);
				}
			),

			CommandDescriptor.Create<RoomList>(
				"test.hold",
				CommandKind.Action,

				async (_, cancellationToken) =>
				{
					int active = Interlocked.Increment(ref _holdActive);

					Interlocked.Increment(ref _holdStarts);
					InterlockedMax(ref _holdMaxActive, active);

					try
					{
						await _holdTickets.WaitAsync(cancellationToken).ConfigureAwait(false);
					}
					finally
					{
						Interlocked.Decrement(ref _holdActive);
					}

					return new RoomList([5]);
				}
			),

			CommandDescriptor.Create<RoomList>(
				"test.block",
				CommandKind.Action,

				(_, cancellationToken) =>
				{
					BlockStarted.TrySetResult(Environment.CurrentManagedThreadId);
					BlockRelease.Wait(CancellationToken.None);

					return Task.FromResult(new RoomList([9]));
				}
			),
		];
	}

	public void Dispose()
	{
		_holdTickets.Dispose();
		BlockRelease.Dispose();
	}
}
