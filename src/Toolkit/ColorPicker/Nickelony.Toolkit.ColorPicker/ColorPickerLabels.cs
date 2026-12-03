namespace Nickelony.Toolkit.ColorPicker;

/// <summary>The texts of the default template of a color picker, which a host replaces to translate them.</summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the texts needed with a <c>with</c> expression;
/// each text validates itself when assigned. A host template that names no label shows none of them.
/// </remarks>
public sealed record ColorPickerLabels
{
	private string _hex = "Hex";
	private string _red = "R";
	private string _green = "G";
	private string _blue = "B";
	private string _alpha = "A";
	private string _redName = "Red";
	private string _greenName = "Green";
	private string _blueName = "Blue";
	private string _alphaName = "Alpha";
	private string _hueName = "Hue";
	private string _intensity = "Intensity";
	private string _squareName = "Saturation and value";
	private string _recentColors = "Recent";
	private string _swatchGridName = "Color swatches";
	private string _emptySwatchName = "Empty";
	private string _colorButtonName = "Color";
	private string _details = "Details";
	private string _accept = "OK";
	private string _cancel = "Cancel";

	/// <summary>The English texts.</summary>
	public static ColorPickerLabels Default { get; } = new();

	/// <summary>The caption of the hex field; the default is "Hex".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Hex
	{
		get => _hex;
		init => _hex = value ?? throw new ArgumentNullException(nameof(Hex));
	}

	/// <summary>The caption of the field of the red channel; the default is "R".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Red
	{
		get => _red;
		init => _red = value ?? throw new ArgumentNullException(nameof(Red));
	}

	/// <summary>The caption of the field of the green channel; the default is "G".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Green
	{
		get => _green;
		init => _green = value ?? throw new ArgumentNullException(nameof(Green));
	}

	/// <summary>The caption of the field of the blue channel; the default is "B".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Blue
	{
		get => _blue;
		init => _blue = value ?? throw new ArgumentNullException(nameof(Blue));
	}

	/// <summary>The caption of the field of the alpha channel; the default is "A".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Alpha
	{
		get => _alpha;
		init => _alpha = value ?? throw new ArgumentNullException(nameof(Alpha));
	}

	/// <summary>
	/// The name of the red field for a screen reader, apart from its short caption; the default is "Red".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RedName
	{
		get => _redName;
		init => _redName = value ?? throw new ArgumentNullException(nameof(RedName));
	}

	/// <summary>
	/// The name of the green field for a screen reader, apart from its short caption; the default is "Green".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string GreenName
	{
		get => _greenName;
		init => _greenName = value ?? throw new ArgumentNullException(nameof(GreenName));
	}

	/// <summary>
	/// The name of the blue field for a screen reader, apart from its short caption; the default is "Blue".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string BlueName
	{
		get => _blueName;
		init => _blueName = value ?? throw new ArgumentNullException(nameof(BlueName));
	}

	/// <summary>
	/// The name of the alpha slider and the alpha field for a screen reader, apart from its short caption;
	/// the default is "Alpha".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string AlphaName
	{
		get => _alphaName;
		init => _alphaName = value ?? throw new ArgumentNullException(nameof(AlphaName));
	}

	/// <summary>The name of the hue slider for a screen reader; the default is "Hue".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string HueName
	{
		get => _hueName;
		init => _hueName = value ?? throw new ArgumentNullException(nameof(HueName));
	}

	/// <summary>
	/// The caption of the intensity, and the name of its slider and its field for a screen reader;
	/// the default is "Intensity".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Intensity
	{
		get => _intensity;
		init => _intensity = value ?? throw new ArgumentNullException(nameof(Intensity));
	}

	/// <summary>
	/// The name of the saturation and value square for a screen reader; the default is "Saturation and value".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SquareName
	{
		get => _squareName;
		init => _squareName = value ?? throw new ArgumentNullException(nameof(SquareName));
	}

	/// <summary>The caption above the swatches of the recent colors; the default is "Recent".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string RecentColors
	{
		get => _recentColors;
		init => _recentColors = value ?? throw new ArgumentNullException(nameof(RecentColors));
	}

	/// <summary>
	/// The name of a swatch grid for a screen reader when the host sets none through <c>AutomationProperties.Name</c>;
	/// the default is "Color swatches".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string SwatchGridName
	{
		get => _swatchGridName;
		init => _swatchGridName = value ?? throw new ArgumentNullException(nameof(SwatchGridName));
	}

	/// <summary>The name of a swatch whose slot holds no color for a screen reader; the default is "Empty".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string EmptySwatchName
	{
		get => _emptySwatchName;
		init => _emptySwatchName = value ?? throw new ArgumentNullException(nameof(EmptySwatchName));
	}

	/// <summary>
	/// The name of a color button for a screen reader when the host sets none through <c>AutomationProperties.Name</c>;
	/// the default is "Color".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string ColorButtonName
	{
		get => _colorButtonName;
		init => _colorButtonName = value ?? throw new ArgumentNullException(nameof(ColorButtonName));
	}

	/// <summary>
	/// The text of the toggle that expands the picker to the square, the sliders and the numeric fields;
	/// the default is "Details".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Details
	{
		get => _details;
		init => _details = value ?? throw new ArgumentNullException(nameof(Details));
	}

	/// <summary>The text of the button that commits the color; the default is "OK".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Accept
	{
		get => _accept;
		init => _accept = value ?? throw new ArgumentNullException(nameof(Accept));
	}

	/// <summary>The text of the button that restores the opening color; the default is "Cancel".</summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string Cancel
	{
		get => _cancel;
		init => _cancel = value ?? throw new ArgumentNullException(nameof(Cancel));
	}
}
