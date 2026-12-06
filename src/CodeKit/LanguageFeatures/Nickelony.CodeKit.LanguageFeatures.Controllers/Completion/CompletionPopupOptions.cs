using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>
/// Stores the size limits and behavior options of the completion popup that a binding's
/// <c>CompletionPresenter</c> shows.
/// </summary>
/// <remarks>
/// <para>
/// The record holds plain numbers and flags only, so it names no toolkit
/// type and sits with the other neutral completion options, such as <see cref="CompletionControllerOptions"/>.
/// The binding's presenter measures the popup width from the items it shows, the item template,
/// the font and the popup chrome, and clamps the result to <see cref="MinWidth"/> and <see cref="MaxWidth"/>.
/// The height sizes to its content up to <see cref="MaxHeight"/>. A host can start from <see cref="Default"/>
/// and override only the options it needs with a <c>with</c> expression.
/// </para>
/// <para>
/// Every numeric option validates itself when it is assigned, so an invalid value is rejected at the offending
/// <c>with</c> expression or object initializer. The presenter checks only the relation between the widths
/// when it is constructed: a record whose <see cref="MaxWidth"/> is smaller than <see cref="MinWidth"/> is rejected,
/// because it could never honor its own floor. Setting both to one value pins the popup width.
/// </para>
/// </remarks>
public sealed record CompletionPopupOptions
{
	private const double DefaultMinWidth = 420.0;
	private const double DefaultMaxWidth = 920.0;
	private const double DefaultMaxHeight = 300.0;

	private readonly double _minWidth = DefaultMinWidth;
	private readonly double _maxWidth = DefaultMaxWidth;
	private readonly double _maxHeight = DefaultMaxHeight;

	/// <summary>The minimum width of the completion popup, including its chrome; defaults to 420.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	/// <remarks>
	/// A list whose items need less width than this value still gets a popup of this width. The value is the width
	/// of the whole popup, so the list inside it is narrower by the chrome. The presenter rejects an options record
	/// whose <see cref="MaxWidth"/> is smaller than this value, because the popup could never honor this floor.
	/// </remarks>
	public double MinWidth
	{
		get => _minWidth;
		init => _minWidth = NumericValidation.ValidateFiniteNonNegative(value, nameof(MinWidth));
	}

	/// <summary>
	/// The maximum width of the completion popup, including its chrome; the popup never grows past it, so an item wider
	/// than it is clipped; defaults to 920.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MaxWidth
	{
		get => _maxWidth;
		init => _maxWidth = NumericValidation.ValidateFiniteNonNegative(value, nameof(MaxWidth));
	}

	/// <summary>
	/// The maximum height of the completion popup, which sizes to its content up to this cap; defaults to 300.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MaxHeight
	{
		get => _maxHeight;
		init => _maxHeight = NumericValidation.ValidateFiniteNonNegative(value, nameof(MaxHeight));
	}

	/// <summary>
	/// Whether the completion popup is closed when its filtered list becomes empty, instead of showing the editor's
	/// empty list template; defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// The check runs when the popup is shown (at <c>ContextIdle</c> priority after the initial selection)
	/// and as part of an in-place refresh. A host that prefers the editor's empty template sets this option
	/// to <see langword="false"/>.
	/// </remarks>
	public bool DismissWhenEmpty { get; init; } = true;

	/// <summary>The default options.</summary>
	public static CompletionPopupOptions Default { get; } = new();

	/// <summary>Checks the relation between the width members, which each member cannot check alone.</summary>
	/// <param name="parameterName">
	/// The name of the argument that carried the options, which the exception reports.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="MaxWidth"/> is smaller than <see cref="MinWidth"/>.
	/// </exception>
	/// <remarks>
	/// Each member validates itself when it is assigned, but a <c>with</c> expression assigns the members
	/// one at a time, so the relation can only be checked once the options are complete. The binding's presenter
	/// calls this when it is constructed, so a host need not; a host that builds options elsewhere may call it to
	/// fail early.
	/// </remarks>
	public void Validate(string parameterName)
	{
		if (MaxWidth < MinWidth)
		{
			throw new ArgumentOutOfRangeException(
				parameterName,
				MaxWidth,
				"The maximum popup width must not be smaller than the minimum popup width."
			);
		}
	}
}
