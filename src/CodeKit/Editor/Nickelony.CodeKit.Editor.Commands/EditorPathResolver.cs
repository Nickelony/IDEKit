using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Turns the path argument of a command into a document URI inside the workspace folders.</summary>
internal sealed class EditorPathResolver
{
	private readonly EditorContextService _context;
	private readonly IReadOnlyList<string>? _workspaceRootFolderPaths;
	private readonly IReadOnlyList<string> _schemes;

	/// <exception cref="ArgumentException">A workspace root folder path is blank, relative or a duplicate.</exception>
	internal EditorPathResolver(EditorContextService context, DocumentIdentityPolicy identityPolicy, EditorCommandOptions options)
	{
		_context = context;
		_schemes = options.AdditionalDocumentSchemes;

		IdentityPolicy = identityPolicy;

		_workspaceRootFolderPaths = options.WorkspaceRootFolderPaths is { } roots ? LocalPath.NormalizeRoots(roots, identityPolicy) : null;
	}

	/// <summary>The identity policy of the host, which decides whether two document URIs name one document.</summary>
	internal DocumentIdentityPolicy IdentityPolicy { get; }

	internal DocumentUriComparer DocumentComparer => IdentityPolicy.Comparer;

	internal static string PathOf(DocumentUri uri) => uri.LocalPath ?? uri.ToString();

	/// <summary>Resolves a path argument, where no path means the active document.</summary>
	/// <remarks>
	/// A path is a <c>file</c> URI, a URI of a scheme the options list, or a local path, and a relative path
	/// starts at the first workspace folder, because the working directory of the process means nothing to a caller.
	/// A text of one letter and a colon is a drive, so it is a local path.
	/// </remarks>
	internal DocumentUri ResolveUri(string? path)
	{
		if (!string.IsNullOrWhiteSpace(path))
			return ResolveGivenUri(path);

		ActiveEditorContext active = _context.Capture().Active ?? throw new CommandUnavailableException("Open a document first.");

		return IsReachable(active.DocumentUri)
			? active.DocumentUri
			: throw new CommandUnavailableException(
				_workspaceRootFolderPaths is { Count: 0 }
					? "The host lists no workspace folder, so the active document cannot be served. Name a document with its path."
					: "The active document is outside the workspace folders. Name a document with its path."
			);
	}

	/// <summary>Resolves a path argument that the command cannot do without.</summary>
	internal DocumentUri ResolveGivenUri(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			throw new CommandInvalidArgumentsException("Name the document with its path.");

		DocumentUri uri = DocumentUri.TryParse(path, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? parsed) ? parsed : FromPath(path);

		if (!uri.IsFile && !IsServedScheme(uri))
		{
			string served = string.Join(", ", _schemes.Prepend("file"));

			throw new CommandInvalidArgumentsException(
				$"The scheme '{uri.Scheme}' is not served. Pass a local path or a URI with the scheme {served}."
			);
		}

		if (!IsReachable(uri))
		{
			throw new CommandInvalidArgumentsException(
				_workspaceRootFolderPaths is { Count: 0 }
					? $"{uri.LocalPath} cannot be served because the host lists no workspace folder."
					: $"{uri.LocalPath} is outside the workspace folders or leads out of them through a link. Pass a path inside {string.Join(", ", _workspaceRootFolderPaths ?? [])}."
			);
		}

		return uri;
	}

	/// <summary>Tells whether a document may be reached.</summary>
	/// <remarks>
	/// A file may be reached when its final path lies inside the final path of a folder, or at any place when no folder
	/// bounds the commands. A link inside a folder that leads out of it does not count, and neither does a path whose
	/// links cannot be followed. On Windows a path that is spelled on a volume the folder does not name is not opened
	/// at all. A document that is no file may be reached when its scheme is one the options list.
	/// </remarks>
	internal bool IsReachable(DocumentUri uri)
	{
		if (!uri.IsFile)
			return IsServedScheme(uri);

		return _workspaceRootFolderPaths is null || _workspaceRootFolderPaths.Any(root => LocalPath.IsFolderOrDescendantThroughLinks(uri.LocalPath, root, DocumentComparer));
	}

	/// <summary>Keeps the items whose document may be reached, asking the disk once for each document.</summary>
	/// <param name="items">The items to filter, which may name one document many times.</param>
	/// <param name="documentOf">Gets the document of an item.</param>
	/// <returns>The items whose document may be reached, in their order.</returns>
	/// <remarks>
	/// A command that lists symbols or diagnostics meets one document once per entry, and resolving a path reads the disk, so the
	/// answer is kept for the call only, because a link may change between two commands.
	/// </remarks>
	internal List<T> WhereReachable<T>(IEnumerable<T> items, Func<T, DocumentUri> documentOf)
	{
		var answers = new Dictionary<DocumentUri, bool>(DocumentComparer);
		List<T> reachable = [];

		foreach (T item in items)
		{
			if (IsReachable(documentOf(item), answers))
				reachable.Add(item);
		}

		return reachable;
	}

	/// <summary>Captures the editor context without the documents that the commands refuse to reach.</summary>
	/// <returns>
	/// The snapshot of the context service, whose active document and open documents are all reachable.
	/// </returns>
	internal EditorContextSnapshot CaptureReachable()
	{
		EditorContextSnapshot snapshot = _context.Capture();
		var answers = new Dictionary<DocumentUri, bool>(DocumentComparer);

		return new EditorContextSnapshot(
			snapshot.Active is { } active && IsReachable(active.DocumentUri, answers) ? active : null,
			[.. snapshot.OpenDocuments.Where(document => IsReachable(document.DocumentUri, answers))]
		);
	}

	private bool IsReachable(DocumentUri uri, Dictionary<DocumentUri, bool> answers)
	{
		if (!answers.TryGetValue(uri, out bool reachable))
		{
			reachable = IsReachable(uri);
			answers[uri] = reachable;
		}

		return reachable;
	}

	private bool IsServedScheme(DocumentUri uri) => _schemes.Contains(uri.Scheme, StringComparer.Ordinal);

	private DocumentUri FromPath(string path)
	{
		try
		{
			if (Path.IsPathFullyQualified(path))
				return DocumentUri.FromLocalPath(path);

			if (_workspaceRootFolderPaths is not { Count: > 0 })
				throw new CommandInvalidArgumentsException(
					$"{path} is not a full path. Pass the full path, because the host lists no workspace folder to start a relative path at."
				);

			return DocumentUri.FromLocalPath(Path.GetFullPath(path, _workspaceRootFolderPaths[0]));
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
		{
			throw new CommandInvalidArgumentsException($"{path} is not a valid path.", exception);
		}
	}
}
