using Avalonia.Input;

namespace Nickelony.Toolkit.KeyBindings.Avalonia.Tests;

/// <summary>
/// Pins the table that maps the physical key of an Avalonia key event to a place of the position set.
/// </summary>
[TestClass]
public sealed class PhysicalKeyConversionTests
{
	[TestMethod]
	[DataRow(PhysicalKey.A, KeyCode.A)]
	[DataRow(PhysicalKey.W, KeyCode.W)]
	[DataRow(PhysicalKey.Z, KeyCode.Z)]
	[DataRow(PhysicalKey.Digit0, KeyCode.D0)]
	[DataRow(PhysicalKey.Digit1, KeyCode.D1)]
	[DataRow(PhysicalKey.Digit9, KeyCode.D9)]
	[DataRow(PhysicalKey.Minus, KeyCode.Minus)]
	[DataRow(PhysicalKey.Equal, KeyCode.Equals)]
	[DataRow(PhysicalKey.BracketLeft, KeyCode.LeftBracket)]
	[DataRow(PhysicalKey.BracketRight, KeyCode.RightBracket)]
	[DataRow(PhysicalKey.Backslash, KeyCode.Backslash)]
	[DataRow(PhysicalKey.Semicolon, KeyCode.Semicolon)]
	[DataRow(PhysicalKey.Quote, KeyCode.Apostrophe)]
	[DataRow(PhysicalKey.Backquote, KeyCode.Grave)]
	[DataRow(PhysicalKey.Comma, KeyCode.Comma)]
	[DataRow(PhysicalKey.Period, KeyCode.Period)]
	[DataRow(PhysicalKey.Slash, KeyCode.Slash)]
	[DataRow(PhysicalKey.IntlBackslash, KeyCode.IntlBackslash)]
	public void ToPosition_AKeyOfThePositionSet_NamesThePlaceThatUsQwertyGivesIt(PhysicalKey physicalKey, KeyCode expected) =>
		Assert.AreEqual(expected, PhysicalKeyConversion.ToPosition(physicalKey));

	[TestMethod]
	public void ToPosition_EveryLetterAndDigit_NamesItsOwnPlace()
	{
		for (int index = 0; index < 26; index++)
			Assert.AreEqual(KeyCode.A + index, PhysicalKeyConversion.ToPosition(PhysicalKey.A + index), $"The letter {(char)('A' + index)}.");

		for (int index = 0; index < 10; index++)
			Assert.AreEqual(KeyCode.D0 + index, PhysicalKeyConversion.ToPosition(PhysicalKey.Digit0 + index), $"The digit {index}.");
	}

	/// <summary>
	/// Each key outside the main block is the same key on every layout, and the Brazilian and the Japanese keys sit
	/// at no place of the US block.
	/// </summary>
	[TestMethod]
	[DataRow(PhysicalKey.None)]
	[DataRow(PhysicalKey.IntlRo)]
	[DataRow(PhysicalKey.IntlYen)]
	[DataRow(PhysicalKey.Space)]
	[DataRow(PhysicalKey.Enter)]
	[DataRow(PhysicalKey.Tab)]
	[DataRow(PhysicalKey.Escape)]
	[DataRow(PhysicalKey.F1)]
	[DataRow(PhysicalKey.ArrowLeft)]
	[DataRow(PhysicalKey.NumPad1)]
	[DataRow(PhysicalKey.NumPadAdd)]
	[DataRow(PhysicalKey.ShiftLeft)]
	[DataRow(PhysicalKey.ControlLeft)]
	[DataRow(PhysicalKey.MediaPlayPause)]
	public void ToPosition_AKeyOutsideThePositionSet_NamesNoPlace(PhysicalKey physicalKey) =>
		Assert.IsNull(PhysicalKeyConversion.ToPosition(physicalKey));

	[TestMethod]
	public void ToPosition_NamesEachPlaceOfThePositionSetOnce()
	{
		HashSet<KeyCode> places = [];

		foreach (PhysicalKey physicalKey in Enum.GetValues<PhysicalKey>())
		{
			if (PhysicalKeyConversion.ToPosition(physicalKey) is { } place)
				Assert.IsTrue(places.Add(place), $"{place} is named by two physical keys.");
		}

		Assert.HasCount(48, places);
	}
}
