using System.Collections.Concurrent;
using System.Globalization;
using System.Windows.Input;

namespace Nickelony.Toolkit.KeyBindings.Wpf;

/// <summary>Renders key strokes with the display strings WPF's <see cref="KeyGesture"/> converter produces.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The text comes from WPF's gesture converter: letters and main-row digits render as characters,
/// and the remaining keys render as WPF's key text, so <see cref="KeyCode.Slash"/> renders as <c>OemQuestion</c>
/// rather than the US glyph.
/// </description>
/// </item>
/// <item>
/// <description>
/// A chord is written as its strokes separated by commas, such as <c>Ctrl+K, Ctrl+S</c> for two strokes.
/// </description>
/// </item>
/// <item>
/// <description>
/// The configured culture is passed to WPF's converter, but WPF's key and modifier converters return
/// the same text for en-US, de-DE, ja-JP, and fr-FR, the cultures checked.
/// </description>
/// </item>
/// <item>
/// <description>
/// WPF rejects a letter or main-row digit without Ctrl, Alt, or the Windows key as a gesture
/// (Shift alone is not sufficient). Those strokes, which the key model still allows, render as the modifier-and-key
/// text WPF's own converters produce, such as <c>Shift+S</c>, instead of throwing.
/// </description>
/// </item>
/// <item>
/// <description>
/// A stroke by position renders as the stroke by character of the key that the layout gives its place,
/// and a punctuation key shows the label of its cap where WPF's own key text would say <c>OemQuestion</c>.
/// Both read the <see cref="KeyLayout"/> that the service passes.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class KeyGestureDisplayTextFormatter : KeyDisplayTextFormatter
{
	private static readonly KeyConverter s_keyConverter = new();
	private static readonly ModifierKeysConverter s_modifierKeysConverter = new();
	private static readonly DesktopKeyDisplayTextFormatter s_gestureFormatter = new(KeyDisplayProfile.Windows);

	// The rendered text of a gesture, keyed by key, modifiers, culture, and the label of the cap. Formatting allocates a
	// KeyGesture and, for a stroke WPF rejects, costs an exception, so the memo keeps one render per key/modifier/culture/label.

	// The label belongs to the key, because a memo keyed by the key alone would serve the text of an earlier layout. The key space
	// is bounded, so the cache needs no eviction; equal-named cultures dedup by value.
	private readonly ConcurrentDictionary<(Key Key, ModifierKeys Modifiers, CultureInfo Culture, string? Label), string> _displayTextCache = new();

	private readonly CultureInfo? _culture;

	/// <param name="culture">
	/// The culture that renders the gesture; when <see langword="null"/>, the current culture is used.
	/// </param>
	public KeyGestureDisplayTextFormatter(CultureInfo? culture = null) => _culture = culture;

	/// <summary>
	/// A formatter that renders each stroke with the culture that is current at the time of the call.
	/// </summary>
	public static KeyGestureDisplayTextFormatter CurrentCulture { get; } = new();

	/// <inheritdoc/>
	protected override string GetStrokeText(KeyStroke keyStroke, KeyLayout? layout)
	{
		// A gesture has no WPF key, so the Windows text of the neutral formatter names it.
		if (keyStroke.IsGesture)
			return s_gestureFormatter.GetDisplayText(keyStroke, layout);

		Key key = KeyCodeConversion.ToWpfKey(keyStroke.Key);
		ModifierKeys modifiers = KeyCodeConversion.ToWpfModifierKeys(keyStroke.Modifiers);
		CultureInfo culture = _culture ?? CultureInfo.CurrentCulture;

		string? label = IsPunctuation(keyStroke.Key) ? layout?.GetLabel(keyStroke.Key) : null;

		// The read and the store are separate instead of GetOrAdd so the common hit costs no closure
		// allocation; a lost race only recomputes the same text.
		(Key key, ModifierKeys modifiers, CultureInfo culture, string? label) cacheKey = (key, modifiers, culture, label);

		if (_displayTextCache.TryGetValue(cacheKey, out string? displayText))
			return displayText;

		displayText = label is null ? FormatGesture(key, modifiers, culture) : FormatLabeledKey(label, modifiers, culture);

		_displayTextCache.TryAdd(cacheKey, displayText);

		return displayText;
	}

	// A punctuation key of the position set: the keys whose cap label depends on the layout, where a letter or a main-row digit shows its key name.
	private static bool IsPunctuation(KeyCode key)
	{
		return key
			is KeyCode.Semicolon
				or KeyCode.Equals
				or KeyCode.Comma
				or KeyCode.Minus
				or KeyCode.Period
				or KeyCode.Slash
				or KeyCode.Grave
				or KeyCode.LeftBracket
				or KeyCode.Backslash
				or KeyCode.RightBracket
				or KeyCode.Apostrophe
				or KeyCode.IntlBackslash;
	}

	private static string FormatLabeledKey(string label, ModifierKeys modifiers, CultureInfo culture)
	{
		string modifierText =
			s_modifierKeysConverter.ConvertTo(context: null, culture, value: modifiers, destinationType: typeof(string)) as string ?? string.Empty;

		return modifierText.Length == 0 ? label : $"{modifierText}+{label}";
	}

	private static string FormatGesture(Key key, ModifierKeys modifiers, CultureInfo culture)
	{
		try
		{
			return new KeyGesture(key, modifiers).GetDisplayStringForCulture(culture);
		}
		catch (NotSupportedException)
		{
			// WPF rejects this gesture; render its key and modifier text through the WPF converters instead.
			return FormatUnsupportedGesture(key, modifiers, culture);
		}
	}

	private static string FormatUnsupportedGesture(Key key, ModifierKeys modifiers, CultureInfo culture)
	{
		string keyText = s_keyConverter.ConvertTo(context: null, culture, value: key, destinationType: typeof(string)) as string ?? key.ToString();

		string modifierText =
			s_modifierKeysConverter.ConvertTo(context: null, culture, value: modifiers, destinationType: typeof(string)) as string ?? string.Empty;

		return modifierText.Length == 0 ? keyText : $"{modifierText}+{keyText}";
	}
}
