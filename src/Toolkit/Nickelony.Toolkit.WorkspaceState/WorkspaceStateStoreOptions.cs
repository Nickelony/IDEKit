namespace Nickelony.Toolkit.WorkspaceState;

/// <summary>
/// Carries the choices of a <see cref="WorkspaceStateStore"/> about how it marks the folder that it creates:
/// whether the folder is hidden and whether it holds a version-control ignore file.
/// </summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned. The default marks nothing.
/// </para>
/// <para>
/// The store marks its folder once, in the write that creates
/// the state folder, and never again, so a user who unhides the folder or edits the ignore file keeps the change. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/WorkspaceStateGuide.md#mark-the-folder">workspace state guide</see>
/// gives the rules in full.
/// </para>
/// </remarks>
public sealed record WorkspaceStateStoreOptions
{
	private string _ignoreFileName = ".gitignore";

	private string? _ignoreFileContent;
	private string? _containerFolderName;

	/// <summary>The options with every option at its documented default, which mark nothing.</summary>
	public static WorkspaceStateStoreOptions Default { get; } = new();

	/// <summary>
	/// Whether the marked folder gets the Windows hidden attribute when the store creates the state folder;
	/// defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The attribute exists on Windows only, so the option does nothing elsewhere, where a leading dot in the folder
	/// name hides it. A folder that already has the attribute keeps it.
	/// </remarks>
	public bool HideFolder { get; init; }

	/// <summary>
	/// The content of the ignore file that the store writes into the marked folder,
	/// or <see langword="null"/> for no ignore file; defaults to <see langword="null"/>.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is empty or whitespace-only.</exception>
	/// <remarks>
	/// The store writes the text as given in UTF-8 without a byte order mark, so the host chooses the line terminator,
	/// and the patterns are relative to the marked folder. A file that exists is never replaced. For example,
	/// <c>*</c> ignores the whole marked folder, and <c>/state/</c> ignores only its <c>state</c> folder.
	/// </remarks>
	public string? IgnoreFileContent
	{
		get => _ignoreFileContent;
		init
		{
			if (value is not null)
				ArgumentException.ThrowIfNullOrWhiteSpace(value);

			_ignoreFileContent = value;
		}
	}

	/// <summary>The name of the ignore file; defaults to <c>.gitignore</c>.</summary>
	/// <exception cref="ArgumentException">The assigned value is not a single portable file name.</exception>
	public string IgnoreFileName
	{
		get => _ignoreFileName;
		init
		{
			StateFileNameValidation.Validate(value, nameof(IgnoreFileName));
			_ignoreFileName = value;
		}
	}

	/// <summary>
	/// The name of the folder directly below the root folder that holds the state folder, which then receives the marks
	/// instead of the state folder; <see langword="null"/> marks the state folder itself.
	/// </summary>
	/// <exception cref="ArgumentException">The assigned value is not a single portable folder name.</exception>
	/// <remarks>
	/// A host whose state folder is nested, such as <c>.myapp/state</c>, names <c>.myapp</c>,
	/// so the one folder that the host owns is hidden and ignored whole or in part. The store creates
	/// the whole path with its first write, and rejects a name whose folder neither is nor contains the state folder,
	/// because it never marks a folder that the host did not choose for its state.
	/// </remarks>
	public string? ContainerFolderName
	{
		get => _containerFolderName;
		init
		{
			if (value is not null)
				StateFileNameValidation.Validate(value, nameof(ContainerFolderName));

			_containerFolderName = value;
		}
	}
}
