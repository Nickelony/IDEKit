using Avalonia;
using Avalonia.Automation;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.LineStatus;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;

/// <include file="../../../../../shared/docs/CodeActionMargin.xml" path="doc/members/member[@name='CodeActionMargin.Class']/*"/>
public sealed class CodeActionMargin : LineStatusIconMarginBase
{
	private static readonly Geometry s_defaultIconGeometry = CreateIconGeometry();
	private static readonly ImmutableSolidColorBrush s_fallbackIconBrush = ArgbColor.FromRgb(0x77, 0x77, 0x77).ToBrush();

	static CodeActionMargin() => IconGeometryProperty.OverrideDefaultValue<CodeActionMargin>(s_defaultIconGeometry);

	private readonly ILineStatusSource _source;
	private readonly CodeActionPresenter _presenter;

	/// <include file="../../../../../shared/docs/CodeActionMargin.xml" path="doc/members/member[@name='OpensOnLeftClickProperty']/*"/>
	public static readonly StyledProperty<bool> OpensOnLeftClickProperty = AvaloniaProperty.Register<CodeActionMargin, bool>(
		nameof(OpensOnLeftClick),
		defaultValue: true
	);

	/// <include file="../../../../../shared/docs/CodeActionMargin.xml" path="doc/members/member[@name='OpensOnLeftClick']/*"/>
	public bool OpensOnLeftClick
	{
		get => GetValue(OpensOnLeftClickProperty);
		set => SetValue(OpensOnLeftClickProperty, value);
	}

	/// <include file="../../../../../shared/docs/CodeActionMargin.xml" path="doc/members/member[@name='IndicatorPressed']/*"/>
	public event EventHandler<IndicatorPressedEventArgs>? IndicatorPressed;

	internal CodeActionMargin(ILineStatusSource source, CodeActionPresenter presenter)
		: base(LanguageFeaturesResourceKeys.CodeActionMarginIconBrush, s_fallbackIconBrush)
	{
		AutomationProperties.SetName(this, "Code actions");

		_source = source;
		_presenter = presenter;

		FollowSourceNotifications(source);
	}

	/// <inheritdoc/>
	protected override IReadOnlyList<int> GetMarkedLineNumbers() => _source.GetMarkedLineNumbers();

	/// <inheritdoc/>
	protected override bool OnIconClicked(VisualLine visualLine, Point position)
	{
		int lineNumber = visualLine.FirstDocumentLine.LineNumber;

		if (!_source.GetMarkedLineNumbers().Contains(lineNumber))
			return false;

		// A margin that no text area hosts has no anchor and nothing to report.
		if (!_presenter.TryGetMarginAnchor(position, out Point anchor))
			return false;

		IndicatorPressed?.Invoke(this, new IndicatorPressedEventArgs(lineNumber, position, anchor));

		// The host owns the gesture when it disabled the default one; the press stays untouched.
		if (!OpensOnLeftClick)
			return false;

		return _presenter.TryOpenMenu(lineNumber, anchor);
	}

	private static StreamGeometry CreateIconGeometry()
	{
		var geometry = new StreamGeometry();

		using (StreamGeometryContext context = geometry.Open())
		{
			// The glass is a circle; the stem is a tapering trapezoid that overlaps the glass, so the
			// circle and stem read as one bulb silhouette.
			context.BeginFigure(new Point(5.5, 0.8), true);

			context.ArcTo(
				point: new Point(9.9, 5.2),
				size: new Size(4.4, 4.4),
				rotationAngle: 0.0,
				isLargeArc: false,
				sweepDirection: SweepDirection.Clockwise,
				isStroked: true
			);

			context.ArcTo(
				point: new Point(5.5, 9.6),
				size: new Size(4.4, 4.4),
				rotationAngle: 0.0,
				isLargeArc: false,
				sweepDirection: SweepDirection.Clockwise,
				isStroked: true
			);

			context.ArcTo(
				point: new Point(1.1, 5.2),
				size: new Size(4.4, 4.4),
				rotationAngle: 0.0,
				isLargeArc: false,
				sweepDirection: SweepDirection.Clockwise,
				isStroked: true
			);

			context.ArcTo(
				point: new Point(5.5, 0.8),
				size: new Size(4.4, 4.4),
				rotationAngle: 0.0,
				isLargeArc: false,
				sweepDirection: SweepDirection.Clockwise,
				isStroked: true
			);

			context.EndFigure(true);

			context.BeginFigure(new Point(4.4, 8.6), true);

			context.LineTo(new Point(6.6, 8.6), true);
			context.LineTo(new Point(6.0, 11.6), true);
			context.LineTo(new Point(5.0, 11.6), true);

			context.EndFigure(true);
		}

		return geometry;
	}
}
