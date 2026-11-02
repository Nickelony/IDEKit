using System.Numerics;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Names the modifier a primary shortcut uses on a platform: Control on Windows and Linux, Meta (Command) on macOS.</summary>
/// <remarks>
/// A host builds the strokes of its key binding catalog with <see cref="Stroke"/>. The presets carry no operating-system check, so the host decides
/// which platform it targets; <see cref="ForCurrentPlatform"/> picks the preset of the running system.
/// </remarks>
public sealed record PrimaryModifierProfile
{
	private readonly KeyModifiers _modifier = KeyModifiers.Control;

	/// <summary>The profile of Windows and Linux: Control is the primary modifier.</summary>
	public static PrimaryModifierProfile Default { get; } = new();

	/// <summary>The macOS preset: Meta (Command) is the primary modifier.</summary>
	public static PrimaryModifierProfile MacOS { get; } = new() { Modifier = KeyModifiers.Meta };

	/// <summary>The preset of the operating system the process runs on: <see cref="MacOS"/>, or <see cref="Default"/> for any other.</summary>
	public static PrimaryModifierProfile ForCurrentPlatform => OperatingSystem.IsMacOS() ? MacOS : Default;

	/// <summary>The modifier a primary shortcut uses; defaults to Control.</summary>
	/// <exception cref="ArgumentException">The assigned value is not exactly one defined modifier.</exception>
	public KeyModifiers Modifier
	{
		get => _modifier;
		init
		{
			if (value == KeyModifiers.None || value.HasUndefinedFlags() || !BitOperations.IsPow2((uint)value))
				throw new ArgumentException("The primary modifier must be exactly one defined modifier.", nameof(Modifier));

			_modifier = value;
		}
	}

	/// <summary>Builds a stroke whose key carries the primary modifier together with any additional modifiers.</summary>
	/// <param name="key">The stroke's primary key.</param>
	/// <param name="additionalModifiers">Any further modifiers to hold with the primary modifier.</param>
	/// <returns>The stroke, which converts implicitly to a one-stroke <see cref="KeyChord"/>.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="key"/> is not a defined <see cref="KeyCode"/> member, or <paramref name="additionalModifiers"/> sets bits outside the defined
	/// <see cref="KeyModifiers"/> flags.
	/// </exception>
	public KeyStroke Stroke(KeyCode key, KeyModifiers additionalModifiers = KeyModifiers.None)
	{
		if (additionalModifiers.HasUndefinedFlags())
			throw new ArgumentException("The additional modifiers must use only defined KeyModifiers flags.", nameof(additionalModifiers));

		return new(key, Modifier | additionalModifiers);
	}
}
