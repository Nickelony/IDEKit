namespace Nickelony.Toolkit.Commands.Surface;

/// <summary>A menu or a submenu: a header over a list of entries.</summary>
public sealed class SurfaceMenu : SurfaceEntry
{
	internal SurfaceMenu(string path, string title, char? accessKey, IReadOnlyList<SurfaceEntry> entries)
	{
		Path = path;
		Title = title;
		AccessKey = accessKey;
		HeaderText = AccessKeyText.Mark(title, accessKey);
		Entries = entries;
	}

	/// <summary>The path of the menu, as the placements of its commands write it, such as <c>File/Recent</c>.</summary>
	public string Path { get; }

	/// <summary>
	/// The plain text of the header, the last name of <see cref="Path"/> unless the host's hook translates it.
	/// </summary>
	public string Title { get; }

	/// <summary>
	/// The character of <see cref="Title"/> that is the access key, or <see langword="null"/> when the menu has none.
	/// </summary>
	public char? AccessKey { get; }

	/// <summary>
	/// The header with the access key marked by an underscore before it, which a WPF or an Avalonia header displays
	/// as an access key.
	/// </summary>
	public string HeaderText { get; }

	/// <summary>The commands, separators and submenus of the menu, in the order their placements give them,
	/// or the order the host listed them in a context menu.</summary>
	public IReadOnlyList<SurfaceEntry> Entries { get; }
}
