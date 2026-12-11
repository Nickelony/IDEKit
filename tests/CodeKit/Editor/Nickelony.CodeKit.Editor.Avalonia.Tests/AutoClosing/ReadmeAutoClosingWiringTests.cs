using Avalonia.Headless;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.AutoClosing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// Verifies the auto-closing wiring that the package readme shows, through the headless input pipeline.
/// </summary>
/// <remarks>
/// The line of <c>Wire</c> is a copy of the readme's, so the test fails when that wiring stops removing the pair,
/// and an edit of the readme's line needs the same edit here.
/// </remarks>
[AvaloniaTestClass]
public sealed class ReadmeAutoClosingWiringTests
{
	[TestMethod]
	public void ReadmeWiring_OpeningParenthesisThenBackspace_RemovesTheWholePair()
	{
		var editor = new TextEditor { Document = new TextDocument("ab") };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		using IDisposable autoClosing = Wire(editor);

		editor.TextArea.Focus();
		editor.CaretOffset = 2;

		hostWindow.KeyTextInput("(");

		Assert.AreEqual("ab()", editor.Text);
		Assert.AreEqual(3, editor.CaretOffset);

		hostWindow.KeyPress(key: Key.Back, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.Backspace, keySymbol: null);

		Assert.AreEqual("ab", editor.Text);
		Assert.AreEqual(2, editor.CaretOffset);
	}

	private static IDisposable Wire(TextEditor editor)
	{
		return new AutoClosingSession(editor);
	}
}
