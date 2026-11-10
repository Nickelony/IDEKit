using System.Text.RegularExpressions;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Benchmarks;

/// <summary>Builds the key binding catalogs the benchmarks run over.</summary>
/// <remarks>
/// The first chords have one stroke, and the rest have two strokes under first strokes that no command binds alone, so the catalog
/// holds no prefix conflict however large it grows.
/// </remarks>
internal static partial class KeyBindingWorkloads
{
	private static readonly KeyModifiers[] s_singleStrokeModifiers =
	[
		KeyModifiers.Control,
		KeyModifiers.Alt,
		KeyModifiers.Control | KeyModifiers.Shift,
		KeyModifiers.Control | KeyModifiers.Alt,
	];

	private static readonly KeyCode[] s_keys =
	[
		.. Enum.GetValues<KeyCode>().Where(key => LetterDigitOrFunctionKey().IsMatch(key.ToString())).OrderBy(key => (int)key),
	];

	/// <summary>The id of the command at <paramref name="index"/>.</summary>
	internal static string CommandId(int index) => $"command.{index}";

	/// <summary>The default chord of the command at <paramref name="index"/>; no two indexes share a chord.</summary>
	internal static KeyChord DefaultChord(int index)
	{
		int singleStrokeCount = s_keys.Length * s_singleStrokeModifiers.Length;

		if (index < singleStrokeCount)
			return new KeyChord(new KeyStroke(s_keys[index % s_keys.Length], s_singleStrokeModifiers[index / s_keys.Length]));

		int pairIndex = index - singleStrokeCount;

		return new KeyChord(
			new KeyStroke(s_keys[pairIndex / s_keys.Length], KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift),
			new KeyStroke(s_keys[pairIndex % s_keys.Length], KeyModifiers.Control)
		);
	}

	/// <summary>A chord that no command of any catalog from <see cref="CreateCatalog"/> binds, and that is a prefix of none.</summary>
	internal static KeyChord UnboundChord(int variant) =>
		new(new KeyStroke(s_keys[variant % s_keys.Length], KeyModifiers.Control | KeyModifiers.Meta));

	internal static KeyBindingCatalog CreateCatalog(int commandCount)
	{
		return new([
			.. Enumerable
				.Range(0, commandCount)
				.Select(index => new KeyBindingDescriptor(CommandId(index), KeyBindingRemappingPolicy.Remappable, DefaultChord(index))),
		]);
	}

	internal static KeyBindingService CreateService(int commandCount) => new(CreateCatalog(commandCount), new MemoryKeyBindingOverrideStore());

	[GeneratedRegex("^([A-Z]|D[0-9]|F[0-9]{1,2})$", RegexOptions.CultureInvariant)]
	private static partial Regex LetterDigitOrFunctionKey();
}
