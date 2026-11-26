namespace Nickelony.Toolkit.Dialogs;

/// <summary>What a file or folder picker returns: the local paths that the user selected, or none when the user canceled.</summary>
public sealed record PickerResult
{
	/// <summary>Creates the result of a picker that the user accepted.</summary>
	/// <param name="paths">The local paths that the user selected, in the order the picker returned them.</param>
	public PickerResult(IReadOnlyList<string> paths)
	{
		ArgumentNullException.ThrowIfNull(paths);

		Paths = paths;
	}

	/// <summary>The result of a picker that the user canceled, which holds no path.</summary>
	public static PickerResult Canceled { get; } = new([]);

	/// <summary>The local paths that the user selected; empty when the user canceled.</summary>
	public IReadOnlyList<string> Paths { get; }

	/// <summary>Whether the user accepted the picker with a selection, so <see cref="Paths"/> holds at least one path.</summary>
	public bool WasAccepted => Paths.Count > 0;

	/// <summary>The first selected path, or <see langword="null"/> when the user canceled.</summary>
	public string? FirstPath => Paths.Count > 0 ? Paths[0] : null;
}
