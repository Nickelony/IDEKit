using System.Text.Json;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>Owns the context service, the fake editors and the runner that the editor command tests drive.</summary>
internal sealed class EditorCommandTestHost : IDisposable
{
	/// <summary>The options of a host that names none: no folder bounds the paths, which a test of the default overrides.</summary>
	private static readonly EditorCommandOptions s_anyPathOptions = new() { WorkspaceRootFolderPaths = null };

	private readonly FakeUiDispatcher _dispatcher = new();
	private readonly EditorContextService _context;
	private readonly Dictionary<DocumentUri, FakeCodeEditor> _editors = new(new DocumentIdentityPolicy().Comparer);

	internal EditorCommandTestHost(
		EditorCommandOptions? options = null,
		bool withRunCommand = false,
		IReadOnlyList<IEditorContextDocument>? documents = null,
		IContextDiagnosticsSource? diagnostics = null,
		Func<DocumentUri, CancellationToken, Task<DocumentDiagnostics?>>? readDiagnostics = null,
		Func<CancellationToken, Task<IReadOnlyList<DocumentDiagnostics>>>? readWorkspaceDiagnostics = null,
		Func<DocumentUri, CancellationToken, Task<string?>>? readText = null,
		Func<DocumentUri, IDocumentSymbolProvider?>? symbolProviderFor = null,
		Func<IReadOnlyList<IWorkspaceSymbolProvider>>? workspaceSymbolProviders = null,
		Func<ChangeReviewRequest, CancellationToken, Task<IReadOnlyList<DocumentReviewDecision>>>? reviewChange = null,
		TimeSpan? reviewNoticeInterval = null,
		Func<DocumentUri, CancellationToken, Task<long?>>? getDocumentVersion = null,
		DocumentIdentityPolicy? identityPolicy = null
	)
	{
		_context = new EditorContextService(_dispatcher, diagnostics);
		_context.SetDocuments(documents ?? []);

		var hooks = new EditorCommandHooks
		{
			OpenDocumentAsync = (uri, _) =>
			{
				Opened.Add(uri);
				return Task.FromResult<CodeEditor?>(_editors.GetValueOrDefault(uri));
			},

			TryRunCommandAsync = withRunCommand
				? (id, _) =>
				{
					RunEditorCommands.Add(id);
					return Task.FromResult(id != "unknown");
				}
				: null,

			GetDiagnosticsAsync = readDiagnostics,
			GetWorkspaceDiagnosticsAsync = readWorkspaceDiagnostics,
			ReadTextAsync = readText,
			GetDocumentSymbolProvider = symbolProviderFor,
			GetWorkspaceSymbolProviders = workspaceSymbolProviders,
			ReviewChangeAsync = reviewChange,
			GetDocumentVersionAsync = getDocumentVersion,
		};

		Descriptors = EditorCommandFactory.CreateCommands(
			context: _context,
			hooks,
			identityPolicy: identityPolicy ?? new DocumentIdentityPolicy(),
			options ?? s_anyPathOptions,
			reviewNoticeInterval: reviewNoticeInterval ?? EditorCommandFactory.DefaultReviewNoticeInterval
		);

		Runner = new CommandRunner(new CommandCatalog(Descriptors), new CommandRunnerOptions { Dispatcher = _dispatcher });
	}

	internal IReadOnlyList<CommandDescriptor> Descriptors { get; }

	internal CommandRunner Runner { get; }

	/// <summary>The documents the hook was asked to show, in order.</summary>
	internal List<DocumentUri> Opened { get; } = [];

	/// <summary>The ids the host was asked to run, in order.</summary>
	internal List<string> RunEditorCommands { get; } = [];

	/// <summary>Registers the editor the hook returns for a document.</summary>
	internal FakeCodeEditor AddEditor(DocumentUri documentUri, params int[] lineLengths)
	{
		var editor = new FakeCodeEditor(lineLengths);

		_editors[documentUri] = editor;

		return editor;
	}

	/// <summary>Runs a command with the text form of its request, such as <c>editor.goTo {"line":1}</c>.</summary>
	internal Task<CommandRunResult> RunAsync(string requestText)
	{
		Assert.IsTrue(CommandRunRequest.TryParse(requestText, out CommandRunRequest? request, out string? error), error);
		return Runner.RunAsync(request);
	}

	/// <summary>Runs a command with the text form of its request and hands its reports to a listener.</summary>
	internal Task<CommandRunResult> RunAsync(string requestText, IProgress<CommandProgress> progress)
	{
		Assert.IsTrue(CommandRunRequest.TryParse(requestText, out CommandRunRequest? request, out string? error), error);
		return Runner.RunAsync(request, progress, CancellationToken.None);
	}

	/// <summary>Runs a command with the arguments serialized as JSON.</summary>
	internal Task<CommandRunResult> RunAsync(string id, object arguments) => RunAsync($"{id} {JsonSerializer.Serialize(arguments)}");

	internal static JsonElement ValueOf(CommandRunResult result)
	{
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		return result.Value!.Value;
	}

	public void Dispose() => _context.Dispose();
}
