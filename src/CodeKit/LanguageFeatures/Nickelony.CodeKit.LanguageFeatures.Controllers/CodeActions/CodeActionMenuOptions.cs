using Nickelony.CodeKit.Text.Validation;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;

/// <summary>Stores the menu presentation options used by a binding's code-action presenter.</summary>
/// <remarks>
/// The record holds the menu geometry as plain numbers, so it names no toolkit type, and it stays
/// apart from <see cref="CodeActionControllerOptions"/> because only the presenter reads it. A host can start
/// from <see cref="Default"/> and override only the options it needs with a <c>with</c> expression, and every option
/// validates itself when it is assigned, so an invalid value is rejected at the offending <c>with</c> expression
/// or object initializer instead of when the presenter is created.
/// </remarks>
public sealed record CodeActionMenuOptions
{
	private readonly double _maxHeight = 320.0;
	private readonly double _anchorHorizontalOffset = 2.0;
	private readonly double _caretAnchorVerticalOffset = 2.0;
	private readonly double _marginAnchorVerticalOffset = 4.0;

	/// <summary>
	/// The maximum height of the actions menu in device-independent pixels; a taller item list scrolls;
	/// defaults to 320.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double MaxHeight
	{
		get => _maxHeight;
		init => _maxHeight = NumericValidation.ValidateFiniteNonNegative(value, nameof(MaxHeight));
	}

	/// <summary>
	/// The horizontal offset between the text view's left edge and the menu's left edge in device-independent pixels,
	/// applied to the caret-anchored and the margin-anchored paths; defaults to 2.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double AnchorHorizontalOffset
	{
		get => _anchorHorizontalOffset;
		init => _anchorHorizontalOffset = NumericValidation.ValidateFiniteNonNegative(value, nameof(AnchorHorizontalOffset));
	}

	/// <summary>
	/// The vertical offset below the anchor line's text top in device-independent pixels,
	/// applied to the caret-anchored path; defaults to 2.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	public double CaretAnchorVerticalOffset
	{
		get => _caretAnchorVerticalOffset;
		init => _caretAnchorVerticalOffset = NumericValidation.ValidateFiniteNonNegative(value, nameof(CaretAnchorVerticalOffset));
	}

	/// <summary>
	/// The vertical offset below the click position in device-independent pixels, applied to the margin-anchored path;
	/// defaults to 4.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative or not finite.</exception>
	/// <remarks>
	/// The margin path anchors at the click position instead of the line top, and its larger default offset keeps
	/// the mouse release that opened the menu from landing on a menu item.
	/// </remarks>
	public double MarginAnchorVerticalOffset
	{
		get => _marginAnchorVerticalOffset;
		init => _marginAnchorVerticalOffset = NumericValidation.ValidateFiniteNonNegative(value, nameof(MarginAnchorVerticalOffset));
	}

	/// <summary>
	/// Whether a newer published set of actions replaces the items of the open menu
	/// instead of closing it; defaults to <see langword="false"/>, so a newer set closes the menu.
	/// </summary>
	/// <remarks>
	/// A menu that the new set empties closes either way. The refreshed menu is the same menu: the keyboard focus
	/// stays in it and moves to the item whose title the user was on, or to the first item when the new set
	/// holds no such title, and it never passes through the editor. A replacement menu that cannot change its actions
	/// in place closes, as it does with the option off.
	/// </remarks>
	public bool RefreshOpenMenu { get; init; }

	/// <summary>The options with every property at its documented default.</summary>
	public static CodeActionMenuOptions Default { get; } = new();
}
