#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Styling;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers how the drag preview asks the system where the pointer is, what it follows when the system does not say,
/// and how it takes its look from the source of the drag.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DragPreviewPresenterTests
{
	private static readonly DragPreviewModel s_model = new(["a.cs", "b.cs", "c.cs"], "3 items");

	private sealed class ScriptedReader(bool answers)
	{
		public int Calls { get; private set; }

		public bool Read(object handle, out double screenX, out double screenY)
		{
			Calls++;

			screenX = 120.0;
			screenY = 80.0;

			return answers;
		}
	}

	[TestMethod]
	public void TheText_OfThePreview_IgnoresAnImplicitTextBlockStyleOfTheHost()
	{
		using IDisposable hostStyle = TextBlockStyleTestHelpers.Install();

		var preview = new DragPreview { Content = s_model };

		using IDisposable scope = TestHost.Realize(preview);

		TextBlockStyleTestHelpers.LayOut(preview);

		Assert.IsNotEmpty(TestHost.FindVisualDescendants<TextBlock>(preview), "The preview draws its label as text.");
		Assert.IsEmpty(TextBlockStyleTestHelpers.Offenders(preview), "The text takes the foreground of the preview.");
	}

	[TestMethod]
	public void AShownPreview_AsksTheSystemWhereThePointerIsOnEveryMove_UntilItIsClosed()
	{
		ScriptedReader reader = new(answers: true);
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), model: s_model);

		Assert.IsNotNull(preview.Handle);
		Assert.AreEqual(1, reader.Calls, "Showing the preview places it once.");

		preview.Move();
		preview.Move();

		Assert.AreEqual(3, reader.Calls);

		preview.Close();
		preview.Move();

		Assert.IsNull(preview.Handle);
		Assert.IsNull(preview.Preview);
		Assert.AreEqual(3, reader.Calls, "A closed preview reads nothing.");
	}

	[TestMethod]
	public void ADisposedPresenter_ClosesTheOpenPreview_ReadsNothingMore_AndShowsNoOther()
	{
		ScriptedReader reader = new(answers: true);
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), model: s_model);
		preview.Dispose();
		preview.Move();

		Assert.IsNull(preview.Handle, "Dispose closes the open preview.");
		Assert.IsNull(preview.Preview);
		Assert.AreEqual(1, reader.Calls, "A closed preview reads nothing.");

		_ = Assert.ThrowsExactly<ObjectDisposedException>(() => preview.Show(owner: new Border(), model: s_model));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => preview.Show(owner: null!, model: s_model));

		preview.Close();
		preview.Dispose();

		Assert.IsNull(preview.Handle, "Close and a second Dispose after Dispose do nothing.");
	}

	[TestMethod]
	public void APresenter_ThatWasNeverShown_DisposesWithoutAPreview()
	{
		DragPreviewPresenter preview = new(new ScriptedReader(answers: true).Read);

		preview.Dispose();

		Assert.IsNull(preview.Handle);
		_ = Assert.ThrowsExactly<ObjectDisposedException>(() => preview.Show(owner: new Border(), model: s_model));
	}

	[TestMethod]
	public void APreviewWhoseSystemReportsNoPosition_SurvivesAMoveBeforeAnyPositionWasSeen()
	{
		ScriptedReader reader = new(answers: false);
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), model: s_model);
		preview.Move();
		preview.HandleSeen(40.0, 30.0);
		preview.Close();

		Assert.AreEqual(3, reader.Calls);
		Assert.IsNull(preview.Handle);
	}

	[TestMethod]
	public void AShownPreview_ClosesTheEarlierOne()
	{
		ScriptedReader reader = new(answers: true);
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), model: s_model);
		object first = preview.Handle!;

		preview.Show(owner: new Border(), model: new DragPreviewModel([], "second"));

		Assert.AreNotSame(first, preview.Handle);

		preview.Close();
	}

	[TestMethod]
	public void AShownPreview_DrawsTheModelInOneControl_WhoseTemplateIsAppliedOnceHoweverOftenThePointerMoves()
	{
		ScriptedReader reader = new(answers: true);
		DragPreviewPresenter preview = new(reader.Read);

		preview.Show(owner: new Border(), model: s_model);

		DragPreview control = preview.Preview!;

		Assert.AreSame(s_model, control.Content);

		for (int move = 0; move < 30; move++)
			preview.Move();

		DragAndDropLookTestHelpers.ApplyTemplate(control);

		Assert.AreEqual(1, control.TemplateApplyCount, "The preview is created once for a drag, and the pointer moving only moves it.");

		preview.Close();
	}

	[TestMethod]
	public void AShownPreview_TakesTheValueOfEachKeyFromTheSource_SoAnOverrideOnAnAncestorReachesIt()
	{
		StackPanel ancestor = new();
		Border source = new();

		ancestor.Children.Add(source);
		ancestor.Resources[DragAndDropResourceKeys.DragPreviewBackground] = new SolidColorBrush(Colors.Magenta);

		using IDisposable scope = TestHost.ShowInHostWindow(ancestor);

		DragPreviewPresenter preview = new(
			(object handle, out double x, out double y) =>
			{
				x = 0.0;
				y = 0.0;

				return true;
			}
		);

		preview.Show(owner: source, model: s_model);

		DragPreview control = preview.Preview!;

		Assert.AreEqual(
			Colors.Magenta,
			DragAndDropLookTestHelpers.ColorOf(control.Background),
			"A separate window does not inherit from the ancestor, so the presenter copies the value."
		);

		Assert.AreEqual(
			Color.FromRgb(0xFF, 0xFF, 0xFF),
			DragAndDropLookTestHelpers.ColorOf(control.Foreground),
			"A key that only the theme defines is found through the source too."
		);

		preview.Close();
	}

	[TestMethod]
	public void AShownPreview_DrawsItsModelWithTheTemplateOfTheHost()
	{
#if AVALONIA
		FuncDataTemplate<DragPreviewModel> template = new((model, _) => new TextBlock { Text = model!.Label });
#else
		DataTemplate template = new() { DataType = typeof(DragPreviewModel) };
#endif // AVALONIA

		DragPreviewPresenter preview = new(
			(object handle, out double x, out double y) =>
			{
				x = 0.0;
				y = 0.0;

				return true;
			}
		);

		preview.Show(owner: new Border(), model: s_model, contentTemplate: template);

		Assert.AreSame(template, preview.Preview!.ContentTemplate);

		preview.Close();
	}

	[TestMethod]
	public void AShownPreview_TakesTheFontFamilyAndTheFontSizeOfTheSource_AsItsWindowInheritsNothingFromIt()
	{
		ContentControl source = new() { FontFamily = new FontFamily("Courier New"), FontSize = 19.0 };
		DragPreviewPresenter preview = new(new ScriptedReader(answers: true).Read);

		preview.Show(owner: source, model: s_model);

		DragPreview control = preview.Preview!;

#if AVALONIA
		Assert.AreEqual("Courier New", control.FontFamily.Name);
#else
		Assert.AreEqual("Courier New", control.FontFamily.Source);
#endif // AVALONIA
		Assert.AreEqual(19.0, control.FontSize);

		preview.Close();
	}

	[TestMethod]
	public void ThePreviewThatIsOpen_ReportsItsHeightToEveryControl_AndNoneOnceItIsClosed()
	{
		DragPreviewPresenter preview = new(new ScriptedReader(answers: true).Read);
		DragPreviewPresenter other = new(new ScriptedReader(answers: true).Read);

		try
		{
			Assert.AreEqual(0.0, DragPreviewPresenter.ShownHeight, "No preview is open, so there is no height.");

			preview.Show(owner: new Border(), model: s_model);

			Assert.IsGreaterThan(0.0, DragPreviewPresenter.ShownHeight, "A preview that is open has the height of its content.");

			other.Close();

			Assert.IsGreaterThan(0.0, DragPreviewPresenter.ShownHeight, "A presenter that shows nothing closes nothing of another one.");

			preview.Close();

			Assert.AreEqual(0.0, DragPreviewPresenter.ShownHeight);
		}
		finally
		{
			// A failed assertion must not leave the preview open for the tests that read the height after this one.
			preview.Dispose();
			other.Dispose();
		}
	}

#if !AVALONIA
	[TestMethod]
	public void ThePreviewOfAnotherUiThread_IsNoHeightOfThisOne_AndReadingItThrowsNothing()
	{
		using ManualResetEventSlim opened = new(initialState: false);
		using ManualResetEventSlim finish = new(initialState: false);

		double heightThere = 0.0;
		Exception? failure = null;

		// A second UI thread of the application opens a preview, as a window of its own thread would for a drag that starts there.
		Thread other = new(() =>
		{
			try
			{
				DragPreviewPresenter presenter = new(new ScriptedReader(answers: true).Read);

				presenter.Show(owner: new Border(), model: s_model);
				heightThere = DragPreviewPresenter.ShownHeight;
				opened.Set();

				finish.Wait();
				presenter.Dispose();
			}
			catch (Exception exception)
			{
				failure = exception;
				opened.Set();
			}
		});

		other.SetApartmentState(ApartmentState.STA);
		other.Start();

		try
		{
			opened.Wait();

			Assert.IsNull(failure, failure?.ToString());
			Assert.IsGreaterThan(0.0, heightThere, "The thread of the preview sees its height.");
			Assert.AreEqual(0.0, DragPreviewPresenter.ShownHeight, "A target on this thread sees no preview, and touches no window of the other one.");
		}
		finally
		{
			finish.Set();
			other.Join();
		}
	}

#endif // AVALONIA
	[TestMethod]
	public void AShownPreview_OfASourceOutsideAnyTree_ReadsTheKeysOfTheTheme()
	{
		DragPreviewPresenter preview = new(
			(object handle, out double x, out double y) =>
			{
				x = 0.0;
				y = 0.0;

				return true;
			}
		);

		preview.Show(owner: new Border(), model: s_model);

		DragPreview control = preview.Preview!;

		Assert.AreEqual(Color.FromArgb(a: 0xF0, r: 0x2D, g: 0x2D, b: 0x30), DragAndDropLookTestHelpers.ColorOf(control.Background));
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), DragAndDropLookTestHelpers.ColorOf(control.Foreground));

		preview.Close();
	}

	[TestMethod]
	public void AShownPreview_TakesTheValuesOfTheVariantThatTheSourceShows()
	{
		Border source = new();

#if AVALONIA
		ThemeVariantScope ancestor = new() { RequestedThemeVariant = ThemeVariant.Dark, Child = source };
#else
		StackPanel ancestor = new();

		ancestor.Children.Add(source);
		ancestor.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = DragAndDropResourceKeys.DarkThemeUri });
#endif // AVALONIA

		using IDisposable scope = TestHost.ShowInHostWindow(ancestor);

		DragPreviewPresenter preview = new(
			(object handle, out double x, out double y) =>
			{
				x = 0.0;
				y = 0.0;

				return true;
			}
		);

		preview.Show(owner: source, model: s_model);

		Assert.AreEqual(Color.FromArgb(a: 0xF0, r: 0x3C, g: 0x3C, b: 0x3C), DragAndDropLookTestHelpers.ColorOf(preview.Preview!.Background));

#if AVALONIA
		Assert.AreEqual(
			ThemeVariant.Dark,
			((Window)preview.Handle!).RequestedThemeVariant,
			"A variant scope above the source does not reach a separate window, so the window takes the variant."
		);
#endif // AVALONIA

		preview.Close();
	}

	[TestMethod]
	public void Show_RejectsMissingArguments()
	{
		DragPreviewPresenter preview = new();

		Assert.ThrowsExactly<ArgumentNullException>(() => preview.Show(owner: null!, model: s_model));
		Assert.ThrowsExactly<ArgumentNullException>(() => preview.Show(owner: new Border(), model: null!));
	}
}
