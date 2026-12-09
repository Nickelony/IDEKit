#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Layout;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.TreeList.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.TreeList.Wpf;

#endif // AVALONIA

/// <summary>
/// The element of one row of the list, a lookless control that assistive technology reads as a tree item.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>The list reuses a few of these elements for whichever rows are on screen.</description></item>
/// <item>
/// <description>
/// An element holds the row it shows now and applies its template once, and a rebind sets its states and its text.
/// </description>
/// </item>
/// <item>
/// <description>
/// The element has no public constructor, and a host restyles the rows with a style or a template of this type.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template names <c>PART_Indent</c> (a border), <c>PART_Expander</c> (an element that is the place of the chevron),
/// <c>PART_ExpanderGlyph</c> (a path in that place, which draws the geometry of <c>TreeListRowElementExpanderGeometry</c>)
/// and <c>PART_Icon</c> (a content presenter whose content is the glyph text, or what <c>IconFactory</c> returns).
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template names <c>PART_Label</c>, a stack panel that the element fills with one text block
/// for each segment of the label, whose matched characters are bold runs. The element sets the left margin of
/// the part to 4, the gap between the icon slot and the label, which leaves the inline rename box room for its
/// border and padding.
/// </description>
/// </item>
/// <item>
/// <description>
/// The default template names <c>PART_Badge</c>, a text block that shows the badge of the decoration of the row,
/// and is collapsed while it has none.
/// </description>
/// </item>
/// <item><description>A template that lacks a part leaves what the part shows out.</description></item>
/// <item>
/// <description>
/// WPF templates trigger on the state properties of the row, and read the kind of its decoration
/// from <c>DecorationKind</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// Avalonia themes select the pseudo-classes <c>:selected</c>, <c>:selection-active</c>, <c>:current</c>,
/// <c>:muted</c> and <c>:read-only</c>, and one for the kind of the decoration of the row, such as <c>:dimmed</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A look is a key of <see cref="TreeListResourceKeys"/> or a standard property of the control.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class TreeListRowElement
{
	internal const string IndentPartName = "PART_Indent";
	internal const string ExpanderPartName = "PART_Expander";
	internal const string ExpanderGlyphPartName = "PART_ExpanderGlyph";
	internal const string IconPartName = "PART_Icon";
	internal const string LabelPartName = "PART_Label";
	internal const string BadgePartName = "PART_Badge";

	// The width of the place of the chevron at the default size, and the least that the place has: a larger size widens it.
	internal const double ExpanderWidth = 16.0;
	internal const double IconWidth = 20.0;

	// The width of the left border of a row in the default styles, which the layout of the list holds until a realized row says otherwise.
	internal const double DefaultRowInset = 1.0;

	// The space between the icon slot and the label, which is the left margin of the label part: the inline box of a rename keeps clear of the icon
	// by this much, and still has room for its own border and padding left of its text.
	internal const double LabelGap = 4.0;

	// The subscription that keeps each label text block on the foreground of the row, found by the block so that no index of the label panel has to match.
	private readonly Dictionary<TextBlock, IDisposable> _labelForegrounds = [];

	private TreeListViewLayout _layout;
	private object _iconContent = string.Empty;

	/// <summary>The list that the row belongs to.</summary>
	internal TreeListView View { get; }

	/// <summary>The row the element shows, or <see langword="null"/> while the element is unused.</summary>
	internal TreeListRow? Row { get; private set; }

	/// <summary>The index of the row that the element shows, or -1 while it is unused.</summary>
	internal int RowIndex { get; private set; } = -1;

	/// <summary>
	/// The rows that nest under this row and the row this row nests under, which assistive technology reads
	/// as the level.
	/// </summary>
	internal TreeListRowPlacement Placement { get; } = new();

	/// <summary>
	/// The parts of the applied template, which a test reads; each is <see langword="null"/> while the template
	/// lacks it.
	/// </summary>
	internal Border? IndentPart { get; private set; }

	internal Element? ExpanderPart { get; private set; }

	internal ChevronPath? ExpanderGlyphPart { get; private set; }

	internal ContentPresenter? IconPart { get; private set; }

	internal StackPanel? LabelPart { get; private set; }

	internal TextBlock? BadgePart { get; private set; }

	/// <summary>
	/// The number of times the template of this element was applied, which stays at one while the list recycles
	/// the element.
	/// </summary>
	internal int TemplateApplyCount { get; private set; }

	/// <summary>Binds the element to a row and tells assistive technology what changed.</summary>
	/// <param name="row">The row to show.</param>
	/// <param name="layout">The measures of the list.</param>
	/// <param name="listHasFocus">Whether the keyboard focus is in the list.</param>
	/// <param name="iconContent">The content that the icon shows, such as glyph text, an image or an element.</param>
	internal void Bind(TreeListRow row, TreeListViewLayout layout, bool listHasFocus, object iconContent)
	{
		RowIndex = row.Index;

		Height = layout.RowHeight;
		Width = layout.Width;

		IsSelected = row.IsSelected;
		IsSelectionActive = listHasFocus;
		IsCurrent = row.IsCurrent && listHasFocus;
		IsMuted = row.Kind != TreeListRowKind.Item;
		IsReadOnly = row.Descriptor.IsReadOnly;
		DecorationKind = row.Decoration?.Kind ?? TreeListDecorationKind.None;

		_layout = layout;
		_iconContent = iconContent;

		TreeListSeam.SetToolTip(this, JoinTooltips(row.Descriptor.Tooltip, row.Decoration?.Tooltip));
		SetRow(row, listHasFocus);
		SetRowContent();
	}

	/// <summary>
	/// Takes the row off the element, which the list hides, and lets go of its icon so that a host that caches
	/// an element can show it in another place.
	/// </summary>
	internal void Clear()
	{
		RowIndex = -1;
		SetRow(null, listHasFocus: false);

		SetIcon(string.Empty);
	}

	/// <summary>The content of the icon that the element shows.</summary>
	internal object IconContent => _iconContent;

	/// <summary>Lets go of the icon unless it is the one that the element is about to show again.</summary>
	/// <param name="next">The content that the next bind gives the element.</param>
	internal void ReleaseIcon(object next)
	{
		if (!Equals(_iconContent, next))
			SetIcon(string.Empty);
	}

	private void SetIcon(object content)
	{
		_iconContent = content;

		if (IconPart is not null)
			IconPart.Content = content;
	}

	private void SetRow(TreeListRow? row, bool listHasFocus)
	{
		TreeListRow? previous = Row;

		Row = row;
		NotifyRowChanged(previous, row, listHasFocus);
	}

	/// <summary>
	/// Returns the segment index of a compact label under a horizontal position, or -1 when the row has fewer than two
	/// segments or the template has no label part.
	/// </summary>
	/// <param name="x">The position relative to the left edge of the row.</param>
	/// <param name="row">The row that the element shows.</param>
	/// <param name="layout">The measures of the list.</param>
	internal int GetSegmentAt(double x, TreeListRow row, TreeListViewLayout layout)
	{
		if (LabelPart is null || row.Descriptor.Segments.Count < 2)
			return -1;

		double left = GetLabelLeft(row, layout);

		for (int index = 0; index < LabelPart.Children.Count; index++)
		{
			double width = TreeListSeam.GetWidth((Element)LabelPart.Children[index]);

			if (index % 2 == 0 && x < left + width)
				return index / 2;

			left += width;
		}

		return row.Descriptor.Segments.Count - 1;
	}

	/// <summary>
	/// Returns the horizontal position at which the label of a row starts, relative to the left edge of the row.
	/// </summary>
	/// <param name="row">The row.</param>
	/// <param name="layout">The measures of the list.</param>
	internal static double GetLabelLeft(TreeListRow row, TreeListViewLayout layout) =>
		layout.RowInset + (row.Depth * layout.IndentWidth) + layout.ExpanderWidth + IconWidth + LabelGap;

	private void AttachParts(
		Border? indent,
		Element? expander,
		ChevronPath? expanderGlyph,
		ContentPresenter? icon,
		StackPanel? label,
		TextBlock? badge
	)
	{
		// The text blocks of the old label panel go with it, and so do their subscriptions.
		ReleaseLabelForegrounds();

		IndentPart = indent;
		ExpanderPart = expander;
		ExpanderGlyphPart = expanderGlyph;
		IconPart = icon;
		LabelPart = label;
		BadgePart = badge;

		if (ExpanderPart is not null)
			ExpanderPart.Width = ExpanderWidth;

		if (IconPart is not null)
			IconPart.Width = IconWidth;

		if (LabelPart is not null)
			TreeListSeam.SetLeftMargin(LabelPart, LabelGap);

		TemplateApplyCount++;
		SetRowContent();
	}

	// The parts hold what the bound row shows, so a template that arrives after the bind shows the row too.
	private void SetRowContent()
	{
		if (Row is not { } row)
			return;

		if (IndentPart is not null)
			IndentPart.Width = row.Depth * _layout.IndentWidth;

		if (ExpanderPart is not null)
			ExpanderPart.Width = _layout.ExpanderWidth;

		// The chevron points right, and an expanded row turns it a quarter around its middle so that it points down.
		if (ExpanderGlyphPart is not null)
		{
			TreeListSeam.SetVisible(ExpanderGlyphPart, row.IsExpandable);
			TreeListSeam.SetQuarterTurn(ExpanderGlyphPart, row.IsExpandable && row.IsExpanded);
		}

		if (IconPart is not null)
			IconPart.Content = _iconContent;

		if (LabelPart is not null)
			SetLabel(this, LabelPart, row);

		if (BadgePart is not null)
		{
			string badge = row.Decoration?.Badge ?? string.Empty;

			BadgePart.Text = badge;
			TreeListSeam.SetVisible(BadgePart, badge.Length > 0);
		}
	}

	private static void SetLabel(TreeListRowElement owner, StackPanel label, TreeListRow row)
	{
		IReadOnlyList<string> segments = row.Descriptor.Segments.Count > 1 ? row.Descriptor.Segments : [row.Descriptor.Label];
		int needed = (segments.Count * 2) - 1;

		while (label.Children.Count < needed)
		{
			var block = new TextBlock { VerticalAlignment = VerticalAlignment.Center };

			// The text takes the foreground of the row, which an implicit TextBlock style of the host would override if the block inherited it.
			if (TreeListSeam.BindForeground(block, owner) is { } subscription)
				owner._labelForegrounds.Add(block, subscription);

			label.Children.Add(block);
		}

		while (label.Children.Count > needed)
		{
			owner.ReleaseLabelForeground((TextBlock)label.Children[label.Children.Count - 1]);
			label.Children.RemoveAt(label.Children.Count - 1);
		}

		// The ranges are those of the joined label, so each segment reads the part that lies over it, after the slashes of the segments before.
		int offset = 0;

		for (int index = 0; index < needed; index++)
		{
			var block = (TextBlock)label.Children[index];

			if (index % 2 != 0)
			{
				TreeListSeam.SetRuns(block, "/", [new HighlightRun("/", IsHighlighted: false)]);
				continue;
			}

			string text = segments[index / 2];

			TreeListSeam.SetRuns(block, text, HighlightSplitter.Split(text, GetRangesWithin(row.MatchRanges, offset, text.Length)));

			offset += text.Length + 1;
		}
	}

	// A removed text block stays subscribed to the foreground of the row until its subscription is released.
	private void ReleaseLabelForeground(TextBlock block)
	{
		if (_labelForegrounds.Remove(block, out IDisposable? subscription))
			subscription.Dispose();
	}

	private void ReleaseLabelForegrounds()
	{
		foreach (IDisposable subscription in _labelForegrounds.Values)
			subscription.Dispose();

		_labelForegrounds.Clear();
	}

	// The ranges that touch a stretch of the label, moved so they start at the stretch.
	private static IReadOnlyList<MatchRange> GetRangesWithin(IReadOnlyList<MatchRange> ranges, int offset, int length)
	{
		if (ranges.Count == 0)
			return ranges;

		List<MatchRange> within = [];

		foreach (MatchRange range in ranges)
		{
			int start = Math.Max(range.Offset, offset);
			int end = Math.Min(range.EndOffset, offset + length);

			if (end > start)
				within.Add(new MatchRange(start - offset, end - start));
		}

		return within;
	}

	private static string? JoinTooltips(string? item, string? decoration)
	{
		if (decoration is null)
			return item;

		return item is null ? decoration : item + Environment.NewLine + decoration;
	}
}
