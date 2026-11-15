using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Roslyn.Tests;

/// <summary>
/// Covers what the project load finds in a folder that a cloud-sync provider keeps on demand, in a process that sees every placeholder
/// as a reparse point.
/// </summary>
[TestClass]
[TestCategory(TestCategories.SyncedFolder)]
[OSCondition(OperatingSystems.Windows)]
public sealed class ProjectLoadNotificationBuilderSyncedFolderTests
{
	private static readonly RoslynLanguageDescriptor s_csharp = RoslynLanguageDescriptor.For(RoslynLanguage.CSharp);

	private static SessionStartNotification Build(string root)
	{
		return Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root],
				cancellationToken: CancellationToken.None
			)
		);
	}

	private static JsonObject ReadParameters(SessionStartNotification notification) =>
		JsonSerializer.SerializeToNode(notification.Parameters)?.AsObject() ?? throw new AssertFailedException("The notification has no parameters.");

	[TestMethod]
	public void Build_ForTheSyncedFolder_OpensItsSolution()
	{
		using var synced = SyncedFolderTestHost.Enter();

		string[] solutions =
		[
			.. Directory.EnumerateFiles(synced.Root).Where(path => Path.GetExtension(path) is ".sln" or ".slnx"),
		];

		if (solutions.Length != 1)
			Assert.Inconclusive("The synced folder needs exactly one solution file at its top level.");

		SessionStartNotification notification = Build(synced.Root);

		Assert.AreEqual("solution/open", notification.Method);
		Assert.AreEqual(FileUriConversion.FromPath(solutions[0]), ReadParameters(notification)["solution"]?.GetValue<string>());
	}

	[TestMethod]
	public void Build_ForAFolderOfTheSyncedFolderThatHoldsAProject_OpensTheProject()
	{
		using var synced = SyncedFolderTestHost.Enter();

		string? project = synced
			.ListFiles(synced.Root)
			.Order(StringComparer.Ordinal)
			.FirstOrDefault(path => Path.GetExtension(path) == ".csproj" && Directory.EnumerateFiles(Path.GetDirectoryName(path)!, "*.sln*").Any() == false);

		if (project is null)
			Assert.Inconclusive("The synced folder has no project file in a folder without a solution file.");

		SessionStartNotification notification = Build(Path.GetDirectoryName(project)!);

		string[] projects = [.. (ReadParameters(notification)["projects"]?.AsArray() ?? []).Select(node => node?.GetValue<string>() ?? string.Empty)];

		Assert.AreEqual("project/open", notification.Method);
		Assert.Contains(FileUriConversion.FromPath(project), projects);
	}
}
