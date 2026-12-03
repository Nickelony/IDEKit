using System.Text.Json;
using Nickelony.CodeKit.Editor.Context;
using Nickelony.Toolkit.Commands;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Editor.Commands.Tests;

/// <summary>
/// Covers the workspace folders on the real disk: the check compares where a path finally leads, so a link inside a folder
/// that leads out of it is refused, a folder that is itself a link holds its files, and a path whose links cannot be
/// followed is outside.
/// </summary>
[TestClass]
public sealed class EditorCommandLinkTests : IDisposable
{
	private readonly TemporaryFolder _folder = new("editor-link-");
	private readonly List<string> _links = [];

	public void Dispose()
	{
		for (int i = _links.Count - 1; i >= 0; i--)
			TestLinks.Remove(_links[i]);

		_folder.Dispose();
	}

	private string CreateFolder(params string[] segments)
	{
		string path = Path.Combine([_folder.Path, .. segments]);

		Directory.CreateDirectory(path);

		return path;
	}

	// A link to a folder is a symbolic link, or a junction on Windows where the session may not create one.
	private string CreateFolderLink(string link, string target)
	{
		if (!TestLinks.TryCreateFolderLink(link, target))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		_links.Add(link);

		return link;
	}

	private static async Task<CommandRunResult> OpenAsync(EditorCommandTestHost host, string path)
	{
		host.AddEditor(TestDocumentUris.Of(path), 3);

		return await host.RunAsync($"editor.openDocument {JsonSerializer.Serialize(new { path })}");
	}

	[TestMethod]
	public async Task OpenDocument_ThroughAFolderLinkInsideAWorkspaceFolderThatLeadsOutside_IsRefused()
	{
		string root = CreateFolder("root");
		string outside = CreateFolder("outside");
		string link = CreateFolderLink(Path.Combine(root, "linked"), outside);

		File.WriteAllText(Path.Combine(outside, "secret.lua"), "secret");

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [root] });

		foreach (string path in new[] { Path.Combine(link, "secret.lua"), Path.Combine(link, "not", "there.lua"), link })
		{
			CommandRunResult result = await OpenAsync(host, path);

			Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome, path);
			Assert.Contains("outside the workspace folders", result.Message!);
		}

		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task OpenDocument_ThroughAFolderLinkThatStaysInsideTheWorkspaceFolder_IsAccepted()
	{
		string root = CreateFolder("root");
		string real = CreateFolder("root", "real");
		string link = CreateFolderLink(Path.Combine(root, "alias"), real);

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [root] });

		CommandRunResult result = await OpenAsync(host, Path.Combine(link, "a.lua"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
	}

	[TestMethod]
	public async Task OpenDocument_OfAFileThatDoesNotExistYetInsideTheWorkspaceFolder_IsAccepted()
	{
		string root = CreateFolder("root");

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [root] });

		CommandRunResult result = await OpenAsync(host, Path.Combine(root, "new", "deeper", "later.lua"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome, result.Message);
	}

	[TestMethod]
	public async Task OpenDocument_WhenTheWorkspaceFolderIsItselfALink_AcceptsItsFilesByEitherName()
	{
		string real = CreateFolder("real");
		string elsewhere = CreateFolder("elsewhere");
		string root = CreateFolderLink(Path.Combine(_folder.Path, "root-link"), real);

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [root] });

		Assert.AreEqual(CommandRunOutcome.Completed, (await OpenAsync(host, Path.Combine(root, "a.lua"))).Outcome, "by the name of the link");
		Assert.AreEqual(CommandRunOutcome.Completed, (await OpenAsync(host, Path.Combine(real, "a.lua"))).Outcome, "by the name of the target");
		Assert.AreEqual(CommandRunOutcome.InvalidArguments, (await OpenAsync(host, Path.Combine(elsewhere, "a.lua"))).Outcome, "a sibling folder");
	}

	[TestMethod]
	public async Task OpenDocument_ThroughALinkWhoseTargetWasDeleted_IsRefused()
	{
		string root = CreateFolder("root");
		string gone = CreateFolder("gone");
		string link = CreateFolderLink(Path.Combine(root, "dangling"), gone);

		Directory.Delete(gone);

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [root] });

		CommandRunResult result = await OpenAsync(host, Path.Combine(link, "a.lua"));

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome, "a path whose final path cannot be read counts as outside");
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task OpenDocument_ThroughAFileLinkInsideAWorkspaceFolderThatLeadsOutside_IsRefused()
	{
		string root = CreateFolder("root");
		string outside = CreateFolder("outside");
		string secret = Path.Combine(outside, "secret.lua");
		string link = Path.Combine(root, "innocent.lua");

		File.WriteAllText(secret, "secret");

		if (!TestLinks.TryCreateFileLink(link, secret))
			Assert.Inconclusive("The session may not create a symbolic link.");

		_links.Add(link);

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [root] });

		CommandRunResult result = await OpenAsync(host, link);

		Assert.AreEqual(CommandRunOutcome.InvalidArguments, result.Outcome);
		Assert.IsEmpty(host.Opened);
	}

	[TestMethod]
	public async Task GetContext_ADocumentThatALinkLeadsOutOfTheWorkspaceFolder_IsLeftOutOfTheContext()
	{
		string root = CreateFolder("root");
		string outside = CreateFolder("outside");
		string link = CreateFolderLink(Path.Combine(root, "linked"), outside);

		DocumentUri inside = TestDocumentUris.Of(Path.Combine(root, "a.lua"));
		DocumentUri linked = TestDocumentUris.Of(Path.Combine(link, "secret.lua"));

		var open = new FakeContextDocument(inside, "one");
		var leaking = new FakeContextDocument(linked, "two") { IsActive = true };

		using var host = new EditorCommandTestHost(new EditorCommandOptions { WorkspaceRootFolderPaths = [root] }, documents: [open, leaking]);

		JsonElement value = EditorCommandTestHost.ValueOf(await host.RunAsync("editor.getContext"));

		Assert.AreEqual(JsonValueKind.Null, value.GetProperty("active").ValueKind, "the active document leads outside the folder");
		Assert.AreEqual(1, value.GetProperty("openDocuments").GetArrayLength());
		Assert.AreEqual(Path.Combine(root, "a.lua"), value.GetProperty("openDocuments")[0].GetProperty("path").GetString());
	}
}
