using Nickelony.CodeKit.LanguageFeatures.Controllers.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Controllers.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
using Brush = Avalonia.Media.IBrush;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
using ShapePath = System.Windows.Shapes.Path;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the breadcrumb bar as a lookless control: its template, its keys, its host part, its segments and a switch
/// of the theme variant.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class BreadcrumbBarTests
{
	private static Color ColorOf(Brush? brush) =>
#if AVALONIA
		((ISolidColorBrush)brush!).Color;
#else
		((SolidColorBrush)brush!).Color;
#endif

	private static void SwitchToDark(HostWindow window)
	{
#if AVALONIA
		window.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif
	}

	private static double Height(BreadcrumbBar bar) =>
#if AVALONIA
		bar.Bounds.Height;
#else
		bar.ActualHeight;
#endif

	// The height of the bar and the top of the text view, which moves when the bar changes its height.
	private static (double Height, double Top) Measure(BreadcrumbBar bar, TextEditor editor, DockPanel panel) =>
#if AVALONIA
		(bar.Bounds.Height, editor.TextArea.TextView.TranslatePoint(default, panel)!.Value.Y);
#else
		(bar.ActualHeight, editor.TextArea.TextView.TranslatePoint(default, panel).Y);
#endif

	private static ContentPresenter FindPart(Control control, string name) =>
#if AVALONIA
		control.GetVisualDescendants().OfType<ContentPresenter>().Single(part => part.Name == name);
#else
		(ContentPresenter)control.Template.FindName(name, control);
#endif

	private static BreadcrumbBar CreateBarWithTwoSegments()
	{
		DocumentSymbol inner = new("inner", DocumentSymbolKind.Function, TextRange.FromBounds(15, 22));
		DocumentSymbol function = new("f", DocumentSymbolKind.Function, TextRange.FromBounds(0, 30));

		var bar = new BreadcrumbBar();

		bar.SetSegments([new DocumentSymbolPathSegment(function, [function]), new DocumentSymbolPathSegment(inner, [inner])]);

		return bar;
	}

	[TestMethod]
	public void Realize_GivesTheBarTheLightValuesOfItsKeys()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		using (TestHost.Realize(bar))
		{
			Assert.AreEqual(1, bar.TemplateApplyCount);
			Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(bar.Background));
			Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(bar.Foreground));
		}
	}

	[TestMethod]
	public void Realize_WithAKeyOverriddenOnTheBar_TakesTheOverrideWithoutATemplate()
	{
		Brush background = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		bar.Resources[LanguageFeaturesResourceKeys.BreadcrumbBarBackground] = background;

		using (TestHost.Realize(bar))
			Assert.AreSame(background, bar.Background);
	}

	[TestMethod]
	public void Realize_ShowsThePanelOfTheSegmentsInTheHostPart()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		using (TestHost.Realize(bar))
			Assert.AreSame(bar.SegmentsPanel, FindPart(bar, BreadcrumbBar.SegmentsHostPartName).Content);
	}

	[TestMethod]
	public void SetSegments_AgainAndAgain_NeverAppliesTheTemplateAgain()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		using (TestHost.Realize(bar))
		{
			DocumentSymbol symbol = new("g", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

			bar.SetSegments([new DocumentSymbolPathSegment(symbol, [symbol])]);
			bar.SetSegments([]);

			Assert.AreEqual(1, bar.TemplateApplyCount);
		}
	}

	[TestMethod]
	public void Show_GivesTheSegmentsTheForegroundOfTheBar()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();
		Brush foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));

		bar.Foreground = foreground;

		using (TestHost.ShowInHostWindow(bar))
		{
			Button[] segments = [.. bar.SegmentsPanel.Children.OfType<Button>()];

			Assert.HasCount(2, segments);
			Assert.IsTrue(segments.All(segment => ReferenceEquals(foreground, segment.Foreground)));
			Assert.AreSame(foreground, bar.SegmentsPanel.Children.OfType<ShapePath>().Single().Stroke);
		}
	}

	// The label, the separators and the segments of a bar that was built before it had a tree, a template or a key, which is how a host that
	// keeps the bar collapsed until a document has symbols builds it.
	private static (BreadcrumbBar Bar, Border Host, Brush Foreground) CreateBarThatWasBuiltBeforeItsKeyExisted()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		bar.FileName = "file.lua";

		var host = new Border { Child = bar };
		Brush foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));

		return (bar, host, foreground);
	}

	private static void AssertEveryTextTakesTheForeground(BreadcrumbBar bar, Brush foreground)
	{
		Color expected = ColorOf(foreground);

		Assert.AreEqual(expected, ColorOf(bar.Foreground));

		TextBlock[] texts = [.. bar.SegmentsPanel.Children.OfType<TextBlock>()];
		ShapePath[] separators = [.. bar.SegmentsPanel.Children.OfType<ShapePath>()];
		Button[] segments = [.. bar.SegmentsPanel.Children.OfType<Button>()];

		// The file name, and a separator before each of the two segments.
		Assert.HasCount(1, texts);
		Assert.HasCount(2, separators);
		Assert.HasCount(2, segments);

		Assert.IsTrue(texts.All(text => ColorOf(text.Foreground) == expected), "The file name takes the foreground of the bar.");
		Assert.IsTrue(separators.All(separator => ColorOf(separator.Stroke) == expected), "The separators stroke the foreground of the bar.");
		Assert.IsTrue(segments.All(segment => ColorOf(segment.Foreground) == expected), "The segments take the foreground of the bar.");
	}

	[TestMethod]
	public void Show_KeyOfAnAncestorThatExistedBeforeTheFirstShow_ColorsTheTextBuiltBeforeTheBarHadATree()
	{
		(BreadcrumbBar bar, Border host, Brush foreground) = CreateBarThatWasBuiltBeforeItsKeyExisted();

		host.Resources[LanguageFeaturesResourceKeys.BreadcrumbBarForeground] = foreground;

		using (TestHost.ShowInHostWindow(host))
			AssertEveryTextTakesTheForeground(bar, foreground);
	}

	[TestMethod]
	public void Show_KeyOfAnAncestorWrittenAfterTheFirstShow_ColorsTheTextBuiltBeforeIt()
	{
		(BreadcrumbBar bar, Border host, Brush foreground) = CreateBarThatWasBuiltBeforeItsKeyExisted();

		using HostWindow window = TestHost.ShowInHostWindow(host);

		// The first paint has the values of the library, and a host writes its theme keys to the resources afterwards.
		host.Resources[LanguageFeaturesResourceKeys.BreadcrumbBarForeground] = foreground;

#if AVALONIA
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif

		AssertEveryTextTakesTheForeground(bar, foreground);
	}

	[TestMethod]
	public void Segments_BuiltBeforeTheTemplateAndTheTree_TakeTheForegroundAndTheFontOfTheBarByInheritance()
	{
		// The order of a host that keeps the bar out of the tree until it has symbols: the segments exist first, and the bar gets its template last.
		BreadcrumbBar bar = CreateBarWithTwoSegments();
		Brush foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));

		bar.Resources[LanguageFeaturesResourceKeys.BreadcrumbBarForeground] = foreground;
		bar.FontSize = 17.0;

		Assert.AreEqual(0, bar.TemplateApplyCount);

		using (TestHost.ShowInHostWindow(bar))
		{
			Button[] segments = [.. bar.SegmentsPanel.Children.OfType<Button>()];

			Assert.HasCount(2, segments);

			foreach (Button segment in segments)
			{
				Assert.AreEqual(ColorOf(foreground), ColorOf(segment.Foreground));
				Assert.AreEqual(17.0, segment.FontSize);

#if !AVALONIA
				// The segment resolves nothing of its own: a value of its style that binds to the bar would wait for the bar to be found, and this one is
				// inherited from the bar through the tree.
				Assert.AreEqual(BaseValueSource.Inherited, DependencyPropertyHelper.GetValueSource(segment, Control.ForegroundProperty).BaseValueSource);
				Assert.AreEqual(BaseValueSource.Inherited, DependencyPropertyHelper.GetValueSource(segment, Control.FontSizeProperty).BaseValueSource);
#endif
			}
		}
	}

	[TestMethod]
	public void Segment_WithoutAnIconBesideOneWithAnIcon_KeepsItsNameInTheMiddle()
	{
		DocumentSymbol iconed = new("iconed", DocumentSymbolKind.Function, TextRange.FromBounds(0, 20));
		DocumentSymbol plain = new("plain", DocumentSymbolKind.Function, TextRange.FromBounds(5, 15));

		var bar = new BreadcrumbBar { IconFactory = symbol => symbol == iconed ? new Border { Width = 16, Height = 16 } : null };

		bar.SetSegments([new DocumentSymbolPathSegment(iconed, [iconed]), new DocumentSymbolPathSegment(plain, [plain])]);

		using (TestHost.ShowInHostWindow(bar))
		{
			Button segment = bar.SegmentsPanel.Children.OfType<Button>().Last();

			Assert.AreEqual("plain", segment.Content);

			// A segment is as high as the room that the bar gives it, whatever its content is, and it centers its name.
			Assert.AreEqual(HeightOf(bar.SegmentsPanel.Children.OfType<Button>().First()), HeightOf(segment), 0.01);
			Assert.IsLessThan(1.0, Math.Abs(VerticalCenterOfTheName(segment) - (HeightOf(segment) / 2.0)));
		}
	}

	[TestMethod]
	public void Bar_HasTheFixedHeight_WhateverItsFontItsIconsAndItsPathAre()
	{
		DocumentSymbol tall = new("tall", DocumentSymbolKind.Function, TextRange.FromBounds(0, 20));
		DocumentSymbol plain = new("plain", DocumentSymbolKind.Function, TextRange.FromBounds(5, 15));
		DocumentSymbolPathSegment[] path = [new DocumentSymbolPathSegment(tall, [tall]), new DocumentSymbolPathSegment(plain, [plain])];

		foreach (double fontSize in new[] { 8.0, 12.0, 20.0, 40.0 })
		{
			foreach (bool hasIcons in new[] { false, true })
			{
				foreach (bool hasName in new[] { false, true })
				{
					foreach (bool hasPath in new[] { false, true })
					{
						var bar = new BreadcrumbBar
						{
							FontSize = fontSize,
							FileName = hasName ? "main.lua" : string.Empty,

							// An icon that is taller than the bar is clipped, and does not stretch it.
							IconFactory = hasIcons ? _ => new Border { Width = 16, Height = 48 } : null,
						};

						bar.SetSegments(hasPath ? path : []);

						using (TestHost.ShowInHostWindow(bar))
						{
							Assert.AreEqual(
								ExpectedHeight,
								Height(bar),
								0.01,
								$"The height of the bar with font size {fontSize}, icons {hasIcons}, a name {hasName} and a path {hasPath}."
							);
						}
					}
				}
			}
		}
	}

	[TestMethod]
	public void Separator_IsAChevronThatIsStrokedInTheForegroundOfTheBar()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();
		Brush foreground = new SolidColorBrush(Color.FromRgb(0x12, 0x34, 0x56));

		bar.Foreground = foreground;

		using (TestHost.ShowInHostWindow(bar))
		{
			ShapePath separator = bar.SegmentsPanel.Children.OfType<ShapePath>().Single();

			Assert.IsNotNull(separator.Data, "The chevron is a geometry of the theme.");
			Assert.AreSame(foreground, separator.Stroke);
			Assert.IsGreaterThan(1.0, separator.StrokeThickness, "A stroke of a pixel or less is too faint to tell an arrow.");

			// The chevron points right: it is taller than it is wide, and it sits in the middle of its box.
			Rect bounds = separator.Data.Bounds;

			Assert.IsGreaterThan(3.0, bounds.Width);
			Assert.IsGreaterThan(bounds.Width, bounds.Height);
			Assert.AreEqual(bounds.Left, separator.Width - bounds.Right, 0.5);
			Assert.AreEqual(bounds.Top, separator.Height - bounds.Bottom, 0.5);
		}
	}

	[TestMethod]
	public void Spacing_OfTheBarAndOfItsSegments_IsTheSameOnBothSides()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		using (TestHost.ShowInHostWindow(bar))
		{
			Assert.AreEqual(bar.Padding.Left, bar.Padding.Right);

			foreach (Button segment in bar.SegmentsPanel.Children.OfType<Button>())
			{
				Assert.AreEqual(segment.Padding.Left, segment.Padding.Right);
				Assert.IsGreaterThanOrEqualTo(3.0, segment.Padding.Left, "A segment keeps its name off the edge of the highlight.");
			}
		}
	}

	// The key BreadcrumbBarHeight in the theme of the package: the height of every bar, which a test pins here so that a change of the number is a decision.
	private const double ExpectedHeight = 22.0;

	private static double HeightOf(Button segment) =>
#if AVALONIA
		segment.Bounds.Height;
#else
		segment.ActualHeight;
#endif // AVALONIA

	// The middle of the text of a segment that shows its plain name, measured from the top of the segment.
	private static double VerticalCenterOfTheName(Button segment)
	{
#if AVALONIA
		TextBlock name = segment.GetVisualDescendants().OfType<TextBlock>().First();

		return name.TranslatePoint(new Point(0.0, name.Bounds.Height / 2.0), segment)!.Value.Y;
#else
		TextBlock name = DescendantsOf(segment).OfType<TextBlock>().First();

		return name.TranslatePoint(new Point(0.0, name.ActualHeight / 2.0), segment).Y;
#endif // AVALONIA
	}

#if !AVALONIA
	private static IEnumerable<DependencyObject> DescendantsOf(DependencyObject root)
	{
		for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);

			yield return child;

			foreach (DependencyObject descendant in DescendantsOf(child))
				yield return descendant;
		}
	}
#endif

	[TestMethod]
	public void Show_BarCollapsedWhileItWasBuilt_ColorsTheTextOnceItIsVisible()
	{
		(BreadcrumbBar bar, Border host, Brush foreground) = CreateBarThatWasBuiltBeforeItsKeyExisted();

		host.Resources[LanguageFeaturesResourceKeys.BreadcrumbBarForeground] = foreground;

#if AVALONIA
		bar.IsVisible = false;
#else
		bar.Visibility = Visibility.Collapsed;
#endif

		using HostWindow window = TestHost.ShowInHostWindow(host);

		// The bar builds its segments again while it is collapsed, so no template was applied to show them.
		DocumentSymbol symbol = new("g", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		bar.SetSegments([new DocumentSymbolPathSegment(symbol, [symbol])]);
		Assert.AreEqual(0, bar.TemplateApplyCount);

#if AVALONIA
		bar.IsVisible = true;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		bar.Visibility = Visibility.Visible;
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif

		Assert.AreEqual(ColorOf(foreground), ColorOf(bar.Foreground));

		Button segment = bar.SegmentsPanel.Children.OfType<Button>().Single();

		Assert.AreEqual(ColorOf(foreground), ColorOf(segment.Foreground));
		Assert.AreEqual(ColorOf(foreground), ColorOf(bar.SegmentsPanel.Children.OfType<TextBlock>().First().Foreground));
	}

	[TestMethod]
	public void Show_ThenASwitchToDark_RecolorsTheBarAndItsSegmentsWithoutBuildingThemAgain()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();
		using HostWindow hostWindow = TestHost.ShowInHostWindow(bar);
		Control firstSegment = bar.SegmentsPanel.Children.OfType<Button>().First();

		SwitchToDark(hostWindow);

		Assert.AreSame(firstSegment, bar.SegmentsPanel.Children.OfType<Button>().First());
		Assert.AreEqual(Color.FromRgb(0x1E, 0x1E, 0x1E), ColorOf(bar.Background));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(bar.Foreground));
		Assert.AreEqual(Color.FromRgb(0xD4, 0xD4, 0xD4), ColorOf(((Button)firstSegment).Foreground));
	}

	[TestMethod]
	public void Bar_WhenTheCaretMovesBetweenAMemberAndABlankLine_KeepsItsHeightAndTheTopOfTheTextView()
	{
		// The function spans offsets 0 to 26, the inner call 15 to 22, and the blank line starts at 27 outside every symbol.
		const string text = "function f()\n  inner()\nend\n\nlocal x";

		TextEditor editor = TestHost.CreateEditor(text);

		var bar = new BreadcrumbBar();
		var panel = new DockPanel();

		DockPanel.SetDock(bar, Dock.Top);

		panel.Children.Add(bar);
		panel.Children.Add(editor);

		DocumentSymbol inner = new("inner", DocumentSymbolKind.Function, TextRange.FromBounds(15, 22));

		DocumentSymbol function = new(
			name: "f",
			kind: DocumentSymbolKind.Function,
			range: TextRange.FromBounds(0, 26),
			selectionRange: TextRange.FromBounds(9, 10)
		)
		{
			Children = [inner],
		};

		using (TestHost.ShowInHostWindow(panel))
		{
			using DocumentSymbolController symbols = DocumentSymbolControllerFactory.Create(
				editor: editor.GetCodeEditor(),
				documentUri: TestDocumentUris.Of("bar-height.lua"),
				provider: new FixedSymbolProvider(function),

				options: DocumentSymbolControllerOptions.Default with
				{
					DebounceDelay = TimeSpan.FromMilliseconds(1.0),
				}
			);

			DispatcherTestHelpers.PumpUntil(() => symbols.Snapshot.Symbols.Count > 0);

			using BreadcrumbsController controller = BreadcrumbsControllerFactory.Create(editor.GetCodeEditor(), symbols, bar);

			editor.TextArea.Caret.Offset = 17;
			panel.UpdateLayout();

			Assert.HasCount(2, bar.Segments);

			(double height, double top) = Measure(bar, editor, panel);

			Assert.IsGreaterThan(10.0, height, "A bar with segments must be higher than its padding.");

			editor.TextArea.Caret.Offset = 27;
			panel.UpdateLayout();

			Assert.IsEmpty(bar.Segments);

			(double emptyHeight, double emptyTop) = Measure(bar, editor, panel);

			Assert.AreEqual(expected: height, actual: emptyHeight, delta: 0.01, message: "The bar keeps its height while the path is empty.");
			Assert.AreEqual(expected: top, actual: emptyTop, delta: 0.01, message: "The text view does not move when the caret leaves the symbols.");

			editor.TextArea.Caret.Offset = 17;
			panel.UpdateLayout();

			(double backHeight, double backTop) = Measure(bar, editor, panel);

			Assert.AreEqual(height, backHeight, 0.01);
			Assert.AreEqual(top, backTop, 0.01);
		}
	}

	[TestMethod]
	public void Bar_WithoutAPath_ShowsAnEmptyRowOfTheHeightOfASegment()
	{
		var withPath = CreateBarWithTwoSegments();
		var empty = new BreadcrumbBar();

		using (TestHost.ShowInHostWindow(withPath))
		{
			using (TestHost.ShowInHostWindow(empty))
			{
				Assert.IsEmpty(empty.Segments);
				Assert.AreEqual(Height(withPath), Height(empty), 0.01);
			}
		}
	}

	[TestMethod]
	public void FileName_ShowsALabelBeforeThePath_AndAnEmptyPathStillShowsIt()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		bar.FileName = "main.lua";

		Assert.AreEqual("main.lua", ((TextBlock)bar.SegmentsPanel.Children[0]).Text);
		Assert.HasCount(2, bar.SegmentsPanel.Children.OfType<Button>());
		Assert.HasCount(1, bar.SegmentsPanel.Children.OfType<TextBlock>(), "The label.");
		Assert.HasCount(2, bar.SegmentsPanel.Children.OfType<ShapePath>(), "The two separators.");

		bar.SetSegments([]);

		Assert.HasCount(1, bar.SegmentsPanel.Children);
		Assert.AreEqual("main.lua", ((TextBlock)bar.SegmentsPanel.Children[0]).Text);

		bar.FileName = string.Empty;

		Assert.HasCount(1, bar.SegmentsPanel.Children, "An empty name leaves the invisible row of an empty bar.");
		Assert.AreNotEqual("main.lua", ((TextBlock)bar.SegmentsPanel.Children[0]).Text);
	}

	[TestMethod]
	public void FileName_Null_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new BreadcrumbBar().FileName = null!);

	[TestMethod]
	public void FileIcon_ShowsBeforeTheLabelOfTheFile_AndNullShowsNone()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		bar.FileName = "main.lua";

		Assert.IsInstanceOfType<TextBlock>(bar.SegmentsPanel.Children[0], "Without an icon the file segment is the label alone.");

		var icon = new Border { Width = 16, Height = 16 };

		bar.FileIcon = icon;

		var file = (StackPanel)bar.SegmentsPanel.Children[0];

		Assert.AreSame(icon, file.Children[0]);
		Assert.AreEqual("main.lua", ((TextBlock)file.Children[1]).Text);
		Assert.AreEqual(4.0, file.Margin.Left, "The icon starts where the icon of a symbol segment does, after the padding of its button.");
		Assert.HasCount(2, bar.SegmentsPanel.Children.OfType<Button>());
		Assert.HasCount(2, bar.SegmentsPanel.Children.OfType<ShapePath>(), "The two separators.");

		bar.FileIcon = null;

		Assert.IsInstanceOfType<TextBlock>(bar.SegmentsPanel.Children[0]);
		Assert.IsNull(icon.Parent, "The bar lets go of an icon it no longer shows.");
	}

	[TestMethod]
	public void FileIcon_AnImage_IsDrawnAtTheSizeOfAnIcon_AndANewSetOfSegmentsKeepsAnElementIcon()
	{
		BreadcrumbBar bar = CreateBarWithTwoSegments();

		bar.FileName = "main.lua";
		bar.FileIcon = new DrawingImage();

		var image = (Image)((StackPanel)bar.SegmentsPanel.Children[0]).Children[0];

		Assert.AreEqual(16.0, image.Width);
		Assert.AreEqual(16.0, image.Height);

		var icon = new Border();

		bar.FileIcon = icon;
		bar.SetSegments(bar.Segments);

		Assert.AreSame(icon, ((StackPanel)bar.SegmentsPanel.Children[0]).Children[0], "A rebuild shows the same element again.");
	}

	[TestMethod]
	public void FileIcon_WithoutAFileName_ShowsNothing()
	{
		var bar = new BreadcrumbBar { FileIcon = new Border() };

		Assert.HasCount(1, bar.SegmentsPanel.Children);
		Assert.IsInstanceOfType<TextBlock>(bar.SegmentsPanel.Children[0], "The invisible gap of an empty bar.");
	}

	[TestMethod]
	public void Bar_WithAFileNameAndNoPath_HasTheHeightOfABarWithSegments()
	{
		var withPath = CreateBarWithTwoSegments();
		var named = new BreadcrumbBar { FileName = "main.lua" };

		using (TestHost.ShowInHostWindow(withPath))
		{
			using (TestHost.ShowInHostWindow(named))
				Assert.AreEqual(Height(withPath), Height(named), 0.01);
		}
	}

	[TestMethod]
	public void CreateMenu_ShowsAnUnderscoreOfASiblingNameAsItIs_AndNamesTheItem()
	{
		DocumentSymbol symbol = new("count_words", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		ContextMenu menu = new BreadcrumbBar().CreateMenu(new DocumentSymbolPathSegment(symbol, [symbol]));

		var item = (MenuItem)menu.Items[0]!;

		Assert.AreEqual("count_words", ((TextBlock)item.Header!).Text);
		Assert.AreEqual("count_words", AutomationProperties.GetName(item));
	}

	[TestMethod]
	public void IconFactory_ThatThrows_LeavesSetSegmentsToTheCaller()
	{
		DocumentSymbol symbol = new("first", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		var bar = new BreadcrumbBar { IconFactory = _ => throw new InvalidOperationException("No icon.") };

		Assert.ThrowsExactly<InvalidOperationException>(() => bar.SetSegments([new DocumentSymbolPathSegment(symbol, [symbol])]));
	}

	[TestMethod]
	public void IconFactory_ForASymbol_ShowsTheIconBeforeTheNameOfItsSegmentAndInItsEntryOfTheList()
	{
		DocumentSymbol first = new("first", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));
		DocumentSymbol second = new("second", DocumentSymbolKind.Function, TextRange.FromBounds(6, 12));
		DocumentSymbolPathSegment segment = new(first, [first, second]);

		var bar = new BreadcrumbBar();

		bar.SetSegments([segment]);

		Assert.AreEqual("first", bar.SegmentsPanel.Children.OfType<Button>().Single().Content, "Without a factory a segment shows its name.");
		Assert.AreEqual("first", AutomationProperties.GetName(bar.SegmentsPanel.Children.OfType<Button>().Single()));

		var created = new List<DocumentSymbol>();

		bar.IconFactory = symbol =>
		{
			created.Add(symbol);

			return symbol.Name == "first" ? new Border() : null;
		};

		Button segmentButton = bar.SegmentsPanel.Children.OfType<Button>().Single();
		var content = (StackPanel)segmentButton.Content!;

		Assert.AreEqual("first", AutomationProperties.GetName(segmentButton), "A segment with an icon keeps the name of its symbol for assistive technology.");
		Assert.IsInstanceOfType<Border>(content.Children[0]);
		Assert.AreEqual("first", ((TextBlock)content.Children[1]).Text);

		ContextMenu menu = bar.CreateMenu(segment);

		Assert.IsInstanceOfType<Border>(((MenuItem)menu.Items[0]).Icon);
		Assert.IsNull(((MenuItem)menu.Items[1]).Icon, "A symbol that has no icon shows none.");
		Assert.AreEqual(3, created.Count, "The factory ran once for the segment and once for each entry of one opening.");

		bar.CreateMenu(segment);

		Assert.AreEqual(5, created.Count, "Every opening of the list asks for the icon of each sibling again.");

		bar.IconFactory = null;

		Assert.AreEqual("first", bar.SegmentsPanel.Children.OfType<Button>().Single().Content);
	}

	[TestMethod]
	public void CreateMenu_ListsTheSiblingsAndTakesTheKeyedStyle()
	{
		DocumentSymbol first = new("first", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));
		DocumentSymbol second = new("second", DocumentSymbolKind.Function, TextRange.FromBounds(6, 12));

		var bar = new BreadcrumbBar();

		ContextMenu menu = bar.CreateMenu(new DocumentSymbolPathSegment(second, [first, second]));

		Assert.AreEqual(2, menu.Items.Count);
#if AVALONIA
		Assert.IsTrue(menu.Classes.Contains(LanguageFeaturesResourceKeys.BreadcrumbBarMenuStyleClass));
#else
		Assert.IsNotNull(menu.Style);
		Assert.AreEqual(Color.FromRgb(0xFF, 0xFF, 0xFF), ColorOf(menu.Background));
#endif
	}

#if !AVALONIA
	// The platform menu draws a gutter for icons in a fixed color, which would stay light on a dark menu, so the keyed style replaces its template.
	[TestMethod]
	public void CreateMenu_DrawsNoGutterOfThePlatformMenu()
	{
		DocumentSymbol first = new("first", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		ContextMenu menu = new BreadcrumbBar().CreateMenu(new DocumentSymbolPathSegment(first, [first]));

		Assert.IsTrue(MenuTemplateTestHelpers.ShowsOnlyItems(menu), "The platform template wraps the items in a grid that draws the gutter.");
	}

	[TestMethod]
	public void CreateMenu_ShowsTheScrollBarOnlyWhenTheSiblingsOverflow()
	{
		DocumentSymbol first = new("first", DocumentSymbolKind.Function, TextRange.FromBounds(0, 5));

		ContextMenu menu = new BreadcrumbBar().CreateMenu(new DocumentSymbolPathSegment(first, [first]));

		Assert.AreEqual(ScrollBarVisibility.Auto, MenuTemplateTestHelpers.VerticalScrollBarVisibilityOf(menu), "A short list draws no bar.");
	}
#endif // !AVALONIA

	private sealed class FixedSymbolProvider(DocumentSymbol symbol) : IDocumentSymbolProvider
	{
		public Task<IReadOnlyList<DocumentSymbol>?> GetDocumentSymbolsAsync(
			DocumentSymbolRequest request,
			CancellationToken cancellationToken = default
		)
		{
			return Task.FromResult<IReadOnlyList<DocumentSymbol>?>([symbol]);
		}
	}
}
