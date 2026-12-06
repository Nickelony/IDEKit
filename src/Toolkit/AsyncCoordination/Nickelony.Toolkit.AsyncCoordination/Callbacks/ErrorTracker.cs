using System.Runtime.CompilerServices;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>
/// Lists the errors an application did not handle, with the repeats of one error counted as one entry.
/// </summary>
/// <remarks>
/// <para>
/// An exception that escapes a handler, a timer or a task nobody awaits is reported to the tracker. It keeps the first
/// report of each error and counts the ones that follow, so a loop that fails a hundred times a second fills one entry.
/// Two reports are the same error when the whole text of their exceptions, stack trace included, is the same.
/// </para>
/// <para>
/// The list holds a bounded number of different errors, and an error past the bound is only counted.
/// </para>
/// <para>
/// The tracker is safe to use from any thread. <see cref="ErrorReported"/> is raised outside its lock, on the thread
/// that reported or, with a dispatcher, on the thread of the dispatcher, and a handler that throws is contained.
/// </para>
/// </remarks>
public sealed class ErrorTracker
{
	private readonly object _sync = new();
	private readonly List<ErrorEntry> _entries = [];

	// The place of each listed error in the list, by the whole text of its exception.
	private readonly Dictionary<string, int> _places = new(StringComparer.Ordinal);

	// The exceptions that were reported already, held weakly so the tracker does not keep them alive.
	private readonly ConditionalWeakTable<Exception, object> _seen = [];

	private readonly int _maxEntries;
	private readonly IUiDispatcher? _dispatcher;
	private readonly TimeProvider _timeProvider;

	private int _unlistedCount;

	/// <summary>Creates a tracker that lists no error yet.</summary>
	/// <param name="maxEntries">
	/// The most different errors the list holds, or <see langword="null"/> for <see cref="DefaultMaxEntries"/>.
	/// </param>
	/// <param name="dispatcher">
	/// The dispatcher that raises <see cref="ErrorReported"/>, or <see langword="null"/> to raise
	/// it on the reporting thread.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxEntries"/> is not positive.</exception>
	public ErrorTracker(int? maxEntries = null, IUiDispatcher? dispatcher = null)
		: this(maxEntries ?? DefaultMaxEntries, dispatcher, TimeProvider.System) { }

	internal ErrorTracker(int maxEntries, IUiDispatcher? dispatcher, TimeProvider timeProvider)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxEntries);

		_maxEntries = maxEntries;
		_dispatcher = dispatcher;
		_timeProvider = timeProvider;
	}

	/// <summary>Raised after each report that counted, for a first report and for a repeat.</summary>
	/// <remarks>
	/// Without a dispatcher it runs inline on the thread that reported, so <see cref="Report"/> returns after the handlers
	/// did. A handler that throws is contained, and the handlers after it still run. Its fault is dropped and not reported,
	/// because <see cref="Report"/> is the receiver that a host wires to every place an exception ends, so the fault of a
	/// handler would raise the event again.
	/// </remarks>
	public event EventHandler<ErrorReportedEventArgs>? ErrorReported;

	/// <summary>The default bound of the list, which is 100 different errors.</summary>
	public static int DefaultMaxEntries => 100;

	/// <summary>The listed errors since the last <see cref="Clear"/>, the oldest first.</summary>
	public IReadOnlyList<ErrorEntry> Entries
	{
		get
		{
			lock (_sync)
				return [.. _entries];
		}
	}

	/// <summary>The reports since the last <see cref="Clear"/> that the full list did not hold.</summary>
	public int UnlistedCount
	{
		get
		{
			lock (_sync)
				return _unlistedCount;
		}
	}

	/// <summary>Records an error.</summary>
	/// <param name="exception">The exception that ended without a handler.</param>
	/// <exception cref="ArgumentNullException"><paramref name="exception"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// A host passes <see cref="Report"/>, an <see cref="Action{T}"/> of an exception,
	/// to each place where an exception ends, such as the <c>reportFault</c>
	/// parameter of <see cref="CallbackContainment"/> and <see cref="TaskFaultObserver"/>,
	/// or a handler of <c>TaskScheduler.UnobservedTaskException</c>,
	/// <c>AppDomain.UnhandledException</c> or the unhandled-exception event of a UI framework.
	/// The same exception reported twice, such as one that a dispatcher caught and that then faults its task,
	/// counts once.
	/// </para>
	/// <para>
	/// A cancellation is no error, but this method records whatever it is given: a caller that wants cancellations left
	/// out passes the exception of a task through <see cref="ObserveAsync"/>.
	/// </para>
	/// </remarks>
	public void Report(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		string details = exception.ToString();
		DateTimeOffset now = _timeProvider.GetUtcNow();
		ErrorEntry entry;
		bool isListed;

		lock (_sync)
		{
			if (!_seen.TryAdd(exception, _sync))
				return;

			if (_places.TryGetValue(details, out int place))
			{
				entry = _entries[place] with { Count = _entries[place].Count + 1, LastReportedAt = now };
				_entries[place] = entry;
				isListed = true;
			}
			else
			{
				entry = new ErrorEntry(
					FirstReportedAt: now,
					LastReportedAt: now,
					ExceptionType: exception.GetType().Name,
					Message: exception.Message,
					details,
					Count: 1
				);

				isListed = _entries.Count < _maxEntries;

				if (isListed)
				{
					_places[details] = _entries.Count;
					_entries.Add(entry);
				}
				else
				{
					_unlistedCount++;
				}
			}
		}

		Raise(new ErrorReportedEventArgs(entry, isListed));
	}

	/// <summary>
	/// Reports the fault of a task that nobody awaits once the task faults, and nothing for a task that succeeds
	/// or is canceled.
	/// </summary>
	/// <param name="task">The task nobody awaits.</param>
	/// <returns>A task that completes once the observation has finished and never faults.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="task"/> is <see langword="null"/>.</exception>
	public Task ObserveAsync(Task task) => TaskFaultObserver.ObserveAsync(task, Report);

	/// <summary>Forgets the listed errors, the count of the unlisted ones and the exceptions that were reported.</summary>
	/// <remarks>
	/// An exception instance that was reported before is listed again when it is reported after the call.
	/// </remarks>
	public void Clear()
	{
		lock (_sync)
		{
			_entries.Clear();
			_places.Clear();
			_seen.Clear();

			_unlistedCount = 0;
		}
	}

	private void Raise(ErrorReportedEventArgs args)
	{
		if (ErrorReported is not { } subscribers)
			return;

		if (_dispatcher is { } dispatcher)
			dispatcher.Post(() => RaiseEach(subscribers, args));
		else
			RaiseEach(subscribers, args);
	}

	// Each handler is contained on its own, so one that throws neither reaches the code that reported, nor the dispatcher, nor hides the error
	// from the next handler.
	private void RaiseEach(EventHandler<ErrorReportedEventArgs> subscribers, ErrorReportedEventArgs args)
	{
		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<ErrorReportedEventArgs>)subscriber;
			_ = CallbackContainment.TryRun(() => handler(this, args), DropFault);
		}
	}

	private static void DropFault(Exception exception)
	{
		// The fault of a handler has no receiver: Report is the receiver of every other fault, so passing it there would raise the event again
		// for the handler that just failed.
	}
}
