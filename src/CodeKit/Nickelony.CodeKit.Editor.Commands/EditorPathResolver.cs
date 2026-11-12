using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Turns the path argument of a command into a document URI inside the workspace folders.</summary>
internal sealed class EditorPathResolver
{
	private readonly EditorContextService _context;
	private readonly IReadOnlyList<string>? _roots;

	/// <exception cref="ArgumentException">A workspace root is blank, relative or a duplicate.</exception>
	internal EditorPathResolver(EditorContextService context, EditorCommandOptions options)
	{
		_context = context;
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
	/// A path is a URI or a local path, and a relative path starts at the first workspace folder, because the working folder of the process means
	/// nothing to a caller.
	/// </remarks>
	internal DocumentUri ResolveUri(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			return _context.Capture().Active?.DocumentUri ?? throw new CommandUnavailableException("Open a document first.");

		return ResolveGivenUri(path);
	}

	/// <summary>Resolves a path argument that the command cannot do without.</summary>
	internal DocumentUri ResolveGivenUri(string? path)
	{
		if (string.IsNullOrWhiteSpace(path))
			throw new CommandInvalidArgumentsException("Name the document with its path.");

		DocumentUri uri = DocumentUri.TryParse(path, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? parsed) ? parsed : FromPath(path);

		if (!IsInsideRoots(uri))
			throw new CommandInvalidArgumentsException($"{uri.LocalPath} is outside the workspace folders. Pass a path inside {string.Join(", ", _roots ?? [])}.");

		return uri;
	}

	/// <summary>
	/// Tells whether a document may be reached: any document when no folders bound the commands, a document that is no file, or a file
	/// inside a folder.
	/// </summary>
	internal bool IsInsideRoots(DocumentUri uri) =>
		_roots is null || !uri.IsFile || _roots.Any(root => LocalPath.IsDirectoryOrDescendant(uri.LocalPath, root, Comparison));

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
