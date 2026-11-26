namespace Nickelony.Toolkit.Dialogs;

/// <summary>What a picker that selects a folder starts with: its title and the folder it opens in.</summary>
/// <remarks>Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression.</remarks>
public sealed record FolderPickerOptions
{
	/// <summary>The options with the default of every option.</summary>
	public static FolderPickerOptions Default { get; } = new();

	/// <summary>The title of the picker; defaults to <see langword="null"/>, which leaves the title to the system.</summary>
	public string? Title { get; init; }

	/// <summary>
	/// The folder that the picker opens in; defaults to <see langword="null"/>, which leaves the folder to the system.
	/// </summary>
	public string? InitialFolderPath { get; init; }

	/// <summary>Whether the user may select several folders; defaults to <see langword="false"/>.</summary>
	public bool AllowMultiple { get; init; }
}
