#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif

/// <summary>A gutter that shows one action icon at the first line of each conflict and runs the action when the icon is clicked.</summary>
/// <remarks>
/// A conflict marks the line that holds the start of its run. The host assigns the conflicts when the merge changes, and the gutter repaints.
/// </remarks>
internal sealed class MergeConflictMargin : LineStatusIconMarginBase
{
	private readonly Action<int> _activate;

	private IReadOnlyList<(int SegmentIndex, int Offset)> _conflicts = [];

	internal MergeConflictMargin(Geometry icon, Action<int> activate)
	{
		_activate = activate;

		IconGeometry = icon;
		HoverPreviewOpacity = 0.0;

		DiffEditorOperations.FollowActionIconBrush(this);
	}

	/// <summary>
	/// Assigns the conflicts to mark, in document order, with the offset in the editor's document where each starts, and repaints the gutter.
	/// </summary>
	internal void SetConflicts(IReadOnlyList<(int SegmentIndex, int Offset)> conflicts)
	{
		_conflicts = conflicts;
		InvalidateVisual();
	}

	protected override IReadOnlyList<int> GetMarkedLineNumbers()
	{
		var lines = new List<int>(_conflicts.Count);

		foreach ((_, int offset) in _conflicts)
		{
			int line = GetLineNumber(offset);

			if (line >= 1 && (lines.Count == 0 || lines[^1] != line))
				lines.Add(line);
		}

		return lines;
	}

	protected override bool OnIconClicked(VisualLine visualLine, Point position)
	{
		int line = visualLine.FirstDocumentLine.LineNumber;

		foreach ((int segmentIndex, int offset) in _conflicts)
		{
			if (GetLineNumber(offset) != line)
				continue;

			_activate(segmentIndex);
			return true;
		}

		return false;
	}

	private int GetLineNumber(int offset) =>
		TextView?.Document is { } document ? document.GetLineByOffset(Math.Min(offset, document.TextLength)).LineNumber : 0;
}
