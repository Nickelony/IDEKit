using Nickelony.Lsp.Protocol;
using Nickelony.Toolkit.FileEnumeration;

namespace Nickelony.Lsp.Provider;

/// <summary>Selects the file changes that the file watchers registered by the server ask for.</summary>
/// <remarks>
/// <para>
/// A change is accepted when one watcher wants its kind and its glob matches the path. A string pattern matches the path relative to each workspace
/// root that holds the file and the absolute path, and a relative pattern matches the path relative to its base, which must hold the file.
/// The matching is the shared <see cref="PathGlobFilter"/> under the case rule of the provider's document identity, after the filter expands
/// the <c>{a,b}</c> alternatives of a pattern into separate globs.
/// </para>
/// <para>
/// A pattern with a <c>[</c> character range is beyond that matching, so its watcher accepts every path of its kinds: forwarding a change the server
/// did not ask for costs a notification it ignores, and dropping one it did ask for leaves it stale.
/// </para>
/// </remarks>
internal sealed class RegisteredFileWatcherFilter
{
	private const int MaxAlternatives = 64;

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
	/// <see langword="true"/> when a watcher that wants the kind of the change matches its path; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool Accepts(FileChange change, IReadOnlyList<string> workspaceRoots)
	{
		WatchKinds kind = ToWatchKind(change.Kind);
		string[]? candidates = null;

		foreach (Watcher watcher in _watchers)
		{
			if ((watcher.Kind & kind) == 0)
				continue;

			if (watcher.Glob is not { } glob)
				return true;

			if (watcher.BaseDirectory is { } baseDirectory)
			{
				if (_identity.Comparer.IsDirectoryOrDescendant(change.FilePath, baseDirectory) && glob.Matches(RelativeTo(baseDirectory, change.FilePath)))
					return true;

				continue;
			}

			candidates ??= CreateCandidates(change.FilePath, workspaceRoots);

			if (candidates.Any(glob.Matches))
				return true;
		}

		return false;
	}

	private string[] CreateCandidates(string path, IReadOnlyList<string> workspaceRoots)
	{
		var candidates = new List<string>();

		foreach (string root in workspaceRoots)
		{
			if (_identity.Comparer.IsDirectoryOrDescendant(path, root))
				candidates.Add(RelativeTo(root, path));
		}

		candidates.Add(path.Replace('\\', '/').TrimStart('/'));

		return [.. candidates];
	}

	private static string RelativeTo(string directory, string path) => Path.GetRelativePath(directory, path).Replace('\\', '/');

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
		string? baseDirectory = null;

		if (payload.BaseUri is not null)
		{
			// A base that names no local directory selects nothing, so its watcher matches no change.
			baseDirectory = DocumentUri.TryParse(payload.BaseUri, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? baseUri) ? baseUri.LocalPath : null;

			if (baseDirectory is null)
				return new Watcher(Glob: null, BaseDirectory: null, WatchKinds.None);
		}

		// A pattern whose alternatives outgrow the bound is beyond the matching too.
		if (payload.Pattern.Contains('[') || ExpandAlternatives(payload.Pattern) is not { } globs)
			return new Watcher(Glob: null, baseDirectory, payload.Kind);

		return new Watcher(new PathGlobFilter(globs, identity.FileDefault), baseDirectory, payload.Kind);
	}

	private static List<string>? ExpandAlternatives(string pattern)
	{
		var expanded = new List<string>();
		return Expand(pattern, expanded) ? expanded : null;
	}

	private static bool Expand(string pattern, List<string> expanded)
	{
		int open = pattern.IndexOf('{');
		int close = open < 0 ? -1 : FindClosingBrace(pattern, open);

		if (close < 0)
		{
			expanded.Add(pattern);
			return expanded.Count <= MaxAlternatives;
		}

		string prefix = pattern[..open];
		string suffix = pattern[(close + 1)..];

		foreach (string alternative in SplitTopLevel(pattern[(open + 1)..close]))
		{
			if (!Expand(prefix + alternative + suffix, expanded))
				return false;
		}

		return true;
	}

	private static int FindClosingBrace(string pattern, int open)
	{
		int depth = 0;

		for (int i = open; i < pattern.Length; i++)
		{
			if (pattern[i] == '{')
				depth++;
			else if (pattern[i] == '}' && --depth == 0)
				return i;
		}

		return -1;
	}

	private static List<string> SplitTopLevel(string alternatives)
	{
		var parts = new List<string>();

		int depth = 0;
		int start = 0;

		for (int i = 0; i < alternatives.Length; i++)
		{
			if (alternatives[i] == '{')
			{
				depth++;
			}
			else if (alternatives[i] == '}')
			{
				depth--;
			}
			else if (alternatives[i] == ',' && depth == 0)
			{
				parts.Add(alternatives[start..i]);
				start = i + 1;
			}
		}

		parts.Add(alternatives[start..]);

		return parts;
	}

	private sealed record Watcher(PathGlobFilter? Glob, string? BaseDirectory, WatchKinds Kind);
}
