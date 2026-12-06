using System.IO;
using System.Text.Json;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;
#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the editor commands of the window through its command runner, as an agent reaches them: what they read
/// of the open tabs, how they move the editors, and which paths they refuse.
/// </summary>
[STATestClass]
public sealed class SampleEditorCommandTests
{
	private static async Task<CommandRunResult> RunAsync(SampleWorkbench workbench, string id, string? arguments = null)
	{
		string text = arguments is null ? id : $"{id} {arguments}";

		Assert.IsTrue(CommandRunRequest.TryParse(text, out CommandRunRequest? request, out string? error), error);

		return await workbench.Commands.Runner.RunAsync(request);
	}

	private static JsonElement Answer(CommandRunResult result)
	{
		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
		return result.Value ?? throw new AssertFailedException("The command answered nothing.");
	}

	private static string Json(object arguments) => JsonSerializer.Serialize(arguments);

	[TestMethod]
	public async Task GetContext_OfTheActiveDocument_AnswersItsSelectionTheOpenTabsAndTheirUnsavedState()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta gamma\n";
				workbench.Tabs.ActivePane = pane;

				pane.Editor.Select(6, 4);

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getContext"));
				JsonElement active = answer.GetProperty("active");

				Assert.AreEqual(pane.FilePath, active.GetProperty("path").GetString());
				Assert.AreEqual("lua", active.GetProperty("languageId").GetString());
				Assert.AreEqual("beta", active.GetProperty("selectedText").GetString());
				Assert.AreEqual(1, active.GetProperty("selection").GetProperty("start").GetProperty("line").GetInt32());
				Assert.IsTrue(active.GetProperty("isDirty").GetBoolean());

				JsonElement open = answer.GetProperty("openDocuments");

				Assert.IsGreaterThan(0, open.GetArrayLength());

				JsonElement entry = open.EnumerateArray().Single(document => document.GetProperty("path").GetString() == pane.FilePath);

				Assert.IsTrue(entry.GetProperty("isActive").GetBoolean());
				Assert.IsTrue(entry.GetProperty("isDirty").GetBoolean());
			}
		);
	}

	[TestMethod]
	public async Task GetContext_NamesTheVersionOfTheStoreThatAnEditAnswersAndTheDiagnosticsCompareWith()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local a = 1\n";
				workbench.Tabs.ActivePane = pane;

				JsonElement before = Answer(await RunAsync(workbench, "editor.getContext")).GetProperty("active");
				long readVersion = Answer(await RunAsync(workbench, "document.read")).GetProperty("version").GetInt64();

				Assert.AreEqual(readVersion, before.GetProperty("version").GetInt64(), "the context and document.read number the text alike");

				JsonElement edited = Answer(await RunAsync(workbench, "edit.replaceText", Json(new { oldText = "a = 1", newText = "a = 2" })));
				long editVersion = edited.GetProperty("version").GetInt64();

				JsonElement after = Answer(await RunAsync(workbench, "editor.getContext")).GetProperty("active");

				Assert.IsGreaterThan(readVersion, editVersion);

				Assert.AreEqual(
					editVersion,
					after.GetProperty("version").GetInt64(),
					"the version of the edit is the one the context reports after it"
				);
			}
		);
	}

	[TestMethod]
	public async Task GetContext_AnOpenDocumentOutsideTheOpenFolder_IsLeftOutByTheCommandsAndNotByASecondRule()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string outside = Path.Combine(Path.GetDirectoryName(workbench.Files.RootFolderPath)!, "outside.lua");

				await File.WriteAllTextAsync(outside, "return 1\n");

				SamplePane pane = await workbench.Tabs.OpenAsync(outside);

				workbench.Tabs.ActivePane = pane;

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getContext"));

				Assert.AreEqual(JsonValueKind.Null, answer.GetProperty("active").ValueKind);

				Assert.IsFalse(
					answer.GetProperty("openDocuments").EnumerateArray().Any(document => document.GetProperty("path").GetString() == outside)
				);
			}
		);
	}

	[TestMethod]
	public async Task GoTo_AndSelect_MoveTheEditorOfTheNamedDocument()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta gamma\n";
				workbench.Tabs.ActivePane = pane;

				Answer(
					await RunAsync(
						workbench,
						"editor.goTo",

						Json(
							new
							{
								line = 1,
								character = 2,
								path = pane.FilePath,
							}
						)
					)
				);

				Assert.AreEqual(8, pane.Editor.CaretOffset);
				Assert.AreEqual(0, pane.Editor.SelectionLength);

				Answer(
					await RunAsync(
						workbench,
						"editor.select",

						Json(
							new
							{
								startLine = 1,
								startCharacter = 5,
								endLine = 1,
								endCharacter = 10,
								path = pane.FilePath,
							}
						)
					)
				);

				Assert.AreEqual("gamma", pane.Editor.SelectedText);

				Answer(await RunAsync(workbench, "editor.revealLine", Json(new { line = 0 })));

				Assert.AreEqual("gamma", pane.Editor.SelectedText);
			}
		);
	}

	[TestMethod]
	public async Task GoTo_APositionOutsideTheDocument_IsRefusedAndMovesNothing()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta\n";
				workbench.Tabs.ActivePane = pane;
				pane.Editor.CaretOffset = 2;

				CommandRunResult result = await RunAsync(workbench, "editor.goTo", Json(new { line = 9 }));

				Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
				Assert.Contains("lines 0 to 2", result.Message!);
				Assert.AreEqual(2, pane.Editor.CaretOffset);
			}
		);
	}

	[TestMethod]
	public async Task OpenDocument_OfAFileThatIsNotOpen_ShowsItInATabAndMakesItActive()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string path = Path.Combine(workbench.Files.RootFolderPath, "other.txt");

				await File.WriteAllTextAsync(path, "one\ntwo\n");

				JsonElement answer = Answer(await RunAsync(workbench, "editor.openDocument", Json(new { path })));

				Assert.AreEqual(path, answer.GetProperty("path").GetString());
				Assert.AreEqual(path, workbench.Tabs.ActivePane!.FilePath);
				Assert.AreEqual("one\ntwo\n", workbench.Tabs.ActivePane.Editor.Text);
			}
		);
	}

	[TestMethod]
	public async Task OpenDocument_OutsideTheOpenFolderOrOfAMissingFile_IsRefused()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string outside = Path.Combine(Path.GetDirectoryName(workbench.Files.RootFolderPath)!, "outside.txt");

				CommandRunResult outsideResult = await RunAsync(workbench, "editor.openDocument", Json(new { path = outside }));

				Assert.AreEqual(CommandRunOutcome.InvalidArguments, outsideResult.Outcome);
				Assert.Contains("outside the workspace folders", outsideResult.Message!);

				CommandRunResult missing = await RunAsync(
					workbench,
					"editor.openDocument",
					Json(new { path = Path.Combine(workbench.Files.RootFolderPath, "missing.txt") })
				);

				Assert.AreEqual(CommandRunOutcome.Unavailable, missing.Outcome);
			}
		);
	}

	[TestMethod]
	public async Task OpenDocument_ADriveRelativeTextOrAForeignScheme_ShowsNoTabAndReadsNoFile()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				int tabs = workbench.Tabs.Panes.Count;
				string[] paths = ["c:../../../../../../../../../../Windows/win.ini", "c:foo.txt", "https://example.com/a.txt", "git:/repo/a.txt"];

				foreach (string path in paths)
				{
					CommandRunResult opened = await RunAsync(workbench, "editor.openDocument", Json(new { path }));
					CommandRunResult read = await RunAsync(workbench, "editor.getDiagnostics", Json(new { path }));

					Assert.AreNotEqual(CommandRunOutcome.Completed, opened.Outcome, path);
					Assert.AreNotEqual(CommandRunOutcome.Completed, read.Outcome, path);
				}

				Assert.AreEqual(tabs, workbench.Tabs.Panes.Count);
			}
		);
	}

	[TestMethod]
	[DataRow("git:/repo/a.txt")]
	[DataRow("https://example.com/a.txt")]
	[DataRow("c:..\\a.txt")]
	public void DocumentIdOf_AUriThatIsNeitherAFileNorUntitled_NamesNoDocument(string text)
	{
		Assert.IsFalse(
			DocumentUri.TryParse(text, FileUriAuthorityPolicy.LocalOnly, out DocumentUri? uri) && SampleDocuments.DocumentIdOf(uri) is not null
		);
	}

	[TestMethod]
	public void DocumentIdOf_AFileAndAnUntitledDocument_NameTheirStoreIdentity()
	{
		var file = DocumentUri.FromLocalPath(Path.Combine(Path.GetTempPath(), "a.txt"));
		var untitled = DocumentUri.Untitled("Untitled-1");

		Assert.AreEqual(file.LocalPath, SampleDocuments.DocumentIdOf(file));
		Assert.AreEqual("untitled:Untitled-1", SampleDocuments.DocumentIdOf(untitled));
	}

	[TestMethod]
	public async Task RunCommand_RunsAnActionCommandOfTheWindowAndRefusesTheOnesAnAgentMustNotReach()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local a = 1   \nprint(a)  \n";
				workbench.Tabs.ActivePane = pane;

				Answer(await RunAsync(workbench, "editor.runCommand", Json(new { id = SampleCommandIds.TrimWhitespace })));

				Assert.AreEqual("local a = 1\nprint(a)\n", pane.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal));

				foreach (string id in new[] { SampleCommandIds.Run, "editor.goTo", "no.such.command" })
				{
					CommandRunResult refused = await RunAsync(workbench, "editor.runCommand", Json(new { id }));
					Assert.AreEqual(CommandRunOutcome.InvalidArguments, refused.Outcome, id);
				}
			}
		);
	}

	[TestMethod]
	public async Task RunCommand_AnActionThatDestroysTheWorkOfThePerson_IsRefusedAndLeavesTheTabAndItsText()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local unsaved = 1\nprint(unsaved)\n";
				workbench.Tabs.ActivePane = pane;

				string[] guarded =
				[
					SampleCommandIds.Revert,
					SampleCommandIds.CloseTab,
					SampleCommandIds.Save,
					SampleCommandIds.SaveAll,
					SampleCommandIds.DeleteLines,
					SampleCommandIds.ReplaceAll,
					SampleCommandIds.ReplaceInFiles,
					SampleCommandIds.AcceptOutsideChanges,
					SampleCommandIds.RejectOutsideChanges,
					SampleCommandIds.UndoDocument,
				];

				foreach (string id in guarded)
				{
					CommandRunResult refused = await RunAsync(workbench, "editor.runCommand", Json(new { id }));

					Assert.AreEqual(CommandRunOutcome.InvalidArguments, refused.Outcome, id);
					Assert.Contains($"The editor command '{id}' does not exist or may not be run", refused.Message!);
				}

				Assert.AreEqual("local unsaved = 1\nprint(unsaved)\n", pane.Editor.Text.Replace("\r\n", "\n", StringComparison.Ordinal));
				Assert.IsTrue(pane.View.IsDirty);
				Assert.Contains(pane, workbench.Tabs.Panes);
			}
		);
	}

	[TestMethod]
	public async Task RunCommand_EveryIdOfTheFixedList_IsAnActionTheBridgeExposesAndNoEditorCommand()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				Assert.IsNotEmpty(SampleEditorContext.RunnableByAgents);

				foreach (string id in SampleEditorContext.RunnableByAgents)
				{
					Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(id, out CommandDescriptor? descriptor), id);
					Assert.AreEqual(CommandKind.Action, descriptor.Kind, id);
					Assert.IsFalse(descriptor.IsPreset, id);
					Assert.IsTrue(SampleAgentBridge.IsExposedToAgents(descriptor), id);
					Assert.IsFalse(id.StartsWith("editor.", StringComparison.Ordinal), id);
				}

				return Task.CompletedTask;
			}
		);
	}

	private static async Task WaitForTrailingWhitespaceAsync(SamplePane pane)
	{
		await SampleTestHost.WaitUntilAsync(
			() => pane.Session.Language.Diagnostics?.Current.Any(diagnostic => diagnostic.Code == "trailing-whitespace") == true,
			"The diagnostics did not arrive."
		);
	}

	// Reads the version the diagnostics of the active document name until the condition holds, letting the UI thread run in between.
	private static async Task<long?> WaitForDiagnosticsVersionAsync(SampleWorkbench workbench, Func<long?, bool> condition, string because)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(10);

		while (true)
		{
			JsonElement version = Answer(await RunAsync(workbench, "editor.getDiagnostics")).GetProperty("version");
			long? value = version.ValueKind == JsonValueKind.Number ? version.GetInt64() : null;

			if (condition(value))
				return value;

			Assert.IsLessThan(deadline, DateTime.UtcNow, because);
			await Task.Delay(25);
		}
	}

	[TestMethod]
	public async Task GetDiagnostics_OfADocumentWithProblems_AnswersEachWithItsRangeSeverityCodeAndSource()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "-- TODO: fix this   \nprint(1)";
				workbench.Tabs.ActivePane = pane;

				await WaitForTrailingWhitespaceAsync(pane);

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getDiagnostics"));

				Assert.AreEqual(pane.FilePath, answer.GetProperty("path").GetString());
				Assert.IsTrue(answer.GetProperty("isOpen").GetBoolean());
				Assert.IsFalse(answer.GetProperty("truncated").GetBoolean());

				JsonElement[] diagnostics = [.. answer.GetProperty("diagnostics").EnumerateArray()];

				Assert.AreEqual(diagnostics.Length, answer.GetProperty("total").GetInt32());
				Assert.AreEqual("marker", diagnostics.First().GetProperty("code").GetString());

				JsonElement whitespace = diagnostics.Single(diagnostic => diagnostic.GetProperty("code").GetString() == "trailing-whitespace");
				JsonElement range = whitespace.GetProperty("range");

				Assert.AreEqual("information", whitespace.GetProperty("severity").GetString(), ignoreCase: true);
				Assert.AreEqual("sample", whitespace.GetProperty("source").GetString());
				Assert.AreEqual("Trailing whitespace", whitespace.GetProperty("message").GetString());
				Assert.AreEqual(0, range.GetProperty("start").GetProperty("line").GetInt32());
				Assert.AreEqual(17, range.GetProperty("start").GetProperty("character").GetInt32());
				Assert.AreEqual(20, range.GetProperty("end").GetProperty("character").GetInt32());
			}
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_AfterTheTextMoved_ReportsWhereEachDiagnosticIsNow()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "x  \n";
				workbench.Tabs.ActivePane = pane;

				await WaitForTrailingWhitespaceAsync(pane);

				pane.Editor.Document.Insert(0, "-- note\n");

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getDiagnostics"));

				JsonElement whitespace = answer
					.GetProperty("diagnostics")
					.EnumerateArray()
					.Single(diagnostic => diagnostic.GetProperty("code").GetString() == "trailing-whitespace");

				// The producer saw the whitespace at character 1 of line 0, and the inserted line moved it to line 1.
				Assert.AreEqual(1, whitespace.GetProperty("range").GetProperty("start").GetProperty("line").GetInt32());
				Assert.AreEqual(1, whitespace.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
			}
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_TheCountIsBounded_AndTheAnswerSaysHowManyThereAre()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "-- TODO: fix this   \nprint(1)";
				workbench.Tabs.ActivePane = pane;

				await WaitForTrailingWhitespaceAsync(pane);

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getDiagnostics", Json(new { maxCount = 1 })));

				Assert.AreEqual(1, answer.GetProperty("diagnostics").GetArrayLength());
				Assert.IsGreaterThanOrEqualTo(2, answer.GetProperty("total").GetInt32());
				Assert.IsTrue(answer.GetProperty("truncated").GetBoolean());

				CommandRunResult negative = await RunAsync(workbench, "editor.getDiagnostics", Json(new { maxCount = -1 }));

				Assert.AreEqual(CommandRunOutcome.InvalidArguments, negative.Outcome);
				Assert.AreEqual("maxCount must not be negative.", negative.Message);
			}
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_AfterAnEdit_NamesAnOlderVersionUntilTheAnalysisOfTheEditFinishes()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "x  \n";
				workbench.Tabs.ActivePane = pane;

				await WaitForTrailingWhitespaceAsync(pane);

				long first = Answer(await RunAsync(workbench, SampleCommandIds.ReadDocument)).GetProperty("version").GetInt64();

				await WaitForDiagnosticsVersionAsync(workbench, version => version >= first, "The diagnostics carry no version of the text.");

				long edited = Answer(await RunAsync(workbench, SampleCommandIds.ReplaceText, Json(new { oldText = "x", newText = "y" })))
					.GetProperty("version")
					.GetInt64();

				Assert.IsGreaterThan(first, edited);

				// The controller pulls 300 milliseconds after the edit, so the answer right after it still describes the text before.
				long? stale = await WaitForDiagnosticsVersionAsync(workbench, _ => true, "The diagnostics did not answer.");

				Assert.IsLessThan(edited, stale!.Value);

				await WaitForDiagnosticsVersionAsync(workbench, version => version == edited, "The diagnostics did not catch up with the edit.");
			}
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_OfASetAServerComputedBeforeAnEdit_NamesTheTextBeforeTheEditEvenWhenItArrivesAfterTheEdit()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "x  \n";
				workbench.Tabs.ActivePane = pane;

				var source = new FakeDiagnosticsSource();

				pane.Session.ReplaceLanguage(SampleLanguageFeatures.None with { DiagnosticsSource = source });

				long before = Answer(await RunAsync(workbench, SampleCommandIds.ReadDocument)).GetProperty("version").GetInt64();

				long edited = Answer(await RunAsync(workbench, SampleCommandIds.ReplaceText, Json(new { oldText = "x", newText = "y" })))
					.GetProperty("version")
					.GetInt64();

				Assert.IsGreaterThan(before, edited);

				DocumentUri uri = SampleDocuments.UriOf(pane.FilePath);
				var warning = new Diagnostic(DiagnosticSeverity.Warning, "Trailing whitespace.", new TextRange(1, 2));

				// The server analyzed the text before the edit, and its set arrives after the host applied the edit but before the provider mirrored it,
				// so the number of the store at the delivery would call the set the answer to the edit.
				source.Raise(uri, [warning], version: before);

				long? stamped = await WaitForDiagnosticsVersionAsync(workbench, version => version is not null, "The pushed set did not arrive.");

				Assert.AreEqual(before, stamped);

				// The set for the text of the edit names the version of the edit.
				source.Raise(uri, [warning], version: edited);

				await WaitForDiagnosticsVersionAsync(workbench, version => version == edited, "The set for the edit did not arrive.");
			}
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_OfASetAServerStatesNoVersionFor_NamesTheStoreVersionAtTheDelivery()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "x  \n";
				workbench.Tabs.ActivePane = pane;

				var source = new FakeDiagnosticsSource();

				pane.Session.ReplaceLanguage(SampleLanguageFeatures.None with { DiagnosticsSource = source });

				source.Raise(
					SampleDocuments.UriOf(pane.FilePath),
					[new Diagnostic(DiagnosticSeverity.Warning, "Trailing whitespace.", new TextRange(1, 2))]
				);

				long read = Answer(await RunAsync(workbench, SampleCommandIds.ReadDocument)).GetProperty("version").GetInt64();

				await WaitForDiagnosticsVersionAsync(
					workbench,
					version => version == read,
					"A set without a version was not stamped with the store version."
				);
			}
		);
	}

	[TestMethod]
	public async Task GetDiagnostics_OfAFileThatIsNotOpen_AnswersEmptyAndNotOpen_AndAMissingFileIsUnavailable()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string path = Path.Combine(workbench.Files.RootFolderPath, "closed.txt");

				await File.WriteAllTextAsync(path, "one  \ntwo\n");

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getDiagnostics", Json(new { path })));

				Assert.AreEqual(path, answer.GetProperty("path").GetString());
				Assert.IsFalse(answer.GetProperty("isOpen").GetBoolean());
				Assert.AreEqual(JsonValueKind.Null, answer.GetProperty("version").ValueKind);
				Assert.AreEqual(0, answer.GetProperty("total").GetInt32());
				Assert.IsNull(workbench.Tabs.Panes.Find(path), "Reading the diagnostics of a file opens no tab.");

				CommandRunResult missing = await RunAsync(
					workbench,
					"editor.getDiagnostics",
					Json(new { path = Path.Combine(workbench.Files.RootFolderPath, "missing.txt") })
				);

				Assert.AreEqual(CommandRunOutcome.Unavailable, missing.Outcome);
			}
		);
	}

	[TestMethod]
	public async Task GetWorkspaceDiagnostics_ListsTheOpenDocumentsThatHaveProblems()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "x  \n";
				workbench.Tabs.ActivePane = pane;

				await WaitForTrailingWhitespaceAsync(pane);

				JsonElement answer = Answer(await RunAsync(workbench, "editor.getWorkspaceDiagnostics"));

				JsonElement file = answer
					.GetProperty("files")
					.EnumerateArray()
					.Single(entry => entry.GetProperty("path").GetString() == pane.FilePath);

				Assert.IsGreaterThanOrEqualTo(1, answer.GetProperty("totalFiles").GetInt32());
				Assert.IsTrue(file.GetProperty("isOpen").GetBoolean());

				Assert.IsTrue(
					file.GetProperty("diagnostics")
						.EnumerateArray()
						.Any(diagnostic => diagnostic.GetProperty("code").GetString() == "trailing-whitespace")
				);
			}
		);
	}

	[TestMethod]
	public async Task GetDocumentSymbols_OfAnOpenLuaDocument_ListsItsFunctionsWithTheirPositions()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local a = 1\nfunction greet()\n  return a\nend\n";
				workbench.Tabs.ActivePane = pane;

				JsonElement answer = Answer(
					await RunAsync(workbench, "editor.getDocumentSymbols", Json(new { path = pane.FilePath, filter = "gre" }))
				);

				JsonElement greet = answer
					.GetProperty("symbols")
					.EnumerateArray()
					.Single(symbol => symbol.GetProperty("name").GetString() == "greet");

				Assert.AreEqual(pane.FilePath, answer.GetProperty("path").GetString());
				Assert.AreEqual("function", greet.GetProperty("kind").GetString(), ignoreCase: true);
				Assert.AreEqual(1, greet.GetProperty("selectionRange").GetProperty("start").GetProperty("line").GetInt32());
			}
		);
	}

	[TestMethod]
	public async Task GetDocumentSymbols_OfAFileThatIsNotOpen_IsUnavailableUntilItIsOpened()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string path = Path.Combine(workbench.Files.RootFolderPath, "closed.lua");

				await File.WriteAllTextAsync(path, "function late() end\n");

				CommandRunResult result = await RunAsync(workbench, "editor.getDocumentSymbols", Json(new { path }));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.Contains("No provider", result.Message!);
			}
		);
	}

	[TestMethod]
	public async Task SearchWorkspaceSymbols_WithNoLanguageServerRunning_IsUnavailableWithAReason()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				CommandRunResult result = await RunAsync(workbench, "editor.searchWorkspaceSymbols", Json(new { query = "greet" }));

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.Contains("language server", result.Message!);
			}
		);
	}

	[TestMethod]
	public async Task TheDiagnosticsSymbolsAndProposeCommands_AreOffered_WithTheirKinds()
	{
		using var directory = new TemporaryFolder("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				string[] queries =
				[
					"editor.getDiagnostics",
					"editor.getWorkspaceDiagnostics",
					"editor.getDocumentSymbols",
					"editor.searchWorkspaceSymbols",
				];

				foreach (string id in queries)
				{
					Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(id, out CommandDescriptor? command), id);
					Assert.AreEqual(CommandKind.Query, command.Kind, id);
					Assert.Contains("read-only", command.Description!, id);
				}

				Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor("editor.proposeChange", out CommandDescriptor? propose));
				Assert.AreEqual(CommandKind.Action, propose.Kind);

				return Task.CompletedTask;
			}
		);
	}
}
