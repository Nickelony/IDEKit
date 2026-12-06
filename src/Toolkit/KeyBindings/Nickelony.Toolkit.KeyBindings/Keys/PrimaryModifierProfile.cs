namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Names the modifier a primary shortcut uses on a platform: Control on Windows and Linux, Meta (Command) on macOS.
/// </summary>
/// <remarks>
/// A host builds the strokes of its key binding catalog with <see cref="Stroke"/>.
/// The presets carry no operating-system check, so the host decides which platform it targets;
/// <see cref="ForCurrentPlatform"/> picks the preset of the running system.
/// </remarks>
public sealed record PrimaryModifierProfile
{
	private readonly KeyModifiers _modifier = KeyModifiers.Control;

	/// <summary>The Windows preset: Control is the primary modifier.</summary>
	public static PrimaryModifierProfile Windows { get; } = new();

	/// <summary>The Linux preset: Control is the primary modifier.</summary>
	public static PrimaryModifierProfile Linux { get; } = new();

	/// <summary>The macOS preset: Meta (Command) is the primary modifier.</summary>
	public static PrimaryModifierProfile MacOS { get; } = new() { Modifier = KeyModifiers.Meta };

	/// <summary>
	/// The preset of the operating system the process runs on: <see cref="MacOS"/>, <see cref="Windows"/>,
	/// or <see cref="Linux"/> for any other.
	/// </summary>
	public static PrimaryModifierProfile ForCurrentPlatform =>
		OperatingSystem.IsMacOS() ? MacOS
		: OperatingSystem.IsWindows() ? Windows
		: Linux;

	/// <summary>The modifier a primary shortcut uses; defaults to Control.</summary>
	/// <exception cref="ArgumentException">The assigned value is not exactly one defined modifier.</exception>
	public KeyModifiers Modifier
	{
		get => _modifier;
		init
		{
			if (!KeyModifierRules.IsSingleDefinedModifier(value))
				throw new ArgumentException("The primary modifier must be exactly one defined modifier.", nameof(Modifier));

			_modifier = value;
		}
	}

	/// <summary>
	/// Builds a stroke whose key carries the primary modifier together with any additional modifiers.
	/// </summary>
	/// <param name="key">The stroke's primary key.</param>
	/// <param name="additionalModifiers">Any further modifiers to hold with the primary modifier.</param>
	/// <returns>The stroke, which converts implicitly to a one-stroke <see cref="KeyChord"/>.</returns>
	/// <exception cref="ArgumentException">
	/// The stroke is invalid, because one of these holds:
	/// <list type="bullet">
	/// <item><description><paramref name="key"/> is not a defined <see cref="KeyCode"/> member.</description></item>
	/// <item>
	/// <description>
	/// <paramref name="additionalModifiers"/> sets bits outside the defined <see cref="KeyModifiers"/> flags.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// <paramref name="key"/> is the double tap of a modifier, which takes no modifiers, and the stroke always adds the
	/// primary one, as the <see cref="KeyStroke"/> constructor documents.
	/// </description>
	/// </item>
	/// </list>
	/// </exception>
	public KeyStroke Stroke(KeyCode key, KeyModifiers additionalModifiers = KeyModifiers.None)
	{
		if (additionalModifiers.HasUndefinedFlags())
			throw new ArgumentException("The additional modifiers must use only defined KeyModifiers flags.", nameof(additionalModifiers));

		return new(key, Modifier | additionalModifiers);
	}
}
