# Application updates guide

An application that updates itself replaces the files it runs from, so the processes that run from them must save their
work and exit first. This guide walks through the update of a desktop application with several executables in one
install, and names the two pieces the Toolkit adds to an updater such as [Velopack](https://docs.velopack.io): the
request to close of `Nickelony.Toolkit.SingleInstance` and the folder replacement of `Nickelony.Toolkit.AtomicFiles`. No
package of this repository references Velopack, because the updater downloads, stages and applies a release, and the
Toolkit only asks the running executables to leave and swaps a folder safely.

The example is Tomb Editor. Its four executables (`TombEditor.exe`, `TombIDE.exe`, `WadTool.exe` and `SoundTool.exe`) sit
in one folder today, and an installer written with NSIS puts them there.

## What Velopack does, and what it leaves open

These are the facts of the [Velopack documentation](https://docs.velopack.io) that the walkthrough relies on:

- **An install is a folder with a `current` folder and `Update.exe`.** The installer extracts the application to
  `%LocalAppData%\{packId}`, and `Setup.exe --installto <DIR>` picks another folder.
- **An update replaces the `current` folder.** On Windows, "only the `current` folder is replaced" during an update.
- **Files in `current` do not survive an update.** The documentation warns that "it's not safe to store settings, logs,
  etc in the `current` dir", and that settings kept beside the main binary "will be erased during updates".
- **Applying an update closes the application.** `ApplyUpdatesAndRestart` and `ApplyUpdatesAndExit` close the application
  before they install. `WaitExitThenApplyUpdates` waits for the application to exit, and "if your app has not exited
  within 60 seconds it will be killed".
- **Other processes of the install are at risk.** Running several instances can make "the update fail or those other
  processes be terminated".
- **The calls are separate steps.** `CheckForUpdatesAsync` answers `null` when there is no update,
  `DownloadUpdatesAsync(update)` downloads it, and `ApplyUpdatesAndRestart(update)` installs it and starts the application
  again. `VelopackApp.Build().Run()` runs at the top of `Main`.
- **A pack names one main executable.** `vpk pack --packId <id> --packVersion <version> --packDir <folder> --mainExe
  <exe>` takes the folder of the published application, and `--mainExe` is singular. The release files, among them
  `releases.{channel}.json` that `UpdateManager` reads, are written to `--outputDir`, which defaults to `.\Releases`.

Velopack kills a process that outlives the application it closes, and it does not know which other executables hold
unsaved work. The request to close fills that gap.

## Four executables in one package

Tomb Editor takes the installed folder as it is, so the steps to a Velopack install are:

1. **Publish the projects of the executables into one folder.** `dotnet publish` of each project with the same `-o` folder, self-contained,
   so the folder holds every executable and the files they share.
2. **Pack that folder with `TombEditor.exe` as the main executable.** The other executables are files of the
   package and start from the main one or from shortcuts that Tomb Editor creates itself; the `--shortcuts` option of
   Velopack only places the shortcuts of the main executable.
3. **Run the pack in CI.** The workflow publishes, runs `vpk pack`, and uploads the files of the output folder to the
   place the feed URL of `UpdateManager` names. A secret reaches `vpk` through a `VPK_<OPTION>` environment variable and
   never the command line.
4. **Move user data out of the install folder.** `GlobalPaths.cs` of Tomb Editor builds the paths of its configuration,
   catalogs and resources from `ProgramDirectory`, the folder of the executables, so a Velopack update would erase what
   the user changed there. The files the user edits move to a folder below `Environment.SpecialFolder.LocalApplicationData`
   (or `ApplicationData`), and the files the install ships stay below `ProgramDirectory`. A settings file in the new folder is
   kept with [`JsonSettingsStore`](SettingsGuide.md), and the first start copies the old file when the new one is missing.

## Asking the executables to close

Each executable owns a name through `SingleInstanceGate.Acquire` and passes a handler for the request to close. The
handler saves, or asks the user, and answers:

```csharp
using Nickelony.Toolkit.SingleInstance;

SingleInstanceAcquireResult acquired = SingleInstanceGate.Acquire(
    "tomb-editor",
    new SingleInstanceGateOptions
    {
        HandleArguments = arguments => OpenFiles(arguments),
        Dispatcher = uiDispatcher,
        HandleCloseRequestAsync = async (reason, cancellationToken) =>
        {
            if (!await SaveOrAskAsync(reason, cancellationToken))
                return SingleInstanceCloseDecision.Refuse($"{DocumentWithUnsavedWork} has unsaved work");

            return SingleInstanceCloseDecision.Agree(exit: () => Application.Exit());
        },
    });
```

The executable that runs the update asks the others. It handles itself, because `ApplyUpdatesAndRestart` closes it:

```csharp
var update = await manager.CheckForUpdatesAsync();

if (update is null)
    return;

await manager.DownloadUpdatesAsync(update);

SingleInstanceCloseResult result = await SingleInstanceCloser.CloseAsync(
    new SingleInstanceCloseRequest
    {
        AppNames = ["tombide", "wadtool", "soundtool"],
        Reason = "Updating Tomb Editor",
    });

if (!result.CanProceed)
{
    foreach (SingleInstanceCloseAnswer open in result.StillOpen)
        Show($"{open.AppName} stays open: {open.Reason ?? open.Outcome.ToString()}");

    return;
}

if (await SaveOrAskAsync("Updating", CancellationToken.None))
    manager.ApplyUpdatesAndRestart(update);
```

- **The request reaches every running executable at once.** Each answer is its own: `Closed` for an executable that agreed
  and exited, `NotRunning` for one that is not open, and `Refused` with the reason the executable gave for the rest. An
  executable that owns its name and passes no handler is `Unreachable`, one that agrees and stays open is `StillRunning`,
  and one that does not answer within `AnswerTimeout` is `Unanswered`.
- **The apply waits for a clear answer.** `CanProceed` holds only when every answer is `Closed` or `NotRunning`, so the
  update is refused while one executable keeps unsaved work, and the files stay as they are.
- **An executable ends itself.** `SingleInstanceCloseDecision.Agree` carries the action that ends the application. The gate
  runs it after the answer has left, and the request waits for the lock of the name to go before it reports `Closed`.
- **The user has time to decide.** `AnswerTimeout` defaults to two minutes and `ExitTimeout` to thirty seconds; a request
  that is canceled reports `Canceled` for the executables it had not heard from.
- **A forced end is the host's decision.** An `Unreachable` or `StillRunning` executable is one the update could still end by
  force, and the host asks its user before it does.

## Replacing a component folder

An update that deletes a component folder and extracts the new one in place, as the update of the engine files of a TombIDE
project does, leaves a project without an engine when the extraction fails. `AtomicFolderReplacer` swaps instead: the update extracts into a staging
folder beside the project's folder, and the replacer moves the old folder aside, moves the staged folder in, and deletes
the old one:

```csharp
string staged = AtomicFolderReplacer.GetStagedFolderPath(engineFolder);
ZipFile.ExtractToDirectory(engineArchive, staged);

AtomicFolderReplaceResult result = await new AtomicFolderReplacer().ReplaceAsync(
    new AtomicFolderReplaceRequest { StagedFolderPath = staged, DestinationFolderPath = engineFolder });

if (result.Outcome is not AtomicFolderReplaceOutcome.Replaced)
    Show(string.Join(", ", FileHolderLocator.Find(engineFolder).Select(holder => holder.Name)));
```

A failed swap leaves the old engine working: `Failed` and `RolledBack` leave the destination as it was, and the
[atomic files guide](AtomicFilesGuide.md#replacing-a-folder) lists the outcomes. A process that works in the folder keeps the
move failing, and `FileHolderLocator` names it so the user knows which program to close.
