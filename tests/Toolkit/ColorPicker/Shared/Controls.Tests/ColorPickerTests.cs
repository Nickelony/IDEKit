using System.Globalization;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using HsvColor = Nickelony.Toolkit.ColorSpaces.HsvColor;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless picker: the default template finds every part and shows the compact or the expanded layout,
/// a part changes only the live color, a commit and a cancel end the edit, the fields apply on Enter, the recent colors
/// and the palettes follow the gestures, and the theme gives the values.
/// </summary>
[STATestClass]
public sealed partial class ColorPickerTests
{
	private static readonly ArgbColor s_orange = ArgbColor.FromRgb(255, 136, 0);
	private static readonly ArgbColor s_blue = ArgbColor.FromRgb(0, 0, 255);

	[TestMethod]
	public void Realize_FindsEveryPartOfTheDefaultTemplate()
	{
		var picker = new ColorPicker();

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsNotNull(picker.SquarePart);
		Assert.IsNotNull(picker.HueSliderPart);
		Assert.IsNotNull(picker.AlphaSliderPart);
		Assert.IsNotNull(picker.IntensitySliderPart);
		Assert.IsNotNull(picker.HexFieldPart);
		Assert.IsNotNull(picker.RedFieldPart);
		Assert.IsNotNull(picker.GreenFieldPart);
		Assert.IsNotNull(picker.BlueFieldPart);
		Assert.IsNotNull(picker.AlphaFieldPart);
		Assert.IsNotNull(picker.IntensityFieldPart);
		Assert.IsNotNull(picker.RecentPart);
		Assert.IsNotNull(picker.PalettesPart);
		Assert.IsNotNull(picker.CurrentPart);
		Assert.IsNotNull(picker.OpeningPart);
		Assert.IsNotNull(picker.AcceptPart);
		Assert.IsNotNull(picker.CancelPart);
	}

	[TestMethod]
	public void ThePicker_StartsOnOpaqueBlackAndCompact()
	{
		var picker = new ColorPicker();

		Assert.AreEqual(ArgbColor.Black, picker.Color);
		Assert.AreEqual(ArgbColor.Black, picker.LiveColor);
		Assert.AreEqual(1.0, picker.Intensity);
		Assert.AreEqual(1.0, picker.MaxIntensity);
		Assert.IsTrue(picker.IsAlphaEnabled);
		Assert.IsFalse(picker.IsExpanded);
		Assert.IsFalse(picker.HasIntensity);
		Assert.IsFalse(picker.HasRecentColors);
		Assert.IsEmpty(picker.RecentColors.Slots);
		Assert.AreSame(ColorPickerLabels.Default, picker.Labels);
	}

	[TestMethod]
	public void TheLightAndDarkThemes_GiveTheValuesOfTheKeys()
	{
		var picker = new ColorPicker();

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual(ArgbColor.FromRgb(0xFF, 0xFF, 0xFF), ColorPickerTestHelpers.ColorOf(picker.Background));
		Assert.AreEqual(ArgbColor.FromRgb(0x1E, 0x1E, 0x1E), ColorPickerTestHelpers.ColorOf(picker.Foreground));
		Assert.AreEqual(ArgbColor.FromRgb(0xA0, 0xA0, 0xA0), ColorPickerTestHelpers.ColorOf(picker.BorderBrush));

		Assert.AreEqual(ArgbColor.FromRgb(0x25, 0x25, 0x26), ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorPickerBackground));
		Assert.AreEqual(ArgbColor.FromRgb(0xD4, 0xD4, 0xD4), ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorPickerForeground));

		Assert.AreEqual(
			ArgbColor.FromRgb(0xF4, 0x87, 0x71),
			ColorPickerTestHelpers.DarkValueOf(ColorPickerResourceKeys.ColorPickerFieldBorderBrushError)
		);
	}

	[TestMethod]
	public void AKeyOfTheHost_WinsOverTheThemeWithoutTouchingTheTemplate()
	{
		var picker = new ColorPicker();

		picker.Resources[ColorPickerResourceKeys.ColorPickerBackground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual(ArgbColor.FromRgb(255, 0, 255), ColorPickerTestHelpers.ColorOf(picker.Background));
		Assert.AreEqual(ArgbColor.FromRgb(0x1E, 0x1E, 0x1E), ColorPickerTestHelpers.ColorOf(picker.Foreground), "Only the overridden key changes.");
	}

	[TestMethod]
	public void TheDefaultTemplate_ShowsTheCompactLayoutUntilThePickerIsExpanded()
	{
		var picker = new ColorPicker();

		using IDisposable scope = TestHost.Realize(picker);

		Element details = Named(picker, "Details");

		Assert.IsFalse(ColorPickerTestHelpers.IsShown(details));

		picker.IsExpanded = true;

		Assert.IsTrue(ColorPickerTestHelpers.IsShown(details));
	}

	[TestMethod]
	public void TheDefaultTemplate_HidesTheAlphaPartsOfAColorWithoutAlpha()
	{
		var picker = new ColorPicker { IsExpanded = true };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsTrue(ColorPickerTestHelpers.IsShown(picker.AlphaSliderPart!));
		Assert.IsTrue(ColorPickerTestHelpers.IsShown(Named(picker, "AlphaFieldGroup")));

		picker.IsAlphaEnabled = false;

		Assert.IsFalse(ColorPickerTestHelpers.IsShown(picker.AlphaSliderPart!));
		Assert.IsFalse(ColorPickerTestHelpers.IsShown(Named(picker, "AlphaFieldGroup")));
	}

	[TestMethod]
	public void TheDefaultTemplate_ShowsTheIntensityRowAndTheRecentColorsOnlyWhenThereIsSomethingToShow()
	{
		var picker = new ColorPicker { IsExpanded = true };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsFalse(ColorPickerTestHelpers.IsShown(Named(picker, "IntensityRow")));
		Assert.IsFalse(ColorPickerTestHelpers.IsShown(Named(picker, "RecentGroup")));

		picker.MaxIntensity = 2.0;
		picker.Commit();

		Assert.IsTrue(picker.HasIntensity);
		Assert.IsTrue(picker.HasRecentColors);
		Assert.IsTrue(ColorPickerTestHelpers.IsShown(Named(picker, "IntensityRow")));
		Assert.IsTrue(ColorPickerTestHelpers.IsShown(Named(picker, "RecentGroup")));
	}

	[TestMethod]
	public void APart_ChangesOnlyTheLiveColor_UntilTheCommit()
	{
		var picker = new ColorPicker { Color = s_blue };

		List<ArgbColor> live = [];
		int commits = 0;

		picker.LiveColorChanged += (_, _) => live.Add(picker.LiveColor);
		picker.ColorCommitted += (_, _) => commits++;

		using IDisposable scope = TestHost.Realize(picker);

		picker.HueSliderPart!.Color = picker.HueSliderPart.Color with { Hue = 120.0 };

		Assert.AreEqual(ArgbColor.FromRgb(0, 255, 0), picker.LiveColor);
		Assert.AreEqual(s_blue, picker.Color);
		Assert.AreEqual(0, commits);
		Assert.HasCount(1, live);
		Assert.AreEqual(ArgbColor.FromRgb(0, 255, 0), live[0]);
	}

	[TestMethod]
	public void ALivePush_ReachesEveryPartThatShowsTheColor()
	{
		var picker = new ColorPicker { IsExpanded = true };

		using IDisposable scope = TestHost.Realize(picker);

		picker.SquarePart!.Color = new HsvColor(Hue: 200.0, Saturation: 0.5, Value: 0.5);

		HsvColor expected = picker.SquarePart.Color;

		Assert.AreEqual(expected, picker.HueSliderPart!.Color);
		Assert.AreEqual(expected, picker.AlphaSliderPart!.Color);
		Assert.AreEqual(picker.LiveColor.ToHex(), picker.HexFieldPart!.Text);
		Assert.AreEqual(picker.LiveColor.R.ToString(CultureInfo.InvariantCulture), picker.RedFieldPart!.Text);
		Assert.AreEqual(picker.LiveColor.G.ToString(CultureInfo.InvariantCulture), picker.GreenFieldPart!.Text);
		Assert.AreEqual(picker.LiveColor.B.ToString(CultureInfo.InvariantCulture), picker.BlueFieldPart!.Text);
		Assert.AreEqual("255", picker.AlphaFieldPart!.Text);
		Assert.AreEqual(picker.LiveColor, ColorPickerTestHelpers.ColorOf(picker.CurrentPart!.Background));
		Assert.AreEqual(ArgbColor.Black, ColorPickerTestHelpers.ColorOf(picker.OpeningPart!.Background));
	}

	[TestMethod]
	public void Commit_MakesTheLiveColorTheCommittedOne_RaisesTheEventAndShowsItAsTheOpeningColor()
	{
		var picker = new ColorPicker();
		ArgbColor? committed = null;
		picker.ColorCommitted += (_, _) => committed = picker.Color;

		using IDisposable scope = TestHost.Realize(picker);

		picker.HexFieldPart!.Text = "#FF8800";

		Assert.IsTrue(picker.ApplyField(picker.HexFieldPart));
		Assert.AreEqual(ArgbColor.Black, picker.Color);

		picker.Commit();

		Assert.AreEqual(s_orange, picker.Color);
		Assert.AreEqual(s_orange, committed);
		Assert.AreEqual(s_orange, ColorPickerTestHelpers.ColorOf(picker.OpeningPart!.Background));
	}

	[TestMethod]
	public void Commit_RaisesTheEventForAnEditThatChangedNothing()
	{
		var picker = new ColorPicker();
		int commits = 0;
		picker.ColorCommitted += (_, _) => commits++;

		picker.Commit();

		Assert.AreEqual(1, commits);
	}

	[TestMethod]
	public void Cancel_GivesTheCommittedColorBack_RaisesTheLiveChangeFirstAndTheCancelAfterIt()
	{
		var picker = new ColorPicker { Color = s_blue };

		List<string> events = [];

		picker.LiveColorChanged += (_, _) => events.Add($"live {picker.LiveColor.ToHex(includeAlpha: false)}");
		picker.ColorCanceled += (_, _) => events.Add($"canceled {picker.Color.ToHex(includeAlpha: false)}");

		using IDisposable scope = TestHost.Realize(picker);

		picker.SquarePart!.Color = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0);
		picker.Cancel();

		Assert.AreEqual(s_blue, picker.LiveColor);
		Assert.AreEqual(s_blue, picker.Color);
		Assert.AreSequenceEqual(["live #FF0000", "live #0000FF", "canceled #0000FF"], events);
	}

	[TestMethod]
	public void Cancel_RaisesNoLiveChangeWhenNothingChanged()
	{
		var picker = new ColorPicker { Color = s_blue };

		int live = 0;
		int canceled = 0;

		picker.LiveColorChanged += (_, _) => live++;
		picker.ColorCanceled += (_, _) => canceled++;

		picker.Cancel();

		Assert.AreEqual(0, live);
		Assert.AreEqual(1, canceled);
	}

	[TestMethod]
	public void AColorOfTheHost_ResetsTheLiveColorWithoutAnEvent()
	{
		var picker = new ColorPicker();
		int live = 0;
		picker.LiveColorChanged += (_, _) => live++;

		picker.Color = s_orange;

		Assert.AreEqual(s_orange, picker.LiveColor);
		Assert.AreEqual(0, live);
	}

	[TestMethod]
	public void TheHue_SurvivesAGray()
	{
		var picker = new ColorPicker { IsExpanded = true };

		using IDisposable scope = TestHost.Realize(picker);

		picker.Color = ArgbColor.FromRgb(0, 0, 255);

		Assert.AreEqual(240.0, picker.HueSliderPart!.Color.Hue, 1e-9);

		picker.Color = ArgbColor.FromRgb(128, 128, 128);

		Assert.AreEqual(
			expected: 240.0,
			actual: picker.HueSliderPart.Color.Hue,
			delta: 1e-9,
			message: "A gray has no hue, so the editor keeps the one it had."
		);

		picker.Color = ArgbColor.Black;

		Assert.AreEqual(240.0, picker.SquarePart!.Color.Hue, 1e-9);
	}

	[TestMethod]
	public void AHexText_AppliesToTheLiveColor_AndKeepsTheAlphaWhenItHasNone()
	{
		var picker = new ColorPicker { Color = new ArgbColor(A: 128, R: 0, G: 0, B: 0) };

		using IDisposable scope = TestHost.Realize(picker);

		picker.HexFieldPart!.Text = "#FF8800";

		Assert.IsTrue(picker.ApplyField(picker.HexFieldPart));
		Assert.AreEqual(new ArgbColor(A: 128, R: 255, G: 136, B: 0), picker.LiveColor);
		Assert.AreEqual("#80FF8800", picker.HexFieldPart.Text);

		picker.HexFieldPart.Text = "10112233";

		Assert.IsTrue(picker.ApplyField(picker.HexFieldPart), "The text may leave the hash sign out.");
		Assert.AreEqual(new ArgbColor(A: 0x10, R: 0x11, G: 0x22, B: 0x33), picker.LiveColor);
	}

	[TestMethod]
	public void ATextThatIsNoValue_MarksTheFieldAndChangesNothing()
	{
		var picker = new ColorPicker { Color = s_blue, IsExpanded = true };

		using IDisposable scope = TestHost.Realize(picker);

		foreach (string text in new[] { "not a color", "#12", "#GGGGGG", string.Empty })
		{
			picker.HexFieldPart!.Text = text;

			Assert.IsFalse(picker.ApplyField(picker.HexFieldPart), text);
			Assert.IsTrue(ColorPicker.GetIsInvalid(picker.HexFieldPart), text);
			Assert.AreEqual(s_blue, picker.LiveColor);
		}

		picker.HexFieldPart!.Text = "#00FF00";

		Assert.IsTrue(picker.ApplyField(picker.HexFieldPart));
		Assert.IsFalse(ColorPicker.GetIsInvalid(picker.HexFieldPart));
	}

	[TestMethod]
	public void ANumericField_SetsOneChannelOfTheLiveColor_AndRefusesWhatIsNotAByte()
	{
		var picker = new ColorPicker { Color = ArgbColor.FromRgb(10, 20, 30), IsExpanded = true };

		using IDisposable scope = TestHost.Realize(picker);

		picker.RedFieldPart!.Text = "200";
		Assert.IsTrue(picker.ApplyField(picker.RedFieldPart));

		picker.GreenFieldPart!.Text = "0";
		Assert.IsTrue(picker.ApplyField(picker.GreenFieldPart));

		picker.BlueFieldPart!.Text = "255";
		Assert.IsTrue(picker.ApplyField(picker.BlueFieldPart));

		picker.AlphaFieldPart!.Text = "64";
		Assert.IsTrue(picker.ApplyField(picker.AlphaFieldPart));

		Assert.AreEqual(new ArgbColor(A: 64, R: 200, G: 0, B: 255), picker.LiveColor);

		foreach (string text in new[] { "256", "-1", "1.5", "x", string.Empty })
		{
			picker.RedFieldPart.Text = text;
			Assert.IsFalse(picker.ApplyField(picker.RedFieldPart), text);
		}

		Assert.AreEqual(200, picker.LiveColor.R);
	}

	[TestMethod]
	public void Enter_InAField_AppliesItAndCommits_ButAnInvalidTextEndsNothing()
	{
		var picker = new ColorPicker();
		int commits = 0;
		picker.ColorCommitted += (_, _) => commits++;

		using IDisposable scope = TestHost.Realize(picker);

		picker.HexFieldPart!.Text = "#nope";

		Assert.IsTrue(picker.HandleKeyInput(Key.Enter, isControlHeld: false, picker.HexFieldPart), "The key is handled so a text box does not beep.");
		Assert.AreEqual(0, commits);

		picker.HexFieldPart.Text = "#0000FF";

		Assert.IsTrue(picker.HandleKeyInput(Key.Enter, isControlHeld: false, picker.HexFieldPart));
		Assert.AreEqual(1, commits);
		Assert.AreEqual(s_blue, picker.Color);
	}

	[TestMethod]
	public void Enter_InTheSquareAndTheSlidersCommits_AndEscapeAnywhereCancels()
	{
		var picker = new ColorPicker { Color = s_blue, IsInPopup = true };

		int commits = 0;
		int cancels = 0;

		picker.ColorCommitted += (_, _) => commits++;
		picker.ColorCanceled += (_, _) => cancels++;

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsTrue(picker.HandleKeyInput(Key.Enter, isControlHeld: false, picker.SquarePart));
		Assert.IsTrue(picker.HandleKeyInput(Key.Enter, isControlHeld: false, picker.HueSliderPart));
		Assert.IsTrue(picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.HexFieldPart));
		Assert.IsTrue(picker.HandleKeyInput(Key.Escape, isControlHeld: false, source: null));

		Assert.AreEqual(2, commits);
		Assert.AreEqual(2, cancels);
	}

	[TestMethod]
	public void AnInlinePickerWithNoChange_LeavesEnterAndEscapeToTheDialogAroundIt()
	{
		var picker = new ColorPicker { Color = s_blue };

		int commits = 0;
		int cancels = 0;

		picker.ColorCommitted += (_, _) => commits++;
		picker.ColorCanceled += (_, _) => cancels++;

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsFalse(picker.HandleKeyInput(Key.Enter, isControlHeld: false, picker.SquarePart));
		Assert.IsFalse(picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.HexFieldPart));
		Assert.AreEqual(0, commits);
		Assert.AreEqual(0, cancels);
	}

	[TestMethod]
	public void AnInlinePickerWithAChange_TakesEnterAndEscapeUntilTheEditEnds()
	{
		var picker = new ColorPicker { Color = s_blue };

		int commits = 0;

		picker.ColorCommitted += (_, _) => commits++;

		using IDisposable scope = TestHost.Realize(picker);

		picker.HexFieldPart!.Text = "#00FF00";

		Assert.IsTrue(picker.ApplyField(picker.HexFieldPart));

		Assert.IsTrue(
			picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.SquarePart),
			"A live color that differs from the committed one is an edit."
		);

		Assert.AreEqual(s_blue, picker.LiveColor);

		Assert.IsFalse(
			picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.SquarePart),
			"The cancel restored the color, so nothing is left to end."
		);

		picker.HexFieldPart.Text = "#0000";

		Assert.IsTrue(picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.HexFieldPart), "Text that no refresh wrote is an edit.");
		Assert.AreEqual(0, commits);
	}

	[TestMethod]
	public void AKeyThatTheButtonsOrTheOtherPartsOwn_IsLeftToThem()
	{
		var picker = new ColorPicker();

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsFalse(picker.HandleKeyInput(Key.Enter, isControlHeld: false, picker.AcceptPart), "A focused button answers Enter itself.");
		Assert.IsFalse(picker.HandleKeyInput(Key.A, isControlHeld: false, picker.HexFieldPart));
	}

	[TestMethod]
	public void TheEscapeOfAField_RestoresTheTextOfTheCommittedColor()
	{
		var picker = new ColorPicker { Color = s_blue };

		using IDisposable scope = TestHost.Realize(picker);

		picker.HexFieldPart!.Text = "#nope";
		picker.ApplyField(picker.HexFieldPart);
		picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.HexFieldPart);

		Assert.AreEqual("#FF0000FF", picker.HexFieldPart.Text);
		Assert.IsFalse(ColorPicker.GetIsInvalid(picker.HexFieldPart));
	}

	[TestMethod]
	public void TheButtons_CommitAndCancel()
	{
		var picker = new ColorPicker { Color = s_blue };

		int commits = 0;
		int cancels = 0;

		picker.ColorCommitted += (_, _) => commits++;
		picker.ColorCanceled += (_, _) => cancels++;

		using IDisposable scope = TestHost.Realize(picker);

		ColorPickerTestHelpers.Click(picker.AcceptPart!);
		ColorPickerTestHelpers.Click(picker.CancelPart!);

		Assert.AreEqual(1, commits);
		Assert.AreEqual(1, cancels);
	}

	[TestMethod]
	public void AColorWithoutAlpha_StaysOpaque_AndTheHexTextHasNoAlpha()
	{
		var picker = new ColorPicker { IsAlphaEnabled = false, Color = new ArgbColor(A: 10, R: 1, G: 2, B: 3) };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual(ArgbColor.FromRgb(1, 2, 3), picker.LiveColor);
		Assert.AreEqual("#010203", picker.HexFieldPart!.Text);

		picker.HexFieldPart.Text = "#80AABBCC";
		picker.ApplyField(picker.HexFieldPart);

		Assert.AreEqual(ArgbColor.FromRgb(0xAA, 0xBB, 0xCC), picker.LiveColor);

		picker.Commit();

		Assert.AreEqual(255, picker.Color.A);
	}

	[TestMethod]
	public void TheIntensity_IsHiddenAtTheDefaultMaximum_AndEditedWithinTheRangeWhenTheHostAllowsMore()
	{
		var picker = new ColorPicker { MaxIntensity = 2.0, IsExpanded = true };

		using IDisposable scope = TestHost.Realize(picker);

		picker.IntensityFieldPart!.Text = "1.5";

		Assert.IsTrue(picker.ApplyField(picker.IntensityFieldPart));
		Assert.AreEqual(1.5, picker.LiveIntensity);
		Assert.AreEqual(1.5, picker.IntensitySliderPart!.Value);
		Assert.AreEqual(1.0, picker.Intensity);

		foreach (string text in new[] { "3", "0.5", "x" })
		{
			picker.IntensityFieldPart.Text = text;
			Assert.IsFalse(picker.ApplyField(picker.IntensityFieldPart), text);
		}

		picker.Commit();

		Assert.AreEqual(1.5, picker.Intensity);
	}

	[TestMethod]
	public void TheIntensitySlider_SetsTheLiveIntensity()
	{
		var picker = new ColorPicker { MaxIntensity = 2.0 };
		double? live = null;
		picker.LiveColorChanged += (_, _) => live = picker.LiveIntensity;

		using IDisposable scope = TestHost.Realize(picker);

		picker.IntensitySliderPart!.Value = 1.75;

		Assert.AreEqual(1.75, picker.LiveIntensity);
		Assert.AreEqual(1.75, live);
	}

	[TestMethod]
	public void TheLiveIntensity_HasAPropertyThatABindingReadsAsItChanges()
	{
		var picker = new ColorPicker { MaxIntensity = 2.0 };

		int notifications = 0;

#if AVALONIA
		picker.PropertyChanged += (_, e) =>
		{
			if (e.Property == ColorPicker.LiveIntensityProperty)
				notifications++;
		};
#else
		System.ComponentModel.DependencyPropertyDescriptor
			.FromProperty(ColorPicker.LiveIntensityProperty, typeof(ColorPicker))
			.AddValueChanged(picker, (_, _) => notifications++);
#endif // AVALONIA

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual(1.0, picker.GetValue(ColorPicker.LiveIntensityProperty));

		picker.IntensitySliderPart!.Value = 1.75;

		Assert.AreEqual(1.75, picker.GetValue(ColorPicker.LiveIntensityProperty));
		Assert.AreEqual(1, notifications, "A binding hears the change of the live intensity once.");

		picker.Cancel();

		Assert.AreEqual(1.0, picker.GetValue(ColorPicker.LiveIntensityProperty));
		Assert.AreEqual(2, notifications);
	}

	[TestMethod]
	public void ALowerMaximum_PullsTheIntensityDown()
	{
		var picker = new ColorPicker { MaxIntensity = 3.0, Intensity = 2.5 };

		picker.MaxIntensity = 2.0;

		Assert.AreEqual(2.0, picker.Intensity);
		Assert.AreEqual(2.0, picker.LiveIntensity);

		picker.MaxIntensity = 1.0;

		Assert.AreEqual(1.0, picker.Intensity);
		Assert.IsFalse(picker.HasIntensity);
	}

	[TestMethod]
	public void TheIntensity_AssignedBeforeTheMaximum_IsKeptWhenTheMaximumAllowsIt()
	{
		var picker = new ColorPicker { Intensity = 2.5, MaxIntensity = 3.0 };

		Assert.AreEqual(2.5, picker.Intensity);
		Assert.AreEqual(2.5, picker.LiveIntensity);
		Assert.IsTrue(picker.HasIntensity);
	}

	[TestMethod]
	public void TheIntensity_AboveTheMaximum_ReadsAsTheMaximum_AndTheAssignedValueReturnsWhenTheMaximumAllowsIt()
	{
		var picker = new ColorPicker { Intensity = 2.5 };

		Assert.AreEqual(1.0, picker.Intensity, "The default maximum is 1.");

		picker.MaxIntensity = 2.0;

		Assert.AreEqual(2.0, picker.Intensity);
		Assert.AreEqual(2.0, picker.LiveIntensity);

		picker.MaxIntensity = 4.0;

		Assert.AreEqual(2.5, picker.Intensity, "The coercion kept the value that the host assigned.");
		Assert.AreEqual(2.5, picker.LiveIntensity);
	}

	[TestMethod]
	public void TheIntensity_AssignedAboveAMaximumThatIsSet_IsHeldAtTheMaximum()
	{
		var picker = new ColorPicker { MaxIntensity = 2.0 };

		picker.Intensity = 5.0;

		Assert.AreEqual(2.0, picker.Intensity);
		Assert.AreEqual(2.0, picker.LiveIntensity);
	}

	[TestMethod]
	public void TheIntensityAndTheMaximum_RefuseAValueBelowOneOrNotANumber()
	{
		Assert.ThrowsExactly<ArgumentException>(() => new ColorPicker { Intensity = 0.5 });
		Assert.ThrowsExactly<ArgumentException>(() => new ColorPicker { MaxIntensity = double.NaN });
		Assert.ThrowsExactly<ArgumentException>(() => new ColorPicker { MaxRecentColors = 0 });
	}

	[TestMethod]
	public void TheRecentColors_TakeEachCommitFirst_WithoutRepeatsAndWithinTheLimit()
	{
		var picker = new ColorPicker { MaxRecentColors = 3 };

		foreach (
			ArgbColor color in new[]
			{
				ArgbColor.FromRgb(1, 0, 0),
				ArgbColor.FromRgb(2, 0, 0),
				ArgbColor.FromRgb(3, 0, 0),
				ArgbColor.FromRgb(2, 0, 0),
				ArgbColor.FromRgb(4, 0, 0),
			}
		)
		{
			picker.Color = color;
			picker.Commit();
		}

		Assert.AreSequenceEqual([ArgbColor.FromRgb(4, 0, 0), ArgbColor.FromRgb(2, 0, 0), ArgbColor.FromRgb(3, 0, 0)], picker.RecentColors.Slots);
	}

	[TestMethod]
	public void ACancel_LeavesTheRecentColorsAlone()
	{
		var picker = new ColorPicker();

		picker.Cancel();

		Assert.IsFalse(picker.HasRecentColors);
	}

	[TestMethod]
	public void ASwatchChoice_SetsTheLiveColor_AndACommitGestureCommitsIt()
	{
		var picker = new ColorPicker();
		var palette = new ColorPalette("Basic", [s_orange, s_blue]);

		int commits = 0;
		picker.ColorCommitted += (_, _) => commits++;

		picker.HandleSwatchActionRequested(Gesture(picker, palette, index: 0, action: ColorSwatchActionKind.Choose));

		Assert.AreEqual(s_orange, picker.LiveColor);
		Assert.AreEqual(ArgbColor.Black, picker.Color);
		Assert.AreEqual(0, commits);

		picker.HandleSwatchActionRequested(Gesture(picker, palette, index: 1, action: ColorSwatchActionKind.Commit));

		Assert.AreEqual(s_blue, picker.Color);
		Assert.AreEqual(1, commits);
	}

	[TestMethod]
	public void ASwatchGesture_ChangesAnEditablePaletteOnly()
	{
		var picker = new ColorPicker { Color = s_blue };
		var custom = new ColorPalette("Custom", [null, s_orange], isEditable: true);
		var fixedPalette = new ColorPalette("Basic", [null, s_orange]);

		picker.HandleSwatchActionRequested(Gesture(picker, palette: custom, index: 0, action: ColorSwatchActionKind.Choose));

		Assert.AreEqual(s_blue, custom.Slots[0], "A click on an empty slot stores the live color.");

		picker.HandleSwatchActionRequested(Gesture(picker, palette: custom, index: 1, action: ColorSwatchActionKind.Assign));

		Assert.AreEqual(s_blue, custom.Slots[1]);

		picker.HandleSwatchActionRequested(Gesture(picker, palette: custom, index: 0, action: ColorSwatchActionKind.Clear));

		Assert.IsNull(custom.Slots[0]);

		picker.HandleSwatchActionRequested(Gesture(picker, palette: fixedPalette, index: 0, action: ColorSwatchActionKind.Choose));
		picker.HandleSwatchActionRequested(Gesture(picker, palette: fixedPalette, index: 1, action: ColorSwatchActionKind.Assign));
		picker.HandleSwatchActionRequested(Gesture(picker, palette: fixedPalette, index: 1, action: ColorSwatchActionKind.Clear));

		Assert.AreSequenceEqual([null, s_orange], fixedPalette.Slots);
	}

	[TestMethod]
	public void ASwatchGesture_IsHandled()
	{
		var picker = new ColorPicker();
		SwatchActionRequestedEventArgs args = Gesture(picker, palette: new ColorPalette("Basic", [s_orange]), index: 0, action: ColorSwatchActionKind.Choose);

		picker.HandleSwatchActionRequested(args);

		Assert.IsTrue(args.Handled);
	}

	[TestMethod]
	public void ThePalettes_ShowOneGridForEachPalette_AndTheRecentGridShowsTheRecentColors()
	{
		var picker = new ColorPicker
		{
			Palettes = [new ColorPalette("Basic", [s_orange, s_blue]), new ColorPalette("Custom", [null], isEditable: true)],
		};

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(picker, 320.0, 480.0);

		Assert.AreEqual(2, picker.PalettesPart!.Items.Count);
		Assert.AreSame(picker.RecentColors, picker.RecentPart!.Palette);
		Assert.AreEqual(2, TestHost.FindVisualDescendants<ColorSwatchGrid>(picker.PalettesPart).Count());
	}

	[TestMethod]
	public void TheLabels_TranslateTheDefaultTemplate()
	{
		var picker = new ColorPicker { Labels = ColorPickerLabels.Default with { Accept = "Apply", Cancel = "Abort" } };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.AreEqual("Apply", picker.AcceptPart!.Content);
		Assert.AreEqual("Abort", picker.CancelPart!.Content);

		picker.Labels = ColorPickerLabels.Default with { Accept = "Anwenden" };

		Assert.AreEqual("Anwenden", picker.AcceptPart.Content);
	}

	[TestMethod]
	public void TheLabels_RefuseNull() => Assert.ThrowsExactly<ArgumentException>(() => new ColorPicker { Labels = null! });

	[TestMethod]
	public void APickerWithoutATemplate_KeepsTheStateWorking()
	{
		var picker = new ColorPicker();

		picker.Color = s_orange;
		picker.Commit();
		picker.Cancel();

		Assert.AreEqual(s_orange, picker.Color);
		Assert.IsNull(picker.SquarePart);
		Assert.IsFalse(picker.FocusEntry());
	}

	private static Element Named(ColorPicker picker, string name) =>
		TestHost.FindVisualDescendants<Element>(picker).First(element => element.Name == name);

	private static SwatchActionRequestedEventArgs Gesture(ColorPicker picker, ColorPalette palette, int index, ColorSwatchActionKind action) =>
		new(routedEvent: ColorSwatchGrid.SwatchActionRequestedEvent, source: picker, palette, index, action);
}
