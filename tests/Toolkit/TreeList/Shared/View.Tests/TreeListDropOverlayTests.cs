#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.VisualTree;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the view draws its drop indicator with the lookless controls of the drag and drop package:
/// it places them where the coordinator says, their templates stay while the pointer moves, and a key that the host
/// sets on the view reaches them.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeListDropOverlayTests
{
	private static FakeViewNode[] Flat(int count) => [.. Enumerable.Range(0, count).Select(index => new FakeViewNode($"item{index}"))];

	private static FakeViewNode[] Tree()
	{
		return
		[
			new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs")),
			new FakeViewNode("docs", new FakeViewNode("readme")),
			new FakeViewNode("license"),
		];
	}

	private static DropInput Over(double y, double x = 100.0)
	{
		return new(
			DescriptorText: null,
			FilePaths: ["C:\\x.txt"],
			Text: null,
			x,
			y,
			Modifiers: InputModifiers.None,
			AllowedEffects: TransferEffects.Move | TransferEffects.Copy
		);
	}

	[TestMethod]
	public void ADragOverTheLowerHalfOfARow_ShowsTheLineOfTheLowerEdgeOfTheRow_AndNoHighlight()
	{
		using ViewTestHost host = new(Flat(10), height: 10 * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable);

		_ = host.View.HandleDragOver(Over(y: (2 * ViewTestHost.RowHeight) + 18.0));

		DropLine line = Find<DropLine>(host);

		Assert.IsTrue(IsShown(line));
		Assert.IsFalse(IsShown(Find<DropHighlight>(host)));

		Assert.AreEqual(
			(3 * ViewTestHost.RowHeight) - (line.Thickness / 2.0),
			Canvas.GetTop(line),
			"The line is centered on the edge between two rows."
		);

		Assert.AreEqual(TreeListRowElement.ExpanderWidth, Canvas.GetLeft(line));
		Assert.IsGreaterThan(0.0, line.Width);
	}

	[TestMethod]
	public void TheLineOfADrag_StartsAfterAnExpanderPlaceThatGrowsWithTheSizeOfTheTriangle()
	{
		using ViewTestHost host = new(Flat(10), height: 10 * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable);
		double y = (2 * ViewTestHost.RowHeight) + 18.0;

		host.View.FontSize = 12.0;
		_ = host.View.HandleDragOver(Over(y));
		Assert.AreEqual(TreeListRowElement.ExpanderWidth, Canvas.GetLeft(Find<DropLine>(host)), "A font of the usual size leaves the place at 16.");

		host.View.FontSize = 24.0;
		host.View.Refresh();
		_ = host.View.HandleDragOver(Over(y));
		Assert.AreEqual(24.0, Canvas.GetLeft(Find<DropLine>(host)), "A row font that is larger than the place widens it.");

		host.View.Resources[TreeListResourceKeys.TreeListRowElementExpanderFontSize] = 30.0;
		host.View.Refresh();
		_ = host.View.HandleDragOver(Over(y));
		Assert.AreEqual(30.0, Canvas.GetLeft(Find<DropLine>(host)), "The key of the host sets the size, whatever the row font.");
	}

	[TestMethod]
	public void ADragOverAContainer_ShowsTheHighlightOfItsRow_AndNoLine()
	{
		using ViewTestHost host = new(Tree());

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

		DropHighlight highlight = Find<DropHighlight>(host);

		Assert.IsTrue(IsShown(highlight));
		Assert.IsFalse(IsShown(Find<DropLine>(host)));
		Assert.AreEqual(0.0, Canvas.GetTop(highlight));
		Assert.AreEqual(ViewTestHost.RowHeight, highlight.Height);
	}

	[TestMethod]
	public void TheHintBesideThePointer_ShowsTheTextOfTheDecisionAndItsEffect()
	{
		using ViewTestHost host = new(Tree());

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

		DropHint hint = Find<DropHint>(host);

		Assert.IsTrue(IsShown(hint));
		Assert.AreEqual("Move here", hint.Text);
		Assert.AreEqual(TransferEffects.Move, hint.DropEffect);
	}

	[TestMethod]
	public void TheHint_OfADragWithNoPreview_SitsBesideThePointer()
	{
		using ViewTestHost host = new(Tree());

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

		DropHint hint = Find<DropHint>(host);

		Assert.AreEqual(116.0, Canvas.GetLeft(hint), "The hint starts 16 to the right of the pointer.");
		Assert.AreEqual(ViewTestHost.RowY(0) + 18.0, Canvas.GetTop(hint), "With no preview the hint starts 18 below the pointer, as it always did.");
	}

	[TestMethod]
	public void TheHint_OfADragWithAPreview_SitsBelowThePreviewAndNotUnderIt()
	{
		ViewTestHost? host = null;
		double previewHeight = 0.0;
		double top = 0.0;

		host = new ViewTestHost(
			Tree(),

			startDragAsync: request =>
			{
				_ = host!.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

				previewHeight = DragPreviewPresenter.ShownHeight;
				top = Canvas.GetTop(Find<DropHint>(host));

				return Task.FromResult(TransferEffects.None);
			}
		);

		using (host)
		{
			host.Press(2);
			host.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(2) + 40.0));

			Assert.IsEmpty(host.Faults);
			Assert.IsGreaterThan(0.0, previewHeight, "The drag shows a preview, which has a height.");

			// The preview stands 16 below the pointer, so the hint begins under its lower edge.
			Assert.AreEqual(ViewTestHost.RowY(0) + 18.0 + previewHeight, top);
			Assert.IsGreaterThanOrEqualTo(ViewTestHost.RowY(0) + 16.0 + previewHeight, top);
		}
	}

	[TestMethod]
	public void TheHint_OfADragThatAnotherTreeStarted_SitsBelowThePreviewToo()
	{
		ViewTestHost? target = null;
		double previewHeight = 0.0;
		double top = 0.0;

		target = new ViewTestHost(Tree());

		using ViewTestHost source = new(
			Flat(5),

			startDragAsync: request =>
			{
				// The pointer is over the other tree, whose presenter shows no preview: the one of the source is the one on the screen.
				_ = target.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

				previewHeight = DragPreviewPresenter.ShownHeight;
				top = Canvas.GetTop(Find<DropHint>(target));

				return Task.FromResult(TransferEffects.None);
			}
		);

		using (target)
		{
			source.Press(2);
			source.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(2) + 40.0));

			Assert.IsEmpty(source.Faults.Concat(target.Faults));
			Assert.IsGreaterThan(0.0, previewHeight);
			Assert.AreEqual(ViewTestHost.RowY(0) + 18.0 + previewHeight, top);
		}
	}

	[TestMethod]
	public void AHint_ThatDoesNotFitBelowThePreview_LiesAboveThePointer_InsideTheCanvas()
	{
		ViewTestHost? host = null;
		double previewHeight = 0.0;
		double top = 0.0;
		double hintHeight = 0.0;

		// Three rows of 22 in a canvas of 70: below the last row there is no room for the preview and the hint.
		host = new ViewTestHost(
			Tree(),
			height: 70.0,

			startDragAsync: request =>
			{
				_ = host!.View.HandleDragOver(Over(y: ViewTestHost.RowY(2)));

				DropHint hint = Find<DropHint>(host);

				previewHeight = DragPreviewPresenter.ShownHeight;
				top = Canvas.GetTop(hint);
				hintHeight = hint.DesiredSize.Height;

				Assert.IsTrue(IsShown(hint), "The drag shows a hint to place.");
				return Task.FromResult(TransferEffects.None);
			}
		);

		using (host)
		{
			host.Press(0);
			host.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(0) + 40.0));

			Assert.IsEmpty(host.Faults);
			Assert.IsGreaterThan(0.0, previewHeight);
			Assert.IsGreaterThan(0.0, hintHeight);

			Assert.IsGreaterThanOrEqualTo(0.0, top);
			Assert.IsLessThanOrEqualTo(70.0, top + hintHeight, "The hint lies inside the canvas, which clips it.");
			Assert.IsLessThanOrEqualTo(ViewTestHost.RowY(2), top + hintHeight, "The hint lies above the pointer, clear of the preview.");
		}
	}

	[TestMethod]
	public void WhenTheDragLeaves_EveryControlOfTheIndicatorIsHidden()
	{
		using ViewTestHost host = new(Tree());

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));
		host.View.HandleDragLeave();

		// The leave waits for the pending input, so a leave between two children of the tree is no end of the hover.
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(IsShown(Find<DropLine>(host)));
		Assert.IsFalse(IsShown(Find<DropHighlight>(host)));
		Assert.IsFalse(IsShown(Find<DropHint>(host)));
		Assert.AreEqual(DropState.Idle, host.Coordinator.State);
	}

	[TestMethod]
	public void ALeaveThatAnOverOfTheSameTreeFollows_KeepsTheHoverWhereItWas()
	{
		using ViewTestHost host = new(Tree());

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

		// The pointer passes from one child of the tree to the next: the leave of the first comes before the over of the second.
		host.View.HandleDragLeave();

		Assert.IsTrue(host.Coordinator.State.IsOver, "A leave alone does not end the hover before the pending input is in.");

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(1)));
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(host.Coordinator.State.IsOver, "An over that followed the leave keeps the hover.");
		Assert.AreEqual(1, host.Coordinator.State.IndicatorIndex);
		Assert.IsTrue(IsShown(Find<DropHint>(host)));
	}

	[TestMethod]
	public void ALeaveThatNoOverFollows_EndsTheHoverOnceThePendingInputIsIn()
	{
		using ViewTestHost host = new(Tree());

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));
		host.View.HandleDragLeave();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(DropState.Idle, host.Coordinator.State);
		Assert.IsFalse(IsShown(Find<DropHint>(host)));
	}

	[TestMethod]
	public void ADragWhoseReleaseTheTreeRefuses_EndsTheHover_AndHidesTheHint()
	{
		ViewTestHost? host = null;

		host = new ViewTestHost(
			Tree(),

			startDragAsync: request =>
			{
				// The system plays a release that the tree refuses: it delivers no leave and no drop.
				_ = host!.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

				Assert.IsTrue(IsShown(Find<DropHint>(host)), "The drag over shows the hint before the release.");
				return Task.FromResult(TransferEffects.None);
			}
		);

		using (host)
		{
			host.Press(2);
			host.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(2) + 40.0));

			Assert.IsEmpty(host.Faults);
			Assert.AreEqual(DropState.Idle, host.Coordinator.State, "The drag is over, so the tree is no drop target any more.");
			Assert.IsFalse(IsShown(Find<DropHint>(host)));
			Assert.IsFalse(IsShown(Find<DropHighlight>(host)));
		}
	}

	[TestMethod]
	public void AViewThatIsDisposedMidDrag_EndsTheHoverOfItsCoordinator_AndLeavesNoLeaveToCome()
	{
		using ViewTestHost host = new(Tree());

		_ = host.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

		// A leave is pending when the owner of the view takes it down, as a pane that is built again does.
		host.View.HandleDragLeave();
		host.View.Dispose();

		Assert.AreEqual(DropState.Idle, host.Coordinator.State, "Disposing the view ends the hover that the coordinator of the host would otherwise keep.");

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsEmpty(host.Faults);
		Assert.AreEqual(DropState.Idle, host.Coordinator.State);
	}

	[TestMethod]
	public void AViewWhoseCoordinatorThrowsOnTheLeaveOfItsDisposal_IsDisposedAllTheSame_AndReportsTheFault()
	{
		CountingCoordinator? counting = null;

		using ViewTestHost host = new(Tree(), wrapCoordinator: inner => counting = new CountingCoordinator(inner) { ThrowsOnLeave = true });

		host.View.Dispose();
		host.View.Dispose();

		Assert.AreEqual(1, counting!.Leaves, "The second disposal does nothing.");
		Assert.HasCount(1, host.Faults);
		Assert.IsInstanceOfType<InvalidOperationException>(host.Faults[0]);
	}

	[TestMethod]
	public void ALeaveThatIsStillPendingWhenTheDragEnds_ReachesTheCoordinatorOnce()
	{
		CountingCoordinator? counting = null;
		ViewTestHost? host = null;

		host = new ViewTestHost(
			Tree(),
			wrapCoordinator: inner => counting = new CountingCoordinator(inner),

			startDragAsync: request =>
			{
				_ = host!.View.HandleDragOver(Over(y: ViewTestHost.RowY(0)));

				// The leave of the system is posted and the drag ends before it runs.
				host.View.HandleDragLeave();
				return Task.FromResult(TransferEffects.None);
			}
		);

		using (host)
		{
			host.Press(2);
			host.View.HandleMoved(ViewTestHost.Pointer(100.0, ViewTestHost.RowY(2) + 40.0));
			DispatcherTestHelpers.PumpUntilIdle();

			Assert.IsEmpty(host.Faults);
			Assert.AreEqual(1, counting!.Leaves, "The end of the drag ends the hover, and the posted leave finds nothing left to end.");
			Assert.AreEqual(DropState.Idle, host.Coordinator.State);
		}
	}

	[TestMethod]
	public void ADragOrADropOnADisposedView_IsRefused_AndTheCoordinatorOfTheHostIsLeftAlone()
	{
		using ViewTestHost host = new(Flat(10), height: 10 * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable);

		host.View.Dispose();

		Assert.AreEqual(TransferEffects.None, host.View.HandleDragOver(Over(y: 18.0)));
		Assert.AreEqual(TransferEffects.None, host.View.HandleDrop(Over(y: 18.0)));
		Assert.AreEqual(DropState.Idle, host.Coordinator.State);
	}

	[TestMethod]
	public void ADragOrADropOnAViewWhoseCoordinatorTheHostDisposed_ThrowsWhereTheHostCanFindTheMistake()
	{
		using ViewTestHost host = new(Flat(10), height: 10 * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable);

		host.Coordinator.Dispose();

		_ = Assert.Throws<ObjectDisposedException>(() => host.View.HandleDragOver(Over(y: 18.0)));
		_ = Assert.Throws<ObjectDisposedException>(() => host.View.HandleDrop(Over(y: 18.0)));
	}

	[TestMethod]
	public void TheControlsOfTheIndicator_KeepTheirTemplatesWhileThePointerMovesBetweenRows()
	{
		using ViewTestHost host = new(Flat(10), height: 10 * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable);

		_ = host.View.HandleDragOver(Over(y: 18.0));
		host.UpdateLayout();

		object lineRoot = TemplateRootOf(Find<DropLine>(host));
		object hintRoot = TemplateRootOf(Find<DropHint>(host));

		for (int frame = 0; frame < 40; frame++)
		{
			_ = host.View.HandleDragOver(Over(y: (frame % 8 * ViewTestHost.RowHeight / 2.0) + 3.0));
			host.UpdateLayout();
		}

		Assert.AreSame(lineRoot, TemplateRootOf(Find<DropLine>(host)), "A pointer move places the line again and never applies its template again.");
		Assert.AreSame(hintRoot, TemplateRootOf(Find<DropHint>(host)));
	}

	[TestMethod]
	public void AKeyThatTheHostSetsOnTheView_ReachesTheLineWithoutATemplateOfTheHost()
	{
		using ViewTestHost host = new(Flat(10), height: 10 * ViewTestHost.RowHeight, zonePolicy: DropZonePolicy.Reorderable);

		host.View.Resources[DragAndDropResourceKeys.DropLineBackground] = new SolidColorBrush(Colors.Magenta);

		_ = host.View.HandleDragOver(Over(y: (2 * ViewTestHost.RowHeight) + 18.0));
		host.UpdateLayout();

		Assert.AreEqual(Colors.Magenta, ColorOf(Find<DropLine>(host).Background));
	}

	// Passes every call to a real coordinator and counts the leaves, as a coordinator of a host that mirrors them would.
	private sealed class CountingCoordinator(ITreeListDragCoordinator inner) : ITreeListDragCoordinator
	{
		public int Leaves { get; private set; }

		public bool ThrowsOnLeave { get; set; }

		public event EventHandler? StateChanged
		{
			add => inner.StateChanged += value;
			remove => inner.StateChanged -= value;
		}

		public DragHub Hub => inner.Hub;

		public DropState State => inner.State;

		public void HandlePress(int rowIndex, InputModifiers modifiers) => inner.HandlePress(rowIndex, modifiers);

		public void HandleRelease(int rowIndex, InputModifiers modifiers) => inner.HandleRelease(rowIndex, modifiers);

		public SystemDragRequest? StartDrag() => inner.StartDrag();

		public void HandleDragFinished(TransferEffects effect) => inner.HandleDragFinished(effect);

		public TransferEffects HandleDragOver(
			DragPayload payload,
			DropHit hit,
			InputModifiers modifiers,
			TransferEffects allowedEffects,
			double pointerY,
			double viewportHeight
		) => inner.HandleDragOver(payload, hit, modifiers, allowedEffects, pointerY, viewportHeight);

		public void HandleDragLeave()
		{
			Leaves++;

			if (ThrowsOnLeave)
				throw new InvalidOperationException("The coordinator of the host fails.");

			inner.HandleDragLeave();
		}

		public DropResult HandleDrop(DragPayload payload, DropHit hit, InputModifiers modifiers, TransferEffects allowedEffects, double pointerY = 0.0) =>
			inner.HandleDrop(payload, hit, modifiers, allowedEffects, pointerY);

		public void Tick() => inner.Tick();
	}

	private static T Find<T>(ViewTestHost host)
		where T : Element
	{
		return TestHost.FindVisualDescendants<T>(host.View).Single();
	}

	private static bool IsShown(Element element)
	{
#if AVALONIA
		return element.IsVisible;
#else
		return element.Visibility == Visibility.Visible;
#endif // AVALONIA
	}

	// The root of the template is created with the template, so the same object before and after a run of moves shows that none was applied in between.
	private static object TemplateRootOf(Element control)
	{
#if AVALONIA
		return control.GetVisualChildren().First();
#else
		// A WPF control that no window shows gets its template when something asks for it, and the call changes nothing for a control that has one.
		_ = control.ApplyTemplate();

		return VisualTreeHelper.GetChild(control, 0);
#endif // AVALONIA
	}

	private static Color ColorOf(object? brush)
	{
#if AVALONIA
		return ((ISolidColorBrush)brush!).Color;
#else
		return ((SolidColorBrush)brush!).Color;
#endif // AVALONIA
	}
}
