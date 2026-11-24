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
	private static readonly ImmutableSolidColorBrush s_fallbackIconBrush = ArgbColor.FromRgb(0xD4, 0x9A, 0x00).ToBrush();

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

	// A bulb with a screw base, filled in one brush (see CodeActionMarginIcon).
	private static StreamGeometry CreateIconGeometry() => StreamGeometry.Parse(CodeActionMarginIcon.PathData);
}
