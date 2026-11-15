using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Lsp.Roslyn.Tests;

[TestClass]
public sealed class ProjectLoadNotificationBuilderTests
{
	private static readonly RoslynLanguageDescriptor s_csharp = RoslynLanguageDescriptor.For(RoslynLanguage.CSharp);

	[TestMethod]
	public void Build_ForARootWithOneSolution_OpensTheSolution()
	{
		using var root = new TemporaryDirectory("roslyn-solution-");
		string solutionPath = CreateFile(root.Path, "App.slnx");
		CreateFile(root.Path, "src", "App", "App.csproj");

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreEqual("solution/open", notification.Method);
		Assert.AreEqual(FileUriConversion.FromPath(solutionPath), ReadParameters(notification)["solution"]?.GetValue<string>());
	}

	[TestMethod]
	public void Build_ForARootWithProjectsOnly_OpensEveryProjectOfTheLanguageAndSkipsBuildAndHiddenFolders()
	{
		using var root = new TemporaryDirectory("roslyn-projects-");

		string app = CreateFile(root.Path, "App", "App.csproj");
		string library = CreateFile(root.Path, "src", "Library", "Library.csproj");

		CreateFile(root.Path, "Legacy", "Legacy.vbproj");
		CreateFile(root.Path, "bin", "Debug", "Copied.csproj");
		CreateFile(root.Path, "obj", "Generated.csproj");
		CreateFile(root.Path, "node_modules", "package", "Package.csproj");
		CreateFile(root.Path, ".hidden", "Hidden.csproj");

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreEqual("project/open", notification.Method);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(app), FileUriConversion.FromPath(library)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_ForARootWithTwoSolutions_OpensTheProjectsInstead()
	{
		using var root = new TemporaryDirectory("roslyn-two-solutions-");

		CreateFile(root.Path, "App.sln");
		CreateFile(root.Path, "App.slnx");

		string app = CreateFile(root.Path, "App", "App.csproj");

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreEqual("project/open", notification.Method);
		Assert.AreSequenceEqual([FileUriConversion.FromPath(app)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_ForVisualBasic_OpensTheVisualBasicProjects()
	{
		using var root = new TemporaryDirectory("roslyn-vb-");
		CreateFile(root.Path, "App", "App.csproj");
		string legacy = CreateFile(root.Path, "Legacy", "Legacy.vbproj");

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [RoslynLanguageDescriptor.For(RoslynLanguage.VisualBasic)],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(legacy)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_ForBothLanguages_OpensTheProjectsOfEachInOneNotification()
	{
		using var root = new TemporaryDirectory("roslyn-mixed-");

		string app = CreateFile(root.Path, "App", "App.csproj");
		string legacy = CreateFile(root.Path, "Legacy", "Legacy.vbproj");

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp, RoslynLanguageDescriptor.For(RoslynLanguage.VisualBasic)],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(app), FileUriConversion.FromPath(legacy)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_WithAMaximum_CapsTheProjectsAcrossTheRootsShallowestFirst()
	{
		using var first = new TemporaryDirectory("roslyn-cap-first-");
		using var second = new TemporaryDirectory("roslyn-cap-second-");

		string shallow = CreateFile(first.Path, "Shallow.csproj");

		CreateFile(first.Path, "deep", "Deep.csproj");
		CreateFile(second.Path, "Other.csproj");

		var options = new RoslynLanguageServerOptions { MaxAutoLoadProjects = 1 };

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options,
				workspaceRootDirectoryPaths: [first.Path, second.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(shallow)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_WithAZeroMaximum_SendsNothing()
	{
		using var root = new TemporaryDirectory("roslyn-disabled-");
		CreateFile(root.Path, "App.sln");

		var options = new RoslynLanguageServerOptions { MaxAutoLoadProjects = 0 };

		Assert.IsEmpty(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);
	}

	[TestMethod]
	public void Build_ForRootsWithoutProjectsOrThatDoNotExist_SendsNothing()
	{
		using var root = new TemporaryDirectory("roslyn-empty-");
		CreateFile(root.Path, "Program.cs");

		string missing = Path.Combine(root.Path, "missing");

		Assert.IsEmpty(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path, missing],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.IsEmpty(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [],
				cancellationToken: CancellationToken.None
			)
		);
	}

	[TestMethod]
	public void Build_WithAFolderMaximum_StopsTheWalkAtTheCapShallowestFirst()
	{
		using var root = new TemporaryDirectory("roslyn-folder-cap-");

		string first = CreateFile(root.Path, "a", "A.csproj");
		string second = CreateFile(root.Path, "b", "B.csproj");

		CreateFile(root.Path, "c", "C.csproj");
		CreateFile(root.Path, "a", "deep", "Deep.csproj");

		var options = new RoslynLanguageServerOptions { MaxAutoLoadFolders = 3 };

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(first), FileUriConversion.FromPath(second)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_WithAFolderMaximum_VisitsNoFolderBeyondTheCapEvenWhenItHoldsFewProjects()
	{
		using var root = new TemporaryDirectory("roslyn-folder-cap-deep-");
		CreateFile(root.Path, "one", "two", "three", "Deep.csproj");

		var options = new RoslynLanguageServerOptions { MaxAutoLoadFolders = 3 };

		Assert.IsEmpty(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);
	}

	[TestMethod]
	public void Build_WithoutAFolderMaximum_WalksEveryFolder()
	{
		using var root = new TemporaryDirectory("roslyn-folder-uncapped-");
		string deep = CreateFile(root.Path, "one", "two", "three", "Deep.csproj");

		var options = new RoslynLanguageServerOptions { MaxAutoLoadFolders = null };

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(deep)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_WithAFolderMaximum_SharesTheCapAcrossTheRoots()
	{
		using var first = new TemporaryDirectory("roslyn-folder-share-first-");
		using var second = new TemporaryDirectory("roslyn-folder-share-second-");

		string inFirst = CreateFile(first.Path, "First.csproj");

		CreateFile(second.Path, "Second.csproj");

		var options = new RoslynLanguageServerOptions { MaxAutoLoadFolders = 1 };

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options,
				workspaceRootDirectoryPaths: [first.Path, second.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreSequenceEqual([FileUriConversion.FromPath(inFirst)], ReadProjects(notification));
	}

	[TestMethod]
	public void Build_WithACanceledToken_ThrowsOperationCanceledException()
	{
		using var root = new TemporaryDirectory("roslyn-canceled-");
		CreateFile(root.Path, "App", "App.csproj");

		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		Assert.ThrowsExactly<OperationCanceledException>(() =>
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: cancellation.Token
			)
		);
	}

	[TestMethod]
	public void Profile_PassesItsTokenToTheWalk()
	{
		using var root = new TemporaryDirectory("roslyn-profile-canceled-");
		CreateFile(root.Path, "App", "App.csproj");

		using var cancellation = new CancellationTokenSource();
		cancellation.Cancel();

		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp);

		Assert.IsNotNull(profile.Hooks.SessionStartNotificationsFactory);

		Assert.ThrowsExactly<OperationCanceledException>(() => profile.Hooks.SessionStartNotificationsFactory([root.Path], cancellation.Token));
	}

	[TestMethod]
	public void Profile_BuildsTheSessionStartNotificationsOfItsLanguage()
	{
		using var root = new TemporaryDirectory("roslyn-profile-");
		string solutionPath = CreateFile(root.Path, "App.sln");

		LanguageServerProfile profile = RoslynLanguageServerProfileFactory.Create(RoslynLanguage.CSharp);

		Assert.IsNotNull(profile.Hooks.SessionStartNotificationsFactory);

		SessionStartNotification notification = Assert.ContainsSingle(
			profile.Hooks.SessionStartNotificationsFactory([root.Path], CancellationToken.None)
		);

		Assert.AreEqual("solution/open", notification.Method);
		Assert.AreEqual(FileUriConversion.FromPath(solutionPath), ReadParameters(notification)["solution"]?.GetValue<string>());
	}

	[TestMethod]
	public void Build_ForARootWithALinkToAFolder_OpensTheProjectsBehindItOnce()
	{
		using var root = new TemporaryDirectory("roslyn-link-");

		string app = CreateFile(root.Path, "App", "App.csproj");

		if (!TestLinks.TryCreateFolderLink(Path.Combine(root.Path, "Alias"), Path.GetDirectoryName(app)!))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		SessionStartNotification notification = Assert.ContainsSingle(
			ProjectLoadNotificationBuilder.Build(
				descriptors: [s_csharp],
				options: RoslynLanguageServerOptions.Default,
				workspaceRootDirectoryPaths: [root.Path],
				cancellationToken: CancellationToken.None
			)
		);

		Assert.AreEqual("project/open", notification.Method);
		Assert.AreSequenceEqual([FileUriConversion.FromPath(app)], ReadProjects(notification));
	}

	private static string CreateFile(string root, params string[] relativeParts)
	{
		string path = Path.Combine([root, .. relativeParts]);

		Directory.CreateDirectory(Path.GetDirectoryName(path) ?? root);
		File.WriteAllText(path, string.Empty);

		return path;
	}

	private static JsonObject ReadParameters(SessionStartNotification notification) =>
		JsonSerializer.SerializeToNode(notification.Parameters)?.AsObject() ?? throw new AssertFailedException("The notification has no parameters.");

	private static string[] ReadProjects(SessionStartNotification notification) =>
		[.. (ReadParameters(notification)["projects"]?.AsArray() ?? []).Select(project => project?.GetValue<string>() ?? string.Empty)];
}
