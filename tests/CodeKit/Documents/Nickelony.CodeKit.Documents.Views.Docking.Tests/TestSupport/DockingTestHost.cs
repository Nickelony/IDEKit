using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Docking.Tests;

/// <summary>
/// An editor layout, a fake docking library and the synchronizer between them, wired the way an adapter wires them.
/// </summary>
internal sealed class DockingTestHost : IDisposable
{
	/// <param name="logger">The logger of the synchronizer, or <see langword="null"/> to log nothing.</param>
	public DockingTestHost(ILogger? logger = null)
	{
		Layout = new EditorLayout();
		Target = new FakeDockingTarget();
		Dispatcher = new FakeQueuedDispatcher();
		Synchronizer = new DockingSynchronizer(Layout, Target, Dispatcher, logger);

		Target.Changed += Synchronizer.RequestReconcile;
		Layout.TabClosed += (_, e) => Closed.Add(e);
	}

	public EditorLayout Layout { get; }

	public FakeDockingTarget Target { get; }

	public FakeQueuedDispatcher Dispatcher { get; }

	public DockingSynchronizer Synchronizer { get; }

	public DockingMap Map => Synchronizer.Map;

	public List<TabClosedEventArgs> Closed { get; } = [];

	/// <summary>Opens a tab whose tag is its name, and lets the library catch up.</summary>
	public EditorTab Open(string name, bool isPinned = false, bool isPreview = false, EditorGroup? group = null)
	{
		EditorTab tab = Layout.Open(documentUri: Uri(name), tag: name, group, isPreview: isPreview);

		if (isPinned)
			Layout.Pin(tab);

		return tab;
	}

	/// <summary>Runs the reconcile that a gesture of the library requested.</summary>
	public void Settle() => Dispatcher.Pump();

	public FakeDockingTarget.Document DocumentOf(EditorTab tab) =>
		Map.KeyOf(tab) as FakeDockingTarget.Document ?? throw new InvalidOperationException($"The library shows no document for '{tab.Tag}'.");

	public FakeDockingTarget.Pane PaneOf(EditorGroup group) =>
		Map.KeyOf(group) as FakeDockingTarget.Pane ?? throw new InvalidOperationException("The library shows no pane for the group.");

	/// <summary>
	/// Describes the layout as a line of text in the form that <see cref="FakeDockingTarget.Show"/> uses.
	/// </summary>
	public string ShowLayout()
	{
		string floating = string.Concat(Layout.FloatingAreas.Select(area => $" | window {Text(area.Root)}"));
		return Text(Layout.MainArea.Root) + floating;
	}

	public void Dispose() => Synchronizer.Dispose();

	public static DocumentUri Uri(string name) => TestDocumentUris.Of(name);

	private static string Text(EditorLayoutNode node)
	{
		return node switch
		{
			EditorGroup group => "["
				+ string.Join(' ', group.Tabs.Select(tab => ReferenceEquals(tab, group.ActiveTab) ? "*" + tab.Tag : (string)tab.Tag!))
				+ "]",

			EditorSplit split => (split.Orientation == EditorSplitOrientation.Columns ? "cols(" : "rows(")
				+ string.Join(' ', split.Children.Select(Text))
				+ ")",

			_ => "?",
		};
	}
}
