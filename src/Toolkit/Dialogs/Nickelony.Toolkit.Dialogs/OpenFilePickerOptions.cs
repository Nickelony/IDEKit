namespace Nickelony.Toolkit.Dialogs;

/// <summary>What a picker that opens files starts with: its title, the folder and file name, the file types, and whether it takes several files.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression. The picker returns
/// the paths of the files that exist, unless <see cref="CheckFileExists"/> is <see langword="false"/> on WPF, so a host that
/// needs a file that does not exist yet uses <see cref="SaveFilePickerOptions"/>.
/// </remarks>
public sealed record OpenFilePickerOptions
{
	private IReadOnlyList<FilePickerFilter> _filters = [];

	/// <summary>The options with the default of every option.</summary>
	public static OpenFilePickerOptions Default { get; } = new();

	/// <summary>The title of the picker; defaults to <see langword="null"/>, which leaves the title to the system.</summary>
	public string? Title { get; init; }

	/// <summary>
	/// The folder that the picker opens in; defaults to <see langword="null"/>, which leaves the folder to the system.
	/// </summary>
	public string? InitialFolderPath { get; init; }

	/// <summary>The name of the file that the picker selects at first; defaults to <see langword="null"/>, which selects none.</summary>
	public string? InitialFileName { get; init; }

	/// <summary>
	/// The file types that the user chooses from, and the first one is selected; defaults to an empty list, which shows every
	/// file.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public IReadOnlyList<FilePickerFilter> Filters
	{
		get => _filters;
		init => _filters = value ?? throw new ArgumentNullException(nameof(Filters));
	}

	/// <summary>Whether the user may select several files; defaults to <see langword="false"/>.</summary>
	public bool AllowMultiple { get; init; }

	/// <summary>
	/// Whether the picker accepts only a file that exists, which applies to WPF only because the Avalonia picker lists
	/// existing files alone; defaults to <see langword="true"/>.
	/// </summary>
	public bool CheckFileExists { get; init; } = true;
}
