using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Turns the path argument of a command into a document URI inside the workspace folders.</summary>
internal sealed class EditorPathResolver
{
	private readonly EditorContextService _context;
	private readonly IReadOnlyList<string>? _roots;
	private readonly IReadOnlyList<string> _schemes;

	/// <exception cref="ArgumentException">A workspace root is blank, relative or a duplicate.</exception>
	internal EditorPathResolver(EditorContextService context, EditorCommandOptions options)
	{
		_context = context;
		_schemes = options.DocumentSchemes;

		DocumentComparer = new DocumentIdentityPolicy { FileDefault = Comparison }.Comparer;

		_roots = options.WorkspaceRoots is { } roots
			? LocalPath.NormalizeRoots(roots, new DocumentIdentityPolicy { FileDefault = Comparison })
			: null;
	}

	/// <summary>The comparison that decides whether two local paths name one file on this platform.</summary>
	internal LocalPathComparisonPolicy Comparison { get; } = LocalPathComparisonPolicy.ForCurrentPlatform;

	/// <summary>The comparer that tells whether two document URIs name one document under that comparison.</summary>
	internal IEqualityComparer<DocumentUri> DocumentComparer { get; }

	internal static string PathOf(DocumentUri uri) => uri.LocalPath ?? uri.ToString();

	/// <summary>Resolves a path argument, where no path means the active document.</summary>
	/// <remarks>
	/// A path is a <c>file</c> URI, a URI of a scheme the options list, or a local path, and a relative path starts at the first workspace folder,
	/// because the working folder of the process means nothing to a caller. A text of one letter and a colon is a drive, so it is a local path.
	/// </remarks>
	internal DocumentUri ResolveUri(string? path)
	{
		if (!string.IsNullOrWhiteSpace(path))
			return ResolveGivenUri(path);

		ActiveEditorContext active = _context.Capture().Active ?? throw new CommandUnavailableException("Open a document first.");

		return IsReachable(active.DocumentUri)
			? active.DocumentUri
			: throw new CommandUnavailableException("The active document is outside the workspace folders. Name a document with its path.");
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
			throw new CommandInvalidArgumentsException($"The scheme '{uri.Scheme}' is not served. Pass a local path or a URI with the scheme {served}.");
		}

		if (!IsReachable(uri))
			throw new CommandInvalidArgumentsException($"{uri.LocalPath} is outside the workspace folders. Pass a path inside {string.Join(", ", _roots ?? [])}.");

		return uri;
	}

	/// <summary>
	/// Tells whether a document may be reached: a file inside a folder, or any file when no folders bound the commands, and a document
	/// that is no file when its scheme is one the options list.
	/// </summary>
	internal bool IsReachable(DocumentUri uri) =>
		uri.IsFile ? _roots is null || _roots.Any(root => LocalPath.IsDirectoryOrDescendant(uri.LocalPath, root, Comparison)) : IsServedScheme(uri);

	/// <summary>Captures the editor context without the documents that the commands refuse to reach.</summary>
	/// <returns>The snapshot of the context service, whose active document and open documents are all reachable.</returns>
	internal EditorContextSnapshot CaptureReachable()
	{
		EditorContextSnapshot snapshot = _context.Capture();

		return new EditorContextSnapshot(
			snapshot.Active is { } active && IsReachable(active.DocumentUri) ? active : null,
			[.. snapshot.OpenDocuments.Where(document => IsReachable(document.DocumentUri))]
		);
	}

	private bool IsServedScheme(DocumentUri uri) => _schemes.Contains(uri.Scheme, StringComparer.Ordinal);

	private DocumentUri FromPath(string path)
	{
		try
		{
			if (Path.IsPathFullyQualified(path))
				return DocumentUri.FromLocalPath(path);

			if (_roots is not { Count: > 0 })
				throw new CommandInvalidArgumentsException($"{path} is not a full path. Pass the full path.");

			return DocumentUri.FromLocalPath(Path.GetFullPath(path, _roots[0]));
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or UriFormatException)
		{
			throw new CommandInvalidArgumentsException($"{path} is not a valid path.", exception);
		}
	}
}
