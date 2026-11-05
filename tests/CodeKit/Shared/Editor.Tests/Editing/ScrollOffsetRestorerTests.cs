#if AVALONIAEDIT
using Avalonia.Threading;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers the scroll call that the editing and navigation code puts a view back with.</summary>
[STATestClass]
#if !AVALONIAEDIT
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class ScrollOffsetRestorerTests
{
	// Every line is wide, because the horizontal extent follows the lines in view and a scroll down would otherwise shrink it.
	private static string WideLongText() => string.Join("\r\n", Enumerable.Range(1, 300).Select(line => $"line {line} " + new string('x', 400)));

	[TestMethod]
	public void Restore_ScrollsTheTextViewToTheGivenOffsets()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(WideLongText());
		using HostWindow _ = hostWindow;

		ScrollOffsetRestorer.Restore(editor, 120, 200);
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(120.0, editor.TextArea.TextView.ScrollOffset.X, 0.5);
		Assert.AreEqual(200.0, editor.TextArea.TextView.ScrollOffset.Y, 0.5);
	}

	[TestMethod]
	public void Restore_Zero_ScrollsBackToTheOrigin()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor(WideLongText());
		using HostWindow _ = hostWindow;

		ScrollOffsetRestorer.Restore(editor, 120, 200);
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);
		ScrollOffsetRestorer.Restore(editor, 0, 0);
		TestHost.PumpDispatcher(hostWindow.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(0.0, editor.TextArea.TextView.ScrollOffset.X, 0.5);
		Assert.AreEqual(0.0, editor.TextArea.TextView.ScrollOffset.Y, 0.5);
	}
}
