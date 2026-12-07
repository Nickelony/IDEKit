using Nickelony.Toolkit.Localization;

namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// Stores how a target reads a drag: the keys that pick an effect, the pause before a hovered container expands,
/// and the texts that it shows.
/// </summary>
/// <remarks>
/// Start from <see cref="Default"/> and override only the options needed with a <c>with</c> expression;
/// each option validates itself when assigned.
/// </remarks>
public sealed record DragOptions
{
	private readonly TimeSpan _autoExpandDelay = TimeSpan.FromMilliseconds(500.0);

	private readonly string _noDropsText = "This list accepts no drops.";
	private readonly string _dropIntoItselfText = "An item cannot be dropped into itself.";
	private readonly string _effectNotAllowedText = "The source does not allow that effect.";
	private readonly string _deferredAgainText = "A deferred decision cannot defer again.";
	private readonly string _checkFailedText = "This drop could not be checked.";
	private readonly string _otherHubText = "The source belongs to another drag hub";
	private readonly string _orderedViewText = "A sorted or grouped list cannot be reordered by dragging";
	private readonly PluralText _itemCountFormat = new("en", "{0} items") { One = "{0} item" };

	/// <summary>
	/// The default options: a 500-millisecond auto-expand delay, <see cref="InputModifiers.Primary"/> to copy and
	/// <see cref="InputModifiers.Primary"/> with Shift to link, except that macOS copies with
	/// <see cref="InputModifiers.Alt"/>, which is the Option key there.
	/// </summary>
	public static DragOptions Default { get; } = ForPlatform(OperatingSystem.IsMacOS());

	/// <summary>How long the pointer rests on a collapsed container before it expands.</summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is not positive.</exception>
	public TimeSpan AutoExpandDelay
	{
		get => _autoExpandDelay;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			_autoExpandDelay = value;
		}
	}

	/// <summary>
	/// The modifiers that turn a move into a copy; defaults to <see cref="InputModifiers.Primary"/>,
	/// and to <see cref="InputModifiers.Alt"/> on macOS, where it is the Option key.
	/// </summary>
	public InputModifiers CopyModifiers { get; init; } = GetCopyModifiers(OperatingSystem.IsMacOS());

	/// <summary>
	/// The modifiers that turn a drop into a link; defaults to <see cref="InputModifiers.Primary"/> with
	/// <see cref="InputModifiers.Shift"/>.
	/// </summary>
	public InputModifiers LinkModifiers { get; init; } = InputModifiers.Primary | InputModifiers.Shift;

	/// <summary>
	/// The reason shown beside the pointer over a target that has no drop policy; defaults to "This list accepts
	/// no drops.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string NoDropsText
	{
		get => _noDropsText;
		init => _noDropsText = value ?? throw new ArgumentNullException(nameof(NoDropsText));
	}

	/// <summary>
	/// The reason shown over a place inside the dragged items themselves; defaults to "An item cannot be dropped
	/// into itself.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string DropIntoItselfText
	{
		get => _dropIntoItselfText;
		init => _dropIntoItselfText = value ?? throw new ArgumentNullException(nameof(DropIntoItselfText));
	}

	/// <summary>
	/// The reason shown when a policy accepts an effect that the source or the system does not allow;
	/// defaults to "The source does not allow that effect.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string EffectNotAllowedText
	{
		get => _effectNotAllowedText;
		init => _effectNotAllowedText = value ?? throw new ArgumentNullException(nameof(EffectNotAllowedText));
	}

	/// <summary>
	/// The reason shown when the answer of a deferred decision defers once more; defaults to "A deferred decision
	/// cannot defer again.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string DeferredAgainText
	{
		get => _deferredAgainText;
		init => _deferredAgainText = value ?? throw new ArgumentNullException(nameof(DeferredAgainText));
	}

	/// <summary>
	/// The reason shown when the <see cref="IDropPolicy.Decide"/> of a policy or its deferred answer throws,
	/// in place of the message of the exception, which goes to the fault report; defaults to "This drop
	/// could not be checked.".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <remarks>
	/// An <see cref="IDropPolicy.DropAsync"/> that throws an exception other than <see cref="OperationCanceledException"/>
	/// ends the drop as <see cref="TransferOutcome.Failed"/>, and the result carries the exception and its message; an
	/// <see cref="OperationCanceledException"/> ends it as <see cref="TransferOutcome.Canceled"/>.
	/// </remarks>
	public string CheckFailedText
	{
		get => _checkFailedText;
		init => _checkFailedText = value ?? throw new ArgumentNullException(nameof(CheckFailedText));
	}

	/// <summary>
	/// The reason shown beside the pointer over a target whose hub does not hold the drag; defaults to "The source
	/// belongs to another drag hub".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string OtherHubText
	{
		get => _otherHubText;
		init => _otherHubText = value ?? throw new ArgumentNullException(nameof(OtherHubText));
	}

	/// <summary>
	/// The reason shown over a sorted or grouped list that a drag would reorder; defaults to "A sorted or grouped list
	/// cannot be reordered by dragging".
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	public string OrderedViewText
	{
		get => _orderedViewText;
		init => _orderedViewText = value ?? throw new ArgumentNullException(nameof(OrderedViewText));
	}

	/// <summary>
	/// The plural forms of the label of the drag preview when a drag carries several items and the policy names none;
	/// <c>{0}</c> is the count, which picks the form; defaults to <c>{0} items</c>, and <c>{0} item</c> for one.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A form of the assigned value is no composite format string, or it names an argument past the ones its call
	/// supplies.
	/// </exception>
	public PluralText ItemCountFormat
	{
		get => _itemCountFormat;
		init => _itemCountFormat = CompositeFormatValidation.ValidatePlural(value ?? throw new ArgumentNullException(nameof(ItemCountFormat)), nameof(ItemCountFormat), 1);
	}

	internal static InputModifiers GetCopyModifiers(bool isMacOS) => isMacOS ? InputModifiers.Alt : InputModifiers.Primary;

	internal static DragOptions ForPlatform(bool isMacOS) => new() { CopyModifiers = GetCopyModifiers(isMacOS) };
}
