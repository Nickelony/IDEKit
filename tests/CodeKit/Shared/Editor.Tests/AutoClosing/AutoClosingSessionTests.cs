using Nickelony.CodeKit.Editor.AutoClosing;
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
	public void Options_AssignedNull_Throws()
	{
		var editor = new TextEditor { Document = new TextDocument("ab") };
		using var session = new AutoClosingSession(editor);

		Assert.ThrowsExactly<ArgumentNullException>(() => session.Options = null!);
	}

	// The Backspace tests raise a WPF key event on the editor. The Avalonia tests press Backspace through the headless
	// input pipeline instead, in AutoClosingSessionInputTests and ReadmeAutoClosingWiringTests.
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

			KeyEventArgs backspace = CreateBackspaceArgs(hostWindow);
			backspace.RoutedEvent = Keyboard.PreviewKeyDownEvent;
			editor.RaiseEvent(backspace);

			Assert.IsFalse(backspace.Handled);
			Assert.AreEqual("ab()", editor.Text);
		}
	}
#endif // !AVALONIA

	private static (TextEditor Editor, HostWindow HostWindow) ShowEditor()
	{
		(TextEditor editor, HostWindow hostWindow) = TestHost.ShowHostedEditor("ab");
		editor.CaretOffset = 2;

		return (editor, hostWindow);
	}
}
