using System.Globalization;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.Documents.Views.Editing;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.TextFiles;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Runs every short sequence of changes that a workspace edit can make to one file, undoes and redoes it, and compares
/// the files and the folders on disk after each call with what they were at that point.
/// </summary>
[TestClass]
public sealed class WorkspaceEditSequenceTests
{
	private const int Length = 3;

	// The edit makes the folder of this file.
	private const string NameInNewFolder = "new/m.lua";

	private static readonly string[] s_names = ["a.lua", "m.lua", NameInNewFolder];

	private static readonly DocumentOpenOptions s_openOptions = new()
	{
		NoBomEncodings = [TextEncoding.Utf8],
		NewFileFormat = TestSnapshots.FileFormat,
	};

	public required TestContext TestContext { get; set; }

	private enum ChangeKind
	{
		Text,
		Create,
		CreateOver,
		Empty,
		Delete,
		Rename,
		RenameOver,
		RenameIntoNewFolder,
		RenameFolder,
	}

	/// <summary>Who knows the file before the first change.</summary>
	public enum Tracking
	{
		None,
		Store,
		RecordingView,
	}

	[TestMethod]
	[DataRow(true, true, Tracking.None)]
	[DataRow(true, true, Tracking.Store)]
	[DataRow(true, true, Tracking.RecordingView)]
	[DataRow(true, false, Tracking.None)]
	[DataRow(true, false, Tracking.Store)]
	[DataRow(true, false, Tracking.RecordingView)]
	[DataRow(false, true, Tracking.None)]
	[DataRow(false, true, Tracking.Store)]
	[DataRow(false, true, Tracking.RecordingView)]
	[DataRow(false, false, Tracking.None)]
	[DataRow(false, false, Tracking.Store)]
	[DataRow(false, false, Tracking.RecordingView)]
	public async Task EverySequenceOfChangesToAFile_UndoesAndRedoes(bool isOneEdit, bool closesDocuments, Tracking tracking)
	{
		List<string> failures = [];

		foreach (Step[] sequence in ListSequences())
		{
			// The deletion of a document closes its view, and with it goes what only the document can take back.
			if (tracking == Tracking.RecordingView && !isOneEdit && Array.Exists(sequence, step => step.Kind is ChangeKind.Delete or ChangeKind.RenameOver))
				continue;

			if (await RunAsync(sequence, isOneEdit, closesDocuments, tracking) is { } failure)
				failures.Add($"{string.Join(", ", sequence.Select(step => $"{step.Kind} {step.Name}"))}: {failure}");
		}

		Assert.IsEmpty(failures, $"{failures.Count} sequences failed, such as\n{string.Join('\n', failures.Take(20))}");
	}

	private async Task<string?> RunAsync(Step[] sequence, bool isOneEdit, bool closesDocuments, Tracking tracking)
	{
		using var directory = new TemporaryFolder();
		string[] folders = [Path.Combine(directory.Path, "lib"), Path.Combine(directory.Path, "src")];

		_ = Directory.CreateDirectory(folders[0]);
		File.WriteAllText(Path.Combine(folders[0], "a.lua"), "return 1\n");

		await using var store = new DocumentStore(new LocalDocumentFileSystem());
		var dispatcher = new FakeUiDispatcher();
		await using var coordinator = new DocumentViewCoordinator(store, dispatcher);
		using var histories = new DocumentHistoryTracker(coordinator);

		string first = Path.Combine(folders[0], "a.lua");

		if (tracking == Tracking.Store)
			await coordinator.OpenAsync(first, s_openOptions, TestContext.CancellationToken);

		if (tracking == Tracking.RecordingView)
		{
			var view = new RecordingWindowView("editor", dispatcher);

			await coordinator.OpenWithViewAsync(first, view, s_openOptions, TestContext.CancellationToken);
			view.Join(histories);
		}

		int folder = 0;
		int line = 0;
		List<WorkspaceChange[]> edits = [.. sequence.Select(step => new[] { ToChange(step) })];

		if (isOneEdit)
			edits = [[.. edits.SelectMany(edit => edit)]];

		List<string> states = [ReadFiles(store, directory.Path)];

		foreach (WorkspaceChange[] edit in edits)
		{
			var applier = new WorkspaceEditApplier(
				coordinator,
				new WorkspaceEditApplierOptions
				{
					OpenOptions = s_openOptions,
					SaveUnattachedDocuments = true,
					CloseSavedOpenedDocuments = closesDocuments,
					Histories = histories,
					UndoDescription = $"Edit {states.Count}",
				}
			);

			WorkspaceEditApplyResult applied = await applier.ApplyAsync(new WorkspaceEdit(edit), TestContext.CancellationToken);

			if (!applied.Succeeded || applied.FailedSaves.Count > 0)
				return $"the edit did not apply: {applied.Outcome} {applied.Failure?.Message}";

			states.Add(ReadFiles(store, directory.Path));
		}

		// Every step is found from the files, as a user finds it who looks at one of them. The last round has a view on each file.
		for (int round = 0; round < 3; round++)
		{
			foreach (string path in round == 2 ? Directory.GetFiles(directory.Path, "*", SearchOption.AllDirectories) : [])
			{
				if (coordinator.GetAttachedViews(DocumentUri.FromLocalPath(path)).Count == 0)
					await coordinator.OpenWithViewAsync(path, new RecordingWindowView(path, dispatcher), s_openOptions, TestContext.CancellationToken);
			}

			for (int done = edits.Count; done > 0; done--)
			{
				if (states[done] != states[done - 1] && await RunNextAsync(redo: false, number: done, expected: states[done - 1]) is { } failure)
					return $"undo {done}: {failure}";
			}

			for (int done = 0; done < edits.Count; done++)
			{
				if (states[done] != states[done + 1] && await RunNextAsync(redo: true, number: done + 1, expected: states[done + 1]) is { } failure)
					return $"redo {done + 1}: {failure}";
			}
		}

		return null;

		async Task<string?> RunNextAsync(bool redo, int number, string expected)
		{
			UndoHistory[] known =
			[
				.. folders
					.SelectMany(path => s_names.Select(name => Path.Combine(path, name)).Prepend(path))
					.Select(path => histories.TryGetHistory(DocumentUri.FromLocalPath(path), out UndoHistory? history) ? history : null)
					.OfType<UndoHistory>()
					.Distinct(),
			];

			UndoStep? next = known
				.Select(history => redo ? history.NextRedo : history.NextUndo)
				.OfType<UndoStep>()
				.FirstOrDefault(step => step.Description == $"Edit {number}");

			if (next is null)
				return $"no step; {string.Join(", ", known.Select(history => history.BarrierDescription))}";

			UndoResult result = redo
				? await next.History.RedoAsync(next, TestContext.CancellationToken)
				: await next.History.UndoAsync(next, TestContext.CancellationToken);

			if (result.Outcome != UndoOutcome.Applied)
				return $"{result.Outcome} {result.Message}";

			string actual = ReadFiles(store, directory.Path);
			return actual == expected ? null : $"the files are {actual} and not {expected}";
		}

		WorkspaceChange ToChange(Step step)
		{
			DocumentUri Of(string name) => DocumentUri.FromLocalPath(Path.Combine(folders[folder], name));

			switch (step.Kind)
			{
				case ChangeKind.Text:
					string text = string.Create(CultureInfo.InvariantCulture, $"-- {++line}\n");
					return new TextDocumentEdit(Of(step.Name), [new TextEdit(new TextPositionRange(new TextPosition(0, 0), new TextPosition(0, 0)), text)]);

				case ChangeKind.Create:
					return new CreateFile(Of(step.Name));

				case ChangeKind.CreateOver or ChangeKind.Empty:
					return new CreateFile(Of(step.Name)) { Overwrite = true };

				case ChangeKind.Delete:
					return new DeleteFile(Of(step.Name));

				case ChangeKind.Rename:
					return new RenameFile(Of(step.Name), Of(step.Name == "a.lua" ? "m.lua" : "a.lua"));

				case ChangeKind.RenameIntoNewFolder:
					return new RenameFile(Of(step.Name), Of(NameInNewFolder));

				case ChangeKind.RenameOver:
					return new RenameFile(Of(step.Name), Of(step.Name == "a.lua" ? "m.lua" : "a.lua")) { Overwrite = true };

				default:
					folder = 1 - folder;
					return new RenameFile(DocumentUri.FromLocalPath(folders[1 - folder]), DocumentUri.FromLocalPath(folders[folder]));
			}
		}
	}

	// Follows which files exist, so every listed sequence is one that a language server can send.
	private static IEnumerable<Step[]> ListSequences()
	{
		return Extend([], ["a.lua"]);

		static IEnumerable<Step[]> Extend(Step[] sequence, HashSet<string> present)
		{
			if (sequence.Length > 0)
				yield return sequence;

			if (sequence.Length == Length)
				yield break;

			foreach (string name in s_names)
			{
				bool isInNewFolder = name == NameInNewFolder;
				string other = name == "a.lua" ? "m.lua" : "a.lua";
				string[] others = [.. present.Except([name])];
				List<(ChangeKind Kind, string[] After)> changes = [];

				if (present.Contains(name))
				{
					changes.Add((ChangeKind.Delete, others));
					changes.Add((present.Contains(other) ? ChangeKind.RenameOver : ChangeKind.Rename, [.. others.Union([other])]));

					if (!isInNewFolder)
						changes.AddRange([(ChangeKind.Text, [.. present]), (ChangeKind.Empty, [.. present])]);

					if (!present.Contains(NameInNewFolder))
						changes.Add((ChangeKind.RenameIntoNewFolder, [.. others, NameInNewFolder]));
				}
				else
				{
					changes.Add((isInNewFolder ? ChangeKind.CreateOver : ChangeKind.Create, [.. present, name]));
				}

				foreach ((ChangeKind kind, string[] after) in changes)
				{
					foreach (Step[] longer in Extend([.. sequence, new Step(kind, name)], [.. after]))
						yield return longer;
				}
			}

			foreach (Step[] longer in Extend([.. sequence, new Step(ChangeKind.RenameFolder, "lib")], present))
				yield return longer;
		}
	}

	// Reads what a user sees: the text of an open document, saved or not, and the files of all others.
	private static string ReadFiles(DocumentStore store, string directory)
	{
		return string.Join(
			" | ",
			Directory
				.GetFileSystemEntries(directory, "*", SearchOption.AllDirectories)
				.Order(StringComparer.Ordinal)
				.Select(path => Path.GetRelativePath(directory, path) + (Directory.Exists(path) ? "/" : $": {ReadText(path).ReplaceLineEndings("/")}"))
		);

		string ReadText(string path) =>
			store.TryGetSnapshot(DocumentUri.FromLocalPath(path), out DocumentSnapshot? snapshot) ? snapshot.Content : File.ReadAllText(path);
	}

	private sealed record Step(ChangeKind Kind, string Name);
}
