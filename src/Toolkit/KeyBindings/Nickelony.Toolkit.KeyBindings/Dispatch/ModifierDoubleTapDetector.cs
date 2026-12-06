namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Recognizes the double tap of a modifier key from the events a toolkit reports, so a host dispatches
/// it like any other stroke.
/// </summary>
/// <remarks>
/// <para>
/// A double tap is two clean taps of one modifier: each press is alone, with no other modifier held and no other key
/// or pointer press between the press and the release, and the two releases come within <see cref="MaxTapInterval"/>.
/// A modifier that was used, as in <c>Shift+A</c> or <c>Shift+Click</c>, never counts as a tap, so typing a capital
/// letter twice cannot raise <see cref="KeyCode.ShiftDoubleTap"/>.
/// </para>
/// <para>
/// The detector holds no clock thread: the second release asks <see cref="TimeProvider.GetTimestamp"/>.
/// It is not thread-safe, and the host feeds it from its input thread. A toolkit adapter converts its events
/// to the four calls: <see cref="HandleModifierDown"/>, <see cref="HandleModifierUp"/>, <see cref="HandleHeldModifiers"/>
/// and <see cref="HandleOtherInput"/>.
/// </para>
/// </remarks>
public sealed class ModifierDoubleTapDetector
{
	private readonly TimeProvider _timeProvider;

	private KeyModifiers _held;
	private bool _wasHeldUsed;
	private KeyModifiers _tapped;
	private long _tappedTimestamp;

	/// <param name="maxTapInterval">
	/// The longest time between the two releases, or <see langword="null"/> for <see cref="DefaultMaxTapInterval"/>.
	/// </param>
	/// <param name="timeProvider">
	/// The source of time, or <see langword="null"/> for <see cref="TimeProvider.System"/>.
	/// </param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxTapInterval"/> is zero or negative.</exception>
	public ModifierDoubleTapDetector(TimeSpan? maxTapInterval = null, TimeProvider? timeProvider = null)
	{
		if (maxTapInterval is { } given && given <= TimeSpan.Zero)
			throw new ArgumentOutOfRangeException(nameof(maxTapInterval), given, "The tap interval must be longer than zero.");

		MaxTapInterval = maxTapInterval ?? DefaultMaxTapInterval;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <summary>The longest time between the two releases when the host gives none: half a second.</summary>
	public static TimeSpan DefaultMaxTapInterval { get; } = TimeSpan.FromMilliseconds(500);

	/// <summary>The longest time between the two releases of a double tap.</summary>
	public TimeSpan MaxTapInterval { get; }

	/// <summary>Tells the detector that a modifier key went down.</summary>
	/// <param name="modifier">The modifier the key is, exactly one defined flag.</param>
	/// <exception cref="ArgumentException"><paramref name="modifier"/> is not exactly one defined modifier.</exception>
	/// <remarks>
	/// The repeat of a key that is still held changes nothing, so a host passes every key-down event of a modifier.
	/// </remarks>
	public void HandleModifierDown(KeyModifiers modifier)
	{
		ValidateSingleModifier(modifier);

		if ((_held & modifier) != KeyModifiers.None)
			return;

		// A modifier that goes down beside another one is part of a combination, and neither is a tap.
		if (_held != KeyModifiers.None)
		{
			_wasHeldUsed = true;
			_tapped = KeyModifiers.None;
		}

		_held |= modifier;
	}

	/// <summary>Tells the detector that a modifier key went up.</summary>
	/// <param name="modifier">The modifier the key is, exactly one defined flag.</param>
	/// <returns>
	/// The stroke of the double tap
	/// when this release completes one, such as <see cref="KeyCode.ShiftDoubleTap"/>; otherwise, <see langword="null"/>.
	/// </returns>
	/// <exception cref="ArgumentException"><paramref name="modifier"/> is not exactly one defined modifier.</exception>
	public KeyStroke? HandleModifierUp(KeyModifiers modifier)
	{
		ValidateSingleModifier(modifier);

		if ((_held & modifier) == KeyModifiers.None)
			return null;

		_held &= ~modifier;

		if (_wasHeldUsed)
		{
			_wasHeldUsed = _held != KeyModifiers.None;
			_tapped = KeyModifiers.None;

			return null;
		}

		long now = _timeProvider.GetTimestamp();

		if (_tapped == modifier && _timeProvider.GetElapsedTime(_tappedTimestamp, now) <= MaxTapInterval)
		{
			_tapped = KeyModifiers.None;
			return new KeyStroke(ToDoubleTapKey(modifier), KeyModifiers.None);
		}

		_tapped = modifier;
		_tappedTimestamp = now;

		return null;
	}

	/// <summary>
	/// Tells the detector which modifiers the toolkit reports as held now, so a release the window never saw leaves
	/// none stuck.
	/// </summary>
	/// <param name="held">The modifiers held at this moment, as the event of the toolkit reports them.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="held"/> sets bits outside the defined modifier flags.
	/// </exception>
	/// <remarks>
	/// A popup or another window can take the keyboard between the press and the release
	/// of a modifier, and the window then never sees the release. The detector drops every modifier that it tracks
	/// and that <paramref name="held"/> lacks. A toolkit adapter calls the method from <c>HandleKeyDown</c>
	/// before the press and from <c>HandleKeyUp</c> after the release, because the event of a release lists
	/// the modifiers that remain and not the key that went up.
	/// </remarks>
	public void HandleHeldModifiers(KeyModifiers held)
	{
		if (held.HasUndefinedFlags())
			throw new ArgumentException("The held modifiers must be defined modifier flags.", nameof(held));

		_held &= held;

		if (_held == KeyModifiers.None)
			_wasHeldUsed = false;
	}

	/// <summary>
	/// Tells the detector that something other than a modifier key was pressed: a key, or a press of a pointer button.
	/// </summary>
	/// <remarks>
	/// The input uses the modifier that is held, if any, and it ends the tap in progress, so the two taps need no input
	/// between them.
	/// </remarks>
	public void HandleOtherInput()
	{
		_tapped = KeyModifiers.None;

		if (_held != KeyModifiers.None)
			_wasHeldUsed = true;
	}

	private static void ValidateSingleModifier(KeyModifiers modifier)
	{
		if (!KeyModifierRules.IsSingleDefinedModifier(modifier))
			throw new ArgumentException("The key is exactly one defined modifier.", nameof(modifier));
	}

	private static KeyCode ToDoubleTapKey(KeyModifiers modifier)
	{
		return modifier switch
		{
			KeyModifiers.Shift => KeyCode.ShiftDoubleTap,
			KeyModifiers.Control => KeyCode.ControlDoubleTap,
			KeyModifiers.Alt => KeyCode.AltDoubleTap,
			_ => KeyCode.MetaDoubleTap,
		};
	}
}
