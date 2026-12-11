using Avalonia.Headless;
using Avalonia.Input;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.AutoClosing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

[AvaloniaTestClass]
public sealed class AutoClosingSessionInputTests
{
	[TestMethod]
	public void Dispose_LeavesBackspaceToTheEditor()
	{
		var editor = new TextEditor { Document = new TextDocument("ab") };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var session = new AutoClosingSession(editor);

		editor.TextArea.Focus();
		editor.CaretOffset = 2;

		hostWindow.KeyTextInput("(");
		Assert.AreEqual("ab()", editor.Text);

		session.Dispose();
		hostWindow.KeyPress(key: Key.Back, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.Backspace, keySymbol: null);

		Assert.AreEqual("ab)", editor.Text);
	}
}
