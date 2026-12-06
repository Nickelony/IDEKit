using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Nickelony.Testing;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Tests the persisted-override codec directly, since it is the single home of the strict stored grammar
/// (canonical names only, no numeric or alias form) that the public serialization surface depends on.
/// </summary>
[TestClass]
public sealed class KeyBindingOverrideCodecTests
{
	private static readonly KeyBindingOverrideCodec s_codec = new(NullLogger.Instance);

	/// <summary>
	/// Pins that every canonical member name survives a write/read round-trip, so a persisted override never resolves
	/// to a different key after a rename.
	/// </summary>
	[TestMethod]
	public void EveryKeyCode_RoundTripsThroughTheCodec()
	{
		foreach (KeyCode keyCode in Enum.GetValues<KeyCode>())
		{
			// The double tap of a modifier takes no modifiers.
			KeyModifiers modifiers = KeyStroke.TryCreate(keyCode, KeyModifiers.Control, out _) ? KeyModifiers.Control : KeyModifiers.None;
			var chord = new KeyChord(new KeyStroke(keyCode, modifiers));

			KeyBindingOverrideChord binding = KeyBindingOverrideCodec.CreateBinding(chord);
			KeyChord? parsed = s_codec.ParseBinding(binding, "Save", logDiagnostics: false);

			Assert.IsNotNull(parsed, $"KeyCode.{keyCode} did not round-trip.");
			Assert.AreEqual(chord, parsed.Value, $"KeyCode.{keyCode} did not round-trip to the same chord.");
		}
	}

	[TestMethod]
	public void MultiStrokeChord_RoundTripsInOrder()
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.K, KeyModifiers.Control), new KeyStroke(KeyCode.S, KeyModifiers.None));

		KeyChord? parsed = s_codec.ParseBinding(KeyBindingOverrideCodec.CreateBinding(chord), "Save", logDiagnostics: false);

		Assert.IsNotNull(parsed);
		Assert.AreEqual(chord, parsed.Value);
	}

	/// <summary>
	/// Pins that the strict grammar accepts only exact canonical member names: a numeric string and the framework alias
	/// names are rejected instead of resolving to the same key.
	/// </summary>
	[TestMethod]
	[DataRow("62")]
	[DataRow("Oem1")]
	[DataRow("Next")]
	[DataRow("Snapshot")]
	[DataRow(" S")]
	[DataRow("S ")]
	public void NonCanonicalKeyName_IsRejected(string keyName)
	{
		var binding = new KeyBindingOverrideChord();
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = keyName, Modifiers = "" });

		Assert.IsNull(s_codec.ParseBinding(binding, "Save", logDiagnostics: false));
	}

	[TestMethod]
	public void EmptyStrokeList_DropsTheWholeBinding() =>
		Assert.IsNull(s_codec.ParseBinding(new KeyBindingOverrideChord(), "Save", logDiagnostics: false));

	/// <summary>
	/// Pins that a binding that repeats a stroke declares the chord that presses the same stroke twice.
	/// </summary>
	[TestMethod]
	public void RepeatedStroke_ParsesToTheRepeatingChord()
	{
		var binding = new KeyBindingOverrideChord();

		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = "Control" });
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = "Control" });

		var stroke = new KeyStroke(KeyCode.S, KeyModifiers.Control);

		Assert.AreEqual(new KeyChord(stroke, stroke), s_codec.ParseBinding(binding, "Save", logDiagnostics: false));
	}

	[TestMethod]
	public void RepeatingChord_RoundTripsInOrder()
	{
		var stroke = new KeyStroke(KeyCode.A, KeyModifiers.None);
		var chord = new KeyChord(stroke, stroke, stroke);

		KeyBindingOverrideChord binding = KeyBindingOverrideCodec.CreateBinding(chord);

		Assert.HasCount(3, binding.Strokes);
		Assert.AreEqual(chord, s_codec.ParseBinding(binding, "Save", logDiagnostics: false));
	}

	[TestMethod]
	public void BindingWithExactlyTheCap_ParsesToTheChord()
	{
		var stroke = new KeyStroke(KeyCode.A, KeyModifiers.None);
		var chord = new KeyChord([.. Enumerable.Repeat(stroke, KeyChord.MaxStrokes)]);

		Assert.AreEqual(chord, s_codec.ParseBinding(KeyBindingOverrideCodec.CreateBinding(chord), "Save", logDiagnostics: false));
	}

	/// <summary>
	/// Pins that an oversized binding is skipped before any stroke is parsed, so a hostile document costs a count
	/// and no allocation.
	/// </summary>
	[TestMethod]
	public void BindingPastTheCap_IsSkippedAndLogsTheEvent()
	{
		var logger = new RecordingLogger();
		var codec = new KeyBindingOverrideCodec(logger);
		var binding = new KeyBindingOverrideChord();

		for (int index = 0; index < 10_000; index++)
			binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "A", Modifiers = "" });

		var stopwatch = Stopwatch.StartNew();
		KeyChord? parsed = codec.ParseBinding(binding, "Save", logDiagnostics: true);
		stopwatch.Stop();

		Assert.IsNull(parsed);
		Assert.IsLessThan(TimeSpan.FromSeconds(5), stopwatch.Elapsed);

		WarningLogTestHelpers.AssertSingleWarning(logger, 4006, "Save");
	}

	[TestMethod]
	public void BindingPastTheCap_WithDiagnosticsOff_IsSkippedSilently()
	{
		var logger = new RecordingLogger();
		var codec = new KeyBindingOverrideCodec(logger);
		var binding = new KeyBindingOverrideChord();

		for (int index = 0; index <= KeyChord.MaxStrokes; index++)
			binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "A", Modifiers = "" });

		Assert.IsNull(codec.ParseBinding(binding, "Save", logDiagnostics: false));
		Assert.IsEmpty(logger.Entries);
	}

	/// <summary>
	/// Pins that a repeated stroke keeps the bad stroke rule: a binding with an unparsable stroke
	/// is still dropped whole.
	/// </summary>
	[TestMethod]
	public void RepeatedStrokeFollowedByAnUnparsableStroke_DropsTheWholeBinding()
	{
		var binding = new KeyBindingOverrideChord();

		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = "Control" });
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = "Control" });
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "62", Modifiers = "Control" });

		Assert.IsNull(s_codec.ParseBinding(binding, "Save", logDiagnostics: false));
	}

	/// <summary>
	/// Pins that modifier bits outside the defined flags are rejected, so an unknown bit never becomes a silently
	/// different combination.
	/// </summary>
	[TestMethod]
	public void UnknownModifierBits_AreRejected()
	{
		var binding = new KeyBindingOverrideChord();

		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = "16" });

		Assert.IsNull(s_codec.ParseBinding(binding, "Save", logDiagnostics: false));
	}

	/// <summary>Pins that the modifiers are written as the flag names in the order of the key text, empty for none.</summary>
	[TestMethod]
	[DataRow(KeyModifiers.None, "")]
	[DataRow(KeyModifiers.Control, "Control")]
	[DataRow(KeyModifiers.Control | KeyModifiers.Shift, "Control, Shift")]
	[DataRow(KeyModifiers.Alt | KeyModifiers.Control, "Control, Alt")]
	[DataRow(KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta, "Control, Shift, Alt, Meta")]
	public void CreateBinding_WritesTheModifiersAsNames(KeyModifiers modifiers, string expected)
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.S, modifiers));

		KeyBindingOverrideChord binding = KeyBindingOverrideCodec.CreateBinding(chord);

		Assert.AreEqual(expected, Assert.ContainsSingle(binding.Strokes).Modifiers);
	}

	/// <summary>Pins that the names read in any order, with spaces around them, and each to its own flag.</summary>
	[TestMethod]
	[DataRow("", KeyModifiers.None)]
	[DataRow("  ", KeyModifiers.None)]
	[DataRow("Alt", KeyModifiers.Alt)]
	[DataRow("Control, Shift", KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow("Shift,Control", KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow(" Meta ,  Alt ", KeyModifiers.Alt | KeyModifiers.Meta)]
	[DataRow("Control, Control", KeyModifiers.Control)]
	public void ParseBinding_TheNamesOfTheModifiers_ReadInAnyOrder(string modifiers, KeyModifiers expected)
	{
		var binding = new KeyBindingOverrideChord { Strokes = [new KeyBindingOverrideStroke { KeyName = "F5", Modifiers = modifiers }] };

		KeyChord? parsed = s_codec.ParseBinding(binding, "Save", logDiagnostics: false);

		Assert.IsNotNull(parsed);
		Assert.AreEqual(expected, parsed.Value.Strokes[0].Modifiers);
	}

	/// <summary>Pins that a nonblank text that is no flag name and no valid flag number skips the stroke.</summary>
	[TestMethod]
	[DataRow("Ctrl")]
	[DataRow("control")]
	[DataRow("CONTROL")]
	[DataRow("None")]
	[DataRow("Control,")]
	[DataRow(",Control")]
	[DataRow("Control Shift")]
	[DataRow("Control+Shift")]
	[DataRow("Control; Shift")]
	[DataRow("Control, Hyper")]
	[DataRow("-2")]
	[DataRow("2.0")]
	[DataRow("+2")]
	[DataRow("16")]
	[DataRow("99999999999")]
	public void ParseBinding_AnUnknownModifierText_IsRejectedAndLogged(string modifiers)
	{
		var logger = new RecordingLogger();
		var codec = new KeyBindingOverrideCodec(logger);
		var binding = new KeyBindingOverrideChord { Strokes = [new KeyBindingOverrideStroke { KeyName = "S", Modifiers = modifiers }] };

		Assert.IsNull(codec.ParseBinding(binding, "Save", logDiagnostics: true));
		WarningLogTestHelpers.AssertSingleWarning(logger, 4004, "Save", modifiers);
	}

	/// <summary>Pins that the flag number of the version before the names still reads, as the flags it names.</summary>
	[TestMethod]
	[DataRow("0", KeyModifiers.None)]
	[DataRow("2", KeyModifiers.Control)]
	[DataRow("6", KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow("15", KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)]
	public void ParseBinding_AFlagNumberOfTheVersionBefore_ReadsAsItsFlags(string modifiers, KeyModifiers expected)
	{
		var binding = new KeyBindingOverrideChord { Strokes = [new KeyBindingOverrideStroke { KeyName = "F5", Modifiers = modifiers }] };

		KeyChord? parsed = s_codec.ParseBinding(binding, "Save", logDiagnostics: false);

		Assert.IsNotNull(parsed);
		Assert.AreEqual(expected, parsed.Value.Strokes[0].Modifiers);
	}

	/// <summary>Pins that a null text, which a serializer can leave on a stroke, means no modifier.</summary>
	[TestMethod]
	public void ParseBinding_ANullModifierText_ReadsAsNone()
	{
		var binding = new KeyBindingOverrideChord { Strokes = [new KeyBindingOverrideStroke { KeyName = "F5", Modifiers = null! }] };

		KeyChord? parsed = s_codec.ParseBinding(binding, "Save", logDiagnostics: false);

		Assert.IsNotNull(parsed);
		Assert.AreEqual(KeyModifiers.None, parsed.Value.Strokes[0].Modifiers);
	}

	/// <summary>Pins that an entry drops a chord it already declared, keeping only the first occurrence.</summary>
	[TestMethod]
	public void ParseEntryBindings_DropsARepeatedChord()
	{
		var chord = new KeyChord(new KeyStroke(KeyCode.S, KeyModifiers.Control));
		var entry = new KeyBindingOverrideEntry { CommandId = "Save" };

		entry.Bindings.Add(KeyBindingOverrideCodec.CreateBinding(chord));
		entry.Bindings.Add(KeyBindingOverrideCodec.CreateBinding(chord));

		List<KeyChord> parsed = s_codec.ParseEntryBindings(entry, "Save", logDiagnostics: false);

		Assert.HasCount(1, parsed);
		Assert.AreEqual(chord, parsed[0]);
	}

	[TestMethod]
	public void ParseEntryBindings_SkipsOnlyTheInvalidBinding()
	{
		var valid = new KeyChord(new KeyStroke(KeyCode.S, KeyModifiers.Control));
		var invalid = new KeyBindingOverrideChord();

		invalid.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "NotAKey", Modifiers = "" });

		var entry = new KeyBindingOverrideEntry { CommandId = "Save" };

		entry.Bindings.Add(KeyBindingOverrideCodec.CreateBinding(valid));
		entry.Bindings.Add(invalid);

		List<KeyChord> parsed = s_codec.ParseEntryBindings(entry, "Save", logDiagnostics: false);

		Assert.HasCount(1, parsed);
		Assert.AreEqual(valid, parsed[0]);
	}
}
