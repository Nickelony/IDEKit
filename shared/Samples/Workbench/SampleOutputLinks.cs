using System.IO;
using Nickelony.CodeKit.Editor.Output;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Follows a link in the text of the Output tab: it opens the file that the link names at its line and column,
/// and reports a web address.
/// </summary>
/// <remarks>
/// The scanner finds the files below the sample folder, so a relative path in the output of a command
/// that ran there leads to its file. The sample leaves a web address to the host of a real editor and shows
/// it in the status line.
/// </remarks>
internal sealed class SampleOutputLinks
{
	private readonly OutputLinkScanner _scanner;
	private readonly SampleTabs _tabs;
	private readonly SampleStatusBar _statusBar;

	/// <param name="rootFolderPath">The sample folder, which a relative path of the output is looked for in.</param>
	/// <param name="tabs">Opens the file of a link.</param>
	/// <param name="statusBar">Receives the outcome of following a link.</param>
	internal SampleOutputLinks(string rootFolderPath, SampleTabs tabs, SampleStatusBar statusBar)
	{
		_scanner = new OutputLinkScanner(new OutputLinkScannerOptions { Folders = [rootFolderPath] });
		_tabs = tabs;
		_statusBar = statusBar;
	}

	/// <summary>Finds the link that covers a character of the text of the Output tab.</summary>
	/// <param name="text">
	/// The text of the tab, whose lines end with a line feed or a carriage return and a line feed.
	/// </param>
	/// <param name="index">The zero-based index of the character.</param>
	/// <returns>The target of the link, or <see langword="null"/> when the character is on no link.</returns>
	internal OutputLinkTarget? FindTarget(string text, int index)
	{
		if (index < 0 || index >= text.Length)
			return null;

		int lineStart = index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
		int lineEnd = text.IndexOf('\n', index);

		string line = text[lineStart..(lineEnd < 0 ? text.Length : lineEnd)].TrimEnd('\r');
		int character = index - lineStart;

		foreach (OutputLink link in _scanner.Scan(line))
		{
			if (character >= link.Range.Offset && character < link.Range.EndOffset)
				return link.Target;
		}

		return null;
	}

	/// <summary>Follows the link that covers a character of the text of the Output tab.</summary>
	/// <param name="text">The text of the tab.</param>
	/// <param name="index">The zero-based index of the character.</param>
	/// <returns>
	/// <see langword="true"/> when the character was on a link and the file opened
	/// or the address was reported; otherwise, <see langword="false"/>.
	/// </returns>
	internal async Task<bool> FollowAsync(string text, int index)
	{
		switch (FindTarget(text, index))
		{
			case OutputFileTarget { DocumentUri.LocalPath: { } path, Position: var position }:
				return await OpenAsync(path, position);

			case OutputWebTarget web:
				_statusBar.Report($"Web address: {web.Address}");
				return true;

			default:
				return false;
		}
	}

	private async Task<bool> OpenAsync(string path, TextPosition? position)
	{
		try
		{
			SamplePane pane = await _tabs.OpenAsync(path);
			int offset = position is { } place ? TextLineMap.Build(pane.Editor.Text).GetOffset(place) : 0;

			return await _tabs.NavigateToAsync(new SampleLocation(string.Empty, pane.FilePath, new TextRange(offset, 0)));
		}
		catch (IOException exception)
		{
			// The store could not read the file, which the status line says, as it does for every file a tab fails to open.
			_statusBar.Report(exception.Message);
			return false;
		}
	}
}
