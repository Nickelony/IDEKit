using Nickelony.Toolkit.Localization;
using Nickelony.Toolkit.Undo;

namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Covers the places that word a message or a label through <see cref="FileOperationMessages"/>: the name rules,
/// the planner, the service with its undo history, and the local file system.
/// </summary>
[TestClass]
public sealed class FileOperationMessagesScenarioTests
{
	private static readonly FileOperationMessages s_german = FileOperationMessages.Default with
	{
		BlankName = "Der Name ist leer.",
		InvalidNameFormat = "\"{0}\" ist kein Name.",
		ForbiddenCharacterFormat = "Das Zeichen \"{0}\" ist verboten.",
		ReservedDeviceNameFormat = "\"{0}\" ist reserviert.",
		NameEndsWithDotOrSpace = "Kein Punkt am Ende.",
		NameTooLongFormat = "Hoechstens {0} Zeichen.",
		LeadingDotWarning = "Ein Punkt am Anfang versteckt das Element.",
		CopyNameFormat = "{0} Kopie{1}",
		CopyNumberedNameFormat = "{0} Kopie {1}{2}",
		LeadingSlash = "Kein Schraegstrich am Anfang.",
		NameRequired = "Gib einen Namen ein.",
		AlreadyExistsInFolderFormat = "\"{0}\" gibt es schon.",
		FileCannotHoldFormat = "\"{0}\" ist eine Datei und enthaelt \"{1}\" nicht.",
		RootCannotBeRenamed = "Eine Wurzel bleibt, wie sie ist.",
		SlashInRename = "Kein Schraegstrich im Namen.",
		FolderMissingFormat = "Der Ordner \"{0}\" fehlt.",
		CopyIntoItselfFormat = "\"{0}\" nicht in sich kopieren.",
		MoveIntoItselfFormat = "\"{0}\" nicht in sich verschieben.",
		OperationCanceled = "Abgebrochen.",
		CannotReplaceOtherKindFormat = "\"{0}\" ersetzt keine andere Art.",
		KeepsNameTakenFormat = "\"{0}\" bleibt, weil \"{1}\" existiert.",
		CreateLabel = "Erstellen",
		RenameLabel = "Umbenennen",
		CopyLabel = "Kopieren",
		MoveLabel = "Verschieben",
		CreateItemLabelFormat = "{0} erstellen",
		RenameItemLabelFormat = "{0} umbenennen",
		RenameToLabelFormat = "{0} in {1} umbenennen",
		CopyItemLabelFormat = "{0} kopieren",
		MoveItemLabelFormat = "{0} verschieben",
		CopyItemsLabelFormat = new PluralText("de", "{0} Elemente kopieren"),
		MoveItemsLabelFormat = new PluralText("de", "{0} Elemente verschieben"),
		DeleteItemLabelFormat = "{0} loeschen",
		DeleteItemsLabelFormat = new PluralText("pl", "{0} Elemente loeschen"),
		UndoLabelFormat = "{0} zuruecknehmen",
		ItemGoneFormat = "\"{0}\" ist weg.",
		AlreadyExistsFormat = "\"{0}\" ist schon da.",
		FolderNotEmptyFormat = "Der Ordner \"{0}\" ist nicht leer.",
		FileNotEmptyFormat = "Die Datei \"{0}\" ist nicht leer.",
	};

	private static readonly FileOperationMessages s_polish = FileOperationMessages.Default with
	{
		CopyItemsLabelFormat = PolishItems("Kopiuj"),
		MoveItemsLabelFormat = PolishItems("Przenies"),
		DeleteItemsLabelFormat = PolishItems("Usun"),
	};

	private readonly FakeWritableFileTree _tree = new(TestPaths.Root, ignoreCase: true);

	private FileOperationPlanner CreatePlanner(FileNestingPolicy? nesting = null) => new(_tree, FileNamePolicy.Windows, nesting, s_german);

	private FileOperationService CreateService(IFileConflictResolver? resolver = null) =>
		new(fileSystem: _tree, namePolicy: FileNamePolicy.Windows, conflictResolver: resolver, messages: s_german);

	private static PluralText PolishItems(string verb) =>
		new("pl", verb + " {0} elementu")
		{
			One = verb + " {0} element",
			Few = verb + " {0} elementy",
			Many = verb + " {0} elementow",
		};

	[TestMethod]
	public void Validate_WithoutMessages_ReportsTheEnglishTexts()
	{
		Assert.AreEqual(FileOperationMessages.Default.BlankName, FileNamePolicy.Windows.Validate(" ")!.Message);
		Assert.AreEqual(FileOperationMessages.Default.BlankName, FileNamePolicy.Windows.Validate(" ", FileOperationMessages.Default)!.Message);
	}

	[TestMethod]
	public void Validate_WithMessages_WordsEachIssueAndKeepsItsSeverity()
	{
		FileOperationIssue? blank = FileNamePolicy.Windows.Validate(" ", s_german);
		FileOperationIssue? dots = FileNamePolicy.Windows.Validate("..", s_german);
		FileOperationIssue? forbidden = FileNamePolicy.Windows.Validate("a:b", s_german);
		FileOperationIssue? reserved = FileNamePolicy.Windows.Validate("con.txt", s_german);
		FileOperationIssue? trailing = FileNamePolicy.Windows.Validate("a.", s_german);
		FileOperationIssue? tooLong = FileNamePolicy.Windows.Validate(new string('a', 256), s_german);
		FileOperationIssue? hidden = FileNamePolicy.Linux.Validate(".hidden", s_german);

		Assert.AreEqual("Der Name ist leer.", blank!.Message);
		Assert.AreEqual("\"..\" ist kein Name.", dots!.Message);
		Assert.AreEqual("Das Zeichen \":\" ist verboten.", forbidden!.Message);
		Assert.AreEqual("\"con.txt\" ist reserviert.", reserved!.Message);
		Assert.AreEqual("Kein Punkt am Ende.", trailing!.Message);
		Assert.AreEqual("Hoechstens 255 Zeichen.", tooLong!.Message);

		Assert.AreEqual("Ein Punkt am Anfang versteckt das Element.", hidden!.Message);
		Assert.AreEqual(FileOperationSeverity.Warning, hidden.Severity);
		Assert.AreEqual(FileOperationSeverity.Error, blank.Severity);
	}

	[TestMethod]
	public void GetUniqueName_WithMessages_UsesTheFormatsOfTheCopyNames()
	{
		HashSet<string> taken = ["datei.txt", "datei Kopie.txt"];

		Assert.AreEqual("datei Kopie 2.txt", FileNamePolicy.GetUniqueName("datei.txt", taken.Contains, isFolder: false, s_german));
		Assert.AreEqual("datei copy 2.txt", FileNamePolicy.GetUniqueName("datei.txt", new HashSet<string> { "datei.txt", "datei copy.txt" }.Contains));
	}

	[TestMethod]
	public void PlanCreate_WithMessages_WordsTheRefusalsAndTheLabel()
	{
		_ = _tree.AddFile("a.txt");

		FileOperationPlanner planner = CreatePlanner();

		FileOperationPlan slash = planner.PlanCreate(_tree.Root, "/x", isFolder: false);
		FileOperationPlan empty = planner.PlanCreate(_tree.Root, "", isFolder: false);
		FileOperationPlan exists = planner.PlanCreate(_tree.Root, "a.txt", isFolder: false);
		FileOperationPlan throughFile = planner.PlanCreate(_tree.Root, "a.txt/b.txt", isFolder: false);
		FileOperationPlan invalid = planner.PlanCreate(_tree.Root, "./x", isFolder: false);
		FileOperationPlan created = planner.PlanCreate(_tree.Root, "docs/readme.md", isFolder: false);

		Assert.AreEqual("Kein Schraegstrich am Anfang.", slash.Issue!.Message);
		Assert.AreEqual("Erstellen", slash.Label);
		Assert.AreEqual("Gib einen Namen ein.", empty.Issue!.Message);
		Assert.AreEqual("\"a.txt\" gibt es schon.", exists.Issue!.Message);
		Assert.AreEqual("\"a.txt\" ist eine Datei und enthaelt \"b.txt\" nicht.", throughFile.Issue!.Message);
		Assert.AreEqual("\".\" ist kein Name.", invalid.Issue!.Message);
		Assert.AreEqual("readme.md erstellen", created.Label);
	}

	[TestMethod]
	public void PlanRename_WithMessages_WordsTheRefusalsAndTheLabels()
	{
		string file = _tree.AddFile("a.txt");
		_ = _tree.AddFile("b.txt");
		FileOperationPlanner planner = CreatePlanner();

		FileOperationPlan root = planner.PlanRename(Path.GetPathRoot(file)!, "x");
		FileOperationPlan slash = planner.PlanRename(file, "x/y");
		FileOperationPlan blank = planner.PlanRename(file, " ");
		FileOperationPlan taken = planner.PlanRename(file, "b.txt");
		FileOperationPlan same = planner.PlanRename(file, "a.txt");
		FileOperationPlan renamed = planner.PlanRename(file, "c.txt");

		Assert.AreEqual("Eine Wurzel bleibt, wie sie ist.", root.Issue!.Message);
		Assert.AreEqual("Umbenennen", root.Label);
		Assert.AreEqual("Kein Schraegstrich im Namen.", slash.Issue!.Message);
		Assert.AreEqual("Der Name ist leer.", blank.Issue!.Message);
		Assert.AreEqual("\"b.txt\" gibt es schon.", taken.Issue!.Message);
		Assert.AreEqual("a.txt umbenennen", same.Label);
		Assert.AreEqual("a.txt in c.txt umbenennen", renamed.Label);
	}

	[TestMethod]
	public void PlanRename_OfAParentWhoseNestedFileMeetsATakenName_WarnsInTheWordsOfTheMessages()
	{
		FileNestingPolicy nesting = new(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive);
		string parent = _tree.AddFile("Counter.razor");

		_ = _tree.AddFile("Counter.razor.cs");
		_ = _tree.AddFile("Clicker.razor.cs");

		FileOperationPlan plan = CreatePlanner(nesting).PlanRename(parent, "Clicker.razor");

		Assert.AreEqual(FileOperationSeverity.Warning, plan.Issue!.Severity);
		Assert.AreEqual("\"Counter.razor.cs\" bleibt, weil \"Clicker.razor.cs\" existiert.", plan.Issue.Message);
	}

	[TestMethod]
	public void PlanTransfer_WithMessages_WordsTheLabelsAndTheRefusals()
	{
		string first = _tree.AddFile("a.txt");
		string second = _tree.AddFile("b.txt");
		string target = _tree.AddFolder("target");
		string folder = _tree.AddFolder("folder");
		FileOperationPlanner planner = CreatePlanner();

		FileOperationPlan moveOne = planner.PlanTransfer([first], target, FileTransferMode.Move);
		FileOperationPlan copyTwo = planner.PlanTransfer([first, second], target, FileTransferMode.Copy);
		FileOperationPlan moveTwo = planner.PlanTransfer([first, second], target, FileTransferMode.Move);
		FileOperationPlan copyOne = planner.PlanTransfer([first], target, FileTransferMode.Copy);
		FileOperationPlan missing = planner.PlanTransfer([first], _tree.PathOf("missing"), FileTransferMode.Move);
		FileOperationPlan intoItself = planner.PlanTransfer([folder], _tree.PathOf("folder/inner"), FileTransferMode.Move);

		Assert.AreEqual("a.txt verschieben", moveOne.Label);
		Assert.AreEqual("2 Elemente kopieren", copyTwo.Label);
		Assert.AreEqual("2 Elemente verschieben", moveTwo.Label);
		Assert.AreEqual("a.txt kopieren", copyOne.Label);

		Assert.AreEqual("Verschieben", missing.Label);
		Assert.AreEqual("Der Ordner \"missing\" fehlt.", missing.Issue!.Message);
		Assert.IsTrue(intoItself.IsRefused);
	}

	[TestMethod]
	public void PlanTransfer_OfAFolderIntoItself_UsesTheFormatOfTheModeAndAnOverwriteOfAnotherKindIsWorded()
	{
		string folder = _tree.AddFolder("folder");
		string inner = _tree.AddFolder("folder/inner");
		string file = _tree.AddFile("a.txt");
		_ = _tree.AddFolder("target/a.txt");
		string target = _tree.PathOf("target");
		FileOperationPlanner planner = CreatePlanner();

		Assert.AreEqual("\"folder\" nicht in sich kopieren.", planner.PlanTransfer([folder], inner, FileTransferMode.Copy).Issue!.Message);
		Assert.AreEqual("\"folder\" nicht in sich verschieben.", planner.PlanTransfer([folder], inner, FileTransferMode.Move).Issue!.Message);

		FileOperationPlan otherKind = planner.PlanTransfer(
			[file],
			target,
			FileTransferMode.Move,
			new Dictionary<string, FileConflictPolicy> { [file] = FileConflictPolicy.Overwrite }
		);

		Assert.AreEqual("\"a.txt\" ersetzt keine andere Art.", otherKind.Issue!.Message);

		FileOperationPlan canceled = planner.PlanTransfer(
			[file],
			target,
			FileTransferMode.Move,
			new Dictionary<string, FileConflictPolicy> { [file] = FileConflictPolicy.Cancel }
		);

		Assert.AreEqual("Abgebrochen.", canceled.Issue!.Message);
	}

	[TestMethod]
	public void PlanDelete_WithMessages_WordsTheLabel()
	{
		string first = _tree.AddFile("a.txt");
		string second = _tree.AddFile("b.txt");
		FileOperationPlanner planner = CreatePlanner();

		Assert.AreEqual("a.txt loeschen", planner.PlanDelete([first]).Label);
		Assert.AreEqual("2 Elemente loeschen", planner.PlanDelete([first, second]).Label);
	}

	[TestMethod]
	[DataRow(2, "elementy")]
	[DataRow(3, "elementy")]
	[DataRow(5, "elementow")]
	[DataRow(12, "elementow")]
	[DataRow(22, "elementy")]
	[DataRow(25, "elementow")]
	public void PlanTransferAndPlanDelete_InAPluralLanguage_PickTheFormOfTheCount(int count, string noun)
	{
		string[] files = [.. Enumerable.Range(0, count).Select(index => _tree.AddFile("file" + index + ".txt"))];
		string target = _tree.AddFolder("target");
		FileOperationPlanner planner = new(_tree, FileNamePolicy.Windows, null, s_polish);

		Assert.AreEqual("Kopiuj " + count + " " + noun, planner.PlanTransfer(files, target, FileTransferMode.Copy).Label);
		Assert.AreEqual("Przenies " + count + " " + noun, planner.PlanTransfer(files, target, FileTransferMode.Move).Label);
		Assert.AreEqual("Usun " + count + " " + noun, planner.PlanDelete(files).Label);
	}

	[TestMethod]
	public void CreateInverse_WithMessages_WordsTheLabelOfTheUndo()
	{
		FileOperationPlan? inverse = FileOperationPlanner.CreateInverse("a.txt erstellen", [new FileOperationStep(FileOperationStepKind.CreateFile, _tree.PathOf("a.txt"))], s_german);

		Assert.AreEqual("a.txt erstellen zuruecknehmen", inverse!.Label);
	}

	[TestMethod]
	public void Planner_WithoutMessages_ReportsTheEnglishLabels()
	{
		var planner = new FileOperationPlanner(_tree, FileNamePolicy.Windows);

		Assert.AreSame(FileOperationMessages.Default, planner.Messages);
		Assert.AreEqual("Create x", planner.PlanCreate(_tree.Root, "x", isFolder: false).Label);
		Assert.AreEqual("Create", planner.PlanCreate(_tree.Root, "/x", isFolder: false).Label);
	}

	[TestMethod]
	public void WithListingCache_KeepsTheMessagesOfThePlanner()
	{
		FileOperationPlanner cached = CreatePlanner().WithListingCache(TimeSpan.FromSeconds(1));

		Assert.AreSame(s_german, cached.Messages);
	}

	[TestMethod]
	public async Task CreateAsync_WithMessages_RecordsTheUndoEntryUnderTheWordedLabel()
	{
		FileOperationService service = CreateService();

		FileOperationResult result = await service.CreateAsync(_tree.Root, "n.txt", isFolder: false, cancellationToken: CancellationToken.None);

		Assert.IsTrue(result.Succeeded);
		Assert.AreSame(s_german, service.Messages);
		Assert.AreSequenceEqual(["n.txt erstellen"], [.. service.History.UndoSteps.Select(step => step.Description)]);
	}

	[TestMethod]
	public async Task CreateAsync_OfARefusedName_ReportsTheWordedReason()
	{
		FileOperationResult result = await CreateService().CreateAsync(_tree.Root, "/x", isFolder: false, cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Refused, result.Outcome);
		Assert.AreEqual("Kein Schraegstrich am Anfang.", result.Message);
	}

	[TestMethod]
	public async Task CreateAsync_WithACanceledToken_ReportsTheWordedCancellation()
	{
		using var source = new CancellationTokenSource();
		source.Cancel();

		FileOperationResult result = await CreateService().CreateAsync(_tree.Root, "n.txt", isFolder: false, cancellationToken: source.Token);

		Assert.AreEqual(FileOperationOutcome.Canceled, result.Outcome);
		Assert.AreEqual("Abgebrochen.", result.Message);
	}

	[TestMethod]
	public async Task TransferAsync_WhenTheResolverCancels_ReportsTheWordedCancellation()
	{
		string file = _tree.AddFile("a.txt");
		string target = _tree.AddFolder("target");
		_ = _tree.AddFile("target/a.txt");

		FileOperationResult result = await CreateService(new CancelingResolver()).TransferAsync([file], target, FileTransferMode.Move, cancellationToken: CancellationToken.None);

		Assert.AreEqual(FileOperationOutcome.Canceled, result.Outcome);
		Assert.AreEqual("Abgebrochen.", result.Message);
	}

	[TestMethod]
	public async Task UndoAsync_OfARenameWhoseResultIsGone_ReportsTheWordedReason()
	{
		FileOperationService service = CreateService();
		string file = _tree.AddFile("a.txt");

		_ = await service.RenameAsync(file, "b.txt", cancellationToken: CancellationToken.None);

		_tree.Delete(_tree.PathOf("b.txt"), onlyIfEmpty: false);

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual("\"b.txt\" ist weg.", undo.Message);
	}

	[TestMethod]
	public async Task UndoAsync_OfARenameWhoseOldNameIsTaken_ReportsTheWordedReason()
	{
		FileOperationService service = CreateService();
		string file = _tree.AddFile("a.txt");

		_ = await service.RenameAsync(file, "b.txt", cancellationToken: CancellationToken.None);

		_ = _tree.AddFile("a.txt");

		UndoResult undo = await service.History.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, undo.Outcome);
		Assert.AreEqual("\"a.txt\" ist schon da.", undo.Message);
	}

	[TestMethod]
	public void Delete_OfANonEmptyItemThatMayBeEmptyOnly_FailsInTheWordsOfTheLocalFileSystemMessages()
	{
		using TemporaryFolder directory = new("messages-");

		string folder = Path.Combine(directory.Path, "full");
		string file = Path.Combine(directory.Path, "full.txt");

		_ = Directory.CreateDirectory(folder);

		File.WriteAllText(Path.Combine(folder, "x.txt"), "x");
		File.WriteAllText(file, "content");

		var fileSystem = new LocalWritableFileTreeFileSystem(s_german);

		Assert.AreEqual($"Der Ordner \"{folder}\" ist nicht leer.", Assert.ThrowsExactly<IOException>(() => fileSystem.Delete(folder, onlyIfEmpty: true)).Message);
		Assert.AreEqual($"Die Datei \"{file}\" ist nicht leer.", Assert.ThrowsExactly<IOException>(() => fileSystem.Delete(file, onlyIfEmpty: true)).Message);

		Assert.AreEqual(
			$"The folder \"{folder}\" is not empty.",
			Assert.ThrowsExactly<IOException>(() => LocalWritableFileTreeFileSystem.Instance.Delete(folder, onlyIfEmpty: true)).Message
		);
	}

	[TestMethod]
	public void Copy_OfAFolderOntoAnExistingItem_FailsInTheWordsOfTheLocalFileSystemMessages()
	{
		using TemporaryFolder directory = new("messages-");

		string source = Path.Combine(directory.Path, "source");
		string destination = Path.Combine(directory.Path, "destination");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(destination);

		var fileSystem = new LocalWritableFileTreeFileSystem(s_german);

		Assert.AreEqual($"\"{destination}\" ist schon da.", Assert.ThrowsExactly<IOException>(() => fileSystem.Copy(source, destination, overwrite: false)).Message);
	}

	private sealed class CancelingResolver : IFileConflictResolver
	{
		public Task<IReadOnlyList<FileConflictPolicy>> ResolveAsync(IReadOnlyList<FileConflict> conflicts, CancellationToken cancellationToken) =>
			Task.FromResult<IReadOnlyList<FileConflictPolicy>>([.. conflicts.Select(_ => FileConflictPolicy.Cancel)]);
	}
}
