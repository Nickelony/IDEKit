using Avalonia.Controls;
using Avalonia.Threading;
using Dock.Avalonia.Controls;
using Dock.Model.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Layout;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using Nickelony.Toolkit.AsyncCoordination.Threading;

namespace Nickelony.CodeKit.Documents.Views.Docking.Dock.Avalonia.Tests;

/// <summary>
/// An editor layout, the dock that shows it and a window that hosts the dock, wired the way an application wires them.
/// </summary>
/// <remarks>
/// The title of a tab is its tag, and the content of a tab is a text block that carries the tag.
/// </remarks>
internal sealed class DockTestHost : IAsyncDisposable
{
	private readonly DocumentStore _store = new(new LocalDocumentFileSystem());
	private readonly DocumentViewCoordinator _coordinator;
	private readonly Window _window;

	/// <param name="logger">The logger of the presenter, or <see langword="null"/> to log nothing.</param>
	public DockTestHost(ILogger? logger = null)
	{
		var dispatcher = UiDispatcher.FromCurrent();

		_coordinator = new DocumentViewCoordinator(_store, dispatcher);

		Layout = new EditorLayout();

		Closer = new EditorTabCloser(
			Layout,
			coordinator: _coordinator,
			confirmCloseAsync: (_, _) => Task.FromResult(EditorTabCloseDecision.Close),
			dispatcher
		);

		Presenter = new EditorDockPresenter(
			Layout,
			Closer,
			dispatcher,

			hooks: new EditorDockPresenterHooks
			{
				TitleOf = static tab => (string)tab.Tag!,

				ContentOf = tab =>
				{
					Created.Add(tab);
					return new TextBlock { Text = (string)tab.Tag! };
				},

				IsModifiedOf = tab => Modified.Contains(tab),

				AttachWindow = window =>
				{
					Attached.Add(window);
					return new Attachment(this);
				},
			},

			logger
		);

		_window = new Window
		{
			Content = Presenter.Root,
			Width = 900,
			Height = 600,
		};

		_window.Show();

		Settle();
	}

	public EditorLayout Layout { get; }

	public EditorTabCloser Closer { get; }

	public EditorDockPresenter Presenter { get; }

	/// <summary>The tabs whose content the presenter asked for, in the order it asked.</summary>
	public List<EditorTab> Created { get; } = [];

	/// <summary>The tabs that the dock marks as unsaved.</summary>
	public HashSet<EditorTab> Modified { get; } = [];

	/// <summary>The floating windows that the host was asked to attach to, in the order they opened.</summary>
	public List<Window> Attached { get; } = [];

	/// <summary>The number of attachments that the presenter disposed.</summary>
	public int Detached { get; private set; }

	public IFactory Factory =>
		Presenter.Root is DockControl { Factory: { } factory } ? factory : throw new InvalidOperationException("The dock has no factory.");

	/// <summary>Opens a tab whose tag is its name.</summary>
	public EditorTab Open(string name, EditorGroup? group = null) => Layout.Open(TestDocumentUris.Of(name), tag: name, group);

	/// <summary>Runs the queued work of the dispatcher, which holds the reconcile that a change requested.</summary>
	public static void Settle() => Dispatcher.UIThread.RunJobs();

	/// <summary>The documents of the library, in tree order.</summary>
	public IReadOnlyList<Document> Documents => [.. Factory.Find(static dockable => dockable is Document).OfType<Document>().Distinct()];

	/// <summary>The document docks of the library, one for each group of the layout, in tree order.</summary>
	public IReadOnlyList<IDocumentDock> DocumentDocks =>
		[.. Factory.Find(static dockable => dockable is IDocumentDock).OfType<IDocumentDock>().Distinct()];

	/// <summary>The tools of the library, which are the panels that are shown.</summary>
	public IReadOnlyList<Tool> Tools => [.. Factory.Find(static dockable => dockable is Tool).OfType<Tool>().Distinct()];

	/// <summary>The dock that holds the root node of the editor layout.</summary>
	public IProportionalDock Area => Factory.Find(static dockable => dockable.Id == "editor-area").OfType<IProportionalDock>().Distinct().Single();

	/// <summary>The root dock of the library, which holds the focused dockable.</summary>
	public IRootDock RootDock =>
		Presenter.Root is DockControl { Layout: IRootDock root } ? root : throw new InvalidOperationException("The dock has no root.");

	/// <summary>The floating windows of the library.</summary>
	public IReadOnlyList<IDockWindow> Windows => Presenter.Root is DockControl { Layout: IRootDock root } ? [.. root.Windows ?? []] : [];

	/// <summary>The document of the library whose title is the name.</summary>
	public Document DocumentOf(string name) => Documents.Single(document => document.Title == name);

	public IDocumentDock DockOf(string name) =>
		DocumentOf(name).Owner as IDocumentDock ?? throw new InvalidOperationException($"'{name}' has no document dock.");

	/// <summary>
	/// Describes the groups of the layout as the text of their tags, one bracketed run for each group in tree order.
	/// </summary>
	public string ShowGroups() =>
		string.Join(' ', Layout.Groups.Select(group => "[" + string.Join(' ', group.Tabs.Select(tab => (string)tab.Tag!)) + "]"));

	public async ValueTask DisposeAsync()
	{
		Presenter.Dispose();
		Closer.Dispose();

		_window.Close();

		await _coordinator.DisposeAsync();
		await _store.DisposeAsync();
	}

	private sealed class Attachment(DockTestHost scene) : IDisposable
	{
		public void Dispose() => scene.Detached++;
	}
}
