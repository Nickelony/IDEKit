# File operations guide

`Nickelony.Toolkit.FileOperations` creates, renames, moves, copies and deletes files and folders for any
application. It plans each operation before it touches the disk, settles name conflicts once, lets a document store
join each step, and records every operation in an undo history. The package draws nothing and references no tree
list, no drag and drop and no UI framework, so a menu command or a script can use it alone. The
[tree list guide](TreeListGuide.md#files) shows the file tree that runs on it.

## Example

```csharp
using Nickelony.Toolkit.FileOperations;

var service = new FileOperationService(LocalWritableFileTreeFileSystem.Instance);

// "a/b/c.txt" creates both folders and the file as one undoable operation.
await service.CreateAsync(@"C:\Projects\Sample", "a/b/c.txt", isFolder: false);
await service.RenameAsync(@"C:\Projects\Sample\a\b\c.txt", "d.txt");
await service.TransferAsync([@"C:\Projects\Sample\a\b\d.txt"], @"C:\Projects\Sample", FileTransferMode.Move);

await service.History.UndoAsync();
```

## Plans

- **A plan comes first.** `FileOperationPlanner` returns a `FileOperationPlan`, the steps of an operation or the
  reason it is refused, reading the disk and changing nothing. `FileOperationService` carries the steps out one at a
  time and stops at the first that fails, is refused or is canceled.
- **Planning runs on the calling thread, and the steps run on a pool thread.** The folder listings of a plan and of the
  conflict check run on the thread of the caller before the first await, so a slow or remote file system blocks the
  caller there, and a conflict resolver may show a dialog. The steps, the participants and the trash run on a pool
  thread.
- **A plan is made at the call, before the operation waits for its turn.** A service runs one operation at a time,
  so an operation that waited runs the plan it made then: a step that an earlier operation made impossible fails,
  such as the creation of a file that the operation before it created, and a delete takes what the folder holds
  when it runs.
- **A refusal or a warning is a `FileOperationIssue`.** Its severity is `Error` when the plan has no steps and
  `Warning` when the plan runs and the user should read the message, such as a nested file that kept its name.
- **A creation follows the syntax of code editors.** `a/b/c.txt` creates the folders that are missing and the file,
  both slashes separate on every system, a trailing slash makes the last segment a folder, and a leading slash, a
  segment of dots and a segment that is a file in the middle are refused. A name is never trimmed.
- **A name is checked per file system.** `FileNamePolicy` has a preset for each `FileNameStyle`, Windows, Linux, macOS
  and a portable one: it refuses the reserved device names and a trailing dot on Windows, counts bytes on Linux, warns
  about the colon on macOS, and compares names by the case and normalization rules of the system. A check on each key press
  of an edit box reads each folder through `FileOperationPlanner.WithListingCache`, and the operation plans again
  against the disk.
- **The disk is a seam.** `IWritableFileTreeFileSystem` adds the changing members to the reading ones of
  `Nickelony.Toolkit.FileEnumeration`, so a host with a virtual or remote file system supplies its own, and
  `LocalWritableFileTreeFileSystem` works on the local disk.

## Move, copy and conflicts

`FileTransferMode.Move` moves the items and `FileTransferMode.Copy` copies them. A move, a copy and a delete act on
the roots of the paths given: an item below another given item goes along with it. A folder is never moved or copied
into itself, and a move into the folder the item is in changes nothing. The same holds when a link, a junction or a
`subst` drive gives that folder another path, so an item is never asked about as a conflict with itself.

`FileOperationService` collects the items that land on existing ones and asks the `IFileConflictResolver` a single
time. The answer, given per item as a `FileConflictPolicy`, is to keep both under the next free name, skip,
overwrite or cancel. An item never overwrites another item of the same call and keeps both then, whatever its answer:
the second of two items of one name does, and so does a folder that would replace one that holds another of the items.
With no resolver, every conflict keeps both. Overwrite replaces a folder as a whole for a copy and for a move alike: a
file of the old folder that the new one lacks is gone. A keep-both name appends " copy" to the whole name of a folder,
so `my.folder` becomes `my.folder copy`, and puts it before the extension of a file.

A host that asks the user once for all the conflicts passes a `SingleAnswerConflictResolver` with the callback that
shows the question. The resolver gives every conflict that answer, so the list never has the wrong length, which would
cancel the operation without a word. A host that answers each conflict on its own implements `IFileConflictResolver`.

## When a step fails

A step fails with any exception that the file system or the trash throws. The operation stops there, and the steps
before it stay in the result and in the undo history, so a delete of three items whose third fails can be undone for the
first two.

`LocalWritableFileTreeFileSystem` handles a failed step by its kind:

- **A copy removes what it started.** A failed copy of a folder deletes the partial copy and puts a replaced folder
  back, so the path of the copy is free again. A file that another program put into the partial copy stays.
- **A move across volumes refuses a folder that holds a link.** A link does not move to another volume, because
  creating it again there can need a privilege and can point outside the moved folder, and the delete of the original
  would remove it. The step fails before anything changes, and the message names the link. A move on one volume keeps
  its links.
- **A move across volumes keeps the copy when the delete of the original fails.** The original can be partly deleted by
  then, so the copy is the only whole one, and the message names both folders. By then, a folder that the move replaced is
  already gone, because the copy stands in its place. The step reports `Failed` with no completed step, so
  `FoldersChanged` is not raised although the copy is on the disk, and a retry after the lock is released keeps both
  under the next free name. The step ends the same way when another program writes a file of the original after it was
  copied: that file stays in the old folder with its newer text.
- **A copy reads every folder it copies.** A folder that the user may not list fails the copy and removes the
  partial copy, instead of leaving that folder empty.
- **A delete of a folder is not undone halfway.** A delete that fails because another program holds a file, a permanent
  one or the trash of another volume, leaves the files it deleted before that file deleted, and reports `Failed` with
  no completed step, so the history keeps no entry and `FoldersChanged` is not raised. The host reloads the folder.
  The undo of a move across volumes and of a trashed delete can end the same way, and so can the undo of a copy, which
  keeps its entry, so a second undo takes the rest.

A delete clears the read-only attribute of a file that refuses it and removes the links of the folder, then tries again,
as a file manager does. It removes a link as the item it is, so it never follows a link, and the target of a link is
neither deleted nor changed. A move or a copy that replaces a link takes its place in the same way.

## Nested files

`FileNestingPolicy` lists `FileNestingRule` values that each give a parent name and the names that nest under it:
`*.razor` with `${capture}.razor.cs` puts `Counter.razor.cs` under `Counter.razor`, where the `*` matches at least one
character and `${capture}` repeats it. A parent without a `*`, such as `appsettings.json`, names one file, and a child
may use `*` for any text, as in `appsettings.*.json`. `FileNestingPolicy.Default` covers .NET markup and designer files,
T4 templates, the outputs of TypeScript, JavaScript and the style preprocessors, the environment files of
`appsettings.json` and the lock files of `package.json`, and a host adds rules to `FileNestingPolicy.DefaultRules`.
Nesting is one level: a file whose parent is nested goes under that parent's parent, a file with two parents goes under
the one of the earlier rule, and files whose parents go round in a circle nest under none.

The service accepts the same policy as a file tree does, and renaming
`Counter.razor` to `Clicker.razor` also renames `Counter.razor.cs` and the files nested under that, as one undoable
operation. A nested file whose new name is taken or invalid keeps its name and the plan warns, and a file that a rule
names without a capture, such as `package-lock.json`, stays. A move, a copy and a delete act on the items given, so a
host that wants the nested files along passes them too. The [tree list guide](TreeListGuide.md#files) shows how the
rows nest.

## Participants

An `IFileOperationParticipant` sees each step before and after it runs and can refuse it. An editor host keeps open
documents in step with a rename and keeps unsaved ones from a delete, and the package knows no store. The members run
on a pool thread, one step at a time, in the order of registration. A service runs one operation at a time, and the undo
and the redo of its entries wait for it too, so a participant is called by one operation at a time and needs no lock
for that. Only `CheckAsync` can be called while another operation runs: an undo and a redo ask it for all their steps
before the first one runs, so a participant that answers it refuses them while everything is as it was. It has a
default that knows nothing against a step. A participant does not start an operation, an undo or a redo of the same
service and wait for it, because the call would wait for the run the participant is in. The undo and the redo of an
entry call the participants too. The service refuses an operation at the call, awaited or not: the returned task
faults with `InvalidOperationException` before anything runs. It refuses an undo or a redo, which keeps its entry,
when the participant awaits it, and also when it does not and the participant is inside an undo or a redo of the
service. An undo or a redo that a participant inside an operation starts and does not await is checked only when its
entry runs, so it is refused while the run lasts and runs after the run ends. A handler of `UndoHistory.Changed` that
the record of an entry raises runs inside the run too, so the same holds there. A host that wants an operation to
follow the current one without waiting for it starts it where the execution context does not flow, such as in
`Task.Run` under `ExecutionContext.SuppressFlow`.
`Nickelony.CodeKit.Documents.Views.FileOperations` supplies the participant and the file system for a host with a
`Nickelony.CodeKit.Documents` store: a move or a delete goes through the view coordinator, so the document is re-keyed
and its views follow or close, and a delete that would lose unsaved text, edits that a view has not published
included, is refused.

## The trash

`DeleteAsync` hands each item to the `IFileTrash` that the service was given, and `DeletePermanentlyAsync` deletes for
good. `FolderFileTrash` keeps the items in a folder, one subfolder for each delete, which should lie outside any folder
a file tree shows. Restoring an item from the recycle bin of a system needs native code for each system, so the package
leaves that to a host that implements `IFileTrash` over it. The [recycle bin guide](RecycleBinGuide.md) describes the
send to the recycle bin of Windows that such a host can use, with the path of the item in the bin as the token. A
participant sees a trashed delete as a `Delete` step with `ToTrash` set, and its undo as a `Restore` step.

A host that sends a delete to the recycle bin but has no restore does not implement `IFileTrash` with a `CanRestore`
that answers `false`, because the service then records an undo that only reports the item gone. It derives from
`WritableFileTreeFileSystemDecorator`, which forwards every member of `IWritableFileTreeFileSystem` to an inner file
system, overrides `Delete`, and gives the service no trash:

```csharp
[SupportedOSPlatform("windows")]
sealed class RecycleBinFileSystem(IWritableFileTreeFileSystem inner) : WritableFileTreeFileSystemDecorator(inner)
{
    public override void Delete(string path, bool onlyIfEmpty)
    {
        // The undo of a creation passes onlyIfEmpty, and an item that holds nothing needs no bin.
        if (onlyIfEmpty)
        {
            Inner.Delete(path, onlyIfEmpty);
            return;
        }

        RecycleResult result = ShellRecycleBin.Recycle(path);

        // An outcome that a later version adds counts as an item that is not in the bin, and so does Unknown.
        if (result.Outcome is not (RecycleOutcome.Recycled or RecycleOutcome.LocationUnknown))
            throw result.Failure as IOException ?? new IOException($"'{path}' could not be recycled.", result.Failure);
    }
}

FileOperationService service = OperatingSystem.IsWindows()
    ? new FileOperationService(new RecycleBinFileSystem(LocalWritableFileTreeFileSystem.Instance))
    : new FileOperationService(LocalWritableFileTreeFileSystem.Instance);
```

The service plans such a delete as a delete for good, so each one is a barrier in the undo history. The `Delete`
override also runs for the undo of a copy, once for each file of a copied folder. `LocationUnknown` means that the item
left its place, which is what a delete needs.

An override that counts more files as empty, such as a new level that holds only its header, overrides
`GetFileLength` too and answers 0 for such a file. The check of the undo of a creation asks for the length and
blocks the undo before `Delete` is called.

## Undo

`FileOperationService.History` is an `UndoHistory` of [`Nickelony.Toolkit.Undo`](UndoGuide.md), the one history type of
the toolkit. A host passes the history of its tracker to the service, so the operations undo in the order of the
typing and the commands around them, and a service built without one creates its own. The service records each
operation in the group that is open in the calling flow, so an operation that a command runs is a part of the step of
that command.

- **Undo reverts what ran.** The service records the inverse steps of a creation, a rename, a move, a copy and a
  delete into the trash as an entry of its history.
- **Each item of an operation has an entry of its own.** A move of ten items is one step, a group with ten
  entries. An item that is gone since leaves the step like [a part that a group
  lost](UndoAuthorsGuide.md#a-group-that-lost-a-part): the undo takes back the other nine and answers
  `Incomplete` with a message that names the missing item. When all items are gone, the undo is refused and
  the history drops the step. An item that is only in the way, such as one in use, still refuses the whole
  step, and when one item fails in the middle, the items before it go back.
- **A copy goes back only as it was.** A copy with unsaved text refuses the undo before anything runs, when
  the participant [answers `CheckAsync`](#participants). An undo that stops in the middle, such as at a copy
  that a participant refuses only when its turn comes, copies the items again whose copies it deleted. An
  original that was edited since gives another copy, so the undo then ends as `Failed` and names what is gone.
  A redo that the user asks for copies what the original holds by then.
- **An entry names its paths.** They are the [places](UndoAuthorsGuide.md#choosing-places) of the step, and a
  folder covers what it holds, so an author can undo a rename while a later operation of another author
  touched other paths.
- **An operation can name its author.** `CreateAsync`, `RenameAsync`, `TransferAsync` and `DeleteAsync` take an
  `author`, and the entry belongs to that one: `service.RenameAsync(path, "b.txt", author: "ada")`. A call without it,
  such as one of a file tree, belongs to the author that has no name. Inside an open group, the entry belongs to the
  author of the group.
- **A barrier replaces an entry that cannot revert.** A permanent delete and a move that overwrites record a barrier for
  their paths, because an undo of an older entry there would act on a state that is gone. The entries of other paths
  stay.
- **The undo of a copy keeps what was changed in the copy.** It deletes the copy, so the entry blocks it once
  a file of the copy was edited or something was added to it, such as a file or a link. A file counts as
  unchanged while it has the length and the write time that its source had when it was copied, or the content
  that its source has now, so an edit that was taken back does not block. A copy that nobody changed goes also
  when its source was edited or deleted since, so the text that the source had at the time of the copy goes
  with it. The check is made again right before the copy is deleted, and once more for each file right before
  its own delete. A file that another program changes in the middle stays with the folders above it, the undo
  is refused, and a later one takes the rest. Only a write in the moment between the last look at a file and
  its delete goes unseen, because no system offers the two as one call.
- **The undo of a copy follows no link.** A copy counts as changed when a link took its place or that of a
  folder in it. It counts as changed as well when a link makes the copy and its source one place, such as a
  source that was replaced by a link to its copy, because then the copy is the only one there is. The undo is
  blocked until the link is gone, and `UndoHistory.Discard` drops the step of a link that stays.
- **The undo of a creation can be blocked.** It deletes only an empty item, so the entry blocks it while the
  file has content or the folder holds something else, and runs once that is gone. A link that took the place
  of the item blocks it too, whatever the link leads to. The undo of a command that created and filled a file
  with two tools empties it only in a document that is open for it, so the message asks to close that
  document. One [workspace edit](DocumentViewsEditsGuide.md#undoing-an-edit-across-files) that does both goes
  back with the document open.
- **A step is checked as a whole before its first entry runs.** An operation can build on another entry of its group, such
  as the rename of a file that the group created or edited. So each check judges the disk as the entries before it will
  leave it, which a [`FileForecast`](LocalPathsGuide.md#what-a-step-will-leave) tells. The operations, the workspace
  edits and the text entries of documents all tell it what they do, and an entry of a host does when it implements
  `IForeseeableFileChange`. Beside an entry that tells nothing, only what changed after the step ended blocks the
  operation, because the rest can be the work of that entry. Each operation is checked again when its turn comes, and an
  obstacle that only then shows fails the step halfway.
- **An entry of a host that writes files has to say so.** Such an entry writes its old text over whatever it
  finds, also over a text that a person typed since, unless it [checks the
  content](UndoAuthorsGuide.md#entries-that-check-the-content). Without `IForeseeableFileChange`, the checks of
  the group cannot follow what it writes either. When a group creates or copies an item, such an entry writes
  it, and a workspace edit of the group renames, moves or deletes it as well, the undo is refused although
  nobody changed the item since, and a later undo is too. It changes nothing on the disk. An entry that
  implements the interface avoids that, and [`Discard`](UndoAuthorsGuide.md#several-histories) gives up such a
  step with the older ones that it was made over.
- **The check does not ask about text that the step itself leaves unsaved.** The undo and the redo of a text leave the
  document that a view shows unsaved, and the user saves it. A copy later in the same group then takes what the file
  on the disk holds, and a delete that a participant refuses because of the unsaved text fails the step halfway. A
  command that edits a shown file, saves it and copies or deletes it records a step for the edit and another one for
  the file.
- **An item in use blocks the undo and the redo that would move or delete it,** and so does a folder that may not take
  the item that goes to it. The check asks the file system
  through `IWritableFileTreeFileSystem.FindHeldItem`, so a group is refused before its first entry runs. The
  local file system asks [`HeldItemProbe`](LocalPathsGuide.md#items-in-use), and a file system of a host that
  does not implement the member finds the obstacle when the step runs.
- **The undo of a trashed delete can be blocked.** It waits while the name or the folder above it is taken or gone, and
  it is obsolete, so the history drops the entry, once the trash lost the item.
- **The undo of a rename or a move is obsolete once its item is gone.** The history drops the entry, also when
  the undo of a delete in another history would bring the item back. A host that offers both undoes the delete
  first. A step that also changed a text waits instead, because the text [waits for its
  file](DocumentViewsHistoryGuide.md#undo-and-redo-of-a-document).
- **An item on a drive that is away is not gone.** While the root of its drive or share is missing, such as
  `E:\` or `\\server\share`, the undo is refused and the entry stays. A system that mounts a drive into a
  folder, such as Linux, shows the same as for a deleted item, so there the entry goes.
- **An operation that is still running decides nothing for good.** An item can be gone because the operation in front of
  the undo moved it, and the undo of that operation brings it back. The undo is then refused and the entry stays.

An undo or a redo of an operation ends in one of three ways that the [undo guide](UndoGuide.md#barriers-and-failures)
describes: a run that was canceled before its first step is `Canceled`, one whose first step was refused or failed is
`Refused` and keeps the entry, and one that stopped after a step is `Failed` and sets a barrier, because the disk was
changed halfway. A first step that failed leaves the disk as it was, except the undo of a copied folder that
[stops halfway](#when-a-step-fails), and the move of a folder whose original cannot be removed. The
[undo history design](UndoHistoryDesign.md) records the reasons.

## Reporting changes

`FoldersChanged` carries a `FoldersChangedEventArgs` with the folders an operation, an undo or a redo touched,
the items that appeared and disappeared, and the steps that ran. An operation raises it once. The undo and the
redo of an operation with several items raise it once for each item, so a handler that reads a large folder
collects the calls. It is raised on the thread that ran the operation, a pool thread, so a host that updates a
window from it marshals to its UI thread. A file tree reloads the folders from it, and a second view of a
folder does the same.

A handler that throws changes no outcome, because the change is made and recorded by then, and the handlers after it
still run. The exception goes to the `reportFault` that the host passes to the constructor, together with the other
faults that no result carries: the rollback of a participant, and a file system or a trash that failed with an
exception of another type than `IOException`, `UnauthorizedAccessException` or `NotSupportedException`.

## Translating the texts

Every text that a user reads comes from a `FileOperationMessages` record: the reasons of a refused name or plan, the
warnings, the cancellation, the reasons that an undo is blocked, the failures of the local file system, the hints and
rejections of a file tree drop, and the labels of the plans. A label is the title that the undo history shows, so it is
a text too. A host starts from `FileOperationMessages.Default`, which holds the English texts, and passes its own record
to the service once:

```csharp
var messages = FileOperationMessages.Default with
{
    BlankName = localizer["Files.BlankName"],
    AlreadyExistsInFolderFormat = localizer["Files.Exists"],       // "\"{0}\" already exists in this folder."
    MoveItemsLabelFormat = localizer.GetPluralText("Files.MoveItems"), // the plural forms of "Move {0} items"
    UndoLabelFormat = localizer["Files.Undo"],                     // "Undo {0}"
};

var disk = new LocalWritableFileTreeFileSystem(messages);
var service = new FileOperationService(disk, messages: messages);
```

- **A format holds `{0}`, `{1}` and `{2}`.** Each member documents what its placeholders hold, a name, a path, a
  count or the message of another failure. A format that is no composite format string, or that names a
  placeholder past the arguments its call supplies, is refused when it is assigned, so a mistyped index never throws
  where the text is shown.
- **A text that counts items is a `PluralText`.** `CopyItemsLabelFormat`, `MoveItemsLabelFormat`,
  `DeleteItemsLabelFormat` and `ItemCountFormat` hold one composite format per plural form of the language, so a
  language with three forms words 2, 5 and 22 items correctly. `{0}` is the count, and `Other` is required. The
  [localization guide](LocalizationGuide.md#plural-texts-of-a-record) shows how `Localizer.GetPluralText` builds one.
- **The service shares its record.** The planner, the runner and the undo entries of the service use it, and a
  `FileTreePolicy` over the service reads its hints and rejections from `FileOperationService.Messages`. A standalone
  `FileOperationPlanner` and `FileNamePolicy.Validate` take the record as an argument.
- **The file system words its own failures.** `LocalWritableFileTreeFileSystem` takes the record in its constructor,
  because it throws the `IOException` whose message the result carries. A file system that a host implements words its
  own failures.
- **A new language needs a new service.** The service, its planner and `LocalWritableFileTreeFileSystem` take the
  record at construction and have no setter, so a host that changes the language creates them again, and passes its
  `UndoHistory` to the new service to keep the entries. A plan label is stored in the undo history when the
  operation runs, so an entry keeps the language it was recorded in.
- **The document adapter has its own record.** `DocumentFileOperationMessages` of
  `Nickelony.CodeKit.Documents.Views.FileOperations` holds the failures of `DocumentWritableFileTreeFileSystem` and
  the refusals of `DocumentFileOperationParticipant`. Its `UnsavedOthersFormat` is a `PluralText` as well, whose `{0}` is
  the number of the other documents and whose `{1}` is the name of the first. The file system defaults its inner file
  system to the English `LocalWritableFileTreeFileSystem.Instance`, so a host that translates passes
  `new LocalWritableFileTreeFileSystem(messages)` as the inner file system and its own `DocumentFileOperationMessages`.
- **A refusal from a participant of the host keeps the host's words.** The result carries that message as it is.
