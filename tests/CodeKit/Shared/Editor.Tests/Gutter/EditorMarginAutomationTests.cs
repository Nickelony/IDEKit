using Nickelony.CodeKit.Editor.Diff;
#if AVALONIA
using Avalonia.Automation.Peers;
using Avalonia.Media;
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Bookmarks;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.CodeKit.Editor.Avalonia.Gutter;
using Nickelony.CodeKit.Editor.Avalonia.LineStatus;
using Element = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Automation.Peers;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Bookmarks;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.CodeKit.Editor.Wpf.Gutter;
using Nickelony.CodeKit.Editor.Wpf.LineStatus;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Verifies what automation reads of the margins of the gutter: each margin of the editor has a peer and a name
/// that says what the margin shows, so a client never falls back to the type of the margin as the name of an item.
/// </summary>
[STATestClass]
public sealed class EditorMarginAutomationTests
{
	[TestMethod]
	public void TheLineNumberMargin_IsNamedLineNumbers()
	{
		TextEditor editor = TestHost.CreateEditor("first\nsecond");

		editor.ShowLineNumbers = true;

		EditorGutter.Apply(editor);

		Assert.AreEqual("Line numbers", NameOf(editor.TextArea.LeftMargins.OfType<ActiveLineNumberMargin>().Single()));
	}

	[TestMethod]
	public void TheLineNumberMargin_TakesTheNameOfTheOptions()
	{
		TextEditor editor = TestHost.CreateEditor("first\nsecond");

		editor.ShowLineNumbers = true;

		EditorGutter.Apply(editor, new EditorGutterOptions { LineNumbersAutomationName = "Zeilennummern" });

		Assert.AreEqual("Zeilennummern", NameOf(editor.TextArea.LeftMargins.OfType<ActiveLineNumberMargin>().Single()));
		Assert.ThrowsExactly<ArgumentNullException>(() => new EditorGutterOptions { LineNumbersAutomationName = null! });
	}

	[TestMethod]
	public void TheDiffPanel_NamesItselfAndItsGuttersByItsLabels()
	{
		var panel = new DiffPanel();

		Assert.AreEqual("Diff", NameOf(panel));
		Assert.AreEqual("Diff hunks", NameOf(panel.OriginalEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single()));
		Assert.AreEqual("Diff hunks", NameOf(panel.ModifiedEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single()));

		panel.Labels = DiffPanelLabels.Default with { AutomationName = "Unterschiede", StageMarginName = "Uebernehmen", RevertMarginName = "Verwerfen" };

		Assert.AreEqual("Unterschiede", NameOf(panel));
		Assert.AreEqual("Uebernehmen", NameOf(panel.OriginalEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single()));
		Assert.AreEqual("Verwerfen", NameOf(panel.ModifiedEditor.TextArea.LeftMargins.OfType<DiffHunkMargin>().Single()));
		Assert.ThrowsExactly<ArgumentNullException>(() => DiffPanelLabels.Default with { StageMarginName = null! });
	}

	[TestMethod]
	public void TheMergePanel_NamesItselfAndItsGuttersByItsLabels()
	{
		var panel = new MergePanel();

		Assert.AreEqual("Merge", NameOf(panel));
		Assert.AreEqual("Merge conflicts", NameOf(panel.CurrentEditor.TextArea.LeftMargins.OfType<MergeConflictMargin>().Single()));
		Assert.AreEqual("Merge conflicts", NameOf(panel.IncomingEditor.TextArea.LeftMargins.OfType<MergeConflictMargin>().Single()));

		panel.Labels = MergePanelLabels.Default with { AutomationName = "Zusammenfuehren", CurrentMarginName = "Aktuell", IncomingMarginName = "Eingehend" };

		Assert.AreEqual("Zusammenfuehren", NameOf(panel));
		Assert.AreEqual("Aktuell", NameOf(panel.CurrentEditor.TextArea.LeftMargins.OfType<MergeConflictMargin>().Single()));
		Assert.AreEqual("Eingehend", NameOf(panel.IncomingEditor.TextArea.LeftMargins.OfType<MergeConflictMargin>().Single()));
		Assert.ThrowsExactly<ArgumentNullException>(() => MergePanelLabels.Default with { CurrentMarginName = null! });
	}

	[TestMethod]
	public void TheFoldingMargin_IsNamedCodeFolding() => Assert.AreEqual("Code folding", NameOf(new FoldingChevronMargin()));

	[TestMethod]
	public void TheBookmarkMargin_IsNamedBookmarks()
	{
		var source = new StubLineStatusSource(() => null, []);
		Assert.AreEqual("Bookmarks", NameOf(new BookmarkMargin(source, source)));
	}

	[TestMethod]
	public void TheChangeMarkerMargin_IsNamedChanges() =>
		Assert.AreEqual("Changes", NameOf(new ChangeMarkerMargin(new StubLineStatusSource(() => null, []))));

	[TestMethod]
	public void TheDiffHunkMargin_IsNamedDiffHunks() =>
		Assert.AreEqual("Diff hunks", NameOf(new DiffHunkMargin(new StreamGeometry(), getLines: _ => default, activate: _ => { })));

	[TestMethod]
	public void TheMergeConflictMargin_IsNamedMergeConflicts() =>
		Assert.AreEqual("Merge conflicts", NameOf(new MergeConflictMargin(new StreamGeometry(), activate: _ => { })));

	private static string NameOf(Element margin)
	{
#if AVALONIA
		return ControlAutomationPeer.CreatePeerForElement(margin).GetName();
#else
		return UIElementAutomationPeer.CreatePeerForElement(margin).GetName();
#endif // AVALONIA
	}
}
