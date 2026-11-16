namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins <see cref="KeyDisplayProfile"/>: the neutral default carries the canonical labels, and every member,
/// including the modifier order and the key text overrides, participates in equality.
/// </summary>
[TestClass]
public sealed class KeyDisplayProfileTests
{
	[TestMethod]
	public void ForCurrentPlatform_IsThePresetOfTheRunningOperatingSystem()
	{
		KeyDisplayProfile expected =
			OperatingSystem.IsMacOS() ? KeyDisplayProfile.MacOS
			: OperatingSystem.IsWindows() ? KeyDisplayProfile.Windows
			: KeyDisplayProfile.Linux;

		Assert.AreSame(expected, KeyDisplayProfile.ForCurrentPlatform);
	}

	[TestMethod]
	public void MacOS_RendersAStrokeWithTheCommandGlyph()
	{
		Assert.AreEqual(
			"⌘S",
			new DesktopKeyDisplayTextFormatter(KeyDisplayProfile.MacOS).GetDisplayText(new KeyStroke(KeyCode.S, KeyModifiers.Meta))
		);
	}

	[TestMethod]
	public void Equals_EqualValues_AreEqual()
	{
		Assert.AreEqual(KeyDisplayProfile.Windows, KeyDisplayProfile.Windows);
		Assert.AreEqual(KeyDisplayProfile.Windows, KeyDisplayProfile.Windows with { });
		Assert.AreEqual(new KeyDisplayProfile(), new KeyDisplayProfile());
	}

	[TestMethod]
	public void BareInstance_CarriesTheCanonicalNeutralLabels()
	{
		var neutral = new KeyDisplayProfile();

		Assert.AreEqual("Control", neutral.ControlLabel);
		Assert.AreEqual("Shift", neutral.ShiftLabel);
		Assert.AreEqual("Alt", neutral.AltLabel);
		Assert.AreEqual("Meta", neutral.MetaLabel);
		Assert.AreEqual("NumPad ", neutral.NumPadPrefix);
		Assert.IsEmpty(neutral.KeyTextOverrides);
		Assert.AreNotEqual(KeyDisplayProfile.Windows, neutral);
	}

	[TestMethod]
	public void Equals_ChangedLabel_IsNotEqual() =>
		Assert.AreNotEqual(KeyDisplayProfile.Windows, KeyDisplayProfile.Windows with { MetaLabel = "Cmd" });

	[TestMethod]
	public void Equals_ReorderedModifiers_IsNotEqual()
	{
		Assert.AreNotEqual(
			KeyDisplayProfile.Windows,

			KeyDisplayProfile.Windows with
			{
				ModifierOrder = [KeyModifiers.Shift, KeyModifiers.Control, KeyModifiers.Alt, KeyModifiers.Meta],
			}
		);
	}

	[TestMethod]
	public void ModifierOrder_Empty_Throws() => Assert.ThrowsExactly<ArgumentException>(() => KeyDisplayProfile.Default with { ModifierOrder = [] });

	[TestMethod]
	public void ModifierOrder_Invalid_NamesTheAssignedValueAsTheParameter()
	{
		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => KeyDisplayProfile.Default with { ModifierOrder = [] });
		Assert.AreEqual("value", exception.ParamName);
	}

	[TestMethod]
	public void ModifierOrder_RepeatedModifier_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			KeyDisplayProfile.Default with
			{
				ModifierOrder = [KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Control, KeyModifiers.Alt, KeyModifiers.Meta],
			}
		);
	}

	[TestMethod]
	[DataRow(KeyModifiers.None)]
	[DataRow(KeyModifiers.Control | KeyModifiers.Shift)]
	[DataRow((KeyModifiers)16)]
	public void ModifierOrder_EntryThatIsNotOneDefinedModifier_Throws(KeyModifiers entry)
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			KeyDisplayProfile.Default with
			{
				ModifierOrder = [KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Alt, KeyModifiers.Meta, entry],
			}
		);
	}

	[TestMethod]
	public void ModifierOrder_MissingModifier_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() =>
			KeyDisplayProfile.Default with
			{
				ModifierOrder = [KeyModifiers.Control, KeyModifiers.Shift, KeyModifiers.Alt],
			}
		);
	}

	[TestMethod]
	public void ModifierOrder_IsCopiedOnAssignment()
	{
		KeyModifiers[] order = [KeyModifiers.Meta, KeyModifiers.Alt, KeyModifiers.Shift, KeyModifiers.Control];
		KeyDisplayProfile profile = KeyDisplayProfile.Default with { ModifierOrder = order };

		order[0] = KeyModifiers.Control;

		Assert.AreEqual(KeyModifiers.Meta, profile.ModifierOrder[0]);
	}

	[TestMethod]
	public void LabelsAndSeparators_Null_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { ControlLabel = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { ShiftLabel = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { AltLabel = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { MetaLabel = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { ModifierSeparator = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { StrokeSeparator = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { NumPadPrefix = null! });
	}

	[TestMethod]
	public void LabelsAndSeparators_Empty_AreAccepted()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Default with
		{
			ControlLabel = string.Empty,
			ShiftLabel = string.Empty,
			AltLabel = string.Empty,
			MetaLabel = string.Empty,
			ModifierSeparator = string.Empty,
			StrokeSeparator = string.Empty,
			NumPadPrefix = string.Empty,
		};

		Assert.AreEqual(string.Empty, profile.ControlLabel);
		Assert.AreEqual(string.Empty, profile.NumPadPrefix);
	}

	[TestMethod]
	public void KeyTextOverrides_Null_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => KeyDisplayProfile.Default with { KeyTextOverrides = null! });

	[TestMethod]
	public void KeyTextOverrides_NullValue_ThrowsArgumentExceptionNamingTheKey()
	{
		var source = new Dictionary<KeyCode, string> { [KeyCode.S] = "s", [KeyCode.K] = null! };

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => KeyDisplayProfile.Default with { KeyTextOverrides = source });

		Assert.Contains(nameof(KeyCode.K), exception.Message);
	}

	[TestMethod]
	public void KeyTextOverrides_EmptyValue_IsAccepted()
	{
		KeyDisplayProfile profile = KeyDisplayProfile.Default with
		{
			KeyTextOverrides = new Dictionary<KeyCode, string> { [KeyCode.S] = string.Empty },
		};

		Assert.AreEqual(string.Empty, profile.KeyTextOverrides[KeyCode.S]);
	}

	[TestMethod]
	public void KeyTextOverrides_IsCopiedOnAssignment()
	{
		var source = new Dictionary<KeyCode, string> { [KeyCode.S] = "s" };
		KeyDisplayProfile profile = KeyDisplayProfile.Default with { KeyTextOverrides = source };

		source[KeyCode.S] = "changed";
		source[KeyCode.K] = "k";

		Assert.HasCount(1, profile.KeyTextOverrides);
		Assert.AreEqual("s", profile.KeyTextOverrides[KeyCode.S]);
	}

	[TestMethod]
	public void With_KeepsTheValuesTheCopyDoesNotChange()
	{
		KeyDisplayProfile changed = KeyDisplayProfile.MacOS with { MetaLabel = "Cmd" };

		Assert.AreEqual("Cmd", changed.MetaLabel);
		Assert.AreEqual(KeyDisplayProfile.MacOS.ControlLabel, changed.ControlLabel);
		Assert.AreEqual(string.Empty, changed.ModifierSeparator);
		Assert.AreSame(KeyDisplayProfile.MacOS.KeyTextOverrides, changed.KeyTextOverrides);
	}

	[TestMethod]
	public void Equals_SameOverridesInAnotherOrder_AreEqualAndHashAlike()
	{
		var first = new KeyDisplayProfile
		{
			KeyTextOverrides = new Dictionary<KeyCode, string> { [KeyCode.S] = "s", [KeyCode.K] = "k" },
		};

		var second = new KeyDisplayProfile
		{
			KeyTextOverrides = new Dictionary<KeyCode, string> { [KeyCode.K] = "k", [KeyCode.S] = "s" },
		};

		Assert.AreEqual(first, second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equals_ChangedOverrideValue_IsNotEqual()
	{
		var first = new KeyDisplayProfile { KeyTextOverrides = new Dictionary<KeyCode, string> { [KeyCode.S] = "s" } };
		var second = new KeyDisplayProfile { KeyTextOverrides = new Dictionary<KeyCode, string> { [KeyCode.S] = "S" } };

		Assert.AreNotEqual(first, second);
	}

	/// <summary>
	/// Pins <c>Equals(object)</c> and the <see langword="null"/> case: a record compares only with another profile,
	/// so a <see langword="null"/> or a value of another type is never equal.
	/// </summary>
	[TestMethod]
	public void Equals_NullOrOtherType_IsFalse()
	{
		KeyDisplayProfile windows = KeyDisplayProfile.Windows;

		Assert.IsFalse(((object)windows).Equals(null));
		Assert.IsFalse(((object)windows).Equals("not a profile"));
		Assert.IsTrue(((object)windows).Equals(KeyDisplayProfile.Windows with { }));
	}

	/// <summary>
	/// Pins that every remaining member participates in equality, not only the labels and the modifier order.
	/// </summary>
	[TestMethod]
	public void Equals_MemberDifferences_AreNotEqual()
	{
		KeyDisplayProfile windows = KeyDisplayProfile.Windows;

		Assert.AreNotEqual(windows, windows with { NumPadPrefix = "Num" });
		Assert.AreNotEqual(windows, windows with { StrokeSeparator = "|" });
		Assert.AreNotEqual(windows, windows with { ModifierSeparator = "-" });
		Assert.AreNotEqual(windows, windows with { ShiftLabel = "Sh" });
		Assert.AreNotEqual(windows, windows with { AltLabel = "Option" });

		// A modifier order of a different length is a different sequence, even though the entries it
		// names are the same flags.
		Assert.AreNotEqual(windows, windows with { ModifierOrder = [KeyModifiers.Control, KeyModifiers.Alt, KeyModifiers.Shift, KeyModifiers.Meta] });
	}

	/// <summary>
	/// Pins the dictionary comparison: an override set with the same count but a different key is not equal,
	/// so a count-only check would silently accept it.
	/// </summary>
	[TestMethod]
	public void Equals_EqualCountWithADifferentKey_IsNotEqual()
	{
		var mutated = new Dictionary<KeyCode, string>(KeyDisplayProfile.Windows.KeyTextOverrides);
		mutated.Remove(KeyCode.Escape);
		mutated[KeyCode.Enter] = "Return";

		Assert.HasCount(KeyDisplayProfile.Windows.KeyTextOverrides.Count, mutated);
		Assert.AreNotEqual(KeyDisplayProfile.Windows, KeyDisplayProfile.Windows with { KeyTextOverrides = mutated });
	}

	/// <summary>
	/// Pins the short <see cref="object.ToString"/> form: it names the labels and prints only the override count,
	/// so a host that logs its options does not flood the log with every key entry.
	/// </summary>
	[TestMethod]
	public void ToString_SummarizesWithoutEveryOverride()
	{
		string text = KeyDisplayProfile.Windows.ToString();

		Assert.Contains(nameof(KeyDisplayProfile.ControlLabel), text);
		Assert.Contains("KeyTextOverrides = ", text);
		Assert.DoesNotContain(nameof(KeyCode.Backslash), text, "ToString must not print every override entry.");
	}
}
