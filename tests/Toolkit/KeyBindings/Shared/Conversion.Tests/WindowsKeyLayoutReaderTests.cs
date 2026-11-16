using Nickelony.Toolkit.KeyBindings.Testing;

#if AVALONIA
namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.KeyBindings.Wpf.Tests;

#endif

/// <summary>
/// Pins the tables of the Windows keyboard and the read of a layout through the calls of the keyboard,
/// which the adapters share.
/// </summary>
/// <remarks>
/// <c>[TestClass]</c> is deliberate: the suite reads tables and touches no event pipeline of the toolkit.
/// </remarks>
[TestClass]
public sealed class WindowsKeyLayoutReaderTests
{
	private const nint UsLayout = 0x04090409;
	private const nint GermanLayout = 0x04070407;
	private const nint UkLayout = 0x08090809;

	[TestMethod]
	public void GetPosition_EveryScanCodeOfThePositionSet_NamesItsPlace()
	{
		Assert.HasCount(48, WindowsKeyTable.s_places);
		Assert.AreEqual(48, WindowsKeyTable.s_places.Select(place => place.Position).Distinct().Count(), "No place is listed twice.");
		Assert.AreEqual(48, WindowsKeyTable.s_places.Select(place => place.ScanCode).Distinct().Count(), "No scan code is listed twice.");

		foreach ((int scanCode, KeyCode position) in WindowsKeyTable.s_places)
			Assert.AreEqual(position, WindowsKeyTable.GetPosition(scanCode), $"0x{scanCode:X2}");
	}

	[TestMethod]
	[DataRow(0x01)] // Escape
	[DataRow(0x0E)] // Backspace
	[DataRow(0x0F)] // Tab
	[DataRow(0x1C)] // Enter
	[DataRow(0x1D)] // Control
	[DataRow(0x2A)] // Left Shift
	[DataRow(0x39)] // Space
	[DataRow(0x3B)] // F1
	[DataRow(0x47)] // Keypad 7
	[DataRow(0x73)] // The ABNT C1 key, which no US key has
	[DataRow(0x7D)] // The Japanese yen key, which no US key has
	[DataRow(0)]
	public void GetPosition_AScanCodeOutsideThePositionSet_NamesNoPlace(int scanCode) => Assert.IsNull(WindowsKeyTable.GetPosition(scanCode));

	[TestMethod]
	public void GetPosition_TheLettersAndTheDigitsAndTheExtraKey_SitWhereTheUsBlockPutsThem()
	{
		Assert.AreEqual(KeyCode.W, WindowsKeyTable.GetPosition(0x11));
		Assert.AreEqual(KeyCode.A, WindowsKeyTable.GetPosition(0x1E));
		Assert.AreEqual(KeyCode.Z, WindowsKeyTable.GetPosition(0x2C));
		Assert.AreEqual(KeyCode.D1, WindowsKeyTable.GetPosition(0x02));
		Assert.AreEqual(KeyCode.D0, WindowsKeyTable.GetPosition(0x0B));
		Assert.AreEqual(KeyCode.Grave, WindowsKeyTable.GetPosition(0x29));
		Assert.AreEqual(KeyCode.Backslash, WindowsKeyTable.GetPosition(0x2B));
		Assert.AreEqual(KeyCode.IntlBackslash, WindowsKeyTable.GetPosition(0x56));
	}

	[TestMethod]
	public void GetKey_EveryVirtualKeyOfAPlaceOnUsQwerty_IsThePlaceItself()
	{
		foreach ((_, KeyCode position) in WindowsKeyTable.s_places)
			Assert.AreEqual(position, WindowsKeyTable.GetKey((int)FakeWindowsKeyboard.GetUsVirtualKey(position)), position.ToString());
	}

	[TestMethod]
	[DataRow(0xDF, KeyCode.Oem8)]
	[DataRow(0xC1, KeyCode.AbntC1)]
	[DataRow(0xC2, KeyCode.AbntC2)]
	public void GetKey_AVirtualKeyThatNoPlaceOfTheUsBlockHas_IsStillAKeyOfTheModel(int virtualKey, KeyCode expected) =>
		Assert.AreEqual(expected, WindowsKeyTable.GetKey(virtualKey));

	[TestMethod]
	[DataRow(0)]
	[DataRow(0x08)] // Backspace
	[DataRow(0x70)] // F1
	[DataRow(0xE5)] // The processing key of an input method
	public void GetKey_AVirtualKeyOfNoPlace_IsNull(int virtualKey) => Assert.IsNull(WindowsKeyTable.GetKey(virtualKey));

	[TestMethod]
	public void Read_UsQwerty_GivesEveryPlaceItsOwnKeyAndLabelsThePunctuationCaps()
	{
		var keyboard = new FakeWindowsKeyboard(UsLayout);

		KeyLayout layout = WindowsKeyLayoutReader.Read(keyboard.Primitives, UsLayout);

		foreach ((_, KeyCode position) in WindowsKeyTable.s_places)
			Assert.AreEqual(position, layout.GetKey(position), position.ToString());

		Assert.AreEqual(";", layout.GetLabel(KeyCode.Semicolon));
		Assert.AreEqual("\\", layout.GetLabel(KeyCode.Backslash));
		Assert.IsNull(layout.GetLabel(KeyCode.A), "A letter shows its key name under every layout, so it takes no label.");
		Assert.IsNull(layout.GetLabel(KeyCode.D1), "A main-row digit shows its key name under every layout, so it takes no label.");
	}

	/// <summary>
	/// On a German layout under Windows the key at the backslash place is the one that the platform calls Slash,
	/// and its cap says the hash sign.
	/// </summary>
	[TestMethod]
	public void Read_AGermanLayout_GivesThePlaceTheKeyThePlatformReportsAndTheLabelOfItsCap()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(UsLayout).AddUsLayout(GermanLayout);

		keyboard
			.SetPlace(handle: GermanLayout, position: KeyCode.Y, virtualKey: 0x5A)
			.SetPlace(handle: GermanLayout, position: KeyCode.Z, virtualKey: 0x59)
			.SetPlace(handle: GermanLayout, position: KeyCode.Grave, virtualKey: 0xDC, label: "^")
			.SetPlace(handle: GermanLayout, position: KeyCode.Backslash, virtualKey: 0xBF, label: "#");

		KeyLayout layout = WindowsKeyLayoutReader.Read(keyboard.Primitives, GermanLayout);

		Assert.AreEqual(KeyCode.Z, layout.GetKey(KeyCode.Y));
		Assert.AreEqual(KeyCode.Y, layout.GetKey(KeyCode.Z));
		Assert.AreEqual(KeyCode.Backslash, layout.GetKey(KeyCode.Grave));
		Assert.AreEqual(KeyCode.Slash, layout.GetKey(KeyCode.Backslash));
		Assert.AreEqual("^", layout.GetLabel(KeyCode.Backslash));
		Assert.AreEqual("#", layout.GetLabel(KeyCode.Slash));
	}

	/// <summary>
	/// The key that a UK layout gives the grave place is a character that layouts reach by position, so it is a key
	/// and no place itself.
	/// </summary>
	[TestMethod]
	public void Read_AUkLayout_GivesTheGravePlaceTheOem8Key()
	{
		FakeWindowsKeyboard keyboard = new FakeWindowsKeyboard(UsLayout).AddUsLayout(UkLayout);

		keyboard
			.SetPlace(handle: UkLayout, position: KeyCode.Grave, virtualKey: 0xDF, label: "`")
			.SetPlace(handle: UkLayout, position: KeyCode.Apostrophe, virtualKey: 0xC0, label: "'")
			.SetPlace(handle: UkLayout, position: KeyCode.Backslash, virtualKey: 0xDE, label: "#")
			.SetPlace(handle: UkLayout, position: KeyCode.IntlBackslash, virtualKey: 0xDC, label: "\\");

		KeyLayout layout = WindowsKeyLayoutReader.Read(keyboard.Primitives, UkLayout);

		Assert.AreEqual(KeyCode.Oem8, layout.GetKey(KeyCode.Grave));
		Assert.AreEqual(KeyCode.Grave, layout.GetKey(KeyCode.Apostrophe));
		Assert.AreEqual(KeyCode.Apostrophe, layout.GetKey(KeyCode.Backslash));
		Assert.AreEqual(KeyCode.Backslash, layout.GetKey(KeyCode.IntlBackslash));
		Assert.AreEqual("#", layout.GetLabel(KeyCode.Apostrophe));
	}

	[TestMethod]
	public void Read_APlaceThatTheLayoutFillsWithNoKeyOfTheModel_IsLeftOut()
	{
		var keyboard = new FakeWindowsKeyboard(UsLayout);

		keyboard.SetPlace(handle: UsLayout, position: KeyCode.Q, virtualKey: 0x08).SetPlace(UsLayout, KeyCode.W, 0);

		KeyLayout layout = WindowsKeyLayoutReader.Read(keyboard.Primitives, UsLayout);

		Assert.IsNull(layout.GetKey(KeyCode.Q), "A virtual key that is no key of the model leaves the place positional.");
		Assert.IsNull(layout.GetKey(KeyCode.W), "A place that the layout fills with no virtual key is positional too.");
		Assert.AreEqual(KeyCode.E, layout.GetKey(KeyCode.E));
	}

	/// <summary>
	/// The smoke test reads the layout of the machine and asserts what every layout shares: a letter place holds a key
	/// of the model.
	/// </summary>
	[TestMethod]
	public void Read_TheLayoutOfTheMachine_FillsThePlacesOfTheLetters()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("The calls of the Windows keyboard exist on Windows only.");
			return;
		}

		KeyboardLayoutPrimitives primitives = KeyboardLayoutPrimitives.Windows;

		KeyLayout layout = WindowsKeyLayoutReader.Read(primitives, primitives.GetLayout(0));

		foreach (KeyCode position in new[] { KeyCode.A, KeyCode.S, KeyCode.D, KeyCode.W, KeyCode.D1 })
			Assert.IsNotNull(layout.GetKey(position), $"The active layout of the machine gives the place {position} no key.");
	}
}
