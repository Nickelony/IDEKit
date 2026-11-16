using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Automation;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.LineStatus;

#else
using System.Windows.Automation;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.LineStatus;

#endif // AVALONIA

public sealed partial class ChangeMarkerMargin
{
	// The 4-DIP bar width that suits a diff gutter instead of the 16-DIP reserved width of the base class.
	private const double BarWidth = 4.0;

	private static readonly Brush s_fallbackMarkerBrush = new ArgbColor(A: 0xFF, R: 0x1E, G: 0x90, B: 0xFF).ToBrush();

	private readonly ILineStatusSource _markerSource;

	// The brush of the key, which an unset MarkerBrush coerces to.
	private readonly ThemeResourceSource<Brush> _themedMarkerBrush;

	/// <include file="../../docs/ChangeMarkerMargin.xml" path="doc/members/member[@name='ChangeMarkerMargin']/*"/>
	public ChangeMarkerMargin(ILineStatusSource markerSource)
	{
		ArgumentNullException.ThrowIfNull(markerSource);

		AutomationProperties.SetName(this, "Changes");

		_markerSource = markerSource;

		_themedMarkerBrush = new ThemeResourceSource<Brush>(this, EditorResourceKeys.ChangeMarkerMarginMarkerBrush, s_fallbackMarkerBrush);
		_themedMarkerBrush.Changed += (_, _) => CoerceValue(MarkerBrushProperty);

		CoerceValue(MarkerBrushProperty);

		FollowSourceNotifications(markerSource);
	}

	/// <summary>Resolves the brush of the key, which an unset <c>MarkerBrush</c> coerces to.</summary>
	private Brush GetThemedMarkerBrush() => _themedMarkerBrush.Value;

	/// <inheritdoc/>
	protected override IReadOnlyList<int> GetMarkedLineNumbers() => _markerSource.GetMarkedLineNumbers();
}
