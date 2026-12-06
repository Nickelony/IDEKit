using System.ComponentModel;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Data;
using Avalonia.Input;
using HsvColor = Nickelony.Toolkit.ColorSpaces.HsvColor;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Data;
using System.Windows.Input;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

public sealed partial class ColorPickerTests
{
	private static readonly ArgbColor s_green = ArgbColor.FromRgb(0, 255, 0);

	private sealed class ColorModel : INotifyPropertyChanged
	{
		private ArgbColor _color = ArgbColor.Black;

		public event PropertyChangedEventHandler? PropertyChanged;

		public int Sets { get; private set; }

		public ArgbColor Color
		{
			get => _color;

			set
			{
				_color = value;
				Sets++;

				PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Color)));
			}
		}
	}

	private static void BindColor(ColorPicker picker, ColorModel model)
	{
#if AVALONIA
		_ = picker.Bind(ColorPicker.ColorProperty, new Binding(nameof(ColorModel.Color)) { Source = model, Mode = BindingMode.TwoWay });
#else
		_ = BindingOperations.SetBinding(
			picker,
			ColorPicker.ColorProperty,
			new Binding(nameof(ColorModel.Color)) { Source = model, Mode = BindingMode.TwoWay }
		);
#endif // AVALONIA
	}

	private static void PushHue(ColorPicker picker, double hue) => picker.HueSliderPart!.Color = picker.HueSliderPart.Color with { Hue = hue };

	[TestMethod]
	public void UpdateColorLive_IsOffByDefault_SoTheColorChangesOnlyAtTheCommit()
	{
		var picker = new ColorPicker { Color = s_blue };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsFalse(picker.UpdateColorLive);

		PushHue(picker, 120.0);

		Assert.AreEqual(s_green, picker.LiveColor);
		Assert.AreEqual(s_blue, picker.Color);
	}

	[TestMethod]
	public void UpdateColorLive_MakesColorFollowEachLiveChange_BeforeTheLiveEventIsRaised()
	{
		var picker = new ColorPicker { Color = s_blue, UpdateColorLive = true };

		List<(ArgbColor Live, ArgbColor Committed)> seen = [];

		picker.LiveColorChanged += (_, _) => seen.Add((picker.LiveColor, picker.Color));

		using IDisposable scope = TestHost.Realize(picker);

		PushHue(picker, 120.0);

		Assert.AreEqual(s_green, picker.Color);
		Assert.AreSequenceEqual([(s_green, s_green)], seen, "The event sees the color that already followed.");

		picker.SquarePart!.Color = new HsvColor(Hue: 0.0, Saturation: 1.0, Value: 1.0);

		Assert.AreEqual(ArgbColor.FromRgb(255, 0, 0), picker.Color);
	}

	[TestMethod]
	public void UpdateColorLive_MakesTheIntensityFollowToo()
	{
		var picker = new ColorPicker { MaxIntensity = 4.0, UpdateColorLive = true };

		using IDisposable scope = TestHost.Realize(picker);

		picker.IntensitySliderPart!.Value = 2.5;

		Assert.AreEqual(2.5, picker.LiveIntensity);
		Assert.AreEqual(2.5, picker.Intensity);
	}

	[TestMethod]
	public void UpdateColorLive_AColorOnlyStep_KeepsAnIntensityThatTheHostSetAboveTheMaximum()
	{
		var picker = new ColorPicker { Color = s_blue, MaxIntensity = 2.0, UpdateColorLive = true };

		picker.Intensity = 5.0;

		using IDisposable scope = TestHost.Realize(picker);

		PushHue(picker, 120.0);

		Assert.AreEqual(s_green, picker.Color);
		Assert.AreEqual(2.0, picker.Intensity, "The intensity reads as the maximum.");

		picker.MaxIntensity = 8.0;

		Assert.AreEqual(5.0, picker.Intensity, "The value that the host assigned is still there, as the remarks of Intensity say.");
	}

	[TestMethod]
	public void UpdateColorLive_MakesATwoWayBindingSeeEachStepOfADrag_AndTheBoundValueIsNotWrittenBackAsAnotherEdit()
	{
		var model = new ColorModel { Color = s_blue };
		var picker = new ColorPicker { UpdateColorLive = true };

		BindColor(picker, model);

		using IDisposable scope = TestHost.Realize(picker);

		int setsBefore = model.Sets;
		int live = 0;

		picker.LiveColorChanged += (_, _) => live++;

		PushHue(picker, 120.0);

		Assert.AreEqual(s_green, model.Color, "The view model follows the drag.");
		Assert.AreEqual(1, model.Sets - setsBefore, "One live change reaches the model once.");
		Assert.AreEqual(1, live, "The value that the binding wrote does not start another edit.");

		model.Color = s_orange;

		Assert.AreEqual(s_orange, picker.Color);
		Assert.AreEqual(s_orange, picker.LiveColor, "A color of the host resets the live color.");
	}

	[TestMethod]
	public void Cancel_WithUpdateColorLive_GivesBackTheColorFromBeforeTheEdit_AndTheLiveEventComesFirst()
	{
		var picker = new ColorPicker { Color = s_blue, MaxIntensity = 4.0, Intensity = 1.5, UpdateColorLive = true };

		List<string> events = [];

		picker.LiveColorChanged += (_, _) => events.Add($"live {picker.LiveColor.ToHex(includeAlpha: false)} {picker.Color.ToHex(includeAlpha: false)}");
		picker.ColorCanceled += (_, _) => events.Add($"canceled {picker.Color.ToHex(includeAlpha: false)}");

		using IDisposable scope = TestHost.Realize(picker);

		PushHue(picker, 120.0);
		picker.IntensitySliderPart!.Value = 3.0;
		picker.Cancel();

		Assert.AreEqual(s_blue, picker.Color);
		Assert.AreEqual(1.5, picker.Intensity);
		Assert.AreEqual(s_blue, picker.LiveColor);
		Assert.AreEqual(1.5, picker.LiveIntensity);
		Assert.AreSequenceEqual(["live #00FF00 #00FF00", "live #00FF00 #00FF00", "live #0000FF #0000FF", "canceled #0000FF"], events);
	}

	[TestMethod]
	public void Commit_WithUpdateColorLive_KeepsTheColor_AndTheNextEditStartsFromIt()
	{
		var picker = new ColorPicker { Color = s_blue, UpdateColorLive = true };
		int commits = 0;

		picker.ColorCommitted += (_, _) => commits++;

		using IDisposable scope = TestHost.Realize(picker);

		PushHue(picker, 120.0);
		picker.Commit();

		Assert.AreEqual(s_green, picker.Color);
		Assert.AreEqual(1, commits);
		Assert.AreEqual(s_green, Assert.ContainsSingle(picker.RecentColors.Slots));

		PushHue(picker, 0.0);
		picker.Cancel();

		Assert.AreEqual(s_green, picker.Color, "The cancel gives back the color that the commit kept, not the one before it.");
	}

	[TestMethod]
	public void TheOpeningSwatch_WithUpdateColorLive_ShowsTheColorFromBeforeTheEdit_UntilTheCommit()
	{
		var picker = new ColorPicker { Color = s_blue, UpdateColorLive = true };

		using IDisposable scope = TestHost.Realize(picker);

		PushHue(picker, 120.0);

		Assert.AreEqual(s_green, ColorPickerTestHelpers.ColorOf(picker.CurrentPart!.Background));
		Assert.AreEqual(s_blue, ColorPickerTestHelpers.ColorOf(picker.OpeningPart!.Background));

		picker.Commit();

		Assert.AreEqual(s_green, ColorPickerTestHelpers.ColorOf(picker.OpeningPart.Background));
	}

	[TestMethod]
	public void AColorOfTheHost_DuringAnEdit_EndsTheEdit_AndIsTheColorThatACancelGivesBack()
	{
		var picker = new ColorPicker { Color = s_blue, UpdateColorLive = true };

		using IDisposable scope = TestHost.Realize(picker);

		PushHue(picker, 120.0);

		picker.Color = s_orange;

		Assert.AreEqual(s_orange, picker.LiveColor, "The color of the host resets the live color.");

		PushHue(picker, 240.0);
		picker.Cancel();

		Assert.AreEqual(s_orange, picker.Color);
	}

	[TestMethod]
	public void TurningUpdateColorLiveOn_DuringAnEdit_MakesColorTakeTheLiveColor_AndTurningItOffLeavesTheColorAsItStands()
	{
		var picker = new ColorPicker { Color = s_blue };

		using IDisposable scope = TestHost.Realize(picker);

		PushHue(picker, 120.0);

		Assert.AreEqual(s_blue, picker.Color);

		picker.UpdateColorLive = true;

		Assert.AreEqual(s_green, picker.Color);

		picker.UpdateColorLive = false;
		PushHue(picker, 0.0);

		Assert.AreEqual(s_green, picker.Color, "A color that no longer follows stays where it was.");

		picker.Cancel();

		Assert.AreEqual(s_green, picker.LiveColor, "With the following off, a cancel goes back to the color as it stands.");
	}

	[TestMethod]
	public void AnInlinePicker_WithUpdateColorLive_TakesEscapeForTheEditThatColorFollowed()
	{
		var picker = new ColorPicker { Color = s_blue, UpdateColorLive = true };

		using IDisposable scope = TestHost.Realize(picker);

		Assert.IsFalse(picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.SquarePart), "With no edit, the key is left to the dialog around the picker.");

		PushHue(picker, 120.0);

		Assert.IsTrue(picker.HandleKeyInput(Key.Escape, isControlHeld: false, picker.SquarePart), "Color equals the live color now, and the edit is still pending.");
		Assert.AreEqual(s_blue, picker.Color);
	}
}
