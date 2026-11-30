using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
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
/// WPF's key and modifier converters return the same text for every culture, so the formatter writes the words of
/// the culture itself: the <see cref="KeyNameProfile"/> of the configured culture, or the one that
/// <see cref="WithNames"/> gives, replaces the modifier and the key text of WPF, and WPF's text stays for a key or
/// a modifier the profile does not name.
/// <c>Ctrl+Delete</c> reads <c>Strg+Entf</c> for a German culture. A culture the package has no names for, such as
/// English, leaves the text of WPF.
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

	// The order in which WPF's modifier converter lists the flags.
	private static readonly (ModifierKeys Flag, KeyModifiers Modifier)[] s_modifierOrder =
	[
		(ModifierKeys.Control, KeyModifiers.Control),
		(ModifierKeys.Alt, KeyModifiers.Alt),
		(ModifierKeys.Shift, KeyModifiers.Shift),
		(ModifierKeys.Windows, KeyModifiers.Meta),
	];
	private static readonly ConcurrentDictionary<KeyNameProfile, DesktopKeyDisplayTextFormatter> s_gestureFormatters = new();

	// The rendered text of a gesture, keyed by key, modifiers, culture, names, and the label of the cap. Formatting allocates a
	// KeyGesture and, for a stroke WPF rejects, costs an exception, so the memo keeps one render per key/modifier/culture/names/label.

	// The label belongs to the key, because a memo keyed by the key alone would serve the text of an earlier layout. The key space
	// is bounded, so the cache needs no eviction; equal-named cultures dedup by value, and a language has one shared profile.
	private readonly ConcurrentDictionary<(KeyCode Key, KeyModifiers Modifiers, CultureInfo Culture, KeyNameProfile Names, string? Label), string> _displayTextCache =
		new();

	private readonly CultureInfo? _culture;
	private readonly KeyNameProfile? _names;

	/// <summary>Creates a formatter that writes the words of the language of a culture.</summary>
	/// <param name="culture">
	/// The culture that renders the gesture and selects the <see cref="KeyNameProfile"/>; when <see langword="null"/>,
	/// the current culture is used at each call.
	/// </param>
	public KeyGestureDisplayTextFormatter(CultureInfo? culture = null) => _culture = culture;

	private KeyGestureDisplayTextFormatter(CultureInfo? culture, KeyNameProfile names)
	{
		_culture = culture;
		_names = names;
	}

	/// <summary>
	/// A formatter that renders each stroke with the words of the culture that is current at the time of the call.
	/// </summary>
	public static KeyGestureDisplayTextFormatter CurrentCulture { get; } = new();

	/// <summary>Returns a formatter that writes the words of a name profile instead of the words of a culture.</summary>
	/// <param name="names">
	/// The words to write for the modifiers and the named keys, such as the names that
	/// <see cref="KeyLayoutSource.ReadKeyNames"/> reads from the keyboard layout.
	/// </param>
	/// <returns>
	/// A formatter that renders as this one does, with <paramref name="names"/> in place of the names of the culture, so
	/// the current culture plays no part in which words it writes.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="names"/> is <see langword="null"/>.</exception>
	public KeyGestureDisplayTextFormatter WithNames(KeyNameProfile names)
	{
		ArgumentNullException.ThrowIfNull(names);

		return new(_culture, names);
	}

	/// <inheritdoc/>
	protected override string GetStrokeText(KeyStroke keyStroke, KeyLayout? layout)
	{
		CultureInfo culture = _culture ?? CultureInfo.CurrentCulture;
		KeyNameProfile names = _names ?? KeyNameProfile.ForCulture(culture);

		// A gesture has no WPF key, so the Windows text of the desktop formatter names it, with the words of the names.
		if (keyStroke.IsGesture)
			return s_gestureFormatters.GetOrAdd(names, static names => new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.Windows, names))
				.GetDisplayText(keyStroke, layout);

		string? label = IsPunctuation(keyStroke.Key) ? layout?.GetLabel(keyStroke.Key) : null;

		// The read and the store are separate instead of GetOrAdd so the common hit costs no closure
		// allocation; a lost race only recomputes the same text.
		(KeyCode Key, KeyModifiers Modifiers, CultureInfo Culture, KeyNameProfile Names, string? Label) cacheKey =
			(keyStroke.Key, keyStroke.Modifiers, culture, names, label);

		if (_displayTextCache.TryGetValue(cacheKey, out string? displayText))
			return displayText;

		displayText = Format(keyStroke, culture, names, label);

		_displayTextCache.TryAdd(cacheKey, displayText);

		return displayText;
	}

	private static string Format(KeyStroke keyStroke, CultureInfo culture, KeyNameProfile names, string? label)
	{
		Key key = KeyCodeConversion.ToWpfKey(keyStroke.Key);
		ModifierKeys modifiers = KeyCodeConversion.ToWpfModifierKeys(keyStroke.Modifiers);

		string wpfText = label is null ? FormatGesture(key, modifiers, culture) : FormatLabeledKey(label, modifiers, culture);

		// WPF's own text stays unless the names spell a modifier of the stroke or its key.
		string? keyName = label is null && names.KeyNames.TryGetValue(keyStroke.Key, out string? name) ? name : null;

		if (keyName is null && !names.ModifierNames.Keys.Any(modifier => (keyStroke.Modifiers & modifier) != KeyModifiers.None))
			return wpfText;

		string wpfModifierText = ConvertModifiers(modifiers, culture);
		string wpfKeyText = wpfText.StartsWith(wpfModifierText + "+", StringComparison.Ordinal) ? wpfText[(wpfModifierText.Length + 1)..] : wpfText;

		return JoinModifiers(modifiers, culture, names) + (keyName ?? wpfKeyText);
	}

	// The modifiers in the order of WPF's converter, each as the names spell it or as WPF does, each followed by a plus sign.
	private static string JoinModifiers(ModifierKeys modifiers, CultureInfo culture, KeyNameProfile names)
	{
		var text = new StringBuilder();

		foreach ((ModifierKeys flag, KeyModifiers modifier) in s_modifierOrder)
		{
			if ((modifiers & flag) == ModifierKeys.None)
				continue;

			text.Append(names.ModifierNames.TryGetValue(modifier, out string? name) ? name : ConvertModifiers(flag, culture)).Append('+');
		}

		return text.ToString();
	}

	private static string ConvertModifiers(ModifierKeys modifiers, CultureInfo culture) =>
		s_modifierKeysConverter.ConvertTo(context: null, culture, value: modifiers, destinationType: typeof(string)) as string ?? string.Empty;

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
		string modifierText = ConvertModifiers(modifiers, culture);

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

		string modifierText = ConvertModifiers(modifiers, culture);

		return modifierText.Length == 0 ? keyText : $"{modifierText}+{keyText}";
	}
}
