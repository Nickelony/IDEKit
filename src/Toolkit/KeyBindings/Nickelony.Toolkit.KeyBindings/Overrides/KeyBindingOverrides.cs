using System.Text.Json.Serialization;
using System.Xml.Serialization;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Collection of key binding overrides with a schema version, serializable as XML or JSON; the <c>JsonKeyBindingOverrideStore</c>
/// of <c>Nickelony.Toolkit.Settings.KeyBindings</c> keeps one in a settings file.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// An override entry replaces its command's catalog defaults: the command claims exactly the entry's bindings,
/// an empty list unbinds it, and a <see cref="KeyBindingRemappingPolicy.HostReserved"/> command ignores its entry.
/// </description>
/// </item>
/// <item>
/// <description>
/// An entry whose bindings are all invalid falls back to the catalog defaults
/// and logs a warning when the overrides load. The warning carries an event id from the key bindings block of the
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ArchitectureGuide.md#log-event-ids">log event ids registry</see>.
/// </description>
/// </item>
/// <item>
/// <description>
/// Only <see cref="CurrentVersion"/> is written. The service reads it and the version before it, which stores the
/// modifiers of a stroke as a flag number. A document of the version before is held and written as the current one,
/// so its numbers become names, and a number in a document of the current version is an unknown word. Any other
/// version is rejected.
/// </description>
/// </item>
/// <item>
/// <description>
/// A reader of an earlier build cannot read a name into its number and refuses the whole document, so the version rises
/// with the format: a reader that knows the version refuses the document by it and says why.
/// </description>
/// </item>
/// <item>
/// <description>
/// The collections stay mutable <see cref="List{T}"/> properties so the serializers can populate them.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class KeyBindingOverrides
{
	/// <summary>The schema version this package writes, and the newest one it reads.</summary>
	/// <remarks>
	/// A property and not a constant, so a host that reads it does not compile a version into its own assembly.
	/// </remarks>
	public static int CurrentVersion => 5;

	/// <summary>
	/// Determines whether the service reads a document of a schema version: the current version and the one before it.
	/// </summary>
	/// <param name="version">The schema version of the document.</param>
	/// <returns>
	/// <see langword="true"/> when the service reads the version; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool IsReadableVersion(int version) => version == CurrentVersion || version == CurrentVersion - 1;

	/// <summary>Creates an empty collection at the current schema version.</summary>
	public KeyBindingOverrides()
	{
		Version = CurrentVersion;
		Entries = [];
	}

	/// <summary>
	/// The schema version, written as the <c>Version</c> XML attribute and the <c>version</c> JSON member;
	/// a new collection starts at <see cref="CurrentVersion"/>.
	/// </summary>
	[XmlAttribute("Version")]
	[JsonPropertyName("version")]
	public int Version { get; set; }

	/// <summary>The entries of the file, one per command that has an override.</summary>
	[XmlElement("Command")]
	[JsonPropertyName("commands")]
	public List<KeyBindingOverrideEntry> Entries { get; set; }

	/// <summary>Creates a deep copy of this collection, including every entry and binding.</summary>
	/// <returns>The copied collection with the same <see cref="Version"/> as this instance.</returns>
	public KeyBindingOverrides Clone() => CloneWhere(static _ => true);

	/// <summary>Rewrites the flag number that a stroke of the version before the names holds as the names.</summary>
	/// <remarks>
	/// A stroke whose text is no valid flag number stays as stored, so an entry that did not read is not changed.
	/// </remarks>
	internal void NormalizeModifiers()
	{
		foreach (KeyBindingOverrideEntry entry in Entries)
		{
			foreach (KeyBindingOverrideChord binding in entry.Bindings)
			{
				foreach (KeyBindingOverrideStroke stroke in binding.Strokes)
					stroke.Modifiers = KeyModifiersText.Normalize(stroke.Modifiers);
			}
		}
	}

	/// <summary>Copies the entries that satisfy a predicate into a new collection of the same version.</summary>
	internal KeyBindingOverrides CloneWhere(Func<KeyBindingOverrideEntry, bool> keep)
	{
		var clone = new KeyBindingOverrides { Version = Version };

		foreach (KeyBindingOverrideEntry entry in Entries)
		{
			if (keep(entry))
				clone.Entries.Add(entry.Clone());
		}

		return clone;
	}

	/// <summary>
	/// Copies the entries into a new collection of the same version, reading each entry of a former id as the entry
	/// of the current id.
	/// </summary>
	/// <remarks>
	/// An entry for the current id of a command wins over its former ones, and among former ids the first
	/// one the descriptor lists wins. An entry for an id the catalog names neither way stays as it is.
	/// </remarks>
	internal KeyBindingOverrides CloneWithCurrentIds(KeyBindingCatalog catalog)
	{
		var clone = new KeyBindingOverrides { Version = Version };

		foreach (KeyBindingOverrideEntry entry in Entries)
		{
			if (!catalog.TryGetDescriptorByFormerId(entry.CommandId, out _))
				clone.Entries.Add(entry.Clone());
		}

		foreach (KeyBindingDescriptor descriptor in catalog.Descriptors)
		{
			if (descriptor.FormerCommandIds.Count == 0 || clone.Find(descriptor.CommandId) is not null)
				continue;

			foreach (string formerId in descriptor.FormerCommandIds)
			{
				if (Find(formerId) is not { } former)
					continue;

				KeyBindingOverrideEntry moved = former.Clone();
				moved.CommandId = descriptor.CommandId;
				clone.Entries.Add(moved);

				break;
			}
		}

		return clone;
	}

	/// <summary>Copies every entry except the one for a command into a new collection of the same version.</summary>
	internal KeyBindingOverrides CloneWithout(string commandId) =>
		CloneWhere(entry => !string.Equals(entry.CommandId, commandId, StringComparison.Ordinal));

	/// <summary>Returns the entry for a command, or <see langword="null"/> when the collection has none.</summary>
	internal KeyBindingOverrideEntry? Find(string commandId) =>
		Entries.Find(entry => string.Equals(entry.CommandId, commandId, StringComparison.Ordinal));

	/// <summary>Replaces the entry of a command with one that holds exactly the given chords.</summary>
	/// <param name="commandId">The id of the command whose entry is written.</param>
	/// <param name="chords">The chords the entry declares; none unbinds the command.</param>
	internal void ReplaceWithout(string commandId, IEnumerable<KeyChord> chords)
	{
		Entries.RemoveAll(entry => string.Equals(entry.CommandId, commandId, StringComparison.Ordinal));
		Entries.Add(KeyBindingOverrideCodec.CreateEntry(commandId, chords));
	}

	/// <summary>Removes the chords from the entry of a command.</summary>
	/// <param name="commandId">The id of the command whose entry is rewritten.</param>
	/// <param name="chords">The chords to remove from the entry.</param>
	/// <param name="codec">The codec that parses the entry's bindings.</param>
	/// <remarks>
	/// A catalog default is never rewritten: the proposal shadows it instead. Only the binding elements that declare
	/// a removed chord leave the entry, so an element that did not parse stays as stored. An entry that loses its last
	/// valid binding is deleted, its unparsed elements included, so the command falls back to its catalog defaults;
	/// the caller analyzes the candidate afterwards, because a restored default can collide with a binding
	/// another command holds. Any invalid stroke was reported when the overrides were loaded, so parsing the entry
	/// here logs nothing.
	/// </remarks>
	internal void RemoveChords(string commandId, IReadOnlyList<KeyChord> chords, KeyBindingOverrideCodec codec)
	{
		KeyBindingOverrideEntry? entry = Find(commandId);

		if (entry is null || entry.Bindings.Count == 0)
			return;

		List<KeyChord> remaining = codec.ParseEntryBindings(entry, commandId, logDiagnostics: false);

		if (remaining.RemoveAll(chord => chords.Contains(chord)) == 0)
			return;

		if (remaining.Count == 0)
		{
			Entries.Remove(entry);
			return;
		}

		entry.Bindings.RemoveAll(binding => codec.ParseBinding(binding, commandId, logDiagnostics: false) is { } chord && chords.Contains(chord));
	}
}
