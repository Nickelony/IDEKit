namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Provides helpers over <see cref="KeyModifiers"/> values.</summary>
public static class KeyModifiersExtensions
{
	/// <summary>Determines whether the set carries a bit that the key model does not define.</summary>
	/// <param name="modifiers">The modifiers to test.</param>
	/// <returns>
	/// <see langword="true"/> when <paramref name="modifiers"/> includes a bit outside the Alt, Control, Shift,
	/// and Meta flags; otherwise, <see langword="false"/>.
	/// </returns>
	public static bool HasUndefinedFlags(this KeyModifiers modifiers) => (modifiers & ~KeyModifierRules.All) != KeyModifiers.None;
}
