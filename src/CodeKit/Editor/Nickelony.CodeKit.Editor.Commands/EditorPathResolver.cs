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
	internal EditorPathResolver(EditorContextService context, DocumentIdentityPolicy identity, EditorCommandOptions options)
	{
		_context = context;
		_schemes = options.DocumentSchemes;

		Identity = identity;

		_roots = options.WorkspaceRoots is { } roots ? LocalPath.NormalizeRoots(roots, identity) : null;
	}

	/// <summary>The identity policy of the host, which decides whether two document URIs name one document.</summary>
	internal DocumentIdentityPolicy Identity { get; }

	internal DocumentUriComparer DocumentComparer => Identity.Comparer;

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

			throw new CommandInvalidArgumentsException(
				$"The scheme '{uri.Scheme}' is not served. Pass a local path or a URI with the scheme {served}."
			);
		}

		if (!IsReachable(uri))
		{
			throw new CommandInvalidArgumentsException(
				$"{uri.LocalPath} is outside the workspace folders. Pass a path inside {string.Join(", ", _roots ?? [])}."
			);
		}

		return uri;
	}

	/// <summary>Tells whether a document may be reached.</summary>
	/// <remarks>
	/// A file may be reached when its final target lies inside the final target of a folder, or at any place when no folder
	/// bounds the commands. A link inside a folder that leads out of it does not count, and neither does a path whose
	/// links cannot be followed. A document that is no file may be reached when its scheme is one the options list.
	/// </remarks>
	internal bool IsReachable(DocumentUri uri)
	{
		if (!uri.IsFile)
			return IsServedScheme(uri);

		return _roots is null || _roots.Any(root => DocumentComparer.IsFolderOrDescendantThroughLinks(uri.LocalPath, root));
	}

	/// <summary>Captures the editor context without the documents that the commands refuse to reach.</summary>
	/// <returns>
	/// The snapshot of the context service, whose active document and open documents are all reachable.
	/// </returns>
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
