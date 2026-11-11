#if AVALONIAMESSAGEBOX
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Brush = Avalonia.Media.IBrush;
using IconImage = Avalonia.Media.IImage;
#else
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using IconImage = System.Windows.Media.ImageSource;
#endif // AVALONIAMESSAGEBOX

#if AVALONIAMESSAGEBOX

namespace Nickelony.Toolkit.MessageBox.Avalonia;

#else

namespace Nickelony.Toolkit.MessageBox.Wpf;

#endif // AVALONIAMESSAGEBOX

/// <summary>Carries every choice about the look and the behavior of a message box beyond its message, buttons and icon.</summary>
/// <remarks>
/// <para>
/// Start from <see cref="Default"/> or from <see cref="MessageBoxWindow.DefaultOptions"/> and override only the options needed
/// with a <c>with</c> expression. Each option validates itself when assigned, so a bad value fails at the object initializer.
/// </para>
/// <para>
/// A brush, a geometry or an image is shared by every window that reads the record, so it is not mutated after the record is built.
/// </para>
/// </remarks>
public sealed record MessageBoxWindowOptions
{
	private const string QuestionPathData =
		"M24 4C35.0457 4 44 12.9543 44 24C44 35.0457 35.0457 44 24 44C12.9543 44 4 35.0457 4 24C4 12.9543 12.9543 4 24 4ZM24 6.5C14.335 6.5 6.5 14.335 6.5 24C6.5 33.665 14.335 41.5 24 41.5C33.665 41.5 41.5 33.665 41.5 24C41.5 14.335 33.665 6.5 24 6.5ZM24.25 32C25.0784 32 25.75 32.6716 25.75 33.5C25.75 34.3284 25.0784 35 24.25 35C23.4216 35 22.75 34.3284 22.75 33.5C22.75 32.6716 23.4216 32 24.25 32ZM24.25 13C27.6147 13 30.5 15.8821 30.5 19.2488C30.502 21.3691 29.7314 22.7192 27.8216 24.7772L26.8066 25.8638C25.7842 27.0028 25.3794 27.7252 25.3409 28.5793L25.3379 28.7411L25.3323 28.8689L25.3143 28.9932C25.2018 29.5636 24.7009 29.9957 24.0968 30.0001C23.4065 30.0049 22.8428 29.4493 22.8379 28.7589C22.8251 26.9703 23.5147 25.7467 25.1461 23.9739L26.1734 22.8762C27.5312 21.3837 28.0012 20.503 28 19.25C28 17.2634 26.2346 15.5 24.25 15.5C22.3307 15.5 20.6142 17.1536 20.5055 19.0587L20.4935 19.3778C20.4295 20.0081 19.8972 20.5 19.25 20.5C18.5596 20.5 18 19.9404 18 19.25C18 15.8846 20.8864 13 24.25 13Z";

	private const string ErrorPathData =
		"M12,2 C17.523,2 22,6.478 22,12 C22,17.522 17.523,22 12,22 C6.477,22 2,17.522 2,12 C2,6.478 6.477,2 12,2 Z M12,3.667 C7.405,3.667 3.667,7.405 3.667,12 C3.667,16.595 7.405,20.333 12,20.333 C16.595,20.333 20.333,16.595 20.333,12 C20.333,7.405 16.595,3.667 12,3.667 Z M11.9986626,14.5022358 C12.5502088,14.5022358 12.9973253,14.9493523 12.9973253,15.5008984 C12.9973253,16.0524446 12.5502088,16.4995611 11.9986626,16.4995611 C11.4471165,16.4995611 11,16.0524446 11,15.5008984 C11,14.9493523 11.4471165,14.5022358 11.9986626,14.5022358 Z M11.9944624,7 C12.3741581,6.99969679 12.6881788,7.28159963 12.7381342,7.64763535 L12.745062,7.7494004 L12.7486629,12.2509944 C12.7489937,12.6652079 12.4134759,13.0012627 11.9992625,13.0015945 C11.6195668,13.0018977 11.3055461,12.7199949 11.2555909,12.3539592 L11.2486629,12.2521941 L11.245062,7.7506001 C11.2447312,7.33638667 11.580249,7.00033178 11.9944624,7 Z";

	private const string WarningPathData =
		"M10.9093922,2.78216375 C11.9491636,2.20625071 13.2471955,2.54089334 13.8850247,3.52240345 L13.9678229,3.66023048 L21.7267791,17.6684928 C21.9115773,18.0021332 22.0085303,18.3772743 22.0085303,18.7586748 C22.0085303,19.9495388 21.0833687,20.9243197 19.9125791,21.003484 L19.7585303,21.0086748 L4.24277801,21.0086748 C3.86146742,21.0086748 3.48641186,20.9117674 3.15282824,20.7270522 C2.11298886,20.1512618 1.7079483,18.8734454 2.20150311,17.8120352 L2.27440063,17.668725 L10.0311968,3.66046274 C10.2357246,3.291099 10.5400526,2.98673515 10.9093922,2.78216375 Z M20.4146132,18.3952808 L12.6556571,4.3870185 C12.4549601,4.02467391 11.9985248,3.89363262 11.6361802,4.09432959 C11.5438453,4.14547244 11.4637001,4.21532637 11.4006367,4.29899869 L11.3434484,4.38709592 L3.58665221,18.3953582 C3.385998,18.7577265 3.51709315,19.2141464 3.87946142,19.4148006 C3.96285732,19.4609794 4.05402922,19.4906942 4.14802472,19.5026655 L4.24277801,19.5086748 L19.7585303,19.5086748 C20.1727439,19.5086748 20.5085303,19.1728883 20.5085303,18.7586748 C20.5085303,18.6633247 20.4903516,18.5691482 20.455275,18.4811011 L20.4146132,18.3952808 L12.6556571,4.3870185 L20.4146132,18.3952808 Z M12.0004478,16.0017852 C12.5519939,16.0017852 12.9991104,16.4489016 12.9991104,17.0004478 C12.9991104,17.5519939 12.5519939,17.9991104 12.0004478,17.9991104 C11.4489016,17.9991104 11.0017852,17.5519939 11.0017852,17.0004478 C11.0017852,16.4489016 11.4489016,16.0017852 12.0004478,16.0017852 Z M11.9962476,8.49954934 C12.3759432,8.49924613 12.689964,8.78114897 12.7399193,9.14718469 L12.7468472,9.24894974 L12.750448,13.7505438 C12.7507788,14.1647572 12.4152611,14.5008121 12.0010476,14.5011439 C11.621352,14.5014471 11.3073312,14.2195442 11.257376,13.8535085 L11.250448,13.7517435 L11.2468472,9.25014944 C11.2465164,8.83593601 11.5820341,8.49988112 11.9962476,8.49954934 Z";

	private const string InformationPathData =
		"M14,2 C20.6274,2 26,7.37258 26,14 C26,20.6274 20.6274,26 14,26 C7.37258,26 2,20.6274 2,14 C2,7.37258 7.37258,2 14,2 Z M14,3.5 C8.20101,3.5 3.5,8.20101 3.5,14 C3.5,19.799 8.20101,24.5 14,24.5 C19.799,24.5 24.5,19.799 24.5,14 C24.5,8.20101 19.799,3.5 14,3.5 Z M14,11 C14.3796833,11 14.6934889,11.2821653 14.7431531,11.6482323 L14.75,11.75 L14.75,19.25 C14.75,19.6642 14.4142,20 14,20 C13.6203167,20 13.3065111,19.7178347 13.2568469,19.3517677 L13.25,19.25 L13.25,11.75 C13.25,11.3358 13.5858,11 14,11 Z M14,7 C14.5523,7 15,7.44772 15,8 C15,8.55228 14.5523,9 14,9 C13.4477,9 13,8.55228 13,8 C13,7.44772 13.4477,7 14,7 Z";

#if AVALONIAMESSAGEBOX
	private const double DefaultWindowPadding = 20;
	private const double DefaultMinButtonWidth = 100;
	private const double DefaultMinButtonHeight = 0;
	private const double DefaultIconToMessageSpacing = 16;
	private const double DefaultButtonSpacing = 8;

	private const bool DefaultShowTitleBarIcon = true;
#else
	private const double DefaultWindowPadding = 0;
	private const double DefaultMinButtonWidth = 75;
	private const double DefaultMinButtonHeight = 23;
	private const double DefaultIconToMessageSpacing = 12;
	private const double DefaultButtonSpacing = 6;

	private const bool DefaultShowTitleBarIcon = false;
#endif // AVALONIAMESSAGEBOX

	private static readonly Geometry s_questionPathGeometry = ParseGeometry(QuestionPathData);
	private static readonly Geometry s_errorPathGeometry = ParseGeometry(ErrorPathData);
	private static readonly Geometry s_warningPathGeometry = ParseGeometry(WarningPathData);
	private static readonly Geometry s_informationPathGeometry = ParseGeometry(InformationPathData);

	private static readonly Brush s_questionPathBrush = CreateBrush(64, 128, 255);
	private static readonly Brush s_errorPathBrush = CreateBrush(255, 64, 64);
	private static readonly Brush s_warningPathBrush = CreateBrush(255, 128, 64);
	private static readonly Brush s_informationPathBrush = CreateBrush(64, 128, 255);

	private MessageBoxLabels _labels = MessageBoxLabels.Default;

	private Geometry _questionPathIconGeometry = s_questionPathGeometry;
	private Geometry _errorPathIconGeometry = s_errorPathGeometry;
	private Geometry _warningPathIconGeometry = s_warningPathGeometry;
	private Geometry _informationPathIconGeometry = s_informationPathGeometry;

	private Brush _questionPathIconBrush = s_questionPathBrush;
	private Brush _errorPathIconBrush = s_errorPathBrush;
	private Brush _warningPathIconBrush = s_warningPathBrush;
	private Brush _informationPathIconBrush = s_informationPathBrush;

	private Thickness _windowPadding = new(DefaultWindowPadding);

	private double _maxIconWidth = 32;
	private double _maxIconHeight = 32;
	private double _minButtonWidth = DefaultMinButtonWidth;
	private double _minButtonHeight = DefaultMinButtonHeight;
	private double _maxTextWidth = 560;

	private double _iconToMessageSpacing = DefaultIconToMessageSpacing;
	private double _buttonSpacing = DefaultButtonSpacing;

	private Orientation _dialogContentOrientation = Orientation.Vertical;
	private Orientation _messagePanelOrientation = Orientation.Horizontal;
	private Orientation _buttonsPanelOrientation = Orientation.Horizontal;

	private HorizontalAlignment _horizontalMessagePanelAlignment = HorizontalAlignment.Center;
	private VerticalAlignment _verticalMessagePanelAlignment = VerticalAlignment.Center;
	private HorizontalAlignment _horizontalButtonsPanelAlignment = HorizontalAlignment.Right;
	private VerticalAlignment _verticalButtonsPanelAlignment = VerticalAlignment.Center;
	private HorizontalAlignment _horizontalIconAlignment = HorizontalAlignment.Center;
	private VerticalAlignment _verticalIconAlignment = VerticalAlignment.Center;
	private HorizontalAlignment _horizontalMessageAlignment = HorizontalAlignment.Center;
	private VerticalAlignment _verticalMessageAlignment = VerticalAlignment.Center;

	private WindowStartupLocation _windowStartupLocation = WindowStartupLocation.CenterOwner;

#if AVALONIAMESSAGEBOX
	private double _messagePanelToButtonsPanelSpacing = 20;
	private HorizontalAlignment _horizontalButtonContentAlignment = HorizontalAlignment.Center;
	private VerticalAlignment _verticalButtonContentAlignment = VerticalAlignment.Center;
#else
	private Thickness _messagePanelPadding = new(20);
	private Thickness _buttonsPanelPadding = new(12);

	private Brush _buttonsPanelBackground = SystemColors.ControlBrush;
#endif // AVALONIAMESSAGEBOX

	/// <summary>The options with the default of every option.</summary>
	public static MessageBoxWindowOptions Default { get; } = new();

	/// <summary>The texts of the preset buttons; defaults to <see cref="MessageBoxLabels.Default"/>.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public MessageBoxLabels Labels
	{
		get => _labels;
		init => _labels = value ?? throw new ArgumentNullException(nameof(Labels));
	}

	/// <summary>The style key that the preset button answering Enter takes, so it can stand out; defaults to <see langword="null"/>.</summary>
	/// <remarks>
	/// The key is looked up like the style key of a button of the host's own, which <see cref="MessageBoxButton{TOutcome}.StyleKey"/> describes.
	/// </remarks>
	public string? DefaultButtonStyleKey { get; init; }

	/// <summary>The geometry of the path icon of a question box; defaults to the Fluent question glyph.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Geometry QuestionPathIconGeometry
	{
		get => _questionPathIconGeometry;
		init => _questionPathIconGeometry = value ?? throw new ArgumentNullException(nameof(QuestionPathIconGeometry));
	}

	/// <summary>The geometry of the path icon of an error box; defaults to the Fluent error glyph.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Geometry ErrorPathIconGeometry
	{
		get => _errorPathIconGeometry;
		init => _errorPathIconGeometry = value ?? throw new ArgumentNullException(nameof(ErrorPathIconGeometry));
	}

	/// <summary>The geometry of the path icon of a warning box; defaults to the Fluent warning glyph.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Geometry WarningPathIconGeometry
	{
		get => _warningPathIconGeometry;
		init => _warningPathIconGeometry = value ?? throw new ArgumentNullException(nameof(WarningPathIconGeometry));
	}

	/// <summary>The geometry of the path icon of an information box; defaults to the Fluent information glyph.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Geometry InformationPathIconGeometry
	{
		get => _informationPathIconGeometry;
		init => _informationPathIconGeometry = value ?? throw new ArgumentNullException(nameof(InformationPathIconGeometry));
	}

	/// <summary>The brush that fills the path icon of a question box; defaults to a blue.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Brush QuestionPathIconBrush
	{
		get => _questionPathIconBrush;
		init => _questionPathIconBrush = value ?? throw new ArgumentNullException(nameof(QuestionPathIconBrush));
	}

	/// <summary>The brush that fills the path icon of an error box; defaults to a red.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Brush ErrorPathIconBrush
	{
		get => _errorPathIconBrush;
		init => _errorPathIconBrush = value ?? throw new ArgumentNullException(nameof(ErrorPathIconBrush));
	}

	/// <summary>The brush that fills the path icon of a warning box; defaults to an orange.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Brush WarningPathIconBrush
	{
		get => _warningPathIconBrush;
		init => _warningPathIconBrush = value ?? throw new ArgumentNullException(nameof(WarningPathIconBrush));
	}

	/// <summary>The brush that fills the path icon of an information box; defaults to a blue.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Brush InformationPathIconBrush
	{
		get => _informationPathIconBrush;
		init => _informationPathIconBrush = value ?? throw new ArgumentNullException(nameof(InformationPathIconBrush));
	}

	/// <summary>An image shown beside the message in place of any icon, even for a box without an icon; defaults to <see langword="null"/>.</summary>
	/// <remarks>
	/// The image takes the size of the icon area, and the box plays the sound of no icon.
	/// </remarks>
	public IconImage? CustomIcon { get; init; }

	/// <summary>The image shown instead of the icon of a question box; defaults to <see langword="null"/>, which keeps the icon.</summary>
	public IconImage? QuestionIconOverride { get; init; }

	/// <summary>The image shown instead of the icon of an error box; defaults to <see langword="null"/>, which keeps the icon.</summary>
	public IconImage? ErrorIconOverride { get; init; }

	/// <summary>The image shown instead of the icon of a warning box; defaults to <see langword="null"/>, which keeps the icon.</summary>
	public IconImage? WarningIconOverride { get; init; }

	/// <summary>The image shown instead of the icon of an information box; defaults to <see langword="null"/>, which keeps the icon.</summary>
	public IconImage? InformationIconOverride { get; init; }

	/// <summary>The width of the icon area, and the size the system icon is loaded at; defaults to <c>32</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MaxIconWidth
	{
		get => _maxIconWidth;
		init => _maxIconWidth = FiniteNonNegative(value, nameof(MaxIconWidth));
	}

	/// <summary>The height of the icon area, and the size the system icon is loaded at; defaults to <c>32</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MaxIconHeight
	{
		get => _maxIconHeight;
		init => _maxIconHeight = FiniteNonNegative(value, nameof(MaxIconHeight));
	}

#if AVALONIAMESSAGEBOX
	/// <summary>The least width of a button; defaults to <c>100</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#else
	/// <summary>The least width of a button; defaults to <c>75</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#endif // AVALONIAMESSAGEBOX
	public double MinButtonWidth
	{
		get => _minButtonWidth;
		init => _minButtonWidth = FiniteNonNegative(value, nameof(MinButtonWidth));
	}

#if AVALONIAMESSAGEBOX
	/// <summary>The least height of a button; defaults to <c>0</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#else
	/// <summary>The least height of a button; defaults to <c>23</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#endif // AVALONIAMESSAGEBOX
	public double MinButtonHeight
	{
		get => _minButtonHeight;
		init => _minButtonHeight = FiniteNonNegative(value, nameof(MinButtonHeight));
	}

	/// <summary>The width at which a text message wraps; defaults to <c>560</c>, and a message that is no text ignores it.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is zero, negative or not a number.</exception>
	public double MaxTextWidth
	{
		get => _maxTextWidth;
		init =>
			_maxTextWidth =
				value > 0 ? value : throw new ArgumentOutOfRangeException(nameof(MaxTextWidth), value, "The value must be greater than zero.");
	}

#if AVALONIAMESSAGEBOX
	/// <summary>The space between the icon and the message; defaults to <c>16</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#else
	/// <summary>The space between the icon and the message; defaults to <c>12</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#endif // AVALONIAMESSAGEBOX
	public double IconToMessageSpacing
	{
		get => _iconToMessageSpacing;
		init => _iconToMessageSpacing = FiniteNonNegative(value, nameof(IconToMessageSpacing));
	}

#if AVALONIAMESSAGEBOX
	/// <summary>The space between two buttons; defaults to <c>8</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#else
	/// <summary>The space between two buttons; defaults to <c>6</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
#endif // AVALONIAMESSAGEBOX
	public double ButtonSpacing
	{
		get => _buttonSpacing;
		init => _buttonSpacing = FiniteNonNegative(value, nameof(ButtonSpacing));
	}

#if AVALONIAMESSAGEBOX
	/// <summary>The padding of the window; defaults to <c>20</c> on every side.</summary>
	/// <exception cref="ArgumentOutOfRangeException">A side of the assigned value is negative or not finite.</exception>
#else
	/// <summary>The padding of the window; defaults to <c>0</c> on every side.</summary>
	/// <exception cref="ArgumentOutOfRangeException">A side of the assigned value is negative or not finite.</exception>
#endif // AVALONIAMESSAGEBOX
	public Thickness WindowPadding
	{
		get => _windowPadding;
		init => _windowPadding = NonNegativeThickness(value, nameof(WindowPadding));
	}

	/// <summary>The orientation of the message panel and the buttons; defaults to vertical, which puts the buttons below.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined orientation.</exception>
	public Orientation DialogContentOrientation
	{
		get => _dialogContentOrientation;
		init => _dialogContentOrientation = Defined(value, nameof(DialogContentOrientation));
	}

	/// <summary>The orientation of the icon and the message; defaults to horizontal, which puts the icon beside the message.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined orientation.</exception>
	public Orientation MessagePanelOrientation
	{
		get => _messagePanelOrientation;
		init => _messagePanelOrientation = Defined(value, nameof(MessagePanelOrientation));
	}

	/// <summary>The orientation of the buttons; defaults to horizontal.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined orientation.</exception>
	public Orientation ButtonsPanelOrientation
	{
		get => _buttonsPanelOrientation;
		init => _buttonsPanelOrientation = Defined(value, nameof(ButtonsPanelOrientation));
	}

	/// <summary>The horizontal alignment of the icon and the message together; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalMessagePanelAlignment
	{
		get => _horizontalMessagePanelAlignment;
		init => _horizontalMessagePanelAlignment = Defined(value, nameof(HorizontalMessagePanelAlignment));
	}

	/// <summary>The vertical alignment of the icon and the message together; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalMessagePanelAlignment
	{
		get => _verticalMessagePanelAlignment;
		init => _verticalMessagePanelAlignment = Defined(value, nameof(VerticalMessagePanelAlignment));
	}

	/// <summary>The horizontal alignment of the buttons; defaults to right.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalButtonsPanelAlignment
	{
		get => _horizontalButtonsPanelAlignment;
		init => _horizontalButtonsPanelAlignment = Defined(value, nameof(HorizontalButtonsPanelAlignment));
	}

	/// <summary>The vertical alignment of the buttons; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalButtonsPanelAlignment
	{
		get => _verticalButtonsPanelAlignment;
		init => _verticalButtonsPanelAlignment = Defined(value, nameof(VerticalButtonsPanelAlignment));
	}

	/// <summary>The horizontal alignment of the icon in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalIconAlignment
	{
		get => _horizontalIconAlignment;
		init => _horizontalIconAlignment = Defined(value, nameof(HorizontalIconAlignment));
	}

	/// <summary>The vertical alignment of the icon in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalIconAlignment
	{
		get => _verticalIconAlignment;
		init => _verticalIconAlignment = Defined(value, nameof(VerticalIconAlignment));
	}

	/// <summary>The horizontal alignment of the message in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalMessageAlignment
	{
		get => _horizontalMessageAlignment;
		init => _horizontalMessageAlignment = Defined(value, nameof(HorizontalMessageAlignment));
	}

	/// <summary>The vertical alignment of the message in the message panel; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalMessageAlignment
	{
		get => _verticalMessageAlignment;
		init => _verticalMessageAlignment = Defined(value, nameof(VerticalMessageAlignment));
	}

	/// <summary>Where the window opens; defaults to the center of its owner, and the center of the screen when it has none.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined location.</exception>
	public WindowStartupLocation WindowStartupLocation
	{
		get => _windowStartupLocation;
		init => _windowStartupLocation = Defined(value, nameof(WindowStartupLocation));
	}

	/// <summary>Whether the window has a taskbar button; defaults to <see langword="false"/>.</summary>
	public bool ShowInTaskbar { get; init; }

	/// <summary>Whether the window stays above the other windows; defaults to <see langword="false"/>.</summary>
	public bool Topmost { get; init; }

#if AVALONIAMESSAGEBOX
	/// <summary>Whether the title bar shows the icon of the owner; defaults to <see langword="true"/>.</summary>
#else
	/// <summary>Whether the title bar shows the icon of the owner; defaults to <see langword="false"/>.</summary>
#endif // AVALONIAMESSAGEBOX
	public bool ShowTitleBarIcon { get; init; } = DefaultShowTitleBarIcon;

	/// <summary>
	/// The key of a style for the window in place of the style of <see cref="MessageBoxWindow.WindowStyleKey"/>; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A WPF window looks the key up as a resource instead of the one of <see cref="MessageBoxWindow.WindowStyleKey"/>. An Avalonia window adds
	/// each space-separated name as a style class beside the class of <see cref="MessageBoxWindow.WindowStyleKey"/>.
	/// </remarks>
	public string? WindowStyleOverrideKey { get; init; }

	/// <summary>
	/// The key of a style for every button in place of the style of <see cref="MessageBoxWindow.ButtonStyleKey"/>;
	/// defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A WPF window looks the key up as a resource and keeps the themed style when no resource has it. An Avalonia window adds each space-separated
	/// name as a style class beside the class of <see cref="MessageBoxWindow.ButtonStyleKey"/>. The style key of a button takes precedence
	/// for that button.
	/// </remarks>
	public string? ButtonStyleOverrideKey { get; init; }

#if AVALONIAMESSAGEBOX
	/// <summary>The space between the message panel and the buttons; defaults to <c>20</c>.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MessagePanelToButtonsPanelSpacing
	{
		get => _messagePanelToButtonsPanelSpacing;
		init => _messagePanelToButtonsPanelSpacing = FiniteNonNegative(value, nameof(MessagePanelToButtonsPanelSpacing));
	}

	/// <summary>The horizontal alignment of the content of a button; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public HorizontalAlignment HorizontalButtonContentAlignment
	{
		get => _horizontalButtonContentAlignment;
		init => _horizontalButtonContentAlignment = Defined(value, nameof(HorizontalButtonContentAlignment));
	}

	/// <summary>The vertical alignment of the content of a button; defaults to center.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not a defined alignment.</exception>
	public VerticalAlignment VerticalButtonContentAlignment
	{
		get => _verticalButtonContentAlignment;
		init => _verticalButtonContentAlignment = Defined(value, nameof(VerticalButtonContentAlignment));
	}
#else
	/// <summary>Whether the icon is the path icon instead of the system icon or an override; defaults to <see langword="false"/>.</summary>
	public bool UsePathIcons { get; init; }

	/// <summary>
	/// The handle of a native window, such as a WinForms form, that owns the box when the call names no WPF owner; defaults to <c>0</c>,
	/// which names none.
	/// </summary>
	/// <remarks>
	/// A WPF owner wins over the handle, and a handle skips the search for the active window. The window opens centered on the handle's
	/// window under <see cref="WindowStartupLocation.CenterOwner"/>. A handle that is no window is ignored, so the box opens unowned.
	/// </remarks>
	public nint OwnerHandle { get; init; }

	/// <summary>Whether the window plays the sound of its icon when it opens; defaults to <see langword="true"/>.</summary>
	public bool PlaysSound { get; init; } = true;

	/// <summary>
	/// A sound that plays in place of the sound of the icon; defaults to <see langword="null"/>, which keeps the sound of the icon.
	/// </summary>
	/// <remarks>
	/// The sound plays only while <see cref="PlaysSound"/> is <see langword="true"/>, and it plays for a box without an icon too.
	/// </remarks>
	public SystemSound? SoundOverride { get; init; }

	/// <summary>The space around the icon and the message together; defaults to <c>20</c> on every side.</summary>
	/// <exception cref="ArgumentOutOfRangeException">A side of the assigned value is negative or not finite.</exception>
	public Thickness MessagePanelPadding
	{
		get => _messagePanelPadding;
		init => _messagePanelPadding = NonNegativeThickness(value, nameof(MessagePanelPadding));
	}

	/// <summary>The space around the buttons; defaults to <c>12</c> on every side.</summary>
	/// <exception cref="ArgumentOutOfRangeException">A side of the assigned value is negative or not finite.</exception>
	public Thickness ButtonsPanelPadding
	{
		get => _buttonsPanelPadding;
		init => _buttonsPanelPadding = NonNegativeThickness(value, nameof(ButtonsPanelPadding));
	}

	/// <summary>The background of the bar behind the buttons; defaults to the control color of the system.</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public Brush ButtonsPanelBackground
	{
		get => _buttonsPanelBackground;
		init => _buttonsPanelBackground = value ?? throw new ArgumentNullException(nameof(ButtonsPanelBackground));
	}
#endif // AVALONIAMESSAGEBOX

	private static Geometry ParseGeometry(string data)
	{
		Geometry geometry = Geometry.Parse(data);

#if !AVALONIAMESSAGEBOX
		geometry.Freeze();
#endif // AVALONIAMESSAGEBOX

		return geometry;
	}

#if AVALONIAMESSAGEBOX
	private static ImmutableSolidColorBrush CreateBrush(byte red, byte green, byte blue) => new(Color.FromRgb(red, green, blue));
#else
	private static SolidColorBrush CreateBrush(byte red, byte green, byte blue)
	{
		var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));

		brush.Freeze();

		return brush;
	}
#endif // AVALONIAMESSAGEBOX

	private static bool IsFiniteNonNegative(double value) => double.IsFinite(value) && value >= 0.0;

	private static double FiniteNonNegative(double value, string name) =>
		IsFiniteNonNegative(value) ? value : throw new ArgumentOutOfRangeException(name, value, "The value must be finite and non-negative.");

	private static Thickness NonNegativeThickness(Thickness value, string name)
	{
		bool isValid =
			IsFiniteNonNegative(value.Left)
			&& IsFiniteNonNegative(value.Top)
			&& IsFiniteNonNegative(value.Right)
			&& IsFiniteNonNegative(value.Bottom);

		return isValid
			? value
			: throw new ArgumentOutOfRangeException(name, value, "Every side of the thickness must be finite and non-negative.");
	}

	private static TEnum Defined<TEnum>(TEnum value, string name)
		where TEnum : struct, Enum
	{
		return Enum.IsDefined(value)
			? value
			: throw new ArgumentOutOfRangeException(name, value, "The value is not a defined member of its enum.");
	}
}
