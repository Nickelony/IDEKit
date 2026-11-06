using System.IO;
using System.Text.Json;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.QuickPick;
#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the query commands that read a document, its selection and its diagnostics. Each test reads the answer as the JSON
/// a client receives, through <see cref="CommandRunner.RunAsync"/>, and never as the C# record.
/// </summary>
[STATestClass]
public sealed class SampleQueryCommandTests
{
	private static async Task<CommandRunResult> ReadAsync(SampleWorkbench workbench, string id, string? arguments = null)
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

	private static string JsonText(string text) => JsonSerializer.Serialize(text);

	[TestMethod]
	public async Task ReadDocument_OfTheActiveDocument_AnswersItsPathLanguageVersionStateAndText()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "local a = 1\nprint(a)\n";
				workbench.Tabs.ActivePane = pane;

				JsonElement before = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDocument));

				Assert.AreEqual(pane.FilePath, before.GetProperty("path").GetString());
				Assert.AreEqual("sample.lua", before.GetProperty("title").GetString());
				Assert.AreEqual("lua", before.GetProperty("language").GetString());
				Assert.AreEqual("local a = 1\nprint(a)\n", before.GetProperty("text").GetString());
				Assert.AreEqual(3, before.GetProperty("lineCount").GetInt32());
				Assert.AreEqual(21, before.GetProperty("textLength").GetInt32());
				Assert.IsFalse(before.GetProperty("textTruncated").GetBoolean());
				Assert.IsTrue(before.GetProperty("isDirty").GetBoolean());

				pane.Editor.Text += "print(2)";

				JsonElement after = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDocument));

				Assert.EndsWith("print(2)", after.GetProperty("text").GetString()!);
				Assert.IsGreaterThan(before.GetProperty("version").GetInt64(), after.GetProperty("version").GetInt64());
			}
		);
	}

	[TestMethod]
	public async Task ReadDocument_OfASavedDocument_IsNotDirty()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				JsonElement answer = Answer(
					await ReadAsync(workbench, SampleCommandIds.ReadDocument, $$"""{"path":{{JsonText(workbench.SettingsPane().FilePath)}}}""")
				);

				Assert.IsFalse(answer.GetProperty("isDirty").GetBoolean());
				Assert.AreEqual("json", answer.GetProperty("language").GetString());
				Assert.AreEqual("settings.json", answer.GetProperty("title").GetString());
			}
		);
	}

	[TestMethod]
	public async Task ReadDocument_NamingAnotherDocument_ReadsThatOneAndNotTheActiveOne()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.Tabs.ActivePane = workbench.SettingsPane();

				JsonElement answer = Answer(
					await ReadAsync(workbench, SampleCommandIds.ReadDocument, $$"""{"path":{{JsonText(workbench.LuaPane().FilePath)}}}""")
				);

				Assert.AreEqual(workbench.LuaPane().FilePath, answer.GetProperty("path").GetString());
				Assert.AreEqual(workbench.LuaPane().Editor.Text, answer.GetProperty("text").GetString());
			}
		);
	}

	[TestMethod]
	public async Task ReadDocument_OfADocumentThatIsNotOpen_IsUnavailableAndSaysHowToOpenIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				string closed = Path.Combine(workbench.Files.Root, "lib", "util.lua");
				CommandRunResult result = await ReadAsync(workbench, SampleCommandIds.ReadDocument, $$"""{"path":{{JsonText(closed)}}}""");

				Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
				Assert.Contains("is not open", result.Message!);
				Assert.Contains(SampleCommandIds.OpenFile, result.Message!);
			}
		);
	}

	[TestMethod]
	public async Task ReadDocument_ALongText_IsCutToTheRequestedLengthAndSaysSo()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.LuaPane().Editor.Text = "0123456789abcdef";
				workbench.Tabs.ActivePane = workbench.LuaPane();

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDocument, """{"maxTextLength":10}"""));

				Assert.AreEqual("0123456789", answer.GetProperty("text").GetString());
				Assert.IsTrue(answer.GetProperty("textTruncated").GetBoolean());
				Assert.AreEqual(16, answer.GetProperty("textLength").GetInt32());

				JsonElement none = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDocument, """{"maxTextLength":0}"""));

				Assert.AreEqual(string.Empty, none.GetProperty("text").GetString());
				Assert.IsTrue(none.GetProperty("textTruncated").GetBoolean());
			}
		);
	}

	[TestMethod]
	public async Task ReadDocument_TheCutKeepsASurrogatePairWhole()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.LuaPane().Editor.Text = "ab\U0001F600cd";
				workbench.Tabs.ActivePane = workbench.LuaPane();

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDocument, """{"maxTextLength":3}"""));

				Assert.AreEqual("ab", answer.GetProperty("text").GetString());
			}
		);
	}

	[TestMethod]
	public async Task ReadSelection_OfASelectedWord_AnswersOffsetsPositionsAndText()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta gamma\n";
				workbench.Tabs.ActivePane = pane;

				pane.Editor.Select(6, 4);

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadSelection));

				Assert.AreEqual(pane.FilePath, answer.GetProperty("path").GetString());
				Assert.AreEqual(6, answer.GetProperty("offset").GetInt32());
				Assert.AreEqual(4, answer.GetProperty("length").GetInt32());
				Assert.AreEqual("beta", answer.GetProperty("text").GetString());
				Assert.AreEqual(1, answer.GetProperty("start").GetProperty("lineIndex").GetInt32());
				Assert.AreEqual(0, answer.GetProperty("start").GetProperty("character").GetInt32());
				Assert.AreEqual(1, answer.GetProperty("end").GetProperty("lineIndex").GetInt32());
				Assert.AreEqual(4, answer.GetProperty("end").GetProperty("character").GetInt32());
				Assert.IsFalse(answer.GetProperty("textTruncated").GetBoolean());
			}
		);
	}

	[TestMethod]
	public async Task ReadSelection_OfJustACaret_IsEmptyAtTheCaret()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta gamma\n";
				workbench.Tabs.ActivePane = pane;

				pane.Editor.Select(0, 0);
				pane.Editor.CaretOffset = 8;

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadSelection));

				Assert.AreEqual(8, answer.GetProperty("offset").GetInt32());
				Assert.AreEqual(8, answer.GetProperty("caretOffset").GetInt32());
				Assert.AreEqual(0, answer.GetProperty("length").GetInt32());
				Assert.AreEqual(string.Empty, answer.GetProperty("text").GetString());
				Assert.AreEqual(1, answer.GetProperty("start").GetProperty("lineIndex").GetInt32());
				Assert.AreEqual(2, answer.GetProperty("start").GetProperty("character").GetInt32());
			}
		);
	}

	[TestMethod]
	public async Task ReadSelection_ALongSelection_IsCutAndSaysSo()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "alpha\nbeta gamma\n";
				workbench.Tabs.ActivePane = pane;

				pane.Editor.Select(6, 10);

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadSelection, """{"maxTextLength":4}"""));

				Assert.AreEqual("beta", answer.GetProperty("text").GetString());
				Assert.AreEqual(10, answer.GetProperty("length").GetInt32());
				Assert.IsTrue(answer.GetProperty("textTruncated").GetBoolean());
			}
		);
	}

	[TestMethod]
	public async Task ReadDiagnostics_OfADocumentWithProblems_AnswersEachWithItsRangeSeverityCodeAndSource()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "-- TODO: fix this   \nprint(1)";
				workbench.Tabs.ActivePane = pane;

				await SampleTestHost.WaitUntilAsync(
					() => pane.Session.Language.Diagnostics?.Current.Any(diagnostic => diagnostic.Code == "trailing-whitespace") == true,
					"The diagnostics did not arrive."
				);

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDiagnostics));

				Assert.AreEqual(pane.FilePath, answer.GetProperty("path").GetString());
				Assert.IsFalse(answer.GetProperty("truncated").GetBoolean());

				JsonElement[] diagnostics = [.. answer.GetProperty("diagnostics").EnumerateArray()];

				Assert.AreEqual(diagnostics.Length, answer.GetProperty("total").GetInt32());
				Assert.AreEqual("marker", diagnostics.First().GetProperty("code").GetString());

				JsonElement whitespace = diagnostics.Single(diagnostic => diagnostic.GetProperty("code").GetString() == "trailing-whitespace");

				Assert.AreEqual("information", whitespace.GetProperty("severity").GetString());
				Assert.AreEqual("sample", whitespace.GetProperty("source").GetString());
				Assert.AreEqual("Trailing whitespace", whitespace.GetProperty("message").GetString());
				Assert.AreEqual(17, whitespace.GetProperty("offset").GetInt32());
				Assert.AreEqual(3, whitespace.GetProperty("length").GetInt32());
				Assert.AreEqual(0, whitespace.GetProperty("start").GetProperty("lineIndex").GetInt32());
				Assert.AreEqual(17, whitespace.GetProperty("start").GetProperty("character").GetInt32());
				Assert.AreEqual(20, whitespace.GetProperty("end").GetProperty("character").GetInt32());
			}
		);
	}

	[TestMethod]
	public async Task ReadDiagnostics_AfterTheTextMoved_ReportsWhereEachDiagnosticIsNow()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "x  \n";
				workbench.Tabs.ActivePane = pane;

				await SampleTestHost.WaitUntilAsync(
					() => pane.Session.Language.Diagnostics?.Current.Any(diagnostic => diagnostic.Code == "trailing-whitespace") == true,
					"The diagnostics did not arrive."
				);

				pane.Editor.Document.Insert(0, "-- note\n");

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDiagnostics));

				JsonElement whitespace = answer
					.GetProperty("diagnostics")
					.EnumerateArray()
					.Single(diagnostic => diagnostic.GetProperty("code").GetString() == "trailing-whitespace");

				// The producer saw the whitespace at offset 1 of line 0, and the inserted line moved it to line 1.
				Assert.AreEqual(9, whitespace.GetProperty("offset").GetInt32());
				Assert.AreEqual(1, whitespace.GetProperty("start").GetProperty("lineIndex").GetInt32());
				Assert.AreEqual(1, whitespace.GetProperty("start").GetProperty("character").GetInt32());
			}
		);
	}

	[TestMethod]
	public async Task ReadDiagnostics_TheCountIsBounded_AndTheAnswerSaysHowManyThereAre()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SamplePane pane = workbench.LuaPane();

				pane.Editor.Text = "-- TODO: fix this   \nprint(1)";
				workbench.Tabs.ActivePane = pane;

				await SampleTestHost.WaitUntilAsync(
					() => pane.Session.Language.Diagnostics?.Current.Any(diagnostic => diagnostic.Code == "trailing-whitespace") == true,
					"The diagnostics did not arrive."
				);

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDiagnostics, """{"maxCount":1}"""));

				Assert.AreEqual(1, answer.GetProperty("diagnostics").GetArrayLength());
				Assert.IsGreaterThanOrEqualTo(2, answer.GetProperty("total").GetInt32());
				Assert.IsTrue(answer.GetProperty("truncated").GetBoolean());
			}
		);
	}

	[TestMethod]
	public async Task ReadDiagnostics_OfACleanDocument_IsAnEmptyList()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				workbench.LuaPane().Editor.Text = "print(1)";
				workbench.Tabs.ActivePane = workbench.LuaPane();

				await Task.Delay(300);

				JsonElement answer = Answer(await ReadAsync(workbench, SampleCommandIds.ReadDiagnostics));

				Assert.AreEqual(0, answer.GetProperty("total").GetInt32());
				Assert.AreEqual(0, answer.GetProperty("diagnostics").GetArrayLength());
			}
		);
	}

	[TestMethod]
	public async Task EveryQuery_WithNoDocumentOpen_IsUnavailableWithAReason()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				foreach (SamplePane pane in workbench.Tabs.Panes.ToArray())
					await workbench.Persister.CloseAsync(pane);

				foreach (string id in new[] { SampleCommandIds.ReadDocument, SampleCommandIds.ReadSelection, SampleCommandIds.ReadDiagnostics })
				{
					CommandRunResult result = await ReadAsync(workbench, id);

					Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome, id);
					Assert.AreEqual("Open a document first.", result.Message, id);
				}
			}
		);
	}

	[TestMethod]
	public async Task EveryQuery_ANegativeBound_IsInvalidArgumentsWithAReason()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				CommandRunResult document = await ReadAsync(workbench, SampleCommandIds.ReadDocument, """{"maxTextLength":-1}""");
				CommandRunResult diagnostics = await ReadAsync(workbench, SampleCommandIds.ReadDiagnostics, """{"maxCount":-1}""");

				Assert.AreEqual(CommandRunOutcome.InvalidArguments, document.Outcome);
				Assert.AreEqual("maxTextLength must not be negative.", document.Message);
				Assert.AreEqual(CommandRunOutcome.InvalidArguments, diagnostics.Outcome);
					Assert.AreEqual("maxCount must not be negative.", diagnostics.Message);
			}
		);
	}

	[TestMethod]
	public async Task TheQueries_AreQueryCommands_TheirDescriptionStatesTheCoordinates_AndThePaletteHidesThem()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			workbench =>
			{
				foreach (string id in new[] { SampleCommandIds.ReadDocument, SampleCommandIds.ReadSelection, SampleCommandIds.ReadDiagnostics })
				{
					Assert.IsTrue(workbench.Commands.Catalog.TryGetDescriptor(id, out CommandDescriptor? command), id);
					Assert.AreEqual(CommandKind.Query, command.Kind, id);
					Assert.IsTrue(command.RunsWithoutArguments, id);

					JsonElement schema = command.ParameterSchema;

					Assert.Contains("read-only", command.Description!);
					Assert.IsFalse(schema.TryGetProperty("required", out _), id);
					Assert.Contains("active document", schema.GetProperty("properties").GetProperty("path").GetProperty("description").GetString()!);
				}

				foreach (string id in new[] { SampleCommandIds.ReadSelection, SampleCommandIds.ReadDiagnostics })
				{
					string description = workbench.Commands.Catalog.TryGetDescriptor(id, out CommandDescriptor? command)
						? command.Description!
						: string.Empty;

					Assert.Contains("zero-based", description);
					Assert.Contains("UTF-16", description);
					Assert.Contains("exclusive", description);
				}

				workbench.Commands.QuickPick.OpenCommands();

				string[] keys =
				[
					.. workbench.Commands.QuickPick.Controller.State.Rows.Select(row => row.Item).OfType<QuickPickItem>().Select(item => item.Key),
				];

				Assert.DoesNotContain(SampleCommandIds.ReadDocument, keys);
				Assert.DoesNotContain(SampleCommandIds.ReadSelection, keys);
				Assert.DoesNotContain(SampleCommandIds.ReadDiagnostics, keys);

				return Task.CompletedTask;
			}
		);
	}
}
