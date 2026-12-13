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

	[TestMethod]
	public void IsEnabledFalse_LeavesBackspaceToTheEditor()
	{
		var editor = new TextEditor { Document = new TextDocument("ab") };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		using var session = new AutoClosingSession(editor);

		editor.TextArea.Focus();
		editor.CaretOffset = 2;

		hostWindow.KeyTextInput("(");
		Assert.AreEqual("ab()", editor.Text);

		session.IsEnabled = false;
		hostWindow.KeyPress(key: Key.Back, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.Backspace, keySymbol: null);

		Assert.AreEqual("ab)", editor.Text);
	}

	[TestMethod]
	public void EditTarget_ReceivesThePairAndItsDeletion()
	{
		var editor = new TextEditor { Document = new TextDocument("ab") };

		using HostWindow hostWindow = TestHost.ShowInHostWindow(editor);

		var target = new FakeEditTarget(editor);
		using var session = new AutoClosingSession(editor, editTarget: target);

		editor.TextArea.Focus();
		editor.CaretOffset = 2;

		hostWindow.KeyTextInput("(");
		hostWindow.KeyPress(key: Key.Back, modifiers: RawInputModifiers.None, physicalKey: PhysicalKey.Backspace, keySymbol: null);

		Assert.HasCount(2, target.Operations);
		Assert.AreEqual("()", target.Operations[0].NewText);
		Assert.AreEqual(string.Empty, target.Operations[1].NewText);
		Assert.AreEqual("ab", editor.Text);
	}
}
