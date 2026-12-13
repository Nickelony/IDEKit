using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class KeyBindingOverrideValidationTests
{
	[TestMethod]
	public void Validate_WellFormedOverrides_Passes()
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(KeyBindingOverrideCodec.CreateEntry("Save", [new KeyChord(new KeyStroke(KeyCode.S, KeyModifiers.Control))]));
		overrides.Entries.Add(new KeyBindingOverrideEntry { CommandId = "Unbound" });

		KeyBindingOverrideValidation.Validate(new KeyBindingOverrides());
		KeyBindingOverrideValidation.Validate(overrides);
	}

	[TestMethod]
	public void Validate_UnsetMember_ThrowsInvalidDataWithAReason()
	{
		foreach (KeyBindingOverrides malformed in CreateMalformedOverrides())
		{
			InvalidDataException exception = Assert.ThrowsExactly<InvalidDataException>(() => KeyBindingOverrideValidation.Validate(malformed));

			Assert.IsFalse(string.IsNullOrWhiteSpace(exception.Message));

			// A store throws these messages from its constructor and from a save, so none says where the document came from.
			Assert.DoesNotContain("loaded", exception.Message);
		}
	}

	private static IEnumerable<KeyBindingOverrides> CreateMalformedOverrides()
	{
		yield return new KeyBindingOverrides { Entries = null! };
		yield return WithEntry(null!);
		yield return WithEntry(new KeyBindingOverrideEntry { CommandId = null!, Bindings = [] });
		yield return WithEntry(new KeyBindingOverrideEntry { CommandId = "Save", Bindings = null! });
		yield return WithEntry(new KeyBindingOverrideEntry { CommandId = "Save", Bindings = [null!] });
		yield return WithEntry(new KeyBindingOverrideEntry { CommandId = "Save", Bindings = [new KeyBindingOverrideChord { Strokes = null! }] });
		yield return WithEntry(new KeyBindingOverrideEntry { CommandId = "Save", Bindings = [new KeyBindingOverrideChord { Strokes = [null!] }] });
	}

	private static KeyBindingOverrides WithEntry(KeyBindingOverrideEntry entry)
	{
		var overrides = new KeyBindingOverrides();

		overrides.Entries.Add(entry);

		return overrides;
	}
}
