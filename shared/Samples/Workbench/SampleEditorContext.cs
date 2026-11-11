using System.IO;
using Nickelony.CodeKit.Editor.Commands;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.Editor.Navigation;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIAEDIT
using Nickelony.CodeKit.Editor.Avalonia.Context;
using Nickelony.CodeKit.Editor.Avalonia.Navigation;
#else
using Nickelony.CodeKit.Editor.Wpf.Context;
using Nickelony.CodeKit.Editor.Wpf.Navigation;
#endif

namespace Nickelony.Samples;

/// <summary>Lets an agent read what the person sees in the editor and move around the open documents.</summary>
/// <remarks>
/// The service follows the open tabs: each document is the pane that shows it, the active pane when a split shows the document twice, and the
/// diagnostics are the ones the language session of that pane shows. The editor commands refuse a path outside the open folder, and the command
/// that runs an editor command by id reaches the action commands of the window.
/// </remarks>
internal sealed class SampleEditorContext : IDisposable
{
	private readonly SampleTabs _tabs;
	private readonly string _root;
	private readonly DiagnosticsContextSource _diagnostics = new(SampleDocuments.UriComparer);
	private readonly Dictionary<SamplePane, TextEditorContextDocument> _contextDocuments = [];
	private readonly Dictionary<DocumentUri, DiagnosticsController> _attached = new(SampleDocuments.UriComparer);

	/// <param name="tabs">Holds the panes the context follows and the commands show.</param>
	/// <param name="root">The open folder, which bounds the paths of the commands.</param>
	/// <param name="dispatcher">The dispatcher of the UI thread.</param>
	internal SampleEditorContext(SampleTabs tabs, string root, IUiDispatcher dispatcher)
	{
		_tabs = tabs;
		_root = LocalPath.Normalize(root);

		// A document outside the open folder is the person's own business, so the context leaves it out.
		var options = new EditorContextOptions { IsDocumentExposed = uri => !uri.IsFile || IsInsideRoot(uri.LocalPath) };

		Service = new EditorContextService(dispatcher, _diagnostics, options);

		_tabs.TabsChanged += (_, _) => Synchronize();
		_tabs.ActivePaneChanged += (_, _) => Synchronize();

		Synchronize();
	}

	/// <summary>Reads the context of the open documents and announces when it changed.</summary>
	internal EditorContextService Service { get; }

	/// <summary>The runner that runs the editor command of an id, which the command set sets once the runner exists.</summary>
	internal CommandRunner? Runner { get; set; }

	internal IReadOnlyList<CommandDescriptor> CreateCommands()
	{
		var hooks = new EditorCommandHooks { OpenDocumentAsync = OpenDocumentAsync, RunEditorCommandAsync = RunEditorCommandAsync };
		return EditorCommandFactory.CreateCommands(Service, hooks, new EditorCommandOptions { WorkspaceRoots = [_root] });
	}

	public void Dispose()
	{
		Service.Dispose();
		_diagnostics.Dispose();

		foreach (TextEditorContextDocument document in _contextDocuments.Values)
			document.Dispose();

		_contextDocuments.Clear();
	}

	private bool IsInsideRoot(string path) => LocalPath.IsDirectoryOrDescendant(path, _root, LocalPathComparisonPolicy.ForCurrentPlatform);

	private async Task<IEditorNavigationTarget?> OpenDocumentAsync(DocumentUri uri, CancellationToken cancellationToken)
	{
		string path = SampleDocuments.PathOf(uri);

		// A path that names no file would open as a new empty document, which an agent that mistyped a name does not mean.
		if (!SampleDocuments.IsUntitled(path) && !File.Exists(path))
			return null;

		try
		{
			SamplePane pane = await _tabs.OpenAsync(path);

			// The pane may have become visible only now, so its layout runs before a position scrolls it.
			pane.Editor.UpdateLayout();

			return new TextEditorNavigationTarget(pane.Editor);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}

	// An agent runs the action commands of the window by id, never one that needs a person or one that the bridge keeps from agents.
	private async Task<bool> RunEditorCommandAsync(string id, CancellationToken cancellationToken)
	{
		CommandRunner runner = Runner ?? throw new CommandUnavailableException("The commands are not ready yet.");

		if (!runner.Catalog.TryGetDescriptor(id, out CommandDescriptor? descriptor) || descriptor.Kind != CommandKind.Action || descriptor.IsPreset)
			return false;

		if (!SampleAgentBridge.IsExposedToAgents(descriptor) || id.StartsWith("editor.", StringComparison.Ordinal))
			return false;

		CommandRunResult result = await runner.RunAsync(new CommandRunRequest(id), cancellationToken);

		if (result.Outcome != CommandRunOutcome.Completed)
			throw new CommandUnavailableException(result.Message ?? $"{id} did not complete.");

		return true;
	}

	// One pane stands for each open document, so a split that shows a document twice lists it once.
	private void Synchronize()
	{
		List<SamplePane> chosen = [];

		foreach (SamplePane pane in _tabs.Panes)
		{
			int index = chosen.FindIndex(other => SampleDocuments.PathComparer.Equals(other.FilePath, pane.FilePath));

			if (index < 0)
				chosen.Add(pane);
			else if (pane == _tabs.ActivePane)
				chosen[index] = pane;
		}

		foreach (SamplePane gone in _contextDocuments.Keys.Where(pane => !chosen.Contains(pane)).ToList())
		{
			_contextDocuments[gone].Dispose();
			_contextDocuments.Remove(gone);
		}

		List<IEditorContextDocument> documents = [];
		HashSet<DocumentUri> open = new(SampleDocuments.UriComparer);

		foreach (SamplePane pane in chosen)
		{
			DocumentUri uri = SampleDocuments.UriOf(pane.FilePath);

			// A rename gives the pane another URI, and a document keeps the URI it was built with.
			if (_contextDocuments.TryGetValue(pane, out TextEditorContextDocument? existing) && !SampleDocuments.UriComparer.Equals(existing.DocumentUri, uri))
			{
				existing.Dispose();
				_contextDocuments.Remove(pane);
			}

			if (!_contextDocuments.TryGetValue(pane, out TextEditorContextDocument? document))
			{
				SamplePane captured = pane;

				document = new TextEditorContextDocument(
					editor: pane.Editor,
					documentUri: uri,
					isActive: () => captured == _tabs.ActivePane,
					languageId: pane.Session.Kind.ToString().ToLowerInvariant(),
					isDirty: () => captured.View.IsDirty
				);

				_contextDocuments[pane] = document;
				pane.Session.LanguageReplaced += (_, _) => Synchronize();
			}

			documents.Add(document);
			open.Add(uri);

			// A language session replaced by a server swap has another controller for the same document.
			DiagnosticsController? controller = pane.Session.Language.Diagnostics;

			if (controller is null)
				continue;

			if (!_attached.TryGetValue(uri, out DiagnosticsController? attached) || attached != controller)
			{
				_diagnostics.Attach(uri, controller);
				_attached[uri] = controller;
			}
		}

		foreach (DocumentUri gone in _attached.Keys.Where(uri => !open.Contains(uri)).ToList())
		{
			_diagnostics.Detach(gone);
			_attached.Remove(gone);
		}

		Service.SetDocuments(documents);
	}
}
