using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// Holds the drag in progress for the sources and targets that share it, so a drop on any control, window or item type
/// finds the session of the drag.
/// </summary>
/// <remarks>
/// <para>
/// The hub is an instance a host creates and gives to the controls that exchange items; no static state decides
/// who can talk to whom, so two windows with two hubs and the tests of one process stay apart. One drag runs at a time,
/// because there is one pointer; the next may begin as soon as the drag of the operating system ended, while the work
/// behind the drop still runs and its session is still found by its id.
/// </para>
/// <para>
/// The members are safe to call from any thread, because the hub takes a lock; <see cref="Changed"/> says on which thread
/// it is raised.
/// </para>
/// </remarks>
public sealed class DragHub
{
	private readonly object _syncRoot = new();
	private readonly Dictionary<Guid, DragSession> _sessions = [];

	private DragSession? _active;

	/// <summary>Raised after a session began, after the drag of the system ended, and after a session ended.</summary>
	/// <remarks>
	/// It is raised on the UI thread when a drag begins and when the drag of the system ends, at which <see cref="Active"/>
	/// turns <see langword="null"/>. The end of a session raises it again, on the UI thread when the work behind the drop
	/// had already finished, and on a pool thread when that work outlasted the drag, so a handler that touches the UI
	/// marshals to its thread.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>
	/// The name of the data format under which a drag stores its descriptor text, which a target outside these packages
	/// reads with <see cref="ReadPayload"/>.
	/// </summary>
	/// <remarks>
	/// The engine packages register this format with their toolkit.
	/// </remarks>
	public static string DescriptorFormatName { get; } = "nickelony-drag";

	/// <summary>The session of the drag in progress, or <see langword="null"/> when none runs.</summary>
	public DragSession? Active
	{
		get
		{
			lock (_syncRoot)
				return _active;
		}
	}

	/// <summary>Returns the descriptor that the data of a session's drag carries.</summary>
	/// <param name="session">The session.</param>
	internal static DragDescriptor CreateDescriptor(DragSession session)
	{
		return new(
			SessionId: session.Id,
			ProcessId: Environment.ProcessId,
			SourceId: session.SourceId,
			SourceKind: session.SourceKind,
			Count: session.Items.Count
		);
	}

	/// <summary>Returns a session by the id that its descriptor carries.</summary>
	/// <param name="sessionId">The id of the session.</param>
	/// <param name="session">The session when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the session is in progress; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetSession(Guid sessionId, [NotNullWhen(true)] out DragSession? session)
	{
		lock (_syncRoot)
			return _sessions.TryGetValue(sessionId, out session);
	}

	/// <summary>Reads what a drag carries from the data that the operating system holds.</summary>
	/// <param name="descriptorText">
	/// The text under <see cref="DescriptorFormatName"/>, or <see langword="null"/>.
	/// </param>
	/// <param name="filePaths">The paths of the files in the data.</param>
	/// <param name="text">The plain text in the data, or <see langword="null"/>.</param>
	/// <returns>
	/// The payload. A descriptor of a session in progress resolves to its session, so the items stay typed.
	/// A descriptor of another process or of an ended session gives no session, and the payload keeps the files, the
	/// text, and the kind of items in <see cref="DragPayload.ForeignSourceKind"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="filePaths"/> is <see langword="null"/>.</exception>
	public DragPayload ReadPayload(string? descriptorText, IReadOnlyList<string> filePaths, string? text)
	{
		ArgumentNullException.ThrowIfNull(filePaths);

		if (!DragDescriptor.TryParse(descriptorText, out DragDescriptor? descriptor))
			return new DragPayload(session: null, foreign: null, filePaths, text);

		if (descriptor.ProcessId == Environment.ProcessId && TryGetSession(descriptor.SessionId, out DragSession? session))
			return new DragPayload(session, foreign: null, filePaths, text);

		return new DragPayload(session: null, foreign: descriptor, filePaths, text);
	}

	internal bool TryBegin(DragSession session)
	{
		lock (_syncRoot)
		{
			if (_active is not null)
				return false;

			_active = session;
			_sessions[session.Id] = session;
		}

		Changed?.Invoke(this, EventArgs.Empty);
		return true;
	}

	// The drag of the operating system ended, so the next drag may begin while the work behind the drop still runs.
	internal void Release(DragSession session)
	{
		lock (_syncRoot)
		{
			if (_active != session)
				return;

			_active = null;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	internal void End(DragSession session)
	{
		lock (_syncRoot)
		{
			if (!_sessions.Remove(session.Id))
				return;

			if (_active == session)
				_active = null;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}
}
