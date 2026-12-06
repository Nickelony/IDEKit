using Nickelony.CodeKit.Editor.Bookmarks;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Automation;
using Avalonia;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Bookmarks;

#else
using System.Windows.Automation;
using System.Windows;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Bookmarks;

#endif // AVALONIA

public partial class BookmarkMargin
{
	private const double IconWidth = 10.0;
	private const double IconHeight = 9.0;

	// The opacity of the preview the margin draws on the row under the pointer, so the row reads as clickable before it is bookmarked.
	private const double PreviewOpacity = 0.38;

	private static readonly Brush s_fallbackIconBrush = new ArgbColor(A: 0xFF, R: 0xE6, G: 0xA2, B: 0x3C).ToBrush();

	private readonly IBookmarkSource _bookmarkSource;
	private readonly IBookmarkToggler _bookmarkToggler;

	/// <include file="../../docs/BookmarkMargin.xml" path="doc/members/member[@name='BookmarkMarginTracker']/*"/>
	public BookmarkMargin(BookmarkTracker tracker)
		: this(tracker ?? throw new ArgumentNullException(nameof(tracker)), tracker) { }

	/// <include file="../../docs/BookmarkMargin.xml" path="doc/members/member[@name='BookmarkMargin']/*"/>
	public BookmarkMargin(IBookmarkSource bookmarkSource, IBookmarkToggler bookmarkToggler)
		: base(EditorResourceKeys.BookmarkMarginIconBrush, s_fallbackIconBrush)
	{
		ArgumentNullException.ThrowIfNull(bookmarkSource);
		ArgumentNullException.ThrowIfNull(bookmarkToggler);

		AutomationProperties.SetName(this, "Bookmarks");

		_bookmarkSource = bookmarkSource;
		_bookmarkToggler = bookmarkToggler;

		HoverPreviewOpacity = PreviewOpacity;

		FollowSourceNotifications(bookmarkSource);
	}

	/// <summary>Returns the vertices of the default icon: a flag with a notch 2.5 DIP above its bottom edge.</summary>
	/// <returns>
	/// The vertices in drawing order, starting at the top-left corner; the engine half closes the figure.
	/// </returns>
	private static Point[] GetIconOutline() =>
		[new(0.0, 0.0), new(IconWidth, 0.0), new(IconWidth, IconHeight), new(IconWidth / 2.0, IconHeight - 2.5), new(0.0, IconHeight)];

	/// <inheritdoc/>
	protected override IReadOnlyList<int> GetMarkedLineNumbers() => _bookmarkSource.GetMarkedLineNumbers();

	/// <inheritdoc/>
	protected override bool OnIconClicked(VisualLine visualLine, Point position)
	{
		if (!OnBookmarkToggleRequested(visualLine.FirstDocumentLine.Offset))
			return false;

		// The toggle changed the marked lines, so the margin repaints itself.
		InvalidateVisual();
		return true;
	}

	/// <include file="../../docs/BookmarkMargin.xml" path="doc/members/member[@name='OnBookmarkToggleRequested']/*"/>
	protected virtual bool OnBookmarkToggleRequested(int offset)
	{
		_bookmarkToggler.ToggleBookmark(offset);
		return true;
	}
}
