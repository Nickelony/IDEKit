using Nickelony.CodeKit.Editor.AutoClosing;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.AutoClosing;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Input;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.AutoClosing;
using static Nickelony.CodeKit.Editor.Wpf.Tests.EditingTestHelpers;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class AutoClosingSessionTests
{
	[TestMethod]
	public void TypedOpeningToken_InsertsThePair_WithTheCaretBetween()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			using var session = new AutoClosingSession(editor);

			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual("ab()", editor.Text);
			Assert.AreEqual(3, editor.CaretOffset);
		}
	}

	[TestMethod]
	public void IsEnabledFalse_LeavesTheInputToTheEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			using var session = new AutoClosingSession(editor) { IsEnabled = false };

			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual("ab(", editor.Text);
		}
	}

	[TestMethod]
	public void Dispose_StopsHandlingTheInput()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			new AutoClosingSession(editor).Dispose();

			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual("ab(", editor.Text);
		}
	}

	[TestMethod]
	public void AssignedOptions_ApplyToTheNextInput()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			using var session = new AutoClosingSession(editor);

			session.Options = AutoClosingOptions.Default with { Pairs = [] };
			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual("ab(", editor.Text);
		}
	}

	[TestMethod]
	public void ConstructorOptions_ApplyToTheFirstInput()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			using var session = new AutoClosingSession(editor, AutoClosingOptions.Default with { Pairs = [] });

			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual("ab(", editor.Text);
		}
	}

	[TestMethod]
	public void ConstructorEditTarget_ReceivesThePair()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			var target = new RecordingEditTarget("ab");
			using var session = new AutoClosingSession(editor, editTarget: target);

			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual(1, target.ApplyCalls);
			Assert.HasCount(1, target.Operations);
			Assert.AreEqual(2, target.Operations[0].Range.Offset);
			Assert.AreEqual("()", target.Operations[0].NewText);

			// The recording target does not update the document, so the edit went through it and not through the editor.
			Assert.AreEqual("ab", editor.Text);
		}
	}

	[TestMethod]
	public void AssignedEditTarget_ReceivesTheNextPair()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			var target = new RecordingEditTarget("ab");
			using var session = new AutoClosingSession(editor);

			session.EditTarget = target;
			editor.TextArea.PerformTextInput("(");

			Assert.AreEqual(1, target.ApplyCalls);
			Assert.AreEqual("ab", editor.Text);
		}
	}

	[TestMethod]
	public void Options_AssignedNull_Throws()
	{
		var editor = new TextEditor { Document = new TextDocument("ab") };
		using var session = new AutoClosingSession(editor);

		Assert.ThrowsExactly<ArgumentNullException>(() => session.Options = null!);
	}

	// The Backspace tests raise the WPF key events on the text area. The Avalonia tests press Backspace through the
	// headless input pipeline instead, in AutoClosingSessionInputTests and ReadmeAutoClosingWiringTests.
#if !AVALONIA
	[TestMethod]
	public void BackspaceBetweenATypedPair_RemovesTheWholePair()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			using var session = new AutoClosingSession(editor);

			editor.TextArea.PerformTextInput("(");

			KeyEventArgs backspace = CreateBackspaceArgs(hostWindow);
			backspace.RoutedEvent = Keyboard.PreviewKeyDownEvent;
			editor.RaiseEvent(backspace);

			Assert.IsTrue(backspace.Handled);
			Assert.AreEqual("ab", editor.Text);
			Assert.AreEqual(2, editor.CaretOffset);
		}
	}

	[TestMethod]
	public void Dispose_LeavesBackspaceToTheEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			var session = new AutoClosingSession(editor);
			editor.TextArea.PerformTextInput("(");
			session.Dispose();

			KeyEventArgs preview = PressBackspace(editor, hostWindow);

			// The editor's own Backspace removed the character before the caret, and only that one.
			Assert.IsFalse(preview.Handled);
			Assert.AreEqual("ab)", editor.Text);
		}
	}

	[TestMethod]
	public void IsEnabledFalse_LeavesBackspaceToTheEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			using var session = new AutoClosingSession(editor);
			editor.TextArea.PerformTextInput("(");
			session.IsEnabled = false;

			KeyEventArgs preview = PressBackspace(editor, hostWindow);

			Assert.IsFalse(preview.Handled);
			Assert.AreEqual("ab)", editor.Text);
		}
	}

	[TestMethod]
	public void EditTarget_ReceivesThePairAndItsDeletion()
	{
		(TextEditor editor, HostWindow hostWindow) = ShowEditor();

		using (hostWindow)
		{
			var target = new FakeEditTarget(editor);
			using var session = new AutoClosingSession(editor, editTarget: target);

			editor.TextArea.PerformTextInput("(");
			PressBackspace(editor, hostWindow);

			Assert.HasCount(2, target.Operations);
			Assert.AreEqual("()", target.Operations[0].NewText);
			Assert.AreEqual(string.Empty, target.Operations[1].NewText);
			Assert.AreEqual("ab", editor.Text);
		}
	}

	// A key press as the input system delivers it: the preview event tunnels first, and the key-down event reaches the
	// text area's own command binding only when the preview left it unhandled.
	private static KeyEventArgs PressBackspace(TextEditor editor, HostWindow hostWindow)
	{
		KeyEventArgs preview = CreateBackspaceArgs(hostWindow);
		preview.RoutedEvent = Keyboard.PreviewKeyDownEvent;
		editor.TextArea.RaiseEvent(preview);

		if (!preview.Handled)
			editor.TextArea.RaiseEvent(CreateBackspaceArgs(hostWindow));

		return preview;
	}
#endif // !AVALONIA

	private static (TextEditor Editor, HostWindow HostWindow) ShowEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("ab");
		editor.CaretOffset = 2;

		return (editor, hostWindow);
	}
}
