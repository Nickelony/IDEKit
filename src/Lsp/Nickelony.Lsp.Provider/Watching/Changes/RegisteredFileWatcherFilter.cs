using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Selects the file changes that the file watchers registered by the server ask for.</summary>
/// <remarks>
/// A change is accepted when one watcher wants its kind and its glob matches the path. A string pattern matches
/// the path relative to each workspace root that holds the file and the absolute path, and a relative pattern matches
/// the path relative to its base, which must hold the file. <see cref="ServerGlobMatcher"/> owns the glob matching
/// and the patterns it cannot match.
/// </remarks>
internal sealed class RegisteredFileWatcherFilter
{
	private readonly Watcher[] _watchers;
	private readonly DocumentIdentityPolicy _identity;

	/// <param name="watchers">The watchers the server registered.</param>
	/// <param name="identity">The document identity whose file case rule and comparer decide how paths match.</param>
	internal RegisteredFileWatcherFilter(IReadOnlyList<FileSystemWatcherPayload> watchers, DocumentIdentityPolicy identity)
	{
		_identity = identity;
		_watchers = [.. watchers.Select(watcher => CreateWatcher(watcher, identity))];
	}

	/// <summary>Reports whether a registered watcher asks for a change.</summary>
	/// <param name="change">The change, whose path is normalized.</param>
	/// <param name="workspaceRoots">The normalized workspace roots.</param>
	/// <returns>
	/// <see langword="true"/> when a watcher that wants the kind of the change
	/// matches its path; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool Accepts(FileChange change, IReadOnlyList<string> workspaceRoots)
	{
		WatchKinds kind = ToWatchKind(change.Kind);
		string[]? candidates = null;

		foreach (Watcher watcher in _watchers)
		{
			if ((watcher.Kind & kind) == 0)
				continue;

			if (watcher.BaseDirectory is { } baseDirectory)
			{
				if (
					_identity.Comparer.IsDirectoryOrDescendant(change.FilePath, baseDirectory)
					&& watcher.Glob.Matches(ServerGlobMatcher.RelativeTo(baseDirectory, change.FilePath))
				)
				{
					return true;
				}

				continue;
			}

			candidates ??= ServerGlobMatcher.CandidatesOf(change.FilePath, workspaceRoots, _identity.Comparer);

			if (watcher.Glob.MatchesAny(candidates))
				return true;
		}

		return false;
	}

	private static WatchKinds ToWatchKind(FileChangeKind kind)
	{
		return kind switch
		{
			FileChangeKind.Created => WatchKinds.Create,
			FileChangeKind.Deleted => WatchKinds.Delete,
			_ => WatchKinds.Change,
		};
	}

	private static Watcher CreateWatcher(FileSystemWatcherPayload payload, DocumentIdentityPolicy identity)
	{
		var glob = new ServerGlobMatcher(payload.Pattern, identity.FileDefault);

		if (payload.BaseUri is null)
			return new Watcher(glob, BaseDirectory: null, payload.Kind);

		// A base that names no local directory selects nothing, so its watcher matches no change.
		return
			DocumentUri.TryParse(payload.BaseUri, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? baseUri)
			&& baseUri.LocalPath is { } baseDirectory
			? new Watcher(glob, baseDirectory, payload.Kind)
			: new Watcher(glob, BaseDirectory: null, WatchKinds.None);
	}

	private sealed record Watcher(ServerGlobMatcher Glob, string? BaseDirectory, WatchKinds Kind);
}
