using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Provider;
using Nickelony.Testing;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the hooks that show the messages, the progress and the edits of a language server in the sample.
/// </summary>
[TestClass]
public sealed class SampleLanguageServersTests
{
	private static readonly WorkspaceEdit s_edit = new([
		new TextDocumentEdit(
			TestDocumentUris.Of("a.cs"),
			[new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), "using System;\n")]
		),
	]);

	[TestMethod]
	public void DescribeProgress_FollowsAUnitOfWorkFromItsBeginToItsEnd()
	{
		var titles = new ConcurrentDictionary<string, string>();

		string[] lines =
		[
			SampleLanguageServers.DescribeProgress(
				"Roslyn",
				new WorkDoneProgress(Token: "load", Kind: WorkDoneProgressKind.Begin, Title: "Loading projects", Message: null, Percentage: 0),
				titles
			),

			SampleLanguageServers.DescribeProgress(
				"Roslyn",
				new WorkDoneProgress(Token: "load", Kind: WorkDoneProgressKind.Report, Title: null, Message: "App.csproj", Percentage: 40),
				titles
			),

			SampleLanguageServers.DescribeProgress(
				"Roslyn",
				new WorkDoneProgress(Token: "load", Kind: WorkDoneProgressKind.End, Title: null, Message: null, Percentage: null),
				titles
			),
		];

		Assert.AreSequenceEqual(
			["Roslyn: Loading projects (0%)", "Roslyn: Loading projects - App.csproj (40%)", "Roslyn: Loading projects finished"],
			lines
		);

		Assert.IsEmpty(titles);
	}

	[TestMethod]
	public void DescribeProgress_KeepsTheTitlesOfConcurrentUnitsOfWorkApart()
	{
		var titles = new ConcurrentDictionary<string, string>();

		SampleLanguageServers.DescribeProgress(
			"Lua",
			new WorkDoneProgress(Token: "a", Kind: WorkDoneProgressKind.Begin, Title: "Indexing", Message: null, Percentage: null),
			titles
		);

		SampleLanguageServers.DescribeProgress(
			"Lua",
			new WorkDoneProgress(Token: "b", Kind: WorkDoneProgressKind.Begin, Title: "Diagnosing", Message: null, Percentage: null),
			titles
		);

		Assert.AreEqual(
			"Lua: Indexing - 3/9",

			SampleLanguageServers.DescribeProgress(
				"Lua",
				new WorkDoneProgress(Token: "a", Kind: WorkDoneProgressKind.Report, Title: null, Message: "3/9", Percentage: null),
				titles
			)
		);

		Assert.AreEqual(
			"Lua: Diagnosing finished",

			SampleLanguageServers.DescribeProgress(
				"Lua",
				new WorkDoneProgress(Token: "b", Kind: WorkDoneProgressKind.End, Title: null, Message: null, Percentage: null),
				titles
			)
		);
	}

	[TestMethod]
	public void DescribeProgress_ForAnEndWithoutABegin_NamesTheWorkGenerically()
	{
		Assert.AreEqual(
			"Lua: Work finished",

			SampleLanguageServers.DescribeProgress(
				"Lua",
				new WorkDoneProgress(Token: "x", Kind: WorkDoneProgressKind.End, Title: null, Message: null, Percentage: null),
				new ConcurrentDictionary<string, string>()
			)
		);
	}

	[TestMethod]
	public void DescribeMessage_NamesAnErrorAsOne()
	{
		Assert.AreEqual(
			"Lua error: Out of memory",
			SampleLanguageServers.DescribeMessage("Lua", new WindowMessage(WindowMessageKind.Error, "Out of memory"))
		);

		Assert.AreEqual("Lua: Reloaded", SampleLanguageServers.DescribeMessage("Lua", new WindowMessage(WindowMessageKind.Information, "Reloaded")));
	}

	[TestMethod]
	public void DescribeTrace_NamesTheServer_AndPutsTheDetailsBelowTheMessage()
	{
		Assert.AreEqual(
			"Lua trace: Received request 'initialize'",
			SampleLanguageServers.DescribeTrace("Lua", new ServerTraceMessage("Received request 'initialize'"))
		);

		Assert.AreEqual(
			"Lua trace: Received request 'initialize'\n{\"processId\":1}",
			SampleLanguageServers.DescribeTrace("Lua", new ServerTraceMessage("Received request 'initialize'", Details: "{\"processId\":1}"))
		);
	}

	[TestMethod]
	public async Task CreateHooks_ShowTheMessagesAndTheProgressAndForwardTheEdits()
	{
		var lines = new List<string>();
		var traces = new List<string>();
		var edits = new List<WorkspaceEdit>();

		LanguageServerFeatureProviderHooks hooks = SampleLanguageServers.CreateHooks(
			serverName: "Roslyn",
			report: lines.Add,

			applyEditAsync: edit =>
			{
				edits.Add(edit);
				return Task.FromResult(true);
			},

			logTrace: traces.Add,
			showDocumentAsync: static _ => Task.FromResult(true)
		);

		hooks.LogTrace!(new ServerTraceMessage("Sent response"));
		Assert.AreSequenceEqual(["Roslyn trace: Sent response"], traces);

		using (var payload = System.Text.Json.JsonDocument.Parse("""{"event":"startup"}"""))
			hooks.TelemetryEvent!(payload.RootElement);

		Assert.AreEqual("""Roslyn telemetry: {"event":"startup"}""", traces[^1]);
		Assert.IsNotNull(hooks.ShowDocumentAsync);

		hooks.ShowMessage!(new WindowMessage(WindowMessageKind.Warning, "The project is restoring"));

		hooks.Progress!(
			new WorkDoneProgress(Token: "load", Kind: WorkDoneProgressKind.Begin, Title: "Loading projects", Message: null, Percentage: null)
		);

		Assert.IsTrue(await hooks.ApplyWorkspaceEditAsync!(s_edit, CancellationToken.None));

		Assert.AreSequenceEqual(["Roslyn: The project is restoring", "Roslyn: Loading projects"], lines);
		Assert.AreSame(s_edit, edits.Single());
		Assert.IsNull(hooks.ShowMessageRequestAsync);
	}

	[TestMethod]
	public void LuaServerArchive_DefaultExtractionFolderPath_SitsInTheApplicationDataFolderOfTheUser()
	{
		string applicationData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

		Assert.IsNotEmpty(applicationData);
		Assert.StartsWith(applicationData, LuaServerArchive.DefaultExtractionFolderPath, StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotStartWith(Path.GetTempPath(), LuaServerArchive.DefaultExtractionFolderPath, StringComparison.OrdinalIgnoreCase);
	}

	[TestMethod]
	public void LuaServerArchive_ExtractsOnce_AndReturnsTheExecutable()
	{
		using var directory = new TemporaryFolder("sample-");

		string archive = Path.Combine(directory.Path, "LuaLS.zip");
		string executableName = OperatingSystem.IsWindows() ? "lua-language-server.exe" : "lua-language-server";

		using (ZipArchive zip = ZipFile.Open(archive, ZipArchiveMode.Create))
		{
			using StreamWriter writer = new(zip.CreateEntry($"bin/{executableName}").Open());
			writer.Write("not a real server");
		}

		string extractionFolderPath = Path.Combine(directory.Path, "extracted");
		string executable = LuaServerArchive.Resolve(archive, extractionFolderPath);

		Assert.AreEqual(Path.Combine(extractionFolderPath, "bin", executableName), executable);

		// An unchanged archive is not extracted again, so a file the server wrote beside it survives.
		string marker = Path.Combine(extractionFolderPath, "marker.txt");
		File.WriteAllText(marker, "kept");
		LuaServerArchive.Resolve(archive, extractionFolderPath);
		Assert.IsTrue(File.Exists(marker));

		Assert.AreEqual("server.exe", LuaServerArchive.Resolve("server.exe", extractionFolderPath));
	}

	[TestMethod]
	public void LuaServerArchive_AfterTheFolderLosesAFolderOfFiles_RestoresThemAndKeepsTheFilesBesideThem()
	{
		using var directory = new TemporaryFolder("sample-");

		string archive = Path.Combine(directory.Path, "LuaLS.zip");
		WriteServerArchive(archive);

		string extractionFolderPath = Path.Combine(directory.Path, "extracted");
		LuaServerArchive.Resolve(archive, extractionFolderPath);

		string marker = Path.Combine(extractionFolderPath, "marker.txt");
		File.WriteAllText(marker, "kept");

		// A cleanup of the temporary directory removes files while the stamp stays.
		Directory.Delete(Path.Combine(extractionFolderPath, "script"), recursive: true);

		LuaServerArchive.Resolve(archive, extractionFolderPath);

		Assert.AreEqual(
			"return 'signature'",
			File.ReadAllText(Path.Combine(path1: extractionFolderPath, path2: "script", path3: "core", path4: "signature.lua"))
		);

		Assert.IsTrue(File.Exists(marker));
	}

	[TestMethod]
	public void LuaServerArchive_AfterAFileOfTheFolderChangesSize_RestoresItFromTheArchive()
	{
		using var directory = new TemporaryFolder("sample-");

		string archive = Path.Combine(directory.Path, "LuaLS.zip");
		WriteServerArchive(archive);

		string extractionFolderPath = Path.Combine(directory.Path, "extracted");
		LuaServerArchive.Resolve(archive, extractionFolderPath);

		string signature = Path.Combine(path1: extractionFolderPath, path2: "script", path3: "core", path4: "signature.lua");
		File.WriteAllText(signature, "cut");

		LuaServerArchive.Resolve(archive, extractionFolderPath);

		Assert.AreEqual("return 'signature'", File.ReadAllText(signature));
	}

	private static void WriteServerArchive(string archivePath)
	{
		string executableName = OperatingSystem.IsWindows() ? "lua-language-server.exe" : "lua-language-server";

		using ZipArchive zip = ZipFile.Open(archivePath, ZipArchiveMode.Create);

		foreach (
			(string name, string content) in new[]
			{
				($"bin/{executableName}", "not a real server"),
				("script/core/signature.lua", "return 'signature'"),
			}
		)
		{
			using StreamWriter writer = new(zip.CreateEntry(name).Open());
			writer.Write(content);
		}
	}
}
