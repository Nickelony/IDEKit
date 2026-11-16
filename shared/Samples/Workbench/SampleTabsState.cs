namespace Nickelony.Samples;

/// <summary>The open tabs of the sample folder as the sample remembers them between runs.</summary>
/// <param name="Version">
/// The version of the form; the sample reads a file of another version as one it does not know and leaves it alone.
/// </param>
/// <param name="Tabs">The workspace keys of the files that the tabs show, in tab order and each once.</param>
/// <param name="Active">
/// The workspace key of the file of the active tab, or <see langword="null"/> when no tab is open.
/// </param>
/// <param name="Pinned">
/// The workspace keys of the pinned tabs, which are among <paramref name="Tabs"/>, or <see langword="null"/> for a file
/// written before tabs could be pinned.
/// </param>
internal sealed record SampleTabsState(int Version, IReadOnlyList<string> Tabs, string? Active, IReadOnlyList<string>? Pinned = null)
{
	/// <summary>The version that this sample writes and reads.</summary>
	internal const int CurrentVersion = 1;
}
