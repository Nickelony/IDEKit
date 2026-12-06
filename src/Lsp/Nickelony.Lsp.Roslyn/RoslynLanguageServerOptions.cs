namespace Nickelony.Lsp.Roslyn;

/// <summary>Configures the Roslyn language server session that a provider over a Roslyn profile starts.</summary>
/// <remarks>
/// <para>
/// The defaults bound automatic project loading, so a root that holds a large tree is neither walked without end
/// nor asked of the server in full, and completion items from unimported namespaces are offered.
/// </para>
/// <para>
/// Pass a <see cref="RoslynLanguageServerOptions"/> instance to <see cref="RoslynLanguageServerProfileFactory"/>
/// to override the session of that profile. The project maximum is applied on the launch command line,
/// carried in the initialization options, and caps the projects the profile asks the server to load
/// on each session start. The folder maximum caps the folders the profile walks to find them. The completion setting
/// is mirrored into the settings document the provider serves for the server's <c>workspace/configuration</c> requests.
/// </para>
/// </remarks>
public sealed record RoslynLanguageServerOptions
{
	private const int DefaultMaxAutoLoadProjects = 200;

	private const int DefaultMaxAutoLoadFolders = 5000;

	private int? _maxAutoLoadProjects = DefaultMaxAutoLoadProjects;

	private int? _maxAutoLoadFolders = DefaultMaxAutoLoadFolders;

	/// <summary>The shared default options instance.</summary>
	/// <remarks>
	/// The instance is shared by every profile created without explicit options.
	/// </remarks>
	public static RoslynLanguageServerOptions Default { get; } = new();

	/// <summary>
	/// The maximum number of projects loaded automatically; defaults to <c>200</c>. <see langword="null"/> puts no cap
	/// on the projects the profile asks the server to open, and passes the bare <c>--autoLoadProjects</c> switch.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// <para>
	/// <c>0</c> disables automatic project loading for the session, so the profile asks
	/// the server to open no solution or project. A positive value caps the project files across the workspace roots;
	/// a solution is opened whole. The cap covers the server's own discovery and the project files the profile asks
	/// it to open. The value only applies to this session.
	/// </para>
	/// <para>
	/// <see langword="null"/> puts no cap on the projects the profile asks the server to open (the walk is still bounded
	/// by <see cref="MaxAutoLoadFolders"/>) and passes the bare <c>--autoLoadProjects</c> switch, so the server's own
	/// discovery keeps its default cap.
	/// </para>
	/// </remarks>
	public int? MaxAutoLoadProjects
	{
		get => _maxAutoLoadProjects;
		init
		{
			if (value is < 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The auto-load-projects maximum must be zero (disabled) or a positive project count."
				);
			}

			_maxAutoLoadProjects = value;
		}
	}

	/// <summary>
	/// The maximum number of folders the walk for project files visits across the workspace roots,
	/// shallower folders first; defaults to 5000, and <see langword="null"/> walks every folder.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative.</exception>
	/// <remarks>
	/// The project maximum counts project files only, so without this cap a tree
	/// that holds few of them is walked in full. A walk that stops at the cap has found the projects nearest the roots.
	/// A root that holds exactly one solution at its top level is not walked.
	/// </remarks>
	public int? MaxAutoLoadFolders
	{
		get => _maxAutoLoadFolders;
		init
		{
			if (value is <= 0)
			{
				throw new ArgumentOutOfRangeException(
					nameof(value),
					value,
					"The auto-load-folders maximum must be a positive folder count, or null for no cap."
				);
			}

			_maxAutoLoadFolders = value;
		}
	}

	/// <summary>
	/// Whether completion offers types and extension methods
	/// that are not imported yet; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// Committing such an item adds the required import.
	/// </remarks>
	public bool ShowCompletionItemsFromUnimportedNamespaces { get; init; } = true;

	/// <summary>
	/// Whether the provider offers the code actions that the server leaves to the client to interpret;
	/// defaults to <see langword="false"/>, so the provider omits them.
	/// </summary>
	/// <remarks>
	/// Those actions are the nested
	/// menu of an issue ("Suppress or configure issues") and the fix-all actions. They arrive as submenus:
	/// <see cref="Nickelony.CodeKit.LanguageFeatures.CodeActions.CodeAction.Children"/> holds the actions
	/// of a submenu, and a fix-all action opens one entry for each scope the server lists. The menu of the editor
	/// bindings shows them. Set it only for a host whose menu shows a submenu, because a menu without submenus
	/// cannot present such an action.
	/// </remarks>
	public bool OfferNestedAndFixAllCodeActions { get; init; }
}
