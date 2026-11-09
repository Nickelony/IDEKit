#if AVALONIAKEYBINDINGS
using Avalonia.Input;
using PlatformModifierKeys = Avalonia.Input.KeyModifiers;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

#else
using System.Windows.Input;
using PlatformModifierKeys = System.Windows.Input.ModifierKeys;

namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

#endif // AVALONIAKEYBINDINGS

/// <summary>Pins the key and modifier conversions of the adapter <see cref="KeyCodeConversion"/>, which both toolkits share.</summary>
/// <remarks>
/// <c>[TestClass]</c> is deliberate: the suite maps values without touching the event pipeline of the toolkit, so it needs no STA thread.
/// The key table of each toolkit, which names its own keys, lives in the engine half of the class.
/// </remarks>
[TestClass]
public sealed partial class KeyCodeConversionTests
{
#if AVALONIAKEYBINDINGS
	private const PlatformModifierKeys PlatformMeta = PlatformModifierKeys.Meta;
#else
	private const PlatformModifierKeys PlatformMeta = PlatformModifierKeys.Windows;
#endif

	[TestMethod]
	[DataRow(Key.S, KeyCode.S)]
	[DataRow(Key.F9, KeyCode.F9)]
	[DataRow(Key.F12, KeyCode.F12)]
	[DataRow(Key.D1, KeyCode.D1)]
	[DataRow(Key.NumPad5, KeyCode.NumPad5)]
	[DataRow(Key.Left, KeyCode.Left)]
	[DataRow(Key.Delete, KeyCode.Delete)]
	[DataRow(Key.Enter, KeyCode.Enter)]
	[DataRow(Key.OemQuestion, KeyCode.Slash)]
	[DataRow(Key.OemComma, KeyCode.Comma)]
	[DataRow(Key.OemPeriod, KeyCode.Period)]
	[DataRow(Key.OemTilde, KeyCode.Grave)]
	public void ToKeyCode_KnownKeys_ReturnsExpectedCode(Key key, KeyCode expected) => Assert.AreEqual(expected, KeyCodeConversion.ToKeyCode(key));

	[TestMethod]
	public void ToKeyCode_UnbindableKeys_ReturnNull()
	{
		foreach ((Key key, string reason) in s_unbindableKeys)
			Assert.IsNull(KeyCodeConversion.ToKeyCode(key), $"Key.{key} is listed as unbindable ({reason}) but converts to a key code.");
	}

	[TestMethod]
	public void ToKeyCode_UnbindableKeys_ListEachKeyOnceWithItsReason()
	{
		Assert.AreEqual(s_unbindableKeys.Length, s_unbindableKeys.Select(entry => entry.Key).Distinct().Count(), "A key is listed twice.");
		Assert.IsFalse(s_unbindableKeys.Any(entry => string.IsNullOrWhiteSpace(entry.Reason)), "A listed key has no reason.");
	}

	[TestMethod]
	public void ToKeyCode_EveryDefinedKey_IsMappedOrListedAsUnbindable()
	{
		HashSet<Key> listed = [.. s_unbindableKeys.Select(entry => entry.Key)];

		string[] undecided =
		[
			.. Enum.GetValues<Key>().Distinct().Where(key => KeyCodeConversion.ToKeyCode(key) is null && !listed.Contains(key)).Select(NamesOf),
		];

		Assert.IsEmpty(
			undecided,
			$"{string.Join(", ", undecided)} converts to no key code and is not listed as unbindable. Map it in KeyCodeConversionTable, or list it in s_unbindableKeys with the reason it cannot be the primary key of a binding."
		);
	}

	// Names every member that shares the value, because the alias members of the enum give one value several names.
	private static string NamesOf(Key key) => "Key." + string.Join('/', Enum.GetNames<Key>().Where(name => Enum.Parse<Key>(name) == key));

	[TestMethod]
	[DataRow(PlatformModifierKeys.None, KeyModifiers.None)]
	[DataRow(PlatformModifierKeys.Control, KeyModifiers.Control)]
	[DataRow(PlatformModifierKeys.Alt | PlatformModifierKeys.Shift | PlatformMeta, KeyModifiers.Alt | KeyModifiers.Shift | KeyModifiers.Meta)]
	public void ToKeyModifiers_ReturnsNeutralFlags(PlatformModifierKeys modifiers, KeyModifiers expected) =>
		Assert.AreEqual(expected, KeyCodeConversion.ToKeyModifiers(modifiers));

	[TestMethod]
	public void ToKeyModifiers_UndefinedBits_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => KeyCodeConversion.ToKeyModifiers((PlatformModifierKeys)16));

	[TestMethod]
	public void ToKeyModifiers_EveryDefinedCombination_MapsEachFlagToItsNeutralFlag()
	{
		for (int mask = 0; mask < 16; mask++)
		{
			var modifiers = (PlatformModifierKeys)mask;
			var converted = KeyCodeConversion.ToKeyModifiers(modifiers);

			string combination = $"The 0b{Convert.ToString(mask, 2).PadLeft(4, '0')} combination";

			Assert.AreEqual(modifiers.HasFlag(PlatformModifierKeys.Alt), converted.HasFlag(KeyModifiers.Alt), $"{combination} does not map Alt.");

			Assert.AreEqual(
				modifiers.HasFlag(PlatformModifierKeys.Control),
				converted.HasFlag(KeyModifiers.Control),
				$"{combination} does not map Control."
			);

			Assert.AreEqual(
				modifiers.HasFlag(PlatformModifierKeys.Shift),
				converted.HasFlag(KeyModifiers.Shift),
				$"{combination} does not map Shift."
			);

			Assert.AreEqual(modifiers.HasFlag(PlatformMeta), converted.HasFlag(KeyModifiers.Meta), $"{combination} does not map Meta.");
		}
	}
}
