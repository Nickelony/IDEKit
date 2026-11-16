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
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = keyName, Modifiers = 0 });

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

		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = 2 });
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = 2 });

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
		var chord = new KeyChord([.. Enumerable.Repeat(stroke, KeyChord.MaxStrokeCount)]);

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
			binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "A", Modifiers = 0 });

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

		for (int index = 0; index <= KeyChord.MaxStrokeCount; index++)
			binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "A", Modifiers = 0 });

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

		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = 2 });
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "S", Modifiers = 2 });
		binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "62", Modifiers = 2 });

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

		binding.Strokes.Add(
			new KeyBindingOverrideStroke
			{
				KeyName = "S",
				Modifiers = (int)(KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta) + 1,
			}
		);

		Assert.IsNull(s_codec.ParseBinding(binding, "Save", logDiagnostics: false));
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

		invalid.Strokes.Add(new KeyBindingOverrideStroke { KeyName = "NotAKey", Modifiers = 0 });

		var entry = new KeyBindingOverrideEntry { CommandId = "Save" };

		entry.Bindings.Add(KeyBindingOverrideCodec.CreateBinding(valid));
		entry.Bindings.Add(invalid);

		List<KeyChord> parsed = s_codec.ParseEntryBindings(entry, "Save", logDiagnostics: false);

		Assert.HasCount(1, parsed);
		Assert.AreEqual(valid, parsed[0]);
	}
}
