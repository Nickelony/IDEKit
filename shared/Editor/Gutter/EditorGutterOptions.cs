#if AVALONIA

namespace Nickelony.CodeKit.Editor.Avalonia.Gutter;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Gutter;

#endif

/// <summary>Sets the spacing that <see cref="EditorGutter.Apply"/> gives the gutter of an editor.</summary>
/// <remarks>
/// Every value is a length in device-independent units.
/// </remarks>
public sealed record EditorGutterOptions
{
	private double _lineNumberLeftPadding = 10.0;
	private double _lineNumberRightPadding = 6.0;
	private double _textPadding = 8.0;
	private string _lineNumbersAutomationName = "Line numbers";

	/// <summary>The options that every member left at its default.</summary>
	public static EditorGutterOptions Default { get; } = new();

	/// <summary>The space left of the line numbers; defaults to 10.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is negative or is not a finite number.
	/// </exception>
	public double LineNumberLeftPadding
	{
		get => _lineNumberLeftPadding;
		init => _lineNumberLeftPadding = Validate(value, nameof(LineNumberLeftPadding));
	}

	/// <summary>The space between the line numbers and the margin that follows them; defaults to 6.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is negative or is not a finite number.
	/// </exception>
	public double LineNumberRightPadding
	{
		get => _lineNumberRightPadding;
		init => _lineNumberRightPadding = Validate(value, nameof(LineNumberRightPadding));
	}

	/// <summary>
	/// The space between the last margin of the gutter and the text; defaults to 8, and <c>0</c> adds none.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is negative or is not a finite number.
	/// </exception>
	public double TextPadding
	{
		get => _textPadding;
		init => _textPadding = Validate(value, nameof(TextPadding));
	}

	/// <summary>
	/// The name that assistive technology reads for the line numbers; defaults to <c>Line numbers</c>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The gutter builds the line number margin itself, so a host that translates the editor names it here.
	/// </remarks>
	public string LineNumbersAutomationName
	{
		get => _lineNumbersAutomationName;
		init => _lineNumbersAutomationName = value ?? throw new ArgumentNullException(nameof(LineNumbersAutomationName));
	}

	/// <summary>
	/// Whether the dotted line that the engine draws right of the line numbers stays;
	/// defaults to <see langword="false"/>.
	/// </summary>
	public bool KeepSeparator { get; init; }

	private static double Validate(double value, string name)
	{
		if (!double.IsFinite(value) || value < 0.0)
			throw new ArgumentOutOfRangeException(name, value, "A padding is a finite length that is not negative.");

		return value;
	}
}
