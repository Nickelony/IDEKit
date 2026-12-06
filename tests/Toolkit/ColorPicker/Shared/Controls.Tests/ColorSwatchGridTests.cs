using System.ComponentModel;
using System.Runtime.CompilerServices;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Input;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows.Controls;
using System.Windows.Input;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies the lookless swatch grid: the default template finds its part, a model describes each slot,
/// the selected color and the keyboard mark their swatches, and a click or a key becomes one gesture that a picker
/// above the grid reads.
/// </summary>
[STATestClass]
public sealed class ColorSwatchGridTests
{
	private static readonly ArgbColor s_red = ArgbColor.FromRgb(255, 0, 0);
	private static readonly ArgbColor s_green = ArgbColor.FromRgb(0, 255, 0);
	private static readonly ArgbColor s_blue = ArgbColor.FromRgb(0, 0, 255);

	[TestMethod]
	public void Realize_FindsThePartOfTheDefaultTemplate_AndShowsOneSwatchForEachSlot()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [s_red, null, s_blue]) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(grid, 200.0, 100.0);

		Assert.IsNotNull(grid.ItemsPart);
		Assert.HasCount(3, grid.Swatches);
		Assert.AreEqual(3, grid.ItemsPart.Items.Count);
	}

	[TestMethod]
	public void TheModels_DescribeEachSlot()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [s_red, null, new ArgbColor(A: 128, R: 1, G: 2, B: 3)]) };

		Assert.AreEqual(s_red, grid.Swatches[0].Color);
		Assert.AreEqual("#FF0000", grid.Swatches[0].Name);
		Assert.IsNotNull(grid.Swatches[0].Brush);
		Assert.IsFalse(grid.Swatches[0].IsEmpty);

		Assert.IsTrue(grid.Swatches[1].IsEmpty);
		Assert.IsNull(grid.Swatches[1].Color);
		Assert.IsNull(grid.Swatches[1].Name);
		Assert.IsNull(grid.Swatches[1].Brush);

		Assert.AreEqual("#80010203", grid.Swatches[2].Name);
		Assert.AreEqual(2, grid.Swatches[2].Index);
	}

	[TestMethod]
	public void TheSelectedColor_MarksTheFirstSwatchThatHoldsIt()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [s_red, s_green, s_green]), SelectedColor = s_green };

		Assert.IsFalse(grid.Swatches[0].IsSelected);
		Assert.IsTrue(grid.Swatches[1].IsSelected);
		Assert.IsFalse(grid.Swatches[2].IsSelected);

		grid.SelectedColor = null;

		Assert.IsFalse(grid.Swatches[1].IsSelected);
	}

	[TestMethod]
	public void AChangeOfTheSelectedColor_RaisesThePropertyChangeOfTheModelsThatChanged()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [s_red, s_green]), SelectedColor = s_red };
		List<string?> names = [];

		((INotifyPropertyChanged)grid.Swatches[0]).PropertyChanged += (_, e) => names.Add(e.PropertyName);
		((INotifyPropertyChanged)grid.Swatches[1]).PropertyChanged += (_, e) => names.Add(e.PropertyName);

		IReadOnlyList<ColorSwatchModel> before = grid.Swatches;

		grid.SelectedColor = s_green;

		Assert.AreSequenceEqual([nameof(ColorSwatchModel.IsSelected), nameof(ColorSwatchModel.IsSelected)], names);
		Assert.AreSame(before, grid.Swatches, "A selection changes the flags of the models and builds none.");
	}

	[TestMethod]
	public void AChangeOfThePalette_BuildsTheModelsAgain_AndSoDoesAChangeOfOneSlot()
	{
		var palette = new ColorPalette("Custom", [null, null], isEditable: true);
		var grid = new ColorSwatchGrid { Palette = palette };

		using var window = TestHost.ShowInHostWindow(grid);

		palette.SetSlot(1, s_blue);

		Assert.AreEqual(s_blue, grid.Swatches[1].Color);

		grid.Palette = new ColorPalette("Other", [s_red]);

		Assert.HasCount(1, grid.Swatches);

		palette.SetSlot(0, s_green);

		Assert.HasCount(1, grid.Swatches, "A palette that the grid no longer shows changes nothing.");

		grid.Palette = null;

		Assert.IsEmpty(grid.Swatches);
	}

	[TestMethod]
	public void AGridThatIsNotShown_DoesNotFollowTheSlotsOfItsPalette_AndBuildsThemWhenItIsShown()
	{
		var palette = new ColorPalette("Custom", [null, null], isEditable: true);
		var grid = new ColorSwatchGrid { Palette = palette };

		palette.SetSlot(1, s_blue);

		Assert.IsNull(grid.Swatches[1].Color, "A grid that is not in the tree holds no subscription to the palette.");

		using var window = TestHost.ShowInHostWindow(grid);

		Assert.AreEqual(s_blue, grid.Swatches[1].Color, "Showing the grid builds the swatches from the palette as it stands.");

		palette.SetSlot(0, s_red);

		Assert.AreEqual(s_red, grid.Swatches[0].Color);
	}

	[TestMethod]
	public void AGridThatLeavesTheTree_StopsFollowingThePalette_AndFollowsItAgainWhenItReturns()
	{
		var palette = new ColorPalette("Custom", [null, null], isEditable: true);
		var grid = new ColorSwatchGrid { Palette = palette };
		var host = new Border();

		using (TestHost.ShowInHostWindow(host))
		{
			host.Child = grid;
			ColorPickerTestHelpers.Pump(grid);

			palette.SetSlot(0, s_red);

			Assert.AreEqual(s_red, grid.Swatches[0].Color);

			host.Child = null;
			ColorPickerTestHelpers.Pump(grid);

			palette.SetSlot(0, s_green);

			Assert.AreEqual(s_red, grid.Swatches[0].Color, "A grid that left the tree no longer follows the palette.");

			host.Child = grid;
			ColorPickerTestHelpers.Pump(grid);

			Assert.AreEqual(s_green, grid.Swatches[0].Color, "A grid that returns builds its swatches again.");
		}
	}

	[TestMethod]
	public void AGridThatWasShownAndHidden_IsNotKeptAliveByAPaletteThatOutlivesIt()
	{
		var palette = new ColorPalette("Custom", [s_red, s_green], isEditable: true);

		WeakReference hidden = ShowAndHide(palette);
		WeakReference shown = Show(palette);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.IsFalse(hidden.IsAlive, "The palette holds no reference to a grid that left the tree.");
		Assert.IsTrue(shown.IsAlive, "The grid that is shown is followed, so the palette holds it.");

		GC.KeepAlive(palette);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference ShowAndHide(ColorPalette palette)
	{
		var grid = new ColorSwatchGrid { Palette = palette };

		grid.HandleShown();
		grid.HandleHidden();

		return new WeakReference(grid);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference Show(ColorPalette palette)
	{
		var grid = new ColorSwatchGrid { Palette = palette };

		grid.HandleShown();

		return new WeakReference(grid);
	}

	[TestMethod]
	public void ThePalette_MustHaveAPositiveNumberOfColumns() => Assert.ThrowsExactly<ArgumentException>(() => new ColorSwatchGrid { Columns = 0 });

	[TestMethod]
	public void TheKeyboard_IsOnTheFirstSwatchAndMovesWithTheArrowHomeAndEndKeys()
	{
		var grid = new ColorSwatchGrid { Columns = 3, Palette = new ColorPalette("Basic", [s_red, s_green, s_blue, s_red, s_green, s_blue, s_red]) };

		Assert.AreEqual(0, grid.CursorIndex);

		Assert.IsTrue(grid.HandleKey(Key.Right, isControlHeld: false));
		Assert.AreEqual(1, grid.CursorIndex);

		Assert.IsTrue(grid.HandleKey(Key.Down, isControlHeld: false));
		Assert.AreEqual(4, grid.CursorIndex);

		Assert.IsTrue(grid.HandleKey(Key.Up, isControlHeld: false));
		Assert.AreEqual(1, grid.CursorIndex);

		Assert.IsTrue(grid.HandleKey(Key.End, isControlHeld: false));
		Assert.AreEqual(6, grid.CursorIndex);

		Assert.IsTrue(grid.HandleKey(Key.Down, isControlHeld: false));
		Assert.AreEqual(6, grid.CursorIndex, "The cursor stops at the last swatch.");

		Assert.IsTrue(grid.HandleKey(Key.Home, isControlHeld: false));
		Assert.AreEqual(0, grid.CursorIndex);

		Assert.IsTrue(grid.HandleKey(Key.Left, isControlHeld: false));
		Assert.AreEqual(0, grid.CursorIndex, "The cursor stops at the first swatch.");
	}

	[TestMethod]
	public void AGridWithNoSwatches_TakesNoKey()
	{
		var grid = new ColorSwatchGrid();
		Assert.IsFalse(grid.HandleKey(Key.Right, isControlHeld: false));
	}

	[TestMethod]
	public void TheKeys_RaiseTheGestureOfTheSwatchTheKeyboardIsOn()
	{
		var palette = new ColorPalette("Custom", [s_red, s_green], isEditable: true);
		var grid = new ColorSwatchGrid { Palette = palette };

		List<(int Index, ColorSwatchActionKind Action, ArgbColor? Color)> gestures = [];

		grid.SwatchActionRequested += (_, e) => gestures.Add((e.Index, e.Action, e.Color));

		grid.HandleKey(Key.Right, isControlHeld: false);

		Assert.IsTrue(grid.HandleKey(Key.Space, isControlHeld: false));
		Assert.IsTrue(grid.HandleKey(Key.Enter, isControlHeld: false));
		Assert.IsTrue(grid.HandleKey(Key.Enter, isControlHeld: true));
		Assert.IsTrue(grid.HandleKey(Key.Delete, isControlHeld: false));

		Assert.AreSequenceEqual(
			[
				(1, ColorSwatchActionKind.Choose, s_green),
				(1, ColorSwatchActionKind.Commit, s_green),
				(1, ColorSwatchActionKind.Assign, s_green),
				(1, ColorSwatchActionKind.Clear, s_green),
			],

			gestures
		);
	}

	[TestMethod]
	public void TheKeyboardSwatch_IsMarkedCurrentOnlyWhileTheGridHoldsTheFocus()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [s_red, s_green]) };

		Assert.IsFalse(grid.Swatches[0].IsCurrent);

		grid.HandleFocusChanged(hasFocus: true);

		Assert.IsTrue(grid.Swatches[0].IsCurrent);

		grid.HandleKey(Key.Right, isControlHeld: false);

		Assert.IsFalse(grid.Swatches[0].IsCurrent);
		Assert.IsTrue(grid.Swatches[1].IsCurrent);

		grid.HandleFocusChanged(hasFocus: false);

		Assert.IsFalse(grid.Swatches[1].IsCurrent);
	}

	[TestMethod]
	public void APress_ChoosesTheSwatchUnderThePointer_AnADoubleClickCommitsIt_AndControlAssigns()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Custom", [s_red, s_green], isEditable: true) };
		List<(int Index, ColorSwatchActionKind Action)> gestures = [];

		grid.SwatchActionRequested += (_, e) => gestures.Add((e.Index, e.Action));

		Assert.IsTrue(grid.HandlePress(ColorPickerTestHelpers.SourceOf(grid.Swatches[1]), clickCount: 1, isControlHeld: false));
		Assert.IsTrue(grid.HandlePress(ColorPickerTestHelpers.SourceOf(grid.Swatches[0]), clickCount: 2, isControlHeld: false));
		Assert.IsTrue(grid.HandlePress(ColorPickerTestHelpers.SourceOf(grid.Swatches[1]), clickCount: 1, isControlHeld: true));

		Assert.AreSequenceEqual([(1, ColorSwatchActionKind.Choose), (0, ColorSwatchActionKind.Commit), (1, ColorSwatchActionKind.Assign)], gestures);
	}

	[TestMethod]
	public void APressOnAnEmptySwatchOfTheDefaultTemplate_StoresTheLiveColorInThePalette()
	{
		var custom = new ColorPalette("Custom", [ArgbColor.FromRgb(1, 2, 3), null, null], isEditable: true);
		var picker = new ColorPicker { Palettes = [custom], Color = ArgbColor.FromRgb(200, 100, 50) };

		using IDisposable scope = ColorPickerTestHelpers.RealizeAt(picker, 320.0, 480.0);

		ColorSwatchGrid grid = TestHost.FindVisualDescendants<ColorSwatchGrid>(picker.PalettesPart!).First();

		ColorPickerTestHelpers.PressSwatch(picker, grid, index: 1);

		Assert.AreEqual(ArgbColor.FromRgb(200, 100, 50), custom.Slots[1]);
	}

	[TestMethod]
	public void APressOutsideTheSwatches_IsNoGesture()
	{
		var grid = new ColorSwatchGrid { Palette = new ColorPalette("Basic", [s_red]) };
		int gestures = 0;
		grid.SwatchActionRequested += (_, _) => gestures++;

		Assert.IsFalse(grid.HandlePress(source: null, clickCount: 1, isControlHeld: false));
		Assert.AreEqual(0, gestures);
	}

	[TestMethod]
	public void TheGesture_BubblesToAnElementAboveTheGrid()
	{
		var palette = new ColorPalette("Basic", [s_red, s_green]);
		var grid = new ColorSwatchGrid { Palette = palette };
		var host = new Border { Child = grid };

		SwatchActionRequestedEventArgs? received = null;

		host.AddHandler(ColorSwatchGrid.SwatchActionRequestedEvent, (EventHandler<SwatchActionRequestedEventArgs>)((_, e) => received = e));

		grid.HandleKey(Key.Right, isControlHeld: false);
		grid.HandleKey(Key.Space, isControlHeld: false);

		Assert.IsNotNull(received);
		Assert.AreSame(palette, received.Palette);
		Assert.AreEqual(1, received.Index);
		Assert.AreEqual(ColorSwatchActionKind.Choose, received.Action);
	}

	[TestMethod]
	public void TheGesture_KeepsTheColorOfTheSlotWhenTheGestureWasMade_AfterThePaletteChanged()
	{
		var palette = new ColorPalette("Basic", [s_red, s_green], isEditable: true);
		var grid = new ColorSwatchGrid { Palette = palette };

		SwatchActionRequestedEventArgs? received = null;

		grid.SwatchActionRequested += (_, e) => received = e;
		grid.HandleKey(Key.Right, isControlHeld: false);
		grid.HandleKey(Key.Space, isControlHeld: false);

		Assert.IsNotNull(received);

		palette.SetSlot(1, s_red);

		Assert.AreEqual(s_green, received.Color);

		palette.Replace([s_red]);

		Assert.AreEqual(s_green, received.Color);
	}
}
