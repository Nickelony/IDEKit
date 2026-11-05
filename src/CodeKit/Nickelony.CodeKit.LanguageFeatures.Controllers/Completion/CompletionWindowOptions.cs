using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

/// <summary>Stores the size limits and behavior options of the completion window that a binding's <c>CompletionPresenter</c> shows.</summary>
/// <remarks>
/// <para>
/// The record holds plain numbers and flags only, so it names no toolkit type and sits with the other neutral completion options,
/// such as <see cref="CompletionControllerOptions"/>. The binding's presenter measures the window width from the items it shows,
/// under the item template, the font and the chrome of the window itself, and clamps the result to <see cref="MinWidth"/> and <see cref="MaxWidth"/>;
/// the height sizes to its content up to <see cref="MaxHeight"/>. A host can start from <see cref="Default"/> and override only the options it needs
/// with a <c>with</c> expression.
/// </para>
/// <para>
/// The presenter rejects an options record whose <see cref="MaxWidth"/> is smaller than <see cref="MinWidth"/>, because such a record
/// could never honor its own floor. Setting both to one value pins the window width.
/// </para>
/// <para>
/// Every numeric option validates itself when it is assigned, so an invalid value is rejected at the offending <c>with</c> expression or object
/// initializer instead of when the presenter is constructed; only the cross-option width relationship is rejected at presenter construction.
/// </para>
/// </remarks>
public sealed record CompletionWindowOptions
{
	private const double DefaultMinWidth = 420.0;
	private const double DefaultMaxWidth = 920.0;
	private const double DefaultMaxHeight = 300.0;

	private readonly double _minWidth = DefaultMinWidth;
	private readonly double _maxWidth = DefaultMaxWidth;
	private readonly double _maxHeight = DefaultMaxHeight;

	/// <summary>The minimum width of the completion window, including its chrome; defaults to 420.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	/// <remarks>
	/// A list whose items need less width than this value still gets a window of this width. The presenter rejects an options record
	/// whose <see cref="MaxWidth"/> is smaller than this value, because the window could never honor this floor.
	/// </remarks>
	public double MinWidth
	{
		get => _minWidth;
		init => _minWidth = NumericValidation.FiniteNonNegative(value, nameof(MinWidth));
	}

	/// <summary>
	/// The maximum width of the completion window, including its chrome; a list whose items need more width is clamped to this value, so an item
	/// wider than the window is clipped; defaults to 920.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MaxWidth
	{
		get => _maxWidth;
		init => _maxWidth = NumericValidation.FiniteNonNegative(value, nameof(MaxWidth));
	}

	/// <summary>The maximum height of the completion window, which sizes to its content up to this cap; defaults to 300.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MaxHeight
	{
		get => _maxHeight;
		init => _maxHeight = NumericValidation.FiniteNonNegative(value, nameof(MaxHeight));
	}

	/// <summary>Whether the completion window is kept from activating when it is clicked; defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// With the default, the presenter applies the binding's non-activation policy to the created window and installs explicit click selection,
	/// so a click in the list never takes focus from the editor. A host that wants the completion list to activate and take focus normally -
	/// for example an embedded editor - sets this option to <see langword="false"/>, and the presenter then installs neither.
	/// </remarks>
	public bool PreventActivation { get; init; } = true;

	/// <summary>
	/// Whether the completion window is closed when its filtered list becomes empty, instead of showing the editor's empty list template;
	/// defaults to <see langword="true"/>.
	/// </summary>
	/// <remarks>
	/// The check runs when the window is shown (at <c>ContextIdle</c> priority after the initial selection) and as part of an in-place refresh.
	/// A host that prefers the editor's empty template sets this option to <see langword="false"/>.
	/// </remarks>
	public bool DismissWhenEmpty { get; init; } = true;

	/// <summary>The default options.</summary>
	public static CompletionWindowOptions Default { get; } = new();

	/// <summary>Checks the relation between the width members, which each member cannot check alone.</summary>
	/// <param name="parameterName">The name of the argument that carried the options, which the exception reports.</param>
	/// <exception cref="ArgumentOutOfRangeException"><see cref="MaxWidth"/> is smaller than <see cref="MinWidth"/>.</exception>
	/// <remarks>
	/// Each member validates itself when it is assigned, but a <c>with</c> expression assigns the members one at a time, so the relation
	/// can only be checked once the options are complete. A host that builds options calls this before using them.
	/// </remarks>
	public void Validate(string parameterName)
	{
		if (MaxWidth < MinWidth)
		{
			throw new ArgumentOutOfRangeException(
				parameterName,
				MaxWidth,
				"The maximum window width must not be smaller than the minimum window width."
			);
		}
	}
}
