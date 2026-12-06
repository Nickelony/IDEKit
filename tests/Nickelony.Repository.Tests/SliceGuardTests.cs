using System;
using System.Collections.Generic;
using System.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A feature has one name in every tier, so a reader finds it by that name in Text, Editor,
/// LanguageFeatures and each editor binding, and a slice name that Text or Editor and LanguageFeatures both declare
/// is listed with the half of the feature that each holds.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class SliceGuardTests
{
	private const string Guard = nameof(SliceGuardTests);

	private static readonly string[] s_bindingRoots =
	[
		"Nickelony.CodeKit.Editor.Wpf",
		"Nickelony.CodeKit.Editor.Avalonia",
		"Nickelony.CodeKit.LanguageFeatures.Wpf",
		"Nickelony.CodeKit.LanguageFeatures.Avalonia",
	];

	// The package whose root namespace is a slice of its own: the types of Nickelony.CodeKit.Text sit in the namespace that names the package.
	private const string TextPackage = "Nickelony.CodeKit.Text";

	private const string ProviderAbstractionsPackage = "Nickelony.Lsp.Provider.Abstractions";

	// A namespace directly below an editor binding root that Text, Editor, LanguageFeatures and its controllers do not name, keyed by its last segment.
	private static readonly AllowList s_bindingOnlySlices = new(
		"binding-only slices",

		(
			"Gutter",
			"The spacing of the list of margins left of a text area, which exists only against an engine's margins and the change event of its list."
		),

		(
			"Media",
			"The conversion of a neutral color to an engine's color and brush, and the factory that builds them, which exist only against an engine's media types."
		),

		("Rendering", "Text-run styling types that exist only against an engine's rendering types."),

		(
			"Themes",
			"The editor surface and the sources that keep a drawn surface in step with the theme resources of an engine, which exist only against an engine's resource dictionaries."
		)
	);

	// A slice name that Text or Editor and LanguageFeatures both declare as a namespace directly below their own root, keyed by the slice name.
	private static readonly AllowList s_homonymSlices = new(
		"homonym slices",
		("Diagnostics", "Text holds the render primitive of a diagnostic span, and LanguageFeatures holds the diagnostic payload."),
		("Editing", "Text holds the offset-based edit kernel, and LanguageFeatures holds the LSP edit payloads."),
		("Formatting", "Editor holds the synchronous text-to-text formatter, and LanguageFeatures holds the asynchronous provider of edits."),

		(
			"Navigation",
			"Editor holds caret history and the navigation location of an editor, and LanguageFeatures holds definition and reference locations."
		)
	);

	// A folder directly under a language-server package or under the protocol package that no slice of Text, Editor or LanguageFeatures names, keyed by
	// the package name below Nickelony.Lsp (Protocol for Nickelony.Lsp.Protocol) and its folder name.
	private static readonly AllowList s_roleFolders = new(
		"language-server role folders",
		("Protocol/Capabilities", "The capability payloads of the initialize handshake belong to no editor feature."),
		("Protocol/Documents", "The document identifiers that every feature request carries are shared wire structures."),
		("Protocol/Json", "The converters and the read and write helpers that the payloads of every feature share."),
		("Protocol/Ranges", "The position and range payloads that every feature carries are shared wire structures."),
		("Protocol/Trace", "The trace payloads of $/setTrace and $/logTrace belong to no editor feature."),

		(
			"Protocol/Window",
			"The window messages and the work-done progress that a server sends to its client belong to no editor feature."
		),

		(
			"Protocol/Workspace",
			"The workspace requests that a client and a server send, the configuration, the watched files, the file operations and the commands, belong to no editor feature."
		),

		(
			"Provider.Abstractions/Failures",
			"The startup and file-watch failure payloads, with their codes and events, which every feature's provider reports the same way."
		),

		("Provider/ClientCapabilities", "The client-capability payload of the initialize handshake belongs to no editor feature."),
		("Provider/Composite", "The composite serves one document from several providers across every feature and belongs to none."),
		("Provider/FileOperations", "The will and did calls for a created, renamed or deleted file belong to no editor feature."),
		("Provider/Globs", "The glob matching that the watched-file filters and the file operation filters of a server share."),
		("Provider/Lifecycle", "The startup and replay flows and the provider state."),
		("Provider/Mirroring", "The mirroring of tracked documents to the server serves every feature and belongs to none."),

		(
			"Provider/Pipeline",
			"The document-request pipeline and the runner that send every request to the server under one timeout and restart policy."
		),

		("Provider/Ranges", "The position and range rules that every feature shares."),
		("Provider/Scheduling", "The scheduler that serializes the operations of each document, which every request uses."),
		("Provider/Session", "The context, the events, the lifetime and the timeout count that every collaborator of a provider shares."),
		("Provider/Tracking", "The tracker of the documents mirrored to the server serves every feature and belongs to none."),
		("Provider/TriggerCharacters", "The mapping of the trigger characters that a server names as strings, which completion, signature help and on-type formatting share."),
		("Provider/Watching", "The file watching and change forwarding that mirror workspace files to the server belong to no editor feature.")
	);

	[TestMethod]
	public void EditorBindingNamespacesNameASliceOfTextEditorOrLanguageFeatures()
	{
		HashSet<string> sliceNames = EditorSliceNames();
		List<string> violations = [];

		foreach (string root in s_bindingRoots)
		{
			string[] children =
			[
				.. RepositoryModel.DeclaredNamespaces(RepositoryModel.Project(root)).Where(declared => IsDirectChild(root, declared)),
			];

			Assert.IsNotEmpty(children, $"{root} declares no namespace directly below its root, so the guard checks none of its slices.");

			foreach (string child in children)
			{
				string slice = LastSegment(child);

				if (!sliceNames.Contains(slice) && !s_bindingOnlySlices.Allows(slice))
					violations.Add(s_bindingOnlySlices.Rejection($"{child} names no slice of Text, Editor or LanguageFeatures.", Guard));
			}
		}

		violations.AddRange(s_bindingOnlySlices.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Slice names differ across tiers:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void LspFoldersNameASliceOfTextEditorOrLanguageFeaturesOrAreListed()
	{
		HashSet<string> sliceNames = EditorSliceNames();
		List<string> violations = [];

		// The provider contract, the provider framework and each language package keep their folders at the root; the protocol package keeps the folders of its wire model.
		// A language package that keeps all its source at the package root has no folder to name.
		IEnumerable<(string Package, string Folder)> packages =
		[
			.. new[] { RepositoryModel.Project(ProviderAbstractionsPackage), RepositoryModel.Project(RepositoryModel.ProviderPackage) }
				.Concat(RepositoryModel.LanguagePackages.Where(HoldsSourceInFolders))
				.Select(project => (project.Name["Nickelony.Lsp.".Length..], project.RelativeFolder)),

			("Protocol", RepositoryModel.Project("Nickelony.Lsp.Protocol").RelativeFolder),
		];

		foreach ((string package, string directory) in packages)
		{
			int folders = 0;

			foreach (string child in RepositoryModel.SubfoldersOf(directory).Select(path => path[(path.LastIndexOf('/') + 1)..]))
			{
				if (child is "Properties")
					continue;

				folders++;

				string key = $"{package}/{child}";

				if (!sliceNames.Contains(child) && !s_roleFolders.Allows(key))
					violations.Add(s_roleFolders.Rejection($"{key} names no slice of Text, Editor or LanguageFeatures.", Guard));
			}

			Assert.IsGreaterThan(0, folders, $"The folder '{directory}' holds no feature folder, so the guard checks none of its folders.");
		}

		violations.AddRange(s_roleFolders.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Language-server folders name no slice:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void ASliceNameThatTextOrEditorAndLanguageFeaturesShareIsListed()
	{
		List<string> violations = [];

		foreach (string package in new[] { TextPackage, "Nickelony.CodeKit.Editor" })
		{
			foreach (
				string slice in DirectSliceNames(package)
					.Intersect(DirectSliceNames("Nickelony.CodeKit.LanguageFeatures"), StringComparer.Ordinal)
					.Order(StringComparer.Ordinal)
			)
			{
				if (!s_homonymSlices.Allows(slice))
				{
					violations.Add(
						s_homonymSlices.Rejection(
							$"{LastSegment(package)} and LanguageFeatures both declare the slice {slice}. Give one of them another name.",
							Guard
						)
					);
				}
			}
		}

		violations.AddRange(s_homonymSlices.UnmatchedMessages(Guard));

		Assert.IsEmpty(
			violations,
			"Slices that share a name across Text, Editor and LanguageFeatures:" + Environment.NewLine + string.Join(Environment.NewLine, violations)
		);
	}

	private static bool HoldsSourceInFolders(ProjectFile project)
	{
		string prefix = project.RelativeFolder + "/";

		return project.Sources.Any(path =>
			path.StartsWith(prefix, StringComparison.Ordinal) && path[prefix.Length..].Contains('/', StringComparison.Ordinal)
		);
	}

	private static string[] DirectSliceNames(string package)
	{
		string[] slices =
		[
			.. RepositoryModel
				.DeclaredNamespaces(RepositoryModel.Project(package))
				.Where(declared => IsDirectChild(package, declared))
				.Select(LastSegment),
		];

		Assert.IsNotEmpty(slices, $"{package} declares no namespace directly below its root, so the guard has no slice name to compare.");

		return slices;
	}

	private static HashSet<string> EditorSliceNames()
	{
		HashSet<string> sliceNames = new(StringComparer.Ordinal)
		{
			// The root namespace of the Text package is the slice that its name gives.
			LastSegment(TextPackage),
		};

		string[] packages =
		[
			TextPackage,
			"Nickelony.CodeKit.Editor",
			"Nickelony.CodeKit.LanguageFeatures",
			"Nickelony.CodeKit.LanguageFeatures.Controllers",
		];

		foreach (string package in packages)
		{
			string[] declaredBelow =
			[
				.. RepositoryModel
					.DeclaredNamespaces(RepositoryModel.Project(package))
					.Where(name => name.StartsWith(package + ".", StringComparison.Ordinal)),
			];

			Assert.IsNotEmpty(declaredBelow, $"{package} declares no feature namespace, so the guard has no slice name to compare.");

			foreach (string declared in declaredBelow)
				sliceNames.Add(LastSegment(declared));
		}

		return sliceNames;
	}

	private static bool IsDirectChild(string root, string declared) =>
		declared.StartsWith(root + ".", StringComparison.Ordinal) && !declared[(root.Length + 1)..].Contains('.', StringComparison.Ordinal);

	private static string LastSegment(string name) => name[(name.LastIndexOf('.') + 1)..];
}
