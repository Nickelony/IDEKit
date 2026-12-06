#if AVALONIA
using System.Runtime.CompilerServices;
using Avalonia;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Runtime.CompilerServices;
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies that the pointer source tracks the pointer events of a real text area and resolves the tracked position
/// through its mapping on every read. The controller that consumes the source is covered by the controller tests,
/// which run without an editor.
/// </summary>
[STATestClass]
public sealed class HoverPointerSourceTests
{
	[TestMethod]
	public void GetHoveredOffset_BeforeAnyPointerMove_ReturnsNull()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		int mappingCalls = 0;

		using var source = new HoverPointerSource(
			editor.TextArea,

			getOffsetOverText: _ =>
			{
				mappingCalls++;
				return 3;
			}
		);

		// A source that has not seen the pointer yet has no position to map, so it reports no offset without asking the mapping.
		Assert.IsNull(source.GetHoveredOffset());
		Assert.AreEqual(0, mappingCalls);
	}

	[TestMethod]
	public void GetHoveredOffset_AfterAPointerMove_ResolvesTheTrackedPositionThroughTheMapping()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		int mappingCalls = 0;

		using var source = new HoverPointerSource(
			editor.TextArea,

			getOffsetOverText: _ =>
			{
				mappingCalls++;
				return 3;
			}
		);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		Assert.AreEqual(3, source.GetHoveredOffset());
		Assert.AreEqual(1, mappingCalls);
	}

	[TestMethod]
	public void GetHoveredOffset_AfterAHandledPointerMove_StillTracksThePosition()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		// A child that consumes a pointer move must not leave a stale position behind, so the source listens to handled events too.
		TestHoverPointerEvents.RaiseMoved(editor.TextArea, handled: true);

		Assert.AreEqual(3, source.GetHoveredOffset());
	}

	[TestMethod]
	public void GetHoveredOffset_ResolvesThePositionAgainOnEveryRead()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		int answer = 3;

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: _ => answer);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		Assert.AreEqual(3, source.GetHoveredOffset());

		// The pointer did not move, but a scroll or an edit moved the offset under it, which the next read must see.
		answer = 9;

		Assert.AreEqual(9, source.GetHoveredOffset());
	}

	[TestMethod]
	public void GetHoveredOffset_MappingWithoutAnOffset_ReturnsNull()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => null);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		Assert.IsNull(source.GetHoveredOffset());
	}

	[TestMethod]
	public void GetHoveredOffset_AfterThePointerLeft_ReturnsNull()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		TestHoverPointerEvents.RaiseLeft(editor.TextArea);

		// A hover that arrives after the pointer left, with no move since, has no target even though the last position still maps to a line.
		Assert.IsNull(source.GetHoveredOffset());
	}

	[TestMethod]
	public void GetHoveredOffset_WhileAPointerButtonIsDown_ReturnsNullUntilItIsReleased()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		TestPointerPressEvents.RaisePress(editor.TextArea);

		// A pointer that selects or presses reads no text, so a hover that was in flight when the button went down has no target.
		Assert.IsNull(source.GetHoveredOffset());

		TestPointerPressEvents.RaiseRelease(editor.TextArea);

		Assert.AreEqual(3, source.GetHoveredOffset());
	}

	[TestMethod]
	public void GetHoveredOffset_AfterThePointerLeftWhileAButtonWasDown_ResolvesAgainOnceItMovedBack()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		TestPointerPressEvents.RaisePress(editor.TextArea);
		TestHoverPointerEvents.RaiseLeft(editor.TextArea);
		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		// A release that the text area never saw, because the pointer left it with the button down, does not keep the hover away.
		Assert.AreEqual(3, source.GetHoveredOffset());
	}

	[TestMethod]
	public void RestingPointer_PressedBeforeItRested_AsksOnceAtThePressAndNotAgainWhileTheButtonIsDown()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		int requests = 0;

		using var source = new HoverPointerSource(
			editor.TextArea,
			getOffsetOverText: static _ => 3,
			restDelay: TimeSpan.FromMilliseconds(10),
			requestHover: () => requests++
		);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		TestPointerPressEvents.RaisePress(editor.TextArea);

		// The press asks the controller at once, which finds no target and hides the tooltip, and cancels the request that was waiting for the rest.
		Assert.AreEqual(1, requests);

		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100));

		Assert.AreEqual(1, requests);
	}

	[TestMethod]
	public void RestDelay_AssignedAfterCreation_MakesTheNextMoveAskOnceThePointerRests()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		int requests = 0;

		using var source = new HoverPointerSource(
			editor.TextArea,
			getOffsetOverText: static _ => 3,
			restDelay: null,
			requestHover: () => requests++
		);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		TestHoverPointerEvents.RaiseLeft(editor.TextArea);
		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100));

		// A source with no delay asks for nothing, not at the rest and not at the leave.
		Assert.IsNull(source.RestDelay);
		Assert.AreEqual(0, requests);

		source.RestDelay = TimeSpan.FromMilliseconds(10);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(150));

		Assert.AreEqual(TimeSpan.FromMilliseconds(10), source.RestDelay);
		Assert.AreEqual(1, requests);
	}

	[TestMethod]
	public void RestDelay_AssignedNull_CancelsTheWaitAndAsksForNothingMore()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		int requests = 0;

		using var source = new HoverPointerSource(
			editor.TextArea,
			getOffsetOverText: static _ => 3,
			restDelay: TimeSpan.FromMilliseconds(10),
			requestHover: () => requests++
		);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		source.RestDelay = null;

		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(100));
		TestPointerPressEvents.RaisePress(editor.TextArea);

		Assert.AreEqual(0, requests);
	}

	[TestMethod]
	public void GetHoveredOffset_AfterThePointerLeftAndMovedBack_ResolvesAgain()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		TestHoverPointerEvents.RaiseLeft(editor.TextArea);
		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		Assert.AreEqual(3, source.GetHoveredOffset());
	}

	[TestMethod]
	public void GetHoveredOffset_AfterDisposal_ReturnsNullAndTracksNothing()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		source.Dispose();

		// Disposal clears the tracked position and detaches the handlers, so a later move cannot bring it back.
		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		Assert.IsNull(source.GetHoveredOffset());
	}

	[TestMethod]
	public void ContextVersion_AdvancesOnEveryTextChangeDocumentSwapAndCaretMove()
	{
		TextEditor editor = TestHost.CreateEditor("sample");
		TextDocument first = editor.Document;

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		int initial = source.ContextVersion;

		first.Insert(0, "x");
		int afterEdit = source.ContextVersion;

		editor.Document = new TextDocument("other");
		int afterSwap = source.ContextVersion;

		// The text area shows another document now, so a change of the swapped-out one leaves the version where it is.
		first.Insert(0, "y");
		int afterOldDocumentEdit = source.ContextVersion;

		editor.Document.Insert(0, "z");

		Assert.IsGreaterThan(initial, afterEdit);
		Assert.IsGreaterThan(afterEdit, afterSwap);
		Assert.AreEqual(afterSwap, afterOldDocumentEdit);
		Assert.IsGreaterThan(afterOldDocumentEdit, source.ContextVersion);
	}

	[TestMethod]
	public void ContextVersion_AdvancesOnACaretMove_AndNotOnACaretThatStaysWhereItIs()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		int initial = source.ContextVersion;

		editor.CaretOffset = 3;
		int afterMove = source.ContextVersion;

		editor.CaretOffset = 3;

		Assert.IsGreaterThan(initial, afterMove);
		Assert.AreEqual(afterMove, source.ContextVersion);
	}

	[TestMethod]
	public void GetHoveredOffset_AMoveThatReportsNoPressedButton_EndsAPressWhoseReleaseWasNeverSeen()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		using var source = new HoverPointerSource(editor.TextArea, getOffsetOverText: static _ => 3);

		TestHoverPointerEvents.RaiseMoved(editor.TextArea);
		TestPointerPressEvents.RaisePress(editor.TextArea);

		Assert.IsNull(source.GetHoveredOffset());

		// The release went to another element that held the pointer, so the text area saw no release and no capture loss.
		TestHoverPointerEvents.RaiseMoved(editor.TextArea);

		Assert.AreEqual(3, source.GetHoveredOffset());
	}

	[TestMethod]
	public void Dispose_DetachesTheHandlers_SoTheTextAreaDoesNotKeepTheSourceAlive()
	{
		TextEditor editor = TestHost.CreateEditor("sample");

		WeakReference sourceReference = CreateAndDisposeSource(editor.TextArea);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		// The text area outlives the source, so a pointer handler that disposal left attached would keep the source reachable.
		Assert.IsFalse(sourceReference.IsAlive);

		GC.KeepAlive(editor);
	}

	// The source is created and disposed in a frame of its own, so no local of the calling test keeps it reachable.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static WeakReference CreateAndDisposeSource(TextArea textArea)
	{
		var source = new HoverPointerSource(textArea, getOffsetOverText: static _ => 3);
		source.Dispose();

		return new WeakReference(source);
	}
}
