using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.WorkspaceSymbols;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.LocalPaths;
using EditorDiagnosticSeverity = Nickelony.CodeKit.Text.Diagnostics.DiagnosticSeverity;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>Live tests against a developer-supplied Roslyn language server.</summary>
/// <remarks>
/// The server is supplied by the developer, so the tests are inconclusive when <c>NICKELONY_ROSLYN_LANGUAGE_SERVER</c>
/// is unset or names no file, and when no <c>dotnet</c> SDK answers <c>dotnet --version</c>, because the scratch
/// project targets the SDK's own framework.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class RoslynLanguageServerRealIntegrationTests
{
	private const string ServerVariable = "NICKELONY_ROSLYN_LANGUAGE_SERVER";
	private const string TypeErrorCode = "CS0029";
	private const string SyntaxErrorCode = "CS1002";
	private const string UnusedVariableCode = "CS0168";

	private const string TypeErrorSource = "class Probe\r\n{\r\n    int Value = \"text\";\r\n}\r\n";
	private const string TypeAndSyntaxErrorSource = "class Probe\r\n{\r\n    int Value = \"text\";\r\n    int Broken = 1\r\n}\r\n";

	private static readonly TimeSpan s_diagnosticsTimeout = TimeSpan.FromSeconds(30);

	public required TestContext TestContext { get; set; }

	// A loaded project reports its compiler errors well inside this window, so a diagnostic that stays absent for it is absent because no project loaded.
	private static readonly TimeSpan s_noProjectWindow = TimeSpan.FromSeconds(10);

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServer_ReportsASeededCompilerErrorThroughPullDiagnosticsOnceTheProjectLoads()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		string filePath = session.WriteSource(TypeErrorSource);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), TypeErrorSource);

		IReadOnlyList<Diagnostic> diagnostics = await TestPolling.WaitForAsync(
			action: () => Task.FromResult(provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics),
			isSatisfied: reported => reported.Any(diagnostic => diagnostic.Code == TypeErrorCode),
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the project to load and the server to report the seeded type error through pull diagnostics.",
			describeLastResult: reported => Describe(reported, logger)
		);

		Diagnostic typeError = diagnostics.First(diagnostic => diagnostic.Code == TypeErrorCode);

		Assert.AreEqual(EditorDiagnosticSeverity.Error, typeError.Severity);
		Assert.AreEqual("\"text\"", typeError.Range.GetText(TypeErrorSource));
		Assert.IsFalse(string.IsNullOrWhiteSpace(typeError.Message));
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServerAndConfirmedAnnotatedEdits_InitializesWithTheChangeAnnotationCapabilityAndReportsDiagnostics()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		string filePath = session.WriteSource(TypeErrorSource);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			options: new LanguageServerFeatureProviderOptions { ApplyResourceOperations = true, ConfirmAnnotatedEdits = true },
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), TypeErrorSource);

		IReadOnlyList<Diagnostic> diagnostics = await TestPolling.WaitForAsync(
			action: () => Task.FromResult(provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics),
			isSatisfied: reported => reported.Any(diagnostic => diagnostic.Code == TypeErrorCode),
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the server to accept the change annotation capability and report the seeded type error.",
			describeLastResult: reported => Describe(reported, logger)
		);

		Assert.IsTrue(diagnostics.Any(diagnostic => diagnostic.Code == TypeErrorCode));
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServer_TagsAnUnusedUsingAsUnnecessaryAndAnObsoleteCallAsDeprecatedAndLinksTheCode()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		const string source =
			"using System;\r\nusing System.Linq;\r\n\r\nclass Probe\r\n{\r\n    [Obsolete(\"use New\")]\r\n    static void Old() { }\r\n\r\n    static void Run() { Old(); }\r\n}\r\n";

		string filePath = session.WriteSource(source);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), source);

		IReadOnlyList<Diagnostic> diagnostics = await TestPolling.WaitForAsync(
			action: () => Task.FromResult(provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics),

			isSatisfied: reported =>
				reported.Any(diagnostic => diagnostic.Tags.HasFlag(DiagnosticTags.Unnecessary))
				&& reported.Any(diagnostic => diagnostic.Tags.HasFlag(DiagnosticTags.Deprecated)),

			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the project to load and the server to tag the unused using as unnecessary and the obsolete call as deprecated.",
			describeLastResult: reported => Describe(reported, logger)
		);

		Diagnostic unused = diagnostics.First(diagnostic => diagnostic.Tags.HasFlag(DiagnosticTags.Unnecessary));
		Diagnostic obsolete = diagnostics.First(diagnostic => diagnostic.Tags.HasFlag(DiagnosticTags.Deprecated));

		Assert.Contains("System.Linq", unused.Range.GetText(source));
		Assert.AreEqual("Old()", obsolete.Range.GetText(source));

		// The compiler diagnostics carry a documentation link for their code.
		Assert.IsNotNull(obsolete.CodeLink, Describe(diagnostics, logger));
		Assert.IsTrue(obsolete.CodeLink.IsAbsoluteUri);
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServerAndBothLanguages_ServesACSharpDocumentFromTheSameSessionThatOpenedAVisualBasicOne()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		string csharpPath = session.WriteSource(TypeErrorSource);
		string visualBasicPath = session.WriteFile("Legacy.vb", "Module Legacy\r\nEnd Module\r\n");

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.CreateForLanguages([RoslynLanguage.CSharp, RoslynLanguage.VisualBasic]),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		// Both documents open in one session, one process: the server of the C# extension carries no Visual Basic, so the second document is
		// accepted and left without a feature, and the first still gets its diagnostics.
		provider.OpenDocument(TestDocumentUris.Of(visualBasicPath), "Module Legacy\r\nEnd Module\r\n");
		provider.OpenDocument(TestDocumentUris.Of(csharpPath), TypeErrorSource);

		IReadOnlyList<Diagnostic> diagnostics = await TestPolling.WaitForAsync(
			action: () => Task.FromResult(provider.GetDiagnostics(TestDocumentUris.Of(csharpPath)).Diagnostics),
			isSatisfied: reported => reported.Any(diagnostic => diagnostic.Code == TypeErrorCode),
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the project to load and the server to report the seeded type error of the C# document.",
			describeLastResult: reported => Describe(reported, logger)
		);

		Assert.IsTrue(diagnostics.Any(diagnostic => diagnostic.Code == TypeErrorCode));
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServer_CompletesAnOverrideWithItsWholeBodyAndTheCaretInsideIt()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		string source = RoslynCompletionTestHelpers.OverrideSource;
		string filePath = session.WriteSource(source);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), source);

		CompletionItem resolved = await ResolveCompletionAsync(
			provider,
			filePath,
			source,
			caret: RoslynCompletionTestHelpers.OverrideCaret,
			label: "Describe()",
			logger
		);

		// The server answers the override with an edit that starts at the keyword and carries the body, so the item commits in full.
		Assert.IsNull(resolved.Command);

		CompletionTextEdit edit = resolved.TextEdit ?? throw new InvalidOperationException("The resolved item has no edit.");
		string completed = string.Concat(source.AsSpan(0, edit.InsertRange.Offset), edit.NewText, source.AsSpan(edit.InsertRange.EndOffset));

		Assert.Contains("public override ", completed);
		Assert.Contains("return base.Describe();", completed);

		Assert.IsLessThan(RoslynCompletionTestHelpers.OverrideCaret, edit.InsertRange.Offset);

		// The caret lands after the statement of the body.
		int caret = edit.InsertRange.Offset + (edit.CaretOffsetInNewText ?? throw new InvalidOperationException("The edit names no caret."));

		Assert.AreEqual("return base.Describe();", completed.Substring(caret - "return base.Describe();".Length, "return base.Describe();".Length));
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServer_WritesTheDocumentationSkeletonAfterTheThirdSlash()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		const string source = "class C\r\n{\r\n    ///\r\n    public int Add(int left, string right) => 1;\r\n}\r\n";
		const int caret = 19;

		string filePath = session.WriteSource(source);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), source);

		var roslyn = new RoslynOnTypeFormattingProvider(provider);

		WorkspaceEdit? edit = await TestPolling.WaitForAsync(
			action: () =>
				roslyn.GetOnTypeFormattingEditsAsync(
					new OnTypeFormattingRequest(
						documentUri: TestDocumentUris.Of(filePath),
						documentText: source,
						caretOffset: caret,
						triggerCharacter: '/',
						options: new FormattingOptions()
					),

					TestContext.CancellationToken
				),

			isSatisfied: answer => answer is not null,
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the server to write the documentation skeleton after the third slash.",
			describeLastResult: _ => string.Join(Environment.NewLine, logger.Logs)
		);

		TextEdit textEdit = Assert.ContainsSingle(Assert.IsInstanceOfType<TextDocumentEdit>(Assert.ContainsSingle(edit!.Changes)).TextEdits);
		string completed = source.Insert(caret, textEdit.NewText);

		Assert.Contains("/// <summary>", completed);
		Assert.Contains("/// </summary>", completed);
		Assert.Contains("<param name=\"left\"></param>", completed);
		Assert.Contains("<param name=\"right\"></param>", completed);
		Assert.Contains("/// <returns></returns>", completed);

		Assert.DoesNotContain("$0", completed);
	}

	[TestMethod]
	public async Task Server_ListsTheCharactersThatTheAutoInsertProviderTriggersOn()
	{
		using var session = new RealRoslynLanguageServerTestSession();

		string[] listed = await ReadAutoInsertTriggerCharactersAsync(session.ExecutablePath, TestContext.CancellationToken);

		Assert.AreSequenceEqual(
			[.. RoslynOnTypeFormattingProvider.AutoInsertTriggerCharacters.Select(static character => character.ToString())],
			listed,
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServer_CompletesAnAwaitWithTheAsyncModifierOfItsMethod()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		string source = RoslynCompletionTestHelpers.AwaitSource;
		string filePath = session.WriteSource(source);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), source);

		CompletionItem resolved = await ResolveCompletionAsync(
			provider,
			filePath,
			source,
			caret: RoslynCompletionTestHelpers.AwaitCaret,
			label: "await",
			logger
		);

		Assert.IsNull(resolved.Command);

		CompletionTextEdit edit = resolved.TextEdit ?? throw new InvalidOperationException("The resolved item has no edit.");
		string completed = string.Concat(source.AsSpan(0, edit.InsertRange.Offset), edit.NewText, source.AsSpan(edit.InsertRange.EndOffset));

		Assert.Contains("async Task M()", completed);
		Assert.Contains("var x = await", completed);
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServerAndTheOptionSet_OffersTheNestedAndFixAllActionsAndChangesTheDocumentWithThem()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		string source = RoslynCodeActionTestHelpers.Source;
		string filePath = session.WriteSource(source);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(
				RoslynLanguage.CSharp,
				new RoslynLanguageServerOptions { OfferNestedAndFixAllCodeActions = true }
			),

			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), source);

		// The server derives its quick fixes from the diagnostics of the request, which the provider reads from the diagnostics it cached.
		await TestPolling.WaitForAsync(
			action: () => Task.FromResult(provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics),
			isSatisfied: reported => reported.Any(diagnostic => diagnostic.Code == UnusedVariableCode),
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the project to load and the server to report the unused variable.",
			describeLastResult: reported => Describe(reported, logger)
		);

		var request = new CodeActionRequest(
			TestDocumentUris.Of(filePath),
			source,
			new TextRange(source.IndexOf("unused", StringComparison.Ordinal), 6)
		);

		IReadOnlyList<CodeAction> actions = await TestPolling.WaitForAsync(
			action: () => provider.GetCodeActionsAsync(request),

			isSatisfied: listed =>
				listed.Any(action => action.Title == RoslynCodeActionTestHelpers.NestedMenuTitle)
				&& listed.Any(action => action.Title == RoslynCodeActionTestHelpers.FixAllTitle),

			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the server to offer the nested menu and the fix-all action of the unused variable.",

			describeLastResult: listed =>
				string.Join(", ", listed.Select(action => action.Title)) + Environment.NewLine + string.Join(Environment.NewLine, logger.Logs)
		);

		var resolver = (ICodeActionResolver)provider;

		CodeAction menu = actions.First(action => action.Title == RoslynCodeActionTestHelpers.NestedMenuTitle);
		CodeAction suppress = menu.Children.First(group => group.Title.StartsWith("Suppress ", StringComparison.Ordinal));
		CodeAction inSource = suppress.Children.First(action => action.Title == "in Source");

		CodeAction suppressed = await resolver.ResolveAsync(inSource);

		Assert.IsNotNull(suppressed.Edit);
		Assert.Contains("#pragma warning disable CS0168", RoslynCodeActionTestHelpers.Apply(suppressed.Edit, source));

		CodeAction fixAll = actions.First(action => action.Title == RoslynCodeActionTestHelpers.FixAllTitle);
		CodeAction document = fixAll.Children.First(scope => scope.Title == "Document");

		CodeAction removed = await resolver.ResolveAsync(document);

		Assert.IsNotNull(removed.Edit);
		Assert.IsFalse(RoslynCodeActionTestHelpers.Apply(removed.Edit, source).Contains("int unused;", StringComparison.Ordinal));
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServerAndAutoLoadDisabled_ReportsASyntaxErrorButLoadsNoProject()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		string filePath = session.WriteSource(TypeAndSyntaxErrorSource);

		// A zero maximum omits the switch, which the server rejects as a value, and sends no project to open.
		var options = new RoslynLanguageServerOptions { MaxAutoLoadProjects = 0 };

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp, options),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), TypeAndSyntaxErrorSource);

		await TestPolling.WaitForAsync(
			action: () => Task.FromResult(provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics),
			isSatisfied: reported => reported.Any(diagnostic => diagnostic.Code == SyntaxErrorCode),
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the server to start and to report the seeded syntax error without a project.",
			describeLastResult: reported => Describe(reported, logger)
		);

		bool typeErrorReported = await TestPolling.ForConditionAsync(
			() => provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics.Any(diagnostic => diagnostic.Code == TypeErrorCode),
			s_noProjectWindow
		);

		Assert.IsFalse(typeErrorReported, "A file in no loaded project reports no compiler error of its types.");
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServer_ListsTheWorkspaceSymbolsOfTheProjectThroughTheStreamingSearch()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		const int ClassCount = 600;

		string source = string.Concat(
			Enumerable.Range(0, ClassCount).Select(index => $"class Widget{index:D4}\r\n{{\r\n    int Value{index:D4};\r\n}}\r\n")
		);

		string filePath = session.WriteSource(source);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), source);

		var reports = new List<int>();

		IReadOnlyList<WorkspaceSymbol> symbols = await TestPolling.WaitForAsync(
			action: async () =>
			{
				reports.Clear();

				return await provider.StreamWorkspaceSymbolsAsync(
					new WorkspaceSymbolRequest("Widget"),
					new SynchronousProgress(batch => reports.Add(batch.Count)),
					CancellationToken.None
				);
			},

			isSatisfied: listed => listed.Count >= ClassCount,
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the project to load and the server to list the classes of the project.",

			describeLastResult: listed =>
				$"Listed {listed.Count} symbols in batches of [{string.Join(", ", reports)}]."
				+ Environment.NewLine
				+ string.Join(Environment.NewLine, logger.Logs)
		);

		// Roslyn streams the symbols under the token and answers the request with an empty list, so the symbols it reported are the symbols returned.
		Assert.IsNotEmpty(reports);
		Assert.AreEqual(symbols.Count, reports.Sum());
	}

	[TestMethod]
	[DataRow('\u0085', DisplayName = "Next line")]
	[DataRow('\u2028', DisplayName = "Line separator")]
	[DataRow('\u2029', DisplayName = "Paragraph separator")]
	public async Task Provider_WithRealRoslynLanguageServerAndALineBreakOfTheUnicodeSet_ReportsADiagnosticWhereTheHostCountsIt(char lineBreak)
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		// A C# comment ends at each of these characters, so the declaration after one is a line of its own for Roslyn, which the host does not count.
		string source = $"class Probe\r\n{{\r\n    // note{lineBreak}    int Broken = 1\r\n}}\r\n";
		string filePath = session.WriteSource(source);

		var options = new RoslynLanguageServerOptions { MaxAutoLoadProjects = 0 };

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp, options),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(TestDocumentUris.Of(filePath), source);

		IReadOnlyList<Diagnostic> diagnostics = await TestPolling.WaitForAsync(
			action: () => Task.FromResult(provider.GetDiagnostics(TestDocumentUris.Of(filePath)).Diagnostics),
			isSatisfied: reported => reported.Any(diagnostic => diagnostic.Code == SyntaxErrorCode),
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the server to report the seeded syntax error.",
			describeLastResult: reported => Describe(reported, logger)
		);

		Diagnostic syntaxError = diagnostics.First(diagnostic => diagnostic.Code == SyntaxErrorCode);

		Assert.AreEqual(source.IndexOf("1\r\n}", StringComparison.Ordinal) + 1, syntaxError.Range.Offset);
	}

	[TestMethod]
	public async Task Provider_WithRealRoslynLanguageServer_ListsTheReferenceCountLensesWithTheCommandThatTheClientRuns()
	{
		using var session = new RealRoslynLanguageServerTestSession();
		using var logger = new RecordingLogger();

		const string Source = "class Probe\r\n{\r\n    public void Run() { Helper(); }\r\n\r\n    void Helper() { }\r\n}\r\n";

		string filePath = session.WriteSource(Source);
		DocumentUri documentUri = TestDocumentUris.Of(filePath);

		using var provider = new LanguageServerFeatureProvider(
			profile: RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp),
			workspaceRootFolderPaths: [session.WorkspaceRoot],
			serverExecutablePath: session.ExecutablePath,
			logger: logger
		);

		provider.OpenDocument(documentUri, Source, 1);

		IReadOnlyList<CodeLens>? listed = await TestPolling.WaitForAsync(
			action: () => provider.GetCodeLensesAsync(new CodeLensRequest(documentUri, Source), TestContext.CancellationToken),
			isSatisfied: lenses => lenses is { Count: > 0 },
			timeout: s_diagnosticsTimeout,
			failureMessage: "Expected the project to load and the server to list the reference counts.",
			describeLastResult: _ => string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.IsNotNull(listed);

		CodeLens helper = listed.First(lens => lens.Range.Offset == Source.IndexOf("Helper() { }", StringComparison.Ordinal));
		CodeLens resolved = await ((ICodeLensResolver)provider).ResolveAsync(helper, TestContext.CancellationToken);

		Assert.AreEqual("1 reference", resolved.Title);

		// The server executes nothing for the command, so the lens carries it for the host that shows the references.
		CodeActionCommand? command = resolved.Command;

		Assert.IsNotNull(command);

		Assert.IsTrue(RoslynClientCommandReader.TryReadPeekReferences(command, out _, out TextPosition position));
		Assert.AreEqual(new TextPosition(Line: 4, Character: 9), position, "The position is the name of the declaration.");

		Assert.IsFalse(
			await ((ICodeActionCommandRunner)provider).TryRunAsync(command, TestContext.CancellationToken),
			"The provider runs only what the server executes."
		);
	}

	private async Task<CompletionItem> ResolveCompletionAsync(
		LanguageServerFeatureProvider provider,
		string filePath,
		string source,
		int caret,
		string label,
		RecordingLogger logger
	)
	{
		// The server lists the completions of a document once its project loaded, so the request repeats until the item is there.
		CompletionItem? listed = await TestPolling.WaitForAsync(
			action: async () =>
				(
					await provider.GetCompletionItemsAsync(
						new CompletionRequest(TestDocumentUris.Of(filePath), source, caret),
						TestContext.CancellationToken
					)
				).FirstOrDefault(item => item.Label == label),

			isSatisfied: item => item is not null,
			timeout: s_diagnosticsTimeout,
			failureMessage: $"Expected the project to load and the server to list the completion '{label}'.",
			describeLastResult: _ => string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.IsNotNull(listed);
		Assert.IsTrue(listed.CanResolve);

		return await listed.ResolveAsync(TestContext.CancellationToken);
	}

	// The provider models none of the Visual Studio extension capabilities, so the test starts the server itself and reads its answer to initialize.
	private static async Task<string[]> ReadAutoInsertTriggerCharactersAsync(string executablePath, CancellationToken cancellationToken)
	{
		var startInfo = new ProcessStartInfo(executablePath, "--stdio --telemetryLevel off")
		{
			RedirectStandardInput = true,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			UseShellExecute = false,
			CreateNoWindow = true,
		};

		using Process process = Process.Start(startInfo) ?? throw new AssertInconclusiveException("The Roslyn language server could not be started.");

		try
		{
			string request = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"processId":null,"rootUri":null,"capabilities":{}}}""";
			byte[] body = System.Text.Encoding.UTF8.GetBytes(request);

			await process.StandardInput.BaseStream.WriteAsync(
				System.Text.Encoding.ASCII.GetBytes($"Content-Length: {body.Length}\r\n\r\n"),
				cancellationToken
			);

			await process.StandardInput.BaseStream.WriteAsync(body, cancellationToken);
			await process.StandardInput.BaseStream.FlushAsync(cancellationToken);

			Stream output = process.StandardOutput.BaseStream;

			while (true)
			{
				int length = 0;
				string? line;

				while (!string.IsNullOrEmpty(line = await ReadHeaderLineAsync(output, cancellationToken)))
				{
					if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
						length = int.Parse(line["Content-Length:".Length..].Trim(), System.Globalization.CultureInfo.InvariantCulture);
				}

				byte[] message = new byte[length];

				await output.ReadExactlyAsync(message, cancellationToken);

				using var document = JsonDocument.Parse(message);

				if (
					!document.RootElement.TryGetProperty("id", out JsonElement id)
					|| id.ValueKind != JsonValueKind.Number
					|| document.RootElement.TryGetProperty("method", out _)
				)
				{
					continue;
				}

				JsonElement capabilities = document.RootElement.GetProperty("result").GetProperty("capabilities");

				return
				[
					.. capabilities
						.GetProperty("_vs_onAutoInsertProvider")
						.GetProperty("_vs_triggerCharacters")
						.EnumerateArray()
						.Select(static character => character.GetString() ?? string.Empty),
				];
			}
		}
		finally
		{
			process.Kill(entireProcessTree: true);
		}
	}

	private static async Task<string> ReadHeaderLineAsync(Stream stream, CancellationToken cancellationToken)
	{
		var builder = new System.Text.StringBuilder();
		byte[] single = new byte[1];

		while (await stream.ReadAsync(single, cancellationToken) == 1)
		{
			if (single[0] == (byte)'\n')
				return builder.ToString().TrimEnd('\r');

			builder.Append((char)single[0]);
		}

		throw new EndOfStreamException("The Roslyn language server ended its output before it answered initialize.");
	}

	private static string Describe(IReadOnlyList<Diagnostic> diagnostics, RecordingLogger logger)
	{
		return "Last diagnostic codes: "
			+ string.Join(
				", ",
				diagnostics.Select(diagnostic => diagnostic.Tags == DiagnosticTags.None ? diagnostic.Code : $"{diagnostic.Code} [{diagnostic.Tags}]")
			)
			+ Environment.NewLine
			+ "Provider log:"
			+ Environment.NewLine
			+ string.Join(Environment.NewLine, logger.Logs);
	}

	private sealed class SynchronousProgress(Action<IReadOnlyList<WorkspaceSymbol>> record) : IProgress<IReadOnlyList<WorkspaceSymbol>>
	{
		public void Report(IReadOnlyList<WorkspaceSymbol> value) => record(value);
	}

	private sealed class RealRoslynLanguageServerTestSession : IDisposable
	{
		private readonly TemporaryFolder _workspace;

		public RealRoslynLanguageServerTestSession()
		{
			string? serverPath = Environment.GetEnvironmentVariable(ServerVariable);

			// The repository ships no Roslyn language server, so the developer points this variable at one;
			// the tier stays opt-in rather than silently passing.
			if (string.IsNullOrWhiteSpace(serverPath) || !File.Exists(serverPath))
			{
				throw new AssertInconclusiveException(
					$"The Roslyn integration fixture is not configured. Set {ServerVariable} to the path of "
						+ "Microsoft.CodeAnalysis.LanguageServer.exe; this repository does not provide one."
				);
			}

			ExecutablePath = serverPath;
			_workspace = new TemporaryFolder("RoslynWorkspace_");

			try
			{
				File.WriteAllText(
					_workspace.GetFilePath("Probe.csproj"),

					"<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup>"
						+ $"<TargetFramework>{FindSdkTargetFramework(_workspace.Path)}</TargetFramework>"
						+ "<OutputType>Library</OutputType></PropertyGroup></Project>"
				);
			}
			catch
			{
				// A constructor that throws never reaches Dispose, so the scratch folder is removed here.
				_workspace.Dispose();
				throw;
			}
		}

		public string ExecutablePath { get; }
		public string WorkspaceRoot => _workspace.Path;

		/// <summary>Writes <paramref name="source"/> into the scratch project and returns the file's path.</summary>
		public string WriteSource(string source) => WriteFile("Probe.cs", source);

		/// <summary>
		/// Writes <paramref name="content"/> into a file of the scratch workspace and returns the file's path.
		/// </summary>
		public string WriteFile(string name, string content)
		{
			string filePath = _workspace.GetFilePath(name);

			File.WriteAllText(filePath, content);
			return filePath;
		}

		public void Dispose() => _workspace.Dispose();

		/// <summary>
		/// Returns the target framework of the SDK that <c>dotnet</c> selects for <paramref name="workingDirectory"/>.
		/// </summary>
		/// <remarks>
		/// The server's build host uses the same SDK, and its targeting pack is the one that restores
		/// without a network.
		/// </remarks>
		private static string FindSdkTargetFramework(string workingDirectory)
		{
			var startInfo = new ProcessStartInfo("dotnet", "--version")
			{
				WorkingDirectory = workingDirectory,
				RedirectStandardOutput = true,
				UseShellExecute = false,
				CreateNoWindow = true,
			};

			try
			{
				using Process process =
					Process.Start(startInfo)
					?? throw new AssertInconclusiveException("The dotnet command could not be started to find the SDK version.");

				string version = process.StandardOutput.ReadToEnd().Trim();

				process.WaitForExit();

				int firstDot = version.IndexOf('.', StringComparison.Ordinal);

				if (process.ExitCode != 0 || firstDot <= 0 || !int.TryParse(version.AsSpan(0, firstDot), out int major))
					throw new AssertInconclusiveException($"The dotnet command did not report an SDK version: '{version}'.");

				return $"net{major}.0";
			}
			catch (Win32Exception exception)
			{
				throw new AssertInconclusiveException("The dotnet command could not be started to find the SDK version: " + exception.Message);
			}
		}
	}
}
