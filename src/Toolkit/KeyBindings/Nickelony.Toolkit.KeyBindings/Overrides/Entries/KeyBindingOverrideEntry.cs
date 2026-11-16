using System.Text.Json.Serialization;
using System.Xml.Serialization;

namespace Nickelony.Toolkit.KeyBindings.OverrideEntries;

/// <summary>A single command override entry in the persisted key binding settings.</summary>
public sealed class KeyBindingOverrideEntry
{
	/// <summary>Creates an entry with no bindings, for a serializer to fill.</summary>
	public KeyBindingOverrideEntry()
	{
		CommandId = string.Empty;
		Bindings = [];
	}

	/// <summary>
	/// The id of the catalog command this entry overrides, stored as the <c>Id</c> XML attribute and the <c>id</c>
	/// JSON member.
	/// </summary>
	/// <remarks>
	/// The value is matched ordinally (case-sensitive) against <see cref="KeyBindingDescriptor.CommandId"/>.
	/// </remarks>
	[XmlAttribute("Id")]
	[JsonPropertyName("id")]
	public string CommandId { get; set; }

	/// <summary>The persisted bindings the command uses, in stored order.</summary>
	/// <remarks>
	/// An empty list explicitly unbinds the command; repeated chords in one entry are ignored after the first.
	/// </remarks>
	[XmlElement("Binding")]
	[JsonPropertyName("bindings")]
	public List<KeyBindingOverrideChord> Bindings { get; set; }

	/// <summary>Creates a deep copy of this entry, including every binding.</summary>
	/// <returns>The copied entry.</returns>
	public KeyBindingOverrideEntry Clone()
	{
		var clone = new KeyBindingOverrideEntry { CommandId = CommandId };

		foreach (KeyBindingOverrideChord binding in Bindings)
			clone.Bindings.Add(binding.Clone());

		return clone;
	}
}
