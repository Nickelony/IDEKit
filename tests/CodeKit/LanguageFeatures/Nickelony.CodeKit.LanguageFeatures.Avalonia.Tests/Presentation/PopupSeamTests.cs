using Avalonia;
using Avalonia.Controls;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

/// <summary>
/// Covers where a feature popup opens in the headless host when its anchor sits on an edge of the text area,
/// because Avalonia moves an anchor that shares no area with the text area to the top left corner.
/// </summary>
[STATestClass]
public sealed class PopupSeamTests
{
	// Taller than the 200 pixels of the host's text area, so the last line is reached by scrolling.
	private static readonly string s_text = string.Join("\n", Enumerable.Range(0, 60).Select(static line => $"call{line}(line)"));

	private static readonly SignatureHelpInformation s_answer = new([new SignatureInformation("call(line)")]);

	[TestMethod]
	public void Show_OnTheLastLineScrolledToTheBottomOfTheTextArea_OpensTheSignaturePopupBelowThatLine()
	{
		using var host = new PopupTestHost(s_text);
		using SignatureHelpPresenter presenter = CreatePresenter(host);

		TextArea textArea = host.Editor.TextArea;
		textArea.Caret.Offset = s_text.Length;
		textArea.Caret.BringCaretToView();
		DispatcherTestHelpers.PumpUntilIdle();

		Point line = CaretLineBottom(host);

		// The line ends on the bottom edge of the text area, which is the edge that the popup anchor then shares no area with.
		Assert.AreEqual(textArea.Bounds.Height, line.Y, 0.5);

		presenter.Show(s_answer, s_text.Length);

		AssertOpenedAt(OpenedOrigin(host, presenter), line);
	}

	[TestMethod]
	public void Show_OnALineInTheMiddleOfTheTextArea_OpensTheSignaturePopupBelowThatLine()
	{
		using var host = new PopupTestHost(s_text);
		using SignatureHelpPresenter presenter = CreatePresenter(host);

		int offset = s_text.IndexOf("call3(", StringComparison.Ordinal) + 6;
		host.Editor.TextArea.Caret.Offset = offset;

		presenter.Show(s_answer, offset);

		AssertOpenedAt(OpenedOrigin(host, presenter), CaretLineBottom(host));
	}

	[TestMethod]
	public void Scrolling_TheLineOfAnOpenPopupOutOfView_KeepsThePopupAtTheEdgeOfTheTextArea()
	{
		using var host = new PopupTestHost(s_text);
		using SignatureHelpPresenter presenter = CreatePresenter(host);

		int offset = s_text.IndexOf("call3(", StringComparison.Ordinal) + 6;
		host.Editor.TextArea.Caret.Offset = offset;
		presenter.Show(s_answer, offset);

		Point shown = OpenedOrigin(host, presenter);
		Point line = CaretLineBottom(host);

		host.Editor.ScrollToLine(60);
		DispatcherTestHelpers.PumpUntil(() => PopupOrigin(host, presenter).Y < shown.Y);

		// The line is above the view now, so the popup stays against the top edge below the column of the call and not in the corner.
		Point moved = PopupOrigin(host, presenter);

		Assert.IsTrue(presenter.IsOpen);
		Assert.AreEqual(line.X, moved.X, 1.5);
		Assert.IsLessThanOrEqualTo(2.0, moved.Y);
	}

	private static SignatureHelpPresenter CreatePresenter(PopupTestHost host) =>
		new(host.Editor.TextArea, static _ => new TextBlock { Text = "content" });

	// The bottom left corner of the line of the caret in the coordinate space of the text area, read from the caret geometry and not from the
	// presenter's anchor.
	private static Point CaretLineBottom(PopupTestHost host)
	{
		TextArea textArea = host.Editor.TextArea;
		Rect caret = textArea.Caret.CalculateCaretRectangle();
		Point visible = new Point(caret.X, caret.Bottom) - textArea.TextView.ScrollOffset;

		return TestHost.TranslatePointTo(textArea.TextView, visible, textArea);
	}

	private static Point PopupOrigin(PopupTestHost host, SignatureHelpPresenter presenter) =>
		TestHost.TranslatePointTo(presenter.Popup.Popup.Child!, new Point(0.0, 0.0), host.Editor.TextArea);

	// The toolkit places the popup after its first layout pass, so the origin is read once the frame has a size and the queued work has run.
	private static Point OpenedOrigin(PopupTestHost host, SignatureHelpPresenter presenter)
	{
		DispatcherTestHelpers.PumpUntil(() => presenter.Popup.Popup.Child!.Bounds.Width > 0.0);
		DispatcherTestHelpers.PumpUntilIdle();

		return PopupOrigin(host, presenter);
	}

	// The popup meets the bottom of its anchor, which is a pixel tall, so it opens at most two pixels below the line.
	private static void AssertOpenedAt(Point origin, Point line)
	{
		Assert.AreEqual(line.X, origin.X, 1.5);
		Assert.AreEqual(line.Y, origin.Y, 2.0);
	}
}
