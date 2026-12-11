using System.Text.RegularExpressions;
using Nickelony.Toolkit.KeyBindings;

namespace Nickelony.Benchmarks;

/// <summary>Builds the key binding catalogs the benchmarks run over.</summary>
/// <remarks>
/// Every tenth command has a two-stroke chord, so a catalog of any size from ten
/// commands up holds one. The other commands have one stroke while single-stroke chords last, and then two strokes.
/// The first strokes of the two-stroke chords are bound by no command alone, so the catalog holds no prefix conflict
/// however large it grows.
/// </remarks>
internal static partial class KeyBindingWorkloads
{
	private const int TwoStrokeInterval = 10;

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

	/// <summary>
	/// The index of a command whose default chord has two strokes, in a catalog
	/// of at least <see cref="TwoStrokeInterval"/> commands.
	/// </summary>
	internal static int TwoStrokeCommandIndex => TwoStrokeInterval - 1;

	/// <summary>The id of the command at <paramref name="index"/>.</summary>
	internal static string CommandId(int index) => $"command.{index}";

	/// <summary>
	/// The default chord of the command at <paramref name="index"/>; the catalog constructor rejects two commands
	/// that share a chord.
	/// </summary>
	internal static KeyChord DefaultChord(int index)
	{
		int singleStrokeCount = s_keys.Length * s_singleStrokeModifiers.Length;
		int singleStrokeSlot = index - (index / TwoStrokeInterval);

		bool isTwoStrokeSlot = index % TwoStrokeInterval == TwoStrokeInterval - 1;

		if (!isTwoStrokeSlot && singleStrokeSlot < singleStrokeCount)
			return new KeyChord(new KeyStroke(s_keys[singleStrokeSlot % s_keys.Length], s_singleStrokeModifiers[singleStrokeSlot / s_keys.Length]));

		int pairIndex = isTwoStrokeSlot ? index / TwoStrokeInterval : index;

		return new KeyChord(
			new KeyStroke(s_keys[pairIndex / s_keys.Length], KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift),
			new KeyStroke(s_keys[pairIndex % s_keys.Length], KeyModifiers.Control)
		);
	}

	/// <summary>
	/// A chord that no command of any catalog from <see cref="CreateCatalog"/> binds, and that is a prefix of none.
	/// </summary>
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

	/// <summary>Fails the benchmark setup when a workload does not have the shape its benchmark name claims.</summary>
	internal static void Require(bool condition, string what)
	{
		if (!condition)
			throw new InvalidOperationException($"The workload does not measure what the benchmark name says: {what}.");
	}

	internal static KeyBindingService CreateService(int commandCount) =>
		KeyBindingService.CreateAsync(CreateCatalog(commandCount), new InMemoryKeyBindingOverrideStore()).GetAwaiter().GetResult();

	[GeneratedRegex("^([A-Z]|D[0-9]|F[0-9]{1,2})$", RegexOptions.CultureInvariant)]
	private static partial Regex LetterDigitOrFunctionKey();
}
