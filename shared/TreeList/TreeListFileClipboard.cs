#if AVALONIA
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif // AVALONIA

/// <summary>
/// The clipboard of the operating system for the files of a tree list, which a file tree uses to cut,
/// copy and paste files.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Files that this clipboard puts there paste into a file manager and into other applications,
/// and files that those applications put there read back as a snapshot.
/// </description>
/// </item>
/// <item>
/// <description>
/// The cut flag travels in the format of the system: the preferred drop effect on Windows, and on Linux the formats
/// that GNOME and KDE file managers read.
/// </description>
/// </item>
/// <item>
/// <description>
/// A system with no cut flag, such as macOS, carries a cut as a copy, and the service that pastes remembers
/// its own cut.
/// </description>
/// </item>
/// <item><description>Any thread may call the members, and each runs on the thread of the toolkit.</description></item>
/// <item>
/// <description>
/// The list must be in a window for the Avalonia clipboard, which belongs to its top-level window.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class TreeListFileClipboard : IFileClipboard
{
	private readonly Element _owner;

	/// <summary>Creates a clipboard for the window that holds an element.</summary>
	/// <param name="owner">
	/// An element of the window, usually the <see cref="TreeListView"/>, whose thread and window the clipboard uses.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="owner"/> is <see langword="null"/>.</exception>
	public TreeListFileClipboard(Element owner)
	{
		ArgumentNullException.ThrowIfNull(owner);
		_owner = owner;
	}

	/// <inheritdoc/>
	public Task SetAsync(FileClipboardSnapshot snapshot, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(snapshot);
		cancellationToken.ThrowIfCancellationRequested();

		return TreeListSeam.InvokeAsync(_owner, () => TreeListSeam.SetClipboardFilesAsync(_owner, snapshot.FilePaths, snapshot.IsCut));
	}

	/// <inheritdoc/>
	public Task<FileClipboardSnapshot?> GetAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return TreeListSeam.InvokeAsync(_owner, () => TreeListSeam.GetClipboardFilesAsync(_owner));
	}

	/// <inheritdoc/>
	public Task ClearAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		return TreeListSeam.InvokeAsync(_owner, () => TreeListSeam.ClearClipboardAsync(_owner));
	}
}
