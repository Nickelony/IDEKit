using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.ColorSpaces;
using Nickelony.Toolkit.TextDiff;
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
/// A gutter that shows one action icon at the first line of each hunk of a diff and runs the action when the icon
/// is clicked.
/// </summary>
/// <remarks>
/// A hunk with no line on the side of this gutter marks the line it precedes, or the last
/// line when it follows every line. The host assigns the hunks when the diff changes, and the gutter repaints.
/// The icon takes the brush of <see cref="EditorResourceKeys.DiffPanelActionIconBrush"/>, which a brush assigned
/// to <see cref="LineStatusIconMarginBase.IconBrush"/> replaces. The name that assistive technology reads for the margin
/// is its <c>AutomationProperties.Name</c>, <c>Diff hunks</c> until it is set. The gutters of a <c>DiffPanel</c> take
/// their names from <c>DiffPanel.Labels</c>, and a host that creates a margin itself sets the property after it creates it.
/// </remarks>
public sealed class DiffHunkMargin : LineStatusIconMarginBase
{
	private static readonly Brush s_fallbackIconBrush = new ArgbColor(A: 0xE0, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly Func<DiffHunk, LineSpan> _lines;
	private readonly Action<DiffHunk> _activate;

	private IReadOnlyList<DiffHunk> _hunks = [];

	/// <param name="icon">The icon that marks a hunk.</param>
	/// <param name="getLines">
	/// Selects the lines of a hunk on the side of the editor that shows this gutter. It runs on the thread of the editor,
	/// inside a render pass, so it answers from data it holds and does not wait.
	/// </param>
	/// <param name="activate">
	/// Runs the action of a hunk when its icon is clicked. It runs on the thread of the editor, from the click.
	/// </param>
	/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
	public DiffHunkMargin(Geometry icon, Func<DiffHunk, LineSpan> getLines, Action<DiffHunk> activate)
		: base(EditorResourceKeys.DiffPanelActionIconBrush, s_fallbackIconBrush)
	{
		ArgumentNullException.ThrowIfNull(icon);
		ArgumentNullException.ThrowIfNull(getLines);
		ArgumentNullException.ThrowIfNull(activate);

		AutomationProperties.SetName(this, "Diff hunks");

		_lines = getLines;
		_activate = activate;

		IconGeometry = icon;
		HoverPreviewOpacity = 0.0;
	}

	/// <summary>Assigns the hunks to mark and repaints the gutter.</summary>
	/// <param name="hunks">The hunks of the current diff.</param>
	/// <exception cref="ArgumentNullException"><paramref name="hunks"/> is <see langword="null"/>.</exception>
	public void SetHunks(IReadOnlyList<DiffHunk> hunks)
	{
		ArgumentNullException.ThrowIfNull(hunks);

		_hunks = hunks;
		InvalidateVisual();
	}

	/// <inheritdoc/>
	protected override IReadOnlyList<int> GetMarkedLineNumbers()
	{
		int lineCount = TextView?.Document?.LineCount ?? 0;
		var lineNumbers = new List<int>(_hunks.Count);

		foreach (DiffHunk hunk in _hunks)
		{
			int lineNumber = Math.Min(_lines(hunk).Start + 1, lineCount);

			if (lineNumber >= 1 && (lineNumbers.Count == 0 || lineNumbers[^1] != lineNumber))
				lineNumbers.Add(lineNumber);
		}

		return lineNumbers;
	}

	/// <inheritdoc/>
	protected override bool OnIconClicked(VisualLine visualLine, Point position)
	{
		int lineCount = TextView?.Document?.LineCount ?? 0;
		int lineNumber = visualLine.FirstDocumentLine.LineNumber;

		foreach (DiffHunk hunk in _hunks)
		{
			if (Math.Min(_lines(hunk).Start + 1, lineCount) != lineNumber)
				continue;

			_activate(hunk);
			return true;
		}

		return false;
	}
}
