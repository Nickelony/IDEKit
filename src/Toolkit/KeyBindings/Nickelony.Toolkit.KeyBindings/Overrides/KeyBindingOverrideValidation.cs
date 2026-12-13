using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Checks that the overrides a store loads, keeps or saves have no unset list, entry, identifier, binding or stroke.
/// </summary>
/// <remarks>
/// A document with such a hole is unusable data, so the check reports it as <see cref="InvalidDataException"/>, the type that
/// the service reports every other unusable document with. The messages name the overrides without saying where they
/// came from, because a store throws them from its constructor and from a save as well as from a load.
/// </remarks>
internal static class KeyBindingOverrideValidation
{
	/// <summary>
	/// Throws when the overrides contain a <see langword="null"/> list, entry, command id, binding or stroke.
	/// </summary>
	/// <param name="overrides">The overrides to check.</param>
	/// <exception cref="InvalidDataException">
	/// A list, entry, command id, binding or stroke is <see langword="null"/>.
	/// </exception>
	internal static void Validate(KeyBindingOverrides overrides)
	{
		if (overrides.Entries is null)
			throw new InvalidDataException("The overrides must have a non-null entry list.");

		foreach (KeyBindingOverrideEntry entry in overrides.Entries)
		{
			if (entry is null)
				throw new InvalidDataException("The overrides must not contain null entries.");

			if (entry.CommandId is null)
				throw new InvalidDataException("The overrides must not contain an entry with a null command id.");

			if (entry.Bindings is null)
				throw new InvalidDataException($"Override entry '{entry.CommandId}' must have a non-null binding list.");

			foreach (KeyBindingOverrideChord binding in entry.Bindings)
			{
				if (binding is null)
					throw new InvalidDataException($"Override entry '{entry.CommandId}' must not contain null binding entries.");

				if (binding.Strokes is null)
					throw new InvalidDataException($"A binding of override entry '{entry.CommandId}' must have a non-null stroke list.");

				foreach (KeyBindingOverrideStroke stroke in binding.Strokes)
				{
					if (stroke is null)
						throw new InvalidDataException($"A binding of override entry '{entry.CommandId}' must not contain null strokes.");
				}
			}
		}
	}
}
