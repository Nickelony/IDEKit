using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands;

/// <summary>Bounds what the editor commands may reach.</summary>
public sealed record EditorCommandOptions
{
	private IReadOnlyList<string> _additionalDocumentSchemes = Array.AsReadOnly(["untitled"]);
	private TimeSpan _workspaceSymbolLoadTimeout = TimeSpan.FromSeconds(10);

	/// <summary>The options the commands use when a host sets none.</summary>
	public static EditorCommandOptions Default { get; } = new();

	/// <summary>
	/// The fully qualified folders that a path argument must lie in; none by default, so no file is served until the
	/// host lists its folders. Set <see langword="null"/> to accept any path the process can read.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A relative path starts at the first folder, so it needs one. With no folder only the documents of
	/// <see cref="AdditionalDocumentSchemes"/> are served, and a file path is refused with a message that says no folder
	/// is listed. <see langword="null"/> is the explicit choice to bound nothing, which a host makes only for a tool
	/// that an agent may point at any file.
	/// </para>
	/// <para>
	/// A path outside every folder is refused before the host sees it, and <c>editor.getContext</c> leaves
	/// out an open document outside them, so the host sets the folders once and needs no second rule for the context.
	/// A document that is not a file has no path to test, so only the schemes of
	/// <see cref="AdditionalDocumentSchemes"/> reach the host, and the host decides about those in
	/// <see cref="EditorCommandHooks.OpenDocumentAsync"/>.
	/// </para>
	/// <para>
	/// The test follows links. It compares the final path of the path with the final path of each folder, so a
	/// symbolic link, a junction or a mount point inside a folder that leads out of it is refused, a folder that is
	/// itself a link still holds its files, and a path whose final path cannot be read is outside. On Windows a path
	/// that is spelled on another drive, or on a server or share that no folder names, is outside without a call to it,
	/// even when a junction on that drive leads into a folder, so such a path is never opened. A symbolic link on the
	/// volume of a folder that points to a share is followed by the open, so the check can contact that server;
	/// creating such a link needs the right to create symbolic links. Other platforms have one root and refuse
	/// nothing by volume: on macOS <c>/net/host</c> and on Linux an autofs mount contact a host when they are opened.
	/// The test stops the links that arrive with content, such as those of a shared project. A process that swaps a
	/// link between the test and the open of the file, a hard link and a bind mount of Linux are outside what it
	/// claims. A host that wants a link out of a folder to work lists the target of the link as another folder.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string>? WorkspaceRootFolderPaths { get; init; } = [];

	/// <summary>
	/// The URI schemes, beside <c>file</c>, that a path argument may name; <c>untitled</c> by default.
	/// </summary>
	/// <exception cref="ArgumentNullException">
	/// The assigned list, or an entry of it, is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">An entry is no URI scheme.</exception>
	/// <remarks>
	/// <para>
	/// A URI of any other scheme is refused before the host sees it, and so is a document
	/// of another scheme that a hook returns, such as a symbol or a diagnostic. The commands read a text of one letter
	/// and a colon (<c>C:</c>, <c>C:..</c>) as a Windows path, never as a scheme, so a drive-relative path is checked
	/// against <see cref="WorkspaceRootFolderPaths"/> like any other.
	/// </para>
	/// <para>
	/// The folders cannot bound a document that is not a file, so a host that lists a scheme decides in its hooks
	/// which documents of it exist. An empty list serves no document but files.
	/// </para>
	/// </remarks>
	public IReadOnlyList<string> AdditionalDocumentSchemes
	{
		get => _additionalDocumentSchemes;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			var schemes = new List<string>(value.Count);

			foreach (string? scheme in value)
			{
				if (scheme is null)
					throw new ArgumentNullException(nameof(value), "The list holds a null scheme.");

				string lowercase = scheme.ToLowerInvariant();

				// DocumentUri owns the scheme grammar, so a text is a scheme when a URI built from it reads back with that scheme.
				if (
					!DocumentUri.TryParse(lowercase + ":scheme", FileUriAuthorityPolicy.LocalOnly, out DocumentUri? probe)
					|| probe.Scheme != lowercase
				)
				{
					throw new ArgumentException($"'{scheme}' is no URI scheme.", nameof(value));
				}

				if (!schemes.Contains(lowercase, StringComparer.Ordinal))
					schemes.Add(lowercase);
			}

			_additionalDocumentSchemes = Array.AsReadOnly([.. schemes]);
		}
	}

	/// <summary>
	/// How long a workspace symbol search that found nothing waits for a provider that is still loading its projects
	/// before it asks again.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned wait is negative.</exception>
	/// <remarks>
	/// A server that loads a workspace answers an empty list until it has finished, which reads like a search
	/// with no match. <see cref="TimeSpan.Zero"/> asks once and answers at once.
	/// </remarks>
	public TimeSpan WorkspaceSymbolLoadTimeout
	{
		get => _workspaceSymbolLoadTimeout;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero);
			_workspaceSymbolLoadTimeout = value;
		}
	}
}
