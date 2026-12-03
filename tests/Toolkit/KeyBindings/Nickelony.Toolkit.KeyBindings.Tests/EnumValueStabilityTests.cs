using System.Globalization;

namespace Nickelony.Toolkit.KeyBindings.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void KeyBindingConflictPolicyValues_AreStable() =>
		AssertPinnedValues((KeyBindingConflictPolicy.Reject, 0), (KeyBindingConflictPolicy.Replace, 1));

	[TestMethod]
	public void KeyBindingOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(KeyBindingOutcome.Unknown, 0),
			(KeyBindingOutcome.Succeeded, 1),
			(KeyBindingOutcome.UnknownCommand, 2),
			(KeyBindingOutcome.HostManagedCommand, 3),
			(KeyBindingOutcome.HostReservedCommand, 4),
			(KeyBindingOutcome.DuplicateInCommand, 5),
			(KeyBindingOutcome.Conflict, 6),
			(KeyBindingOutcome.PrefixConflict, 7),
			(KeyBindingOutcome.PersistenceFailed, 8),
			(KeyBindingOutcome.Canceled, 9),
			(KeyBindingOutcome.InvalidOverrides, 10)
		);
	}

	[TestMethod]
	public void KeyBindingRemappingPolicyValues_AreStable()
	{
		AssertPinnedValues(
			(KeyBindingRemappingPolicy.Remappable, 0),
			(KeyBindingRemappingPolicy.HostManaged, 1),
			(KeyBindingRemappingPolicy.HostReserved, 2)
		);
	}

	[TestMethod]
	public void KeyChordRecordOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(KeyChordRecordOutcome.Unknown, 0),
			(KeyChordRecordOutcome.Ignored, 1),
			(KeyChordRecordOutcome.Recorded, 2),
			(KeyChordRecordOutcome.Canceled, 3),
			(KeyChordRecordOutcome.PassedOn, 4)
		);
	}

	[TestMethod]
	public void KeyCodeValues_AreStable()
	{
		AssertPinnedValues(
			(KeyCode.Cancel, 1),
			(KeyCode.Backspace, 2),
			(KeyCode.Tab, 3),
			(KeyCode.Clear, 4),
			(KeyCode.Enter, 5),
			(KeyCode.Pause, 6),
			(KeyCode.KanaMode, 7),
			(KeyCode.JunjaMode, 8),
			(KeyCode.FinalMode, 9),
			(KeyCode.HanjaMode, 10),
			(KeyCode.Escape, 11),
			(KeyCode.ImeConvert, 12),
			(KeyCode.ImeNonConvert, 13),
			(KeyCode.ImeAccept, 14),
			(KeyCode.ImeModeChange, 15),
			(KeyCode.Space, 16),
			(KeyCode.PageUp, 17),
			(KeyCode.PageDown, 18),
			(KeyCode.End, 19),
			(KeyCode.Home, 20),
			(KeyCode.Left, 21),
			(KeyCode.Up, 22),
			(KeyCode.Right, 23),
			(KeyCode.Down, 24),
			(KeyCode.Select, 25),
			(KeyCode.Print, 26),
			(KeyCode.Execute, 27),
			(KeyCode.PrintScreen, 28),
			(KeyCode.Insert, 29),
			(KeyCode.Delete, 30),
			(KeyCode.Help, 31),
			(KeyCode.D0, 32),
			(KeyCode.D1, 33),
			(KeyCode.D2, 34),
			(KeyCode.D3, 35),
			(KeyCode.D4, 36),
			(KeyCode.D5, 37),
			(KeyCode.D6, 38),
			(KeyCode.D7, 39),
			(KeyCode.D8, 40),
			(KeyCode.D9, 41),
			(KeyCode.A, 42),
			(KeyCode.B, 43),
			(KeyCode.C, 44),
			(KeyCode.D, 45),
			(KeyCode.E, 46),
			(KeyCode.F, 47),
			(KeyCode.G, 48),
			(KeyCode.H, 49),
			(KeyCode.I, 50),
			(KeyCode.J, 51),
			(KeyCode.K, 52),
			(KeyCode.L, 53),
			(KeyCode.M, 54),
			(KeyCode.N, 55),
			(KeyCode.O, 56),
			(KeyCode.P, 57),
			(KeyCode.Q, 58),
			(KeyCode.R, 59),
			(KeyCode.S, 60),
			(KeyCode.T, 61),
			(KeyCode.U, 62),
			(KeyCode.V, 63),
			(KeyCode.W, 64),
			(KeyCode.X, 65),
			(KeyCode.Y, 66),
			(KeyCode.Z, 67),
			(KeyCode.Apps, 68),
			(KeyCode.Sleep, 69),
			(KeyCode.NumPad0, 70),
			(KeyCode.NumPad1, 71),
			(KeyCode.NumPad2, 72),
			(KeyCode.NumPad3, 73),
			(KeyCode.NumPad4, 74),
			(KeyCode.NumPad5, 75),
			(KeyCode.NumPad6, 76),
			(KeyCode.NumPad7, 77),
			(KeyCode.NumPad8, 78),
			(KeyCode.NumPad9, 79),
			(KeyCode.Multiply, 80),
			(KeyCode.Add, 81),
			(KeyCode.Separator, 82),
			(KeyCode.Subtract, 83),
			(KeyCode.Decimal, 84),
			(KeyCode.Divide, 85),
			(KeyCode.F1, 86),
			(KeyCode.F2, 87),
			(KeyCode.F3, 88),
			(KeyCode.F4, 89),
			(KeyCode.F5, 90),
			(KeyCode.F6, 91),
			(KeyCode.F7, 92),
			(KeyCode.F8, 93),
			(KeyCode.F9, 94),
			(KeyCode.F10, 95),
			(KeyCode.F11, 96),
			(KeyCode.F12, 97),
			(KeyCode.F13, 98),
			(KeyCode.F14, 99),
			(KeyCode.F15, 100),
			(KeyCode.F16, 101),
			(KeyCode.F17, 102),
			(KeyCode.F18, 103),
			(KeyCode.F19, 104),
			(KeyCode.F20, 105),
			(KeyCode.F21, 106),
			(KeyCode.F22, 107),
			(KeyCode.F23, 108),
			(KeyCode.F24, 109),
			(KeyCode.BrowserBack, 110),
			(KeyCode.BrowserForward, 111),
			(KeyCode.BrowserRefresh, 112),
			(KeyCode.BrowserStop, 113),
			(KeyCode.BrowserSearch, 114),
			(KeyCode.BrowserFavorites, 115),
			(KeyCode.BrowserHome, 116),
			(KeyCode.VolumeMute, 117),
			(KeyCode.VolumeDown, 118),
			(KeyCode.VolumeUp, 119),
			(KeyCode.MediaNextTrack, 120),
			(KeyCode.MediaPreviousTrack, 121),
			(KeyCode.MediaStop, 122),
			(KeyCode.MediaPlayPause, 123),
			(KeyCode.LaunchMail, 124),
			(KeyCode.SelectMedia, 125),
			(KeyCode.LaunchApplication1, 126),
			(KeyCode.LaunchApplication2, 127),
			(KeyCode.Semicolon, 128),
			(KeyCode.Equals, 129),
			(KeyCode.Comma, 130),
			(KeyCode.Minus, 131),
			(KeyCode.Period, 132),
			(KeyCode.Slash, 133),
			(KeyCode.Grave, 134),
			(KeyCode.AbntC1, 135),
			(KeyCode.AbntC2, 136),
			(KeyCode.LeftBracket, 137),
			(KeyCode.Backslash, 138),
			(KeyCode.RightBracket, 139),
			(KeyCode.Apostrophe, 140),
			(KeyCode.Oem8, 141),
			(KeyCode.IntlBackslash, 142),
			(KeyCode.MouseLeft, 143),
			(KeyCode.MouseMiddle, 144),
			(KeyCode.MouseRight, 145),
			(KeyCode.MouseBack, 146),
			(KeyCode.MouseForward, 147),
			(KeyCode.MouseLeftDouble, 148),
			(KeyCode.ShiftDoubleTap, 149),
			(KeyCode.ControlDoubleTap, 150),
			(KeyCode.AltDoubleTap, 151),
			(KeyCode.MetaDoubleTap, 152)
		);
	}

	[TestMethod]
	public void KeyModifiersValues_AreStable() =>
		AssertPinnedValues((KeyModifiers.None, 0), (KeyModifiers.Alt, 1), (KeyModifiers.Control, 2), (KeyModifiers.Shift, 4), (KeyModifiers.Meta, 8));

	[TestMethod]
	public void KeyStrokeDispatchOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(KeyStrokeDispatchOutcome.NotHandled, 0),
			(KeyStrokeDispatchOutcome.Pending, 1),
			(KeyStrokeDispatchOutcome.Dispatched, 2),
			(KeyStrokeDispatchOutcome.Abandoned, 3)
		);
	}

	/// <summary>
	/// Pins every member of one enum exactly once: an added member, a renumbered member, a duplicated pin,
	/// or (for non-flags enums) a duplicated numeric value all fail the test.
	/// </summary>
	private static void AssertPinnedValues<TEnum>(params (TEnum Member, int Value)[] pinned)
		where TEnum : struct, Enum
	{
		TEnum[] members = Enum.GetValues<TEnum>();

		Assert.HasCount(members.Length, pinned, $"Every {typeof(TEnum).Name} member must be pinned exactly once.");

		var pinnedNames = new HashSet<string>(StringComparer.Ordinal);
		var pinnedValues = new HashSet<int>();

		foreach ((TEnum member, int value) in pinned)
		{
			string name = member.ToString();

			Assert.IsTrue(pinnedNames.Add(name), $"The {typeof(TEnum).Name} member {name} is pinned more than once.");
			Assert.AreEqual(value, Convert.ToInt32(member, CultureInfo.InvariantCulture), $"The value of {typeof(TEnum).Name}.{name} changed.");

			if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
				Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}
