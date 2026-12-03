using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.Editor.Diagnostics;

/// <summary>
/// Configures the shape of the diagnostic underlines that an editor draws: which shape each severity takes
/// and how a squiggle is laid out.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned. The defaults draw a squiggle for an error, a warning and an information,
/// and a straight line for a hint. The squiggle has the period and the height of the one that Visual Studio Code draws,
/// for a pen 1 unit thick. The options leave the colors and the thickness to the pens of the renderer, so a theme stays
/// in the pens. Distances are in device-independent units.
/// </remarks>
public sealed record UnderlineGeometryOptions
{
	private double _squiggleAmplitude = 1.35;
	private double _squigglePeriod = 6.0;
	private double _squiggleInset = 0.7;
	private double _straightInset = 1.0;

	private Func<DiagnosticSeverity, UnderlineShapeKind> _shapeSelector = DefaultShapeOf;

	/// <summary>The options with every member at its default.</summary>
	public static UnderlineGeometryOptions Default { get; } = new();

	/// <summary>The distance from the baseline of a squiggle to its crests and its troughs; defaults to 1.35.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not finite and positive.</exception>
	/// <remarks>
	/// A rectangle too short for the wave shrinks it to fit. The steeper the wave, which a larger amplitude
	/// or a shorter period makes, the longer the miter tip that a pen with a miter join draws at each crest and trough.
	/// </remarks>
	public double SquiggleAmplitude
	{
		get => _squiggleAmplitude;
		init => _squiggleAmplitude = NumericValidation.ValidateFinitePositive(value, nameof(SquiggleAmplitude));
	}

	/// <summary>The horizontal length of one full wave of a squiggle, from crest to crest; defaults to 6.</summary>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The assigned value is not finite or is less than <see cref="MinSquigglePeriod"/>.
	/// </exception>
	/// <remarks>
	/// The renderer adds a point for each half period of an underline's width, so a period near zero would build
	/// a figure of millions of points.
	/// </remarks>
	public double SquigglePeriod
	{
		get => _squigglePeriod;
		init =>
			_squigglePeriod =
				double.IsFinite(value) && value >= MinSquigglePeriod
					? value
					: throw new ArgumentOutOfRangeException(
						nameof(SquigglePeriod),
						value,
						$"The squiggle period must be finite and at least {MinSquigglePeriod}."
					);
	}

	/// <summary>The shortest squiggle period the options accept, in device-independent units.</summary>
	public static double MinSquigglePeriod => 1.0;

	/// <summary>
	/// The distance the lowest point of a squiggle keeps above the bottom of the line box; defaults to 0.7.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not finite and non-negative.</exception>
	/// <remarks>
	/// The inset keeps the stroke from bleeding into the leading of the next line, so it covers half the thickness
	/// of the pen and the miter tip of a trough; the default fits a pen 1 unit thick.
	/// </remarks>
	public double SquiggleInset
	{
		get => _squiggleInset;
		init => _squiggleInset = NumericValidation.ValidateFiniteNonNegative(value, nameof(SquiggleInset));
	}

	/// <summary>The distance a straight underline keeps above the bottom of the line box; defaults to 1.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not finite and non-negative.</exception>
	public double StraightInset
	{
		get => _straightInset;
		init => _straightInset = NumericValidation.ValidateFiniteNonNegative(value, nameof(StraightInset));
	}

	/// <summary>
	/// Chooses the shape of the underline of each severity; defaults to <see cref="DefaultShapeOf"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned delegate is <see langword="null"/>.</exception>
	/// <remarks>
	/// The renderer asks once per severity each time it builds the geometry, on the thread of the view.
	/// A kind that is not defined draws as a squiggle. Record equality compares the delegate by reference.
	/// </remarks>
	public Func<DiagnosticSeverity, UnderlineShapeKind> ShapeSelector
	{
		get => _shapeSelector;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_shapeSelector = value;
		}
	}

	/// <summary>
	/// Returns the shape that the defaults give a severity: a straight line for a hint and a squiggle
	/// for every other severity.
	/// </summary>
	/// <param name="severity">The severity of the diagnostic.</param>
	/// <returns>The shape of the underline.</returns>
	public static UnderlineShapeKind DefaultShapeOf(DiagnosticSeverity severity) =>
		severity == DiagnosticSeverity.Hint ? UnderlineShapeKind.Straight : UnderlineShapeKind.Squiggle;
}
