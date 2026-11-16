using System.Globalization;
using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.KeyBindings.OverrideEntries;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// Converts a persisted override entry to the chords it declares and a chord back to the stored stroke shape.
/// </summary>
/// <remarks>
/// <para>
/// The codec is the single home of the strict persisted grammar. It accepts only exact
/// canonical <see cref="KeyCode"/> member names, never a numeric or alias form, so tolerating typed input
/// in <c>KeyChord.TryParse</c> does not loosen a stored document.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A stroke by position stores its member name in brackets, so <c>[W]</c> is the document form of <c>Control+[W]</c>
/// with its modifiers, and a main-row digit stores <c>[D1]</c>.
/// </description>
/// </item>
/// <item><description>A bracketed name of a key outside the position set is no stroke.</description></item>
/// <item>
/// <description>
/// A stroke that cannot be parsed is skipped, and a diagnostic is logged when the caller asks for one.
/// </description>
/// </item>
/// <item>
/// <description>
/// A binding with a skipped stroke is skipped whole, because a chord with a missing stroke is not the declared chord,
/// and so is a binding of more than <see cref="KeyChord.MaxStrokeCount"/> strokes.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed partial class KeyBindingOverrideCodec
{
	[LoggerMessage(
		EventId = 4002,
		EventName = "EmptyKeyName",
		Level = LogLevel.Warning,
		Message = "Key binding override for '{CommandId}' has an empty key name. Skipping."
	)]
	private static partial void LogEmptyKeyName(ILogger logger, string commandId);

	[LoggerMessage(
		EventId = 4003,
		EventName = "InvalidKeyName",
		Level = LogLevel.Warning,
		Message = "Key binding override for '{CommandId}' has invalid key name '{KeyName}'. Skipping."
	)]
	private static partial void LogInvalidKeyName(ILogger logger, string commandId, string keyName);

	[LoggerMessage(
		EventId = 4004,
		EventName = "UnknownModifierBits",
		Level = LogLevel.Warning,
		Message = "Key binding override for '{CommandId}' has unknown modifier bits '{Modifiers}'. Skipping."
	)]
	private static partial void LogUnknownModifierBits(ILogger logger, string commandId, string modifiers);

	[LoggerMessage(
		EventId = 4006,
		EventName = "ChordTooLong",
		Level = LogLevel.Warning,
		Message = "Key binding override for '{CommandId}' has a binding of {StrokeCount} strokes, past the limit of {MaxStrokeCount}. Skipping."
	)]
	private static partial void LogChordTooLong(ILogger logger, string commandId, int strokeCount, int maxStrokeCount);

	[LoggerMessage(
		EventId = 4007,
		EventName = "InvalidGesture",
		Level = LogLevel.Warning,
		Message = "Key binding override for '{CommandId}' has a gesture that no binding can hold: {Reason}. Skipping."
	)]
	private static partial void LogInvalidGesture(ILogger logger, string commandId, string reason);

	private readonly ILogger _logger;

	/// <param name="logger">The logger for override diagnostics.</param>
	internal KeyBindingOverrideCodec(ILogger logger) => _logger = logger;

	internal static KeyBindingOverrideEntry CreateEntry(string commandId, IEnumerable<KeyChord> bindings)
	{
		var entry = new KeyBindingOverrideEntry { CommandId = commandId };

		foreach (KeyChord binding in bindings)
			entry.Bindings.Add(CreateBinding(binding));

		return entry;
	}

	internal static KeyBindingOverrideChord CreateBinding(KeyChord chord)
	{
		var binding = new KeyBindingOverrideChord();

		foreach (KeyStroke stroke in chord.Strokes)
			binding.Strokes.Add(new KeyBindingOverrideStroke { KeyName = GetKeyName(stroke), Modifiers = (int)stroke.Modifiers });

		return binding;
	}

	private static string GetKeyName(KeyStroke stroke) => stroke.Kind == KeyStrokeKind.Position ? $"[{stroke.Key}]" : stroke.Key.ToString();

	/// <summary>
	/// Parses an override entry into the chords that dispatch to its command, skipping the bindings that are invalid.
	/// </summary>
	/// <param name="entry">The entry to parse.</param>
	/// <param name="commandId">The command the entry belongs to, for diagnostics.</param>
	/// <param name="logDiagnostics">
	/// <see langword="true"/> to log an offending stroke or binding; <see langword="false"/> to parse silently.
	/// </param>
	/// <returns>The chords the entry declares, in stored order.</returns>
	/// <remarks>
	/// A binding is invalid when it is empty, repeats a chord, contains a stroke that cannot be parsed,
	/// or holds more than <see cref="KeyChord.MaxStrokeCount"/> strokes.
	/// </remarks>
	internal List<KeyChord> ParseEntryBindings(KeyBindingOverrideEntry entry, string commandId, bool logDiagnostics)
	{
		var parsed = new List<KeyChord>();
		var seen = new HashSet<KeyChord>();

		foreach (KeyBindingOverrideChord binding in entry.Bindings)
		{
			KeyChord? chord = ParseBinding(binding, commandId, logDiagnostics);

			if (chord is not null && seen.Add(chord.Value))
				parsed.Add(chord.Value);
		}

		return parsed;
	}

	/// <summary>
	/// Parses a binding entry into the chord it declares, or <see langword="null"/> when the entry does not declare
	/// a valid chord.
	/// </summary>
	/// <param name="binding">The binding entry to parse.</param>
	/// <param name="commandId">The command the entry belongs to, for diagnostics.</param>
	/// <param name="logDiagnostics">
	/// <see langword="true"/> to log the offending stroke; <see langword="false"/> to parse silently.
	/// </param>
	internal KeyChord? ParseBinding(KeyBindingOverrideChord binding, string commandId, bool logDiagnostics)
	{
		if (binding.Strokes.Count == 0)
			return null;

		if (binding.Strokes.Count > KeyChord.MaxStrokeCount)
		{
			if (logDiagnostics)
				LogChordTooLong(logger: _logger, commandId, strokeCount: binding.Strokes.Count, maxStrokeCount: KeyChord.MaxStrokeCount);

			return null;
		}

		var strokes = new List<KeyStroke>(binding.Strokes.Count);

		foreach (KeyBindingOverrideStroke stroke in binding.Strokes)
		{
			KeyStroke? parsed = ParseStroke(stroke, commandId, logDiagnostics);

			if (parsed is null)
				return null;

			strokes.Add(parsed.Value);
		}

		// A gesture is a chord of one stroke, so a stored sequence that holds one is no chord a binding can declare.
		if (strokes.Count > 1 && strokes.Exists(stroke => stroke.IsGesture))
		{
			if (logDiagnostics)
				LogInvalidGesture(_logger, commandId, "a mouse button press or a modifier double tap beside another stroke");

			return null;
		}

		return new KeyChord([.. strokes]);
	}

	/// <summary>
	/// Parses one stroke of a binding entry, or returns <see langword="null"/> when it is not a valid canonical key
	/// and modifier combination.
	/// </summary>
	/// <param name="stroke">The stroke to parse.</param>
	/// <param name="commandId">The command the entry belongs to, for diagnostics.</param>
	/// <param name="logDiagnostics">
	/// <see langword="true"/> to log the offending value; <see langword="false"/> to parse silently.
	/// </param>
	private KeyStroke? ParseStroke(KeyBindingOverrideStroke stroke, string commandId, bool logDiagnostics)
	{
		if (string.IsNullOrEmpty(stroke.KeyName))
		{
			if (logDiagnostics)
				LogEmptyKeyName(_logger, commandId);

			return null;
		}

		if (!TryReadKeyName(stroke.KeyName, out KeyCode key, out KeyStrokeKind kind))
		{
			if (logDiagnostics)
				LogInvalidKeyName(_logger, commandId, stroke.KeyName);

			return null;
		}

		if (((KeyModifiers)stroke.Modifiers).HasUndefinedFlags())
		{
			if (logDiagnostics)
				LogUnknownModifierBits(_logger, commandId, stroke.Modifiers.ToString(CultureInfo.InvariantCulture));

			return null;
		}

		if (!KeyStroke.TryCreate(key, modifiers: (KeyModifiers)stroke.Modifiers, kind, keyStroke: out KeyStroke created))
		{
			if (logDiagnostics)
				LogInvalidGesture(_logger, commandId, $"{key} takes no modifiers");

			return null;
		}

		return created;
	}

	// Only exact KeyCode member names are accepted; Enum.TryParse alone would also accept a numeric string such as "62". A bracketed name is a stroke by
	// position, and it must be the exact member name of a key of the position set.
	private static bool TryReadKeyName(string keyName, out KeyCode key, out KeyStrokeKind kind)
	{
		kind = KeyStrokeKind.Character;

		string name = keyName;

		if (keyName.Length > 2 && keyName[0] == '[' && keyName[^1] == ']')
		{
			name = keyName[1..^1];
			kind = KeyStrokeKind.Position;
		}

		if (!Enum.TryParse(name, out key) || !Enum.IsDefined<KeyCode>(key) || !string.Equals(Enum.GetName(key), name, StringComparison.Ordinal))
			return false;

		return kind == KeyStrokeKind.Character || KeyCodeRules.IsPosition(key);
	}
}
