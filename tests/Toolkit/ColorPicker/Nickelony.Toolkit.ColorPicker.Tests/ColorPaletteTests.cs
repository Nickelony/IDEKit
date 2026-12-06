using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Tests;

[TestClass]
public sealed class ColorPaletteTests
{
	private static readonly ArgbColor s_red = ArgbColor.FromRgb(255, 0, 0);
	private static readonly ArgbColor s_green = ArgbColor.FromRgb(0, 255, 0);

	[TestMethod]
	public void TheConstructor_KeepsTheNameTheFlagAndTheSlotsInOrder()
	{
		var palette = new ColorPalette("Custom", [s_red, null, s_green], isEditable: true);

		Assert.AreEqual("Custom", palette.Name);
		Assert.IsTrue(palette.IsEditable);
		Assert.AreSequenceEqual([s_red, null, s_green], palette.Slots);
	}

	[TestMethod]
	public void ThePalette_IsNotEditableUnlessAsked() => Assert.IsFalse(new ColorPalette("Basic", [s_red]).IsEditable);

	[TestMethod]
	public void TheConstructor_RejectsANullNameAndNullSlots()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new ColorPalette(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => new ColorPalette("Basic", null!));
	}

	[TestMethod]
	public void SetSlot_ReplacesTheSlotAndRaisesChangedOnce()
	{
		var palette = new ColorPalette("Custom", [null, null]);
		int changes = 0;
		palette.Changed += (_, _) => changes++;

		palette.SetSlot(1, s_green);

		Assert.AreEqual(s_green, palette.Slots[1]);
		Assert.IsNull(palette.Slots[0]);
		Assert.AreEqual(1, changes);
	}

	[TestMethod]
	public void SetSlot_RaisesNothingWhenTheColorIsTheSame()
	{
		var palette = new ColorPalette("Custom", [s_red, null]);
		int changes = 0;
		palette.Changed += (_, _) => changes++;

		palette.SetSlot(0, s_red);
		palette.SetSlot(1, null);

		Assert.AreEqual(0, changes);
	}

	[TestMethod]
	public void SetSlot_EmptiesASlotWithNull()
	{
		var palette = new ColorPalette("Custom", [s_red]);

		palette.SetSlot(0, null);

		Assert.IsNull(palette.Slots[0]);
	}

	[TestMethod]
	public void SetSlot_LeavesAListThatWasReadEarlierAsItWas()
	{
		var palette = new ColorPalette("Custom", [s_red]);
		IReadOnlyList<ArgbColor?> before = palette.Slots;

		palette.SetSlot(0, s_green);

		Assert.AreEqual(s_red, before[0]);
		Assert.AreEqual(s_green, palette.Slots[0]);
	}

	[TestMethod]
	public void Slots_ACastOfTheList_ReachesNoStorageOfThePalette()
	{
		var palette = new ColorPalette("Custom", [s_red, s_green]);

		Assert.IsNotInstanceOfType<ArgbColor?[]>(palette.Slots);

		IList<ArgbColor?> asList = (IList<ArgbColor?>)palette.Slots;

		Assert.IsTrue(asList.IsReadOnly);
		Assert.ThrowsExactly<NotSupportedException>(() => asList[0] = s_green);
		Assert.AreEqual(s_red, palette.Slots[0]);
	}

	[TestMethod]
	public void SetSlot_AndReplace_AlsoGiveAListThatACastCannotWrite()
	{
		var palette = new ColorPalette("Custom", [s_red]);

		palette.SetSlot(0, s_green);

		Assert.IsNotInstanceOfType<ArgbColor?[]>(palette.Slots);

		palette.Replace([s_red, s_green]);

		Assert.IsNotInstanceOfType<ArgbColor?[]>(palette.Slots);
		Assert.IsTrue(((IList<ArgbColor?>)palette.Slots).IsReadOnly);
	}

	[TestMethod]
	public void SetSlot_RejectsAnIndexOutsideTheSlots()
	{
		var palette = new ColorPalette("Custom", [s_red]);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => palette.SetSlot(-1, s_red));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => palette.SetSlot(1, s_red));
	}

	[TestMethod]
	public void Replace_ChangesTheNumberOfSlotsAndRaisesChangedOnce()
	{
		var palette = new ColorPalette("Recent", [s_red]);
		int changes = 0;
		palette.Changed += (_, _) => changes++;

		palette.Replace([s_green, s_red, null]);

		Assert.AreSequenceEqual([s_green, s_red, null], palette.Slots);
		Assert.AreEqual(1, changes);
	}

	[TestMethod]
	public void Replace_RaisesNothingForTheSameSlots()
	{
		var palette = new ColorPalette("Recent", [s_red, null]);
		int changes = 0;
		palette.Changed += (_, _) => changes++;

		palette.Replace([s_red, null]);

		Assert.AreEqual(0, changes);
	}

	[TestMethod]
	public void Replace_RejectsNullSlots() => Assert.ThrowsExactly<ArgumentNullException>(() => new ColorPalette("Recent", []).Replace(null!));
}
