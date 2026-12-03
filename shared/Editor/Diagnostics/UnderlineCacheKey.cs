using System.Collections.ObjectModel;
#if AVALONIA
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;

namespace Nickelony.CodeKit.Editor.Wpf.Diagnostics;

#endif // AVALONIA

/// <summary>
/// The state of a text view and of the applied spans that a cached underline geometry was built for.
/// </summary>
/// <remarks>
/// Every component moves or changes a rectangle that the text view reports for a span. The visual-line collection
/// is replaced when the view lays out again, which covers text, font, wrapping, size, and flow changes.
/// The scroll offset shifts every rectangle and changes before the view lays out again. The document version moves
/// the anchored spans, and the span generation covers a new applied set and its severities.
/// </remarks>
internal readonly struct UnderlineCacheKey
{
	private readonly ReadOnlyCollection<VisualLine> _visualLines;

	private readonly double _scrollOffsetX;
	private readonly double _scrollOffsetY;

	private readonly ITextSourceVersion? _documentVersion;
	private readonly int _spanGeneration;

	internal UnderlineCacheKey(
		ReadOnlyCollection<VisualLine> visualLines,
		double scrollOffsetX,
		double scrollOffsetY,
		ITextSourceVersion? documentVersion,
		int spanGeneration
	)
	{
		_visualLines = visualLines;
		_scrollOffsetX = scrollOffsetX;
		_scrollOffsetY = scrollOffsetY;
		_documentVersion = documentVersion;
		_spanGeneration = spanGeneration;
	}

	/// <summary>Determines whether a geometry built for this key is valid for the other key.</summary>
	/// <param name="other">The key of the pass that asks for the geometry.</param>
	/// <returns>
	/// <see langword="true"/> when every component is the same instance or value; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool Matches(UnderlineCacheKey other)
	{
		return ReferenceEquals(_visualLines, other._visualLines)
			&& _scrollOffsetX.Equals(other._scrollOffsetX)
			&& _scrollOffsetY.Equals(other._scrollOffsetY)
			&& ReferenceEquals(_documentVersion, other._documentVersion)
			&& _spanGeneration == other._spanGeneration;
	}
}
