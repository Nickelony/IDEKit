using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Automation;
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else
using System.Windows.Automation;
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif // AVALONIA

/// <summary>
/// A gutter that shows one action icon at the first line of each conflict and runs the action when the icon is clicked.
/// </summary>
/// <remarks>
/// A conflict marks the line that holds the start of its run. The host assigns the conflicts when the merge changes,
/// and the gutter repaints.
/// </remarks>
internal sealed class MergeConflictMargin : LineStatusIconMarginBase
{
	private static readonly Brush s_fallbackIconBrush = new ArgbColor(A: 0xE0, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly Action<int> _activate;

	private IReadOnlyList<(int SegmentIndex, int Offset)> _conflicts = [];

	internal MergeConflictMargin(Geometry icon, Action<int> activate)
		: base(EditorResourceKeys.DiffPanelActionIconBrush, s_fallbackIconBrush)
	{
		AutomationProperties.SetName(this, "Merge conflicts");

		_activate = activate;

		IconGeometry = icon;
		HoverPreviewOpacity = 0.0;
	}

	/// <summary>
	/// Assigns the conflicts to mark, in document order, with the offset in the editor's document where each starts,
	/// and repaints the gutter.
	/// </summary>
	internal void SetConflicts(IReadOnlyList<(int SegmentIndex, int Offset)> conflicts)
	{
		_conflicts = conflicts;
		InvalidateVisual();
	}

	protected override IReadOnlyList<int> GetMarkedLineNumbers()
	{
		var lineNumbers = new List<int>(_conflicts.Count);

		foreach ((_, int offset) in _conflicts)
		{
			int lineNumber = GetLineNumber(offset);

			if (lineNumber >= 1 && (lineNumbers.Count == 0 || lineNumbers[^1] != lineNumber))
				lineNumbers.Add(lineNumber);
		}

		return lineNumbers;
	}

	protected override bool OnIconClicked(VisualLine visualLine, Point position)
	{
		int lineNumber = visualLine.FirstDocumentLine.LineNumber;

		foreach ((int segmentIndex, int offset) in _conflicts)
		{
			if (GetLineNumber(offset) != lineNumber)
				continue;

			_activate(segmentIndex);
			return true;
		}

		return false;
	}

	private int GetLineNumber(int offset) =>
		TextView?.Document is { } document ? document.GetLineByOffset(Math.Min(offset, document.TextLength)).LineNumber : 0;
}
