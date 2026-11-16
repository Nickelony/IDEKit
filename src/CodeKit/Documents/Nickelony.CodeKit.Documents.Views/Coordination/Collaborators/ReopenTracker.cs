using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Records the documents that a caller without a view opened while another call was still loading, so that call
/// does not release a document someone else holds now.
/// </summary>
/// <remarks>
/// A call that loads a document for a view
/// releases the document when no view shows it, because no one else holds it. A caller that opened the same file
/// without a view between the load and the release holds it too, and the release would leave that caller's
/// identity without a document. The tracker keeps the keys of those opens only while a call is watching, so it holds
/// nothing at rest.
/// </remarks>
internal sealed class ReopenTracker
{
	private readonly object _syncRoot = new();
	private readonly List<DocumentKey> _reopened = [];

	private int _watchers;

	/// <summary>Starts watching the opens that follow.</summary>
	/// <returns>The position that <see cref="HasReopened"/> counts the opens from.</returns>
	internal int Watch()
	{
		lock (_syncRoot)
		{
			_watchers++;
			return _reopened.Count;
		}
	}

	/// <summary>Stops watching; the last watcher to stop clears the log.</summary>
	internal void Unwatch()
	{
		lock (_syncRoot)
		{
			if (--_watchers == 0)
				_reopened.Clear();
		}
	}

	/// <summary>Records that a caller without a view opened a document that was already open.</summary>
	/// <param name="documentKey">The document instance the open answered.</param>
	internal void NoteReopened(DocumentKey documentKey)
	{
		lock (_syncRoot)
		{
			if (_watchers > 0)
				_reopened.Add(documentKey);
		}
	}

	/// <summary>Whether a caller without a view opened the document after the position.</summary>
	/// <param name="documentKey">The document instance to look for.</param>
	/// <param name="position">The position <see cref="Watch"/> returned.</param>
	/// <returns><see langword="true"/> when the document was opened since.</returns>
	internal bool HasReopened(DocumentKey documentKey, int position)
	{
		lock (_syncRoot)
		{
			for (int index = position; index < _reopened.Count; index++)
			{
				if (_reopened[index] == documentKey)
					return true;
			}

			return false;
		}
	}
}
