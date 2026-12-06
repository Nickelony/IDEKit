using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins <see cref="PrimaryModifierProfile"/>: the Windows and Linux presets use Control, the macOS preset uses Meta,
/// the modifier is a single defined flag, and <see cref="PrimaryModifierProfile.Stroke"/> resolves a primary-relative
/// stroke that a host can declare as a catalog default.
/// </summary>
[TestClass]
public sealed class PrimaryModifierProfileTests
{
	[TestMethod]
	public void WindowsAndLinux_UseControl()
	{
		Assert.AreEqual(KeyModifiers.Control, PrimaryModifierProfile.Windows.Modifier);
		Assert.AreEqual(KeyModifiers.Control, PrimaryModifierProfile.Linux.Modifier);
	}

	[TestMethod]
	public void MacOS_UsesMeta() => Assert.AreEqual(KeyModifiers.Meta, PrimaryModifierProfile.MacOS.Modifier);

	[TestMethod]
	public void ForCurrentPlatform_IsThePresetOfTheRunningOperatingSystem()
	{
		PrimaryModifierProfile expected =
			OperatingSystem.IsMacOS() ? PrimaryModifierProfile.MacOS
			: OperatingSystem.IsWindows() ? PrimaryModifierProfile.Windows
			: PrimaryModifierProfile.Linux;

		Assert.AreSame(expected, PrimaryModifierProfile.ForCurrentPlatform);
	}

	[TestMethod]
	public void MacOS_Stroke_ResolvesToMeta() =>
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Meta), PrimaryModifierProfile.MacOS.Stroke(KeyCode.S));

	[TestMethod]
	public void ToString_NamesTheModifier() => Assert.Contains("Modifier = Meta", PrimaryModifierProfile.MacOS.ToString());

	[TestMethod]
	public void Equals_ChangedModifier_IsNotEqual() =>
		Assert.AreNotEqual(PrimaryModifierProfile.Windows, PrimaryModifierProfile.Windows with { Modifier = KeyModifiers.Meta });

	[TestMethod]
	public void Equals_SameModifier_IsEqual()
	{
		Assert.AreEqual(new PrimaryModifierProfile { Modifier = KeyModifiers.Meta }, PrimaryModifierProfile.MacOS);
		Assert.AreEqual(new PrimaryModifierProfile(), PrimaryModifierProfile.Windows);
	}

	[TestMethod]
	[DataRow(KeyModifiers.None)]
	[DataRow(KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow(KeyModifiers.Alt | KeyModifiers.Control | KeyModifiers.Shift | KeyModifiers.Meta)]
	[DataRow((KeyModifiers)16)]
	public void Modifier_NotExactlyOneDefinedFlag_Throws(KeyModifiers modifier) =>
		Assert.ThrowsExactly<ArgumentException>(() => new PrimaryModifierProfile { Modifier = modifier });

	[TestMethod]
	[DataRow(KeyModifiers.Control)]
	[DataRow(KeyModifiers.Alt)]
	[DataRow(KeyModifiers.Shift)]
	[DataRow(KeyModifiers.Meta)]
	public void Modifier_EveryDefinedSingleFlagIsAccepted(KeyModifiers modifier) =>
		Assert.AreEqual(modifier, new PrimaryModifierProfile { Modifier = modifier }.Modifier);

	[TestMethod]
	public void Stroke_AppliesThePrimaryModifier() =>
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), PrimaryModifierProfile.Windows.Stroke(KeyCode.S));

	[TestMethod]
	public void Stroke_AdditionalModifiersAreCombinedWithThePrimaryModifier()
	{
		Assert.AreEqual(
			new KeyStroke(KeyCode.S, KeyModifiers.Control | KeyModifiers.Shift),
			PrimaryModifierProfile.Windows.Stroke(KeyCode.S, KeyModifiers.Shift)
		);
	}

	[TestMethod]
	public void Stroke_ConvertsImplicitlyToAOneStrokeChord()
	{
		KeyChord chord = PrimaryModifierProfile.Windows.Stroke(KeyCode.S);

		Assert.AreEqual(1, chord.StrokeCount);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), chord.Strokes[0]);
	}

	[TestMethod]
	public void Stroke_ChordsComposeFromPrimaryStrokes()
	{
		KeyChord chord = new(PrimaryModifierProfile.Windows.Stroke(KeyCode.K), PrimaryModifierProfile.Windows.Stroke(KeyCode.S));

		Assert.AreEqual(2, chord.StrokeCount);
		Assert.AreEqual(new KeyStroke(KeyCode.K, KeyModifiers.Control), chord.Strokes[0]);
		Assert.AreEqual(new KeyStroke(KeyCode.S, KeyModifiers.Control), chord.Strokes[1]);
	}

	[TestMethod]
	public void Stroke_DeclaresADescriptorDefault()
	{
		var descriptor = new KeyBindingDescriptor(
			TestCommand.Save,
			KeyBindingRemappingPolicy.Remappable,
			PrimaryModifierProfile.Windows.Stroke(KeyCode.S)
		);

		Assert.AreEqual(new KeyChord(new KeyStroke(KeyCode.S, KeyModifiers.Control)), descriptor.DefaultBindings[0]);
	}

	[TestMethod]
	public void Stroke_UndefinedKey_Throws() => Assert.ThrowsExactly<ArgumentException>(() => PrimaryModifierProfile.Windows.Stroke(default));

	[TestMethod]
	public void Stroke_TheDoubleTapOfAModifier_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => PrimaryModifierProfile.Windows.Stroke(KeyCode.ControlDoubleTap));
		Assert.ThrowsExactly<ArgumentException>(() => PrimaryModifierProfile.MacOS.Stroke(KeyCode.ShiftDoubleTap, KeyModifiers.Shift));
	}

	[TestMethod]
	public void Stroke_AdditionalModifiersWithUndefinedBits_Throws()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() =>
			PrimaryModifierProfile.Windows.Stroke(KeyCode.S, (KeyModifiers)16)
		);

		// The diagnostic names the caller's parameter, not the internal KeyStroke constructor's.
		Assert.AreEqual("additionalModifiers", exception.ParamName);
	}
}
