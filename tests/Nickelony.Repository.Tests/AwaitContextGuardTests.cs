using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// A library await ends in <c>ConfigureAwait(false)</c>, because a host may block on the task
/// from a UI thread, and the build enforces it with CA2007. A binding awaits on the captured context and says
/// so with <c>ConfigureAwait(true)</c>, because it touches the editor after the await. A package that holds controllers
/// beside engine-free machinery states the kind at every await, so a bare await fails a guard.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class AwaitContextGuardTests
{
	private const string Guard = nameof(AwaitContextGuardTests);

	// The projects whose awaits all resume on the thread that owns the editor or the toolkit element, keyed by project name. CA2007 stays off
	// for them, because it cannot tell true from false, and this guard requires ConfigureAwait(true) instead.
	private static readonly AllowList s_contextProjects = new(
		"projects that resume on the captured context",
		("Nickelony.CodeKit.Editor.Wpf", "The WPF editor bindings touch the editor and its elements after an await."),
		("Nickelony.CodeKit.LanguageFeatures.Wpf", "The WPF editor bindings touch the editor and its elements after an await."),
		("Nickelony.CodeKit.Markdown.Wpf", "The WPF editor bindings touch the editor and its elements after an await."),
		("Nickelony.CodeKit.TextMate.Wpf", "The WPF editor bindings touch the editor and its elements after an await."),
		("Nickelony.CodeKit.Editor.Avalonia", "The Avalonia editor bindings touch the editor and its elements after an await."),
		("Nickelony.CodeKit.LanguageFeatures.Avalonia", "The Avalonia editor bindings touch the editor and its elements after an await."),
		("Nickelony.CodeKit.Markdown.Avalonia", "The Avalonia editor bindings touch the editor and its elements after an await."),
		("Nickelony.CodeKit.TextMate.Avalonia", "The Avalonia editor bindings touch the editor and its elements after an await."),

		(
			"Nickelony.CodeKit.Editor.Commands",
			"The handlers show a document and move its editor after the await of the host, so they resume on the thread of the editors."
		),

		(
			"Nickelony.Toolkit.Dialogs.Avalonia",
			"The service tells a view model that its dialog closed, and the pickers touch the storage provider of an Avalonia window, after an await."
		),

		(
			"Nickelony.Toolkit.Dialogs.Wpf",
			"The service tells a view model that its dialog closed after an await, on the thread of the dialog."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.Avalonia",
			"The drag awaits the storage provider and the drag of the system, and the preview and the drop events touch Avalonia elements after the await."
		),

		(
			"Nickelony.Toolkit.DragAndDrop.Wpf",
			"The preview and the drop events touch WPF elements, and the drag is a modal call that returns on the thread of the element."
		),

		("Nickelony.Toolkit.KeyBindings.Avalonia", "The adapter handles input on the thread of the Avalonia element."),
		("Nickelony.Toolkit.KeyBindings.Wpf", "The adapter handles input on the thread of the WPF element."),
		("Nickelony.Toolkit.QuickPick.Avalonia", "The popup touches Avalonia elements after an await."),
		("Nickelony.Toolkit.QuickPick.Wpf", "The popup touches WPF elements after an await."),
		("Nickelony.Toolkit.TreeList.Avalonia", "The view touches Avalonia elements after an await."),
		("Nickelony.Toolkit.TreeList.Wpf", "The view touches WPF elements after an await."),

		(
			"Nickelony.Toolkit.Undo",
			"The history resumes on the context of its caller after each await, so an entry that touches an editor or a view continues where it started."
		)
	);

	// The projects that hold controllers, which resume on the captured context, beside engine-free machinery, which does not. CA2007 stays off for
	// them for the same reason, and this guard requires every await to state its kind.
	private static readonly AllowList s_mixedProjects = new(
		"projects that hold controllers beside engine-free machinery",

		(
			"Nickelony.CodeKit.LanguageFeatures.Controllers",
			"The controllers resume on the editor thread, and the sessions, resolvers and sources they drive do not."
		),

		(
			"Nickelony.Toolkit.DragAndDrop",
			"The coordinators resume on the thread of their target after a deferred answer, the expansion of a node or the work of a drop, and the hub, the session and the policies do not."
		),

		("Nickelony.Toolkit.QuickPick", "The quick-pick controller and its accept gate resume on the creating thread; the provider query does not."),

		(
			"Nickelony.Toolkit.TreeList",
			"The tree list controller resumes on its creating thread after the load of children, a commit or a drop, and the row structure does not."
		)
	);

	// An await in a binding that does not end in ConfigureAwait(true), keyed "{path}: {type}.{member}".
	private static readonly AllowList s_unmarkedBindingAwaits = new(
		"binding awaits without ConfigureAwait(true)",

		(
			"src/Toolkit/Undo/Nickelony.Toolkit.Undo/UndoHostCalls.cs: UndoHostCalls.LeaveLockAsync",
			"The task completes under a lock, and an await on the captured context would post to the host there, so this one goes on in the thread pool and its caller returns to the context."
		)
	);

	// An await in a mixed project that states no ConfigureAwait, keyed "{path}: {type}.{member}".
	private static readonly AllowList s_bareAwaits = new(
		"awaits that state no ConfigureAwait",

		(
			"src/Toolkit/DragAndDrop/Nickelony.Toolkit.DragAndDrop/Adapters/DropTargetCoordinator.cs: DropTargetCoordinator.RunDropAsync",
			"Task.Yield returns an awaiter that has no ConfigureAwait, and the yield resumes through the captured context, so the work of a drop starts after the drop callback of the system returned."
		)
	);

	// A library await that ends in ConfigureAwait(true), keyed "{path}: {type}.{member}".
	private static readonly AllowList s_capturingLibraryAwaits = new(
		"library awaits that resume on the captured context",

		("src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/WindowCloseGate.cs: WindowCloseGate.CloseAsync", "The gate runs the host stop and the final close on the UI thread of the window, which a continuation that left the context could not do."),

		("src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/WindowCloseGate.cs: WindowCloseGate.ConfirmAsync", "The question of the host shows prompts of the window, and the gate then clears its state on the thread that owns it."),

		("src/Toolkit/Windowing/Nickelony.Toolkit.Windowing/WindowCloseGate.cs: WindowCloseGate.StopAsync", "The stop of the host touches what the window hosts, so it resumes on the UI thread of the window."),

		(
			"src/Toolkit/Undo/Nickelony.Toolkit.Undo.Commands/UndoCommandSet.cs: UndoCommandSet.RunAsync",
			"The command prepares and runs the undo on the thread of the runner's handlers, and an entry without a dispatcher touches what belongs to that thread after the preparation."
		),

		(
			"src/Toolkit/Undo/Nickelony.Toolkit.Undo.Commands/UndoableCommandFactory.cs: UndoableCommandFactory.Create",
			"The entry is recorded on the thread of the runner's handlers, because the history asks the entry before it there whether the two merge."
		),

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/History/DocumentHistoryTracker.cs: DocumentHistoryTracker.RunAfterPublicationAsync",
			"The undo runs on the thread of its caller after the views published, and an entry without a dispatcher touches what belongs to that thread."
		),

		(
			"shared/Editor.Documents.Views/EditorUndoRecorder.cs: EditorUndoRecorder.RunGestureAsync",
			"The key runs the undo on the thread of the editor after the views published, and an entry without a dispatcher touches what belongs to that thread."
		),

		(
			"src/CodeKit/Documents/Nickelony.CodeKit.Documents.Views/History/DocumentSavedPointTracker.cs: DocumentSavedPointTracker.MarkAcrossWindowsAsync",
			"The mark follows the answers of the views in other windows on the dispatcher of the coordinator, where typing cannot land between the look and the mark, and it raises the events of the history there."
		),

		(
			"shared/Editor.Documents.Views/ChangeReviewPanel.Common.cs: ChangeReviewPanel.RunAsync",
			"The panel is a control of the editor bindings, which a shared home compiles, and it shows the result of each action in its own controls after the await."
		),

		(
			"shared/Editor.Documents.Views/InlineReviewPresenter.cs: InlineReviewPresenter.DecideAsync",
			"The presenter belongs to the thread of the editor, which a shared home compiles for both bindings, and it raises the completion of a click on that thread after the await."
		),

		(
			"src/CodeKit/Editor/Nickelony.CodeKit.Editor/Navigation/NavigationHistory.cs: NavigationHistory.NavigateAsync",
			"The history is not thread-safe and belongs to the thread of the editors it observes, so the loop completes the step and forgets a document on the thread of the caller after each await."
		),

		(
			"src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Files/FileClipboardService.cs: FileClipboardService.PasteAsync",
			"The move question of a host may show a dialog of the tree and the conflict question of the service follows it, so the paste comes back to the thread that called it after the read of the clipboard and after the move question; the work after the transfer resumes on any thread."
		),

		(
			"src/Toolkit/TreeList/Nickelony.Toolkit.TreeList.Files/FileTreePolicy.cs: FileTreePolicy.DropAsync",
			"The conflict question of the service follows the move question of the host, so the drop comes back to the context that the coordinator awaits it on, which is the thread of the tree; the work after the transfer resumes on any thread."
		)
	);

	[TestMethod]
	public void EveryLibraryProjectEnablesCa2007UnlessItResumesOnTheCapturedContext()
	{
		List<string> violations = [];

		foreach (ProjectFile project in RepositoryModel.SourceProjects)
		{
			bool enabled = project.Document.Descendants("RequireConfigureAwait").Any(element => element.Value.Trim() == "true");
			bool exempt = s_contextProjects.Allows(project.Name) || s_mixedProjects.Allows(project.Name);

			if (!exempt && !enabled)
			{
				violations.Add(
					$"{project.Name} does not set RequireConfigureAwait, so CA2007 does not run for it. Set it, or list the project in {Guard} with the reason it resumes on the captured context."
				);
			}

			if (exempt && enabled)
			{
				violations.Add(
					$"{project.Name} resumes on the captured context and sets RequireConfigureAwait, which makes CA2007 reject its ConfigureAwait(true)."
				);
			}
		}

		violations.AddRange(s_contextProjects.UnmatchedMessages(Guard));
		violations.AddRange(s_mixedProjects.UnmatchedMessages(Guard));

		bool addsConfig = BuildTargets
			.Load()
			.Descendants("ItemGroup")
			.Where(group => BuildTargets.ConditionHolds(group, "'$(RequireConfigureAwait)' == 'true'"))
			.SelectMany(group => group.Elements("EditorConfigFiles"))
			.Any(item => ((string?)item.Attribute("Include"))?.EndsWith("ConfigureAwait.globalconfig", StringComparison.Ordinal) == true);

		if (!addsConfig)
			violations.Add("Directory.Build.targets does not add ConfigureAwait.globalconfig for a project that sets RequireConfigureAwait.");

		string config = File.ReadAllText(RepositoryPaths.Below("ConfigureAwait.globalconfig"));

		if (!Ca2007Severity().IsMatch(config))
			violations.Add("ConfigureAwait.globalconfig does not set dotnet_diagnostic.CA2007.severity to warning or error.");

		Assert.IsEmpty(violations, "CA2007 projects:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AnAwaitInAnEditorBindingOrAnAdapterSaysConfigureAwaitTrue()
	{
		HashSet<string> offenders = new(StringComparer.Ordinal);
		int read = 0;

		foreach (ProductFile file in ProductSyntax.Files().Where(file => s_contextProjects.Allows(file.Project.Name)))
		{
			foreach ((string key, AwaitContextKind kind) in Awaits(file))
			{
				read++;

				if (kind != AwaitContextKind.CapturesContext)
					offenders.Add($"{key} ({Describe(kind)})");
			}
		}

		Assert.IsGreaterThan(0, read, "The guard read no await of a binding, so it checks nothing.");

		List<string> violations = [];

		foreach (string offender in offenders.Order(StringComparer.Ordinal))
		{
			string key = offender[..offender.LastIndexOf(" (", StringComparison.Ordinal)];

			if (!s_unmarkedBindingAwaits.Allows(key))
			{
				violations.Add(
					s_unmarkedBindingAwaits.Rejection(
						$"{offender} does not end in ConfigureAwait(true), and a binding touches the editor after an await.",
						Guard
					)
				);
			}
		}

		violations.AddRange(s_unmarkedBindingAwaits.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Binding awaits:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AnAwaitInAControllerPackageStatesItsContext()
	{
		HashSet<string> offenders = new(StringComparer.Ordinal);
		int read = 0;

		foreach (ProductFile file in ProductSyntax.Files().Where(file => s_mixedProjects.Allows(file.Project.Name)))
		{
			foreach ((string key, AwaitContextKind kind) in Awaits(file))
			{
				read++;

				if (kind == AwaitContextKind.Unstated)
					offenders.Add(key);
			}
		}

		Assert.IsGreaterThan(0, read, "The guard read no await of a controller package, so it checks nothing.");

		List<string> violations = [];

		foreach (string offender in offenders.Order(StringComparer.Ordinal).Where(offender => !s_bareAwaits.Allows(offender)))
		{
			violations.Add(
				s_bareAwaits.Rejection(
					$"{offender} awaits without ConfigureAwait. Say ConfigureAwait(true) where the code touches the editor afterwards, and ConfigureAwait(false) where it does not.",
					Guard
				)
			);
		}

		violations.AddRange(s_bareAwaits.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Controller package awaits:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void ALibraryAwaitNeverResumesOnTheCapturedContext()
	{
		HashSet<string> offenders = new(StringComparer.Ordinal);
		int read = 0;

		foreach (
			ProductFile file in ProductSyntax
				.Files()
				.Where(file => !s_contextProjects.Allows(file.Project.Name) && !s_mixedProjects.Allows(file.Project.Name))
		)
		{
			foreach ((string key, AwaitContextKind kind) in Awaits(file))
			{
				read++;

				if (kind == AwaitContextKind.CapturesContext)
					offenders.Add(key);
			}
		}

		Assert.IsGreaterThan(0, read, "The guard read no await of a library, so it checks nothing.");

		List<string> violations = [];

		foreach (string offender in offenders.Order(StringComparer.Ordinal).Where(offender => !s_capturingLibraryAwaits.Allows(offender)))
		{
			violations.Add(
				s_capturingLibraryAwaits.Rejection(
					$"{offender} ends in ConfigureAwait(true), and a host may block on the task of a library from a UI thread. Use ConfigureAwait(false).",
					Guard
				)
			);
		}

		violations.AddRange(s_capturingLibraryAwaits.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Library awaits:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>
	/// The awaits of a file, as an <c>await</c> expression, an <c>await using</c> statement or declaration,
	/// or an <c>await foreach</c>.
	/// </summary>
	private static IEnumerable<(string Key, AwaitContextKind Kind)> Awaits(ProductFile file)
	{
		foreach (SyntaxNode node in file.Root.DescendantNodes())
		{
			ExpressionSyntax? awaited = node switch
			{
				AwaitExpressionSyntax expression => expression.Expression,

				UsingStatementSyntax { AwaitKeyword.RawKind: not 0 } statement => statement.Expression
					?? statement.Declaration?.Variables.FirstOrDefault()?.Initializer?.Value,

				LocalDeclarationStatementSyntax { AwaitKeyword.RawKind: not 0 } declaration => declaration
					.Declaration.Variables.FirstOrDefault()
					?.Initializer?.Value,

				CommonForEachStatementSyntax { AwaitKeyword.RawKind: not 0 } loop => loop.Expression,
				_ => null,
			};

			if (awaited is null)
				continue;

			yield return ($"{file.Path}: {EnclosingMember(node)}", Classify(awaited));
		}
	}

	private static AwaitContextKind Classify(ExpressionSyntax awaited)
	{
		ExpressionSyntax expression = awaited;

		while (expression is ParenthesizedExpressionSyntax parenthesized)
			expression = parenthesized.Expression;

		if (
			expression is InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax { Name.Identifier.ValueText: "ConfigureAwait" } } call
		)
		{
			return call.ArgumentList.Arguments.FirstOrDefault()?.Expression switch
			{
				LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.TrueLiteralExpression) => AwaitContextKind.CapturesContext,
				LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.FalseLiteralExpression) => AwaitContextKind.LeavesContext,
				_ => AwaitContextKind.Computed,
			};
		}

		return AwaitContextKind.Unstated;
	}

	private static string Describe(AwaitContextKind kind)
	{
		return kind switch
		{
			AwaitContextKind.LeavesContext => "ends in ConfigureAwait(false)",
			AwaitContextKind.Computed => "ends in ConfigureAwait with a computed argument",
			_ => "states no ConfigureAwait",
		};
	}

	/// <summary>
	/// The type and the member that contain the node, as <c>Type.Member</c>, where a constructor is <c>.ctor</c>.
	/// </summary>
	private static string EnclosingMember(SyntaxNode node)
	{
		TypeDeclarationSyntax? type = node.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();

		string member =
			node.Ancestors()
				.Select(ancestor =>
					ancestor switch
					{
						MethodDeclarationSyntax method => method.Identifier.ValueText,
						ConstructorDeclarationSyntax => ".ctor",
						PropertyDeclarationSyntax property => property.Identifier.ValueText,
						OperatorDeclarationSyntax => "operator",
						_ => null,
					}
				)
				.FirstOrDefault(name => name is not null)
			?? "<member>";

		return $"{(type is null ? string.Empty : ProductSyntax.NameOf(type))}.{member}";
	}

	[GeneratedRegex(@"^dotnet_diagnostic\.CA2007\.severity\s*=\s*(warning|error)\s*$", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
	private static partial Regex Ca2007Severity();

	private enum AwaitContextKind
	{
		/// <summary>The await states no ConfigureAwait.</summary>
		Unstated,

		/// <summary>The await ends in <c>ConfigureAwait(true)</c>.</summary>
		CapturesContext,

		/// <summary>The await ends in <c>ConfigureAwait(false)</c>.</summary>
		LeavesContext,

		/// <summary>The await ends in <c>ConfigureAwait</c> with an argument that is no literal.</summary>
		Computed,
	}
}
