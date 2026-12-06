namespace Nickelony.Toolkit.Dialogs;

/// <summary>What a picker that names a file to write starts with: its title, the folder and file name, and the file types.</summary>
/// <remarks>Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression.</remarks>
public sealed record SaveFilePickerOptions
{
	private IReadOnlyList<FilePickerFilter> _filters = [];

	/// <summary>The options with the default of every option.</summary>
	public static SaveFilePickerOptions Default { get; } = new();

	/// <summary>The title of the picker; defaults to <see langword="null"/>, which leaves the title to the system.</summary>
	public string? Title { get; init; }

	/// <summary>
	/// The folder that the picker opens in; defaults to <see langword="null"/>, which leaves the folder to the system.
	/// </summary>
	public string? InitialFolderPath { get; init; }

	/// <summary>The file name that the picker suggests; defaults to <see langword="null"/>, which suggests none.</summary>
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

	/// <summary>
	/// The extension that the picker adds to a name typed without one, with or without the leading dot; defaults to
	/// <see langword="null"/>, which adds none.
	/// </summary>
	public string? DefaultExtension { get; init; }

	/// <summary>
	/// Whether the picker asks before it accepts the name of a file that exists; defaults to <see langword="true"/>. The
	/// option reaches the WPF dialog as its <c>OverwritePrompt</c> and the Avalonia picker as its
	/// <c>ShowOverwritePrompt</c>, which the platform may ignore.
	/// </summary>
	public bool OverwritePrompt { get; init; } = true;
}
