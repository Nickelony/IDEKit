using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// Holds the drag in progress for the trees that share it, so a drop in any tree, window or item type finds the session of the drag.
/// </summary>
/// <remarks>
/// <para>
/// The hub is an instance a host creates and gives to the trees that exchange items; no static state decides who can talk to whom, so two windows
/// with two hubs and the tests of one process stay apart. One drag runs at a time, because there is one pointer; the next may begin as soon
/// as the drag of the operating system ended, while the work behind the drop still runs and its session is still found by its id.
/// </para>
/// <para>
/// The members are safe to call from any thread, because a session ends on the thread that completed its work.
/// </para>
/// </remarks>
public sealed class TreeListDragHub
{
	private readonly object _syncRoot = new();
	private readonly Dictionary<Guid, TreeListDragSession> _sessions = [];

	private TreeListDragSession? _active;

	/// <summary>
	/// Raised after a session began or ended, on the thread that made the change, which is a pool thread when the work
	/// behind a drop ended there; a handler that touches the UI marshals to its thread.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>
	/// The name of the data format under which a drag stores its descriptor text, which both toolkit packages register with their toolkit.
	/// </summary>
	public static string DescriptorFormatName { get; } = "nickelony-treelist";

	/// <summary>The session of the drag in progress, or <see langword="null"/> when none runs.</summary>
	internal TreeListDragSession? Active
	{
		get
		{
			lock (_syncRoot)
				return _active;
		}
	}

	/// <summary>Gets the descriptor that the data of a session's drag carries.</summary>
	/// <param name="session">The session.</param>
	internal static TreeListDragDescriptor DescribeSession(TreeListDragSession session) =>
		new(SessionId: session.SessionId, ProcessId: Environment.ProcessId, SourceId: session.SourceId, SourceKind: session.SourceKind, Count: session.Items.Count);

	/// <summary>Gets a session by the id that its descriptor carries.</summary>
	/// <param name="sessionId">The id of the session.</param>
	/// <param name="session">The session when the call returns <see langword="true"/>.</param>
	/// <returns><see langword="true"/> when the session is in progress; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetSession(Guid sessionId, [NotNullWhen(true)] out TreeListDragSession? session)
	{
		lock (_syncRoot)
			return _sessions.TryGetValue(sessionId, out session);
	}

	/// <summary>Reads what a drag carries from the data that the operating system holds.</summary>
	/// <param name="descriptorText">The text under <see cref="DescriptorFormatName"/>, or <see langword="null"/>.</param>
	/// <param name="files">The paths of the files in the data.</param>
	/// <param name="text">The plain text in the data, or <see langword="null"/>.</param>
	/// <returns>
	/// The payload. A descriptor of a session in progress resolves to its session, so the items stay typed; a descriptor of another process
	/// or of an ended session leaves only the files and the text.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
	public TreeListDragPayload ReadPayload(string? descriptorText, IReadOnlyList<string> files, string? text)
	{
		ArgumentNullException.ThrowIfNull(files);

		if (!TreeListDragDescriptor.TryParse(descriptorText, out TreeListDragDescriptor? descriptor))
			return new TreeListDragPayload(session: null, foreign: null, files, text);

		if (descriptor.ProcessId == Environment.ProcessId && TryGetSession(descriptor.SessionId, out TreeListDragSession? session))
			return new TreeListDragPayload(session, foreign: null, files, text);

		return new TreeListDragPayload(session: null, foreign: descriptor, files, text);
	}

	internal bool TryBegin(TreeListDragSession session)
	{
		lock (_syncRoot)
		{
			if (_active is not null)
				return false;

			_active = session;
			_sessions[session.SessionId] = session;
		}

		Changed?.Invoke(this, EventArgs.Empty);
		return true;
	}

	// The drag of the operating system ended, so the next drag may begin while the work behind the drop still runs.
	internal void Release(TreeListDragSession session)
	{
		lock (_syncRoot)
		{
			if (_active != session)
				return;

			_active = null;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}

	internal void End(TreeListDragSession session)
	{
		lock (_syncRoot)
		{
			if (!_sessions.Remove(session.SessionId))
				return;

			if (_active == session)
				_active = null;
		}

		Changed?.Invoke(this, EventArgs.Empty);
	}
}
