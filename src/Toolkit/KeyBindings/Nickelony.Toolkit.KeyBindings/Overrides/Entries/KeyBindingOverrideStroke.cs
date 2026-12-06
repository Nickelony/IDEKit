using System.Text.Json.Serialization;
using System.Xml.Serialization;

namespace Nickelony.Toolkit.KeyBindings.OverrideEntries;

/// <summary>Key and modifier values for one persisted stroke.</summary>
/// <remarks>
/// A stroke is one press inside a <see cref="KeyBindingOverrideChord"/>: a one-stroke binding
/// is a persisted <see cref="KeyStroke"/> and a multi-stroke binding a persisted <see cref="KeyChord"/>.
/// The members use the persisted shapes, <see cref="KeyName"/> the canonical <see cref="KeyCode"/> member name
/// and <see cref="Modifiers"/> the <see cref="KeyModifiers"/> member names.
/// </remarks>
public sealed class KeyBindingOverrideStroke
{
	/// <summary>Creates a stroke with an empty key name and no modifiers, for a serializer to fill.</summary>
	public KeyBindingOverrideStroke()
	{
		KeyName = string.Empty;
		Modifiers = string.Empty;
	}

	/// <summary>The <see cref="KeyCode"/> member name, such as <c>S</c>, <c>F9</c>, or <c>Slash</c>.</summary>
	/// <remarks>
	/// The name is the canonical serialized name of a <see cref="KeyCode"/> member.
	/// Loading accepts only exact member names; numeric strings and alias names that other frameworks use
	/// for the same key, such as <c>Oem1</c>, <c>Next</c>, or <c>Snapshot</c>, are ignored.
	/// </remarks>
	[XmlAttribute("Key")]
	[JsonPropertyName("key")]
	public string KeyName { get; set; }

	/// <summary>
	/// The <see cref="KeyModifiers"/> member names pressed with the key, joined by <c>, </c>, such as
	/// <c>Control, Shift</c>, or an empty string for none.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The names are <c>Alt</c>, <c>Control</c>, <c>Shift</c> and <c>Meta</c>, case sensitive and in any order, and the
	/// service writes them as <c>Control</c>, <c>Shift</c>, <c>Alt</c>, <c>Meta</c>. A stroke with any other word is
	/// skipped, and its binding with it, when overrides are loaded.
	/// </para>
	/// <para>
	/// A document of the version before the names stores the flag number instead. The service reads the number of such
	/// a document as the flags it names, and a number with a bit that is no flag is skipped like an unknown name. In a
	/// document of the current version a number is an unknown word, so the numbering of <see cref="KeyModifiers"/> is
	/// no part of the format. A JSON number is no string, so a plain serializer refuses it; the JSON store of the
	/// settings adapter reshapes the number of a document of the version before into text first.
	/// </para>
	/// </remarks>
	[XmlAttribute("Modifiers")]
	[JsonPropertyName("modifiers")]
	public string Modifiers { get; set; }

	/// <summary>Creates a copy of this stroke.</summary>
	/// <returns>The copied stroke.</returns>
	public KeyBindingOverrideStroke Clone() => new() { KeyName = KeyName, Modifiers = Modifiers };
}
