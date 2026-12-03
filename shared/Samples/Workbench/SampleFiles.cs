using System.IO;
using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.WorkspaceState;

namespace Nickelony.Samples;

/// <summary>
/// The folder the sample edits.
/// </summary>
/// <remarks>
/// The sample writes its starter files into the folder the first time it is opened. The file of its key-binding overrides and the
/// state that the sample keeps about the folder belong to it too.
/// </remarks>
internal sealed class SampleFiles
{
	/// <summary>The name of the hidden folder below the sample folder that holds its state.</summary>
	internal const string StateFolderName = ".nickelony-samples";

	/// <summary>The name of the state file, in the state folder, that holds the open tabs.</summary>
	internal const string TabsStateFileName = "tabs.json";

	internal const string LuaFileName = "sample.lua";
	internal const string SettingsFileName = "settings.json";
	internal const string ReadmeFileName = "README.md";
	internal const string CSharpFileName = "Sample.cs";
	internal const string CSharpProjectFileName = "Sample.csproj";
	internal const string VisualBasicFileName = "Sample.vb";
	internal const string CharacterMarksFileName = "marks.txt";
	internal const string KeyBindingsFileName = "keybindings.json";
	internal const string QuickPickRecentsFileName = "quickpick.json";

	private const string LuaTemplate = """
		-- A sample script for the Nickelony editor features.
		-- Hover a name, press Ctrl+Space, type "print(", or use the Navigate menu on "greet".
		-- The Language menu starts the Lua language server, which also follows "require" into lib/util.lua.

		local util = require("lib.util")

		local GREETINGS = 3

		--- Returns a greeting for a name.
		---@param name string The name to greet.
		---@return string
		local function greet(name)
		    if name == nil then
		        return "nobody" -- TODO: reject a missing name
		    end

		    return string.format("hello, %s", name)
		end

		--- Counts the words of a text.
		---@param text string The text to count in.
		---@return integer
		local function count_words(text)
		    local total = 0

		    for _ in string.gmatch(text, "%S+") do
		        total = total + 1
		    end

		    return total
		end

		for index = 1, GREETINGS do
		    print(greet("world"), index)
		end

		print(count_words("the quick brown fox"))
		print(util.shout("done"))
		prnt("this call has a typo")

		local ACCENT = "#ff8000" -- Click the swatch.
		""";

	private const string UtilTemplate = """
		-- A module that sample.lua requires: with the Lua language server, Go to definition on util.shout opens this file.
		local util = {}

		--- Returns the text in capitals, followed by an exclamation mark.
		---@param text string The text to shout.
		---@return string
		function util.shout(text)
		    return string.upper(text) .. "!"
		end

		return util
		""";

	private const string SettingsTemplate = """
		{
		  "theme": "Light",
		  "fontSize": 14,
		  "tabSize": 4,
		  "hoverDelay": 400,
		  "trimTrailingWhitespace": true,
		  "runCommand": "dotnet --info",
		  "autosaveOnFocusLoss": false,
		  "autosaveSeconds": 0
		}
		""";

	private const string ReadmeTemplate = """
		# The sample folder

		Every file here opens in the editor from the **Explorer**. *View > Open preview* shows this file rendered
		beside its text, and the preview follows each edit.

		## What to try

		1. Hover `greet` in `sample.lua`, then press **F12** on it.
		2. Open `lib/util.lua` and rename the folder `lib` in the explorer: the open tab follows.
		3. Split a tab with *View > Split editor* and type in either half.
		4. Write TODO or FIXME in this file or in any other Markdown or text file: each open editor of such a file marks it.
		5. Open `marks.txt`: each invisible character, no-break space and bidirectional control shows as a box, and a hover names it.

		| File | Language features |
		| --- | --- |
		| `sample.lua` | In-process providers, or LuaLS from the Language menu |
		| `settings.json` | Regular-expression checks and the trailing-whitespace fix; saving applies the settings |
		| `Sample.cs`, `Sample.vb` | The Roslyn language server, when it is started; Visual Basic needs a build that carries it |
		| `Sample.csproj` | The project that Roslyn loads, so it reports compiler errors and not only syntax errors |

		> A deleted file goes to the trash folder of the sample, not the recycle bin.

		```lua
		print("code blocks are highlighted too")
		```
		""";

	private const string CSharpTemplate = """
		// A sample class for the Roslyn language server: hover a type, or press Ctrl+Space after a dot.
		using System;

		internal static class Greeter
		{
		    internal static string Greet(string name) => $"hello, {name}";

		    internal static void Main() => Console.WriteLine(Greet("world"));
		}
		""";

	private const string VisualBasicTemplate = """
		' A sample module for a Roslyn language server that carries Visual Basic, which the build that Visual Studio Code installs does not.
		Imports System

		Friend Module Greeter
		    Friend Function Greet(name As String) As String
		        Return $"hello, {name}"
		    End Function

		    Friend Sub Main()
		        Console.WriteLine(Greet("world"))
		    End Sub
		End Module
		""";

	// The invisible characters are written as escapes, so this source file holds none of them.
	private const string CharacterMarksTemplate =
		"Every marked character below shows as a box with its short name, and a hover on the box names its code point.\n"
		+ "\n"
		+ "A zero-width space inside a word: invis\u200Bible\n"
		+ "A no-break space in a price: 100\u00A0EUR\n"
		+ "A right-to-left override that reorders what follows: txt.\u202Egnp.exe\u2069\n";

	// Three versions of one text for the merge view: both sides changed the version and one highlight to different text, which makes two
	// conflicts, and each side also changed lines the other left alone.
	private const string MergeBaseTemplate = """
		Release notes
		Version: 1.0
		Product: Sample
		Status: draft
		Platform: any
		Owner: nobody

		Highlights
		- fast start
		- small download
		- plain text

		Contact: nobody at example dot com
		""";

	private const string MergeCurrentTemplate = """
		Release notes
		Version: 1.1
		Product: Sample
		Status: draft
		Platform: any
		Owner: Alex

		Highlights
		- fast start
		- small installer
		- plain text

		Contact: alex at example dot com
		""";

	private const string MergeIncomingTemplate = """
		Release notes
		Version: 2.0
		Product: Sample
		Status: released
		Platform: any
		Owner: nobody

		Highlights
		- fast start
		- tiny download
		- plain text

		Contact: alex at example dot com
		""";

	// Roslyn reads a source file that no project contains as a loose script, which gets syntax errors and no compiler errors, so the starter files
	// include the project that makes Sample.cs a part of a compilation.
	private static string CSharpProjectTemplate()
	{
		return $"""
			<Project Sdk="Microsoft.NET.Sdk">
			  <PropertyGroup>
			    <OutputType>Exe</OutputType>
			    <TargetFramework>net{Environment.Version.Major}.0</TargetFramework>
			  </PropertyGroup>
			</Project>
			""";
	}

	/// <param name="rootFolderPath">
	/// The folder the files live in, which the constructor creates when it is missing.
	/// </param>
	/// <param name="writeStarterFiles">
	/// Whether each missing starter file is written, which a folder of the user's own, such as a project, does without.
	/// </param>
	internal SampleFiles(string rootFolderPath, bool writeStarterFiles = true)
	{
		RootFolderPath = Path.GetFullPath(rootFolderPath);
		LuaPath = Path.Combine(RootFolderPath, LuaFileName);
		SettingsPath = Path.Combine(RootFolderPath, SettingsFileName);
		ReadmePath = Path.Combine(RootFolderPath, ReadmeFileName);
		CSharpPath = Path.Combine(RootFolderPath, CSharpFileName);
		VisualBasicPath = Path.Combine(RootFolderPath, VisualBasicFileName);
		KeyBindingsPath = Path.Combine(RootFolderPath, KeyBindingsFileName);
		QuickPickRecentsPath = Path.Combine(RootFolderPath, QuickPickRecentsFileName);
		State = WorkspaceStateStore.CreateInWorkspace(RootFolderPath, StateFolderName, SampleDocuments.PathComparison);

		// The drafts are unsaved typing of the user, so they live in the application data of the user and apart for each folder, not in the folder.
		DraftsFolderPath = Path.Combine(
			WorkspaceStateStore
				.CreateInUserData(
					RootFolderPath,
					userDataFolderPath: Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nickelony.Samples"),
					SampleDocuments.PathComparison
				)
				.StateFolderPath,

			"drafts"
		);

		Directory.CreateDirectory(RootFolderPath);

		if (!writeStarterFiles)
			return;

		Directory.CreateDirectory(Path.Combine(RootFolderPath, "lib"));
		Directory.CreateDirectory(Path.Combine(RootFolderPath, "merge"));

		WriteWhenMissing(LuaPath, LuaTemplate);
		WriteWhenMissing(Path.Combine(RootFolderPath, "lib", "util.lua"), UtilTemplate);
		WriteWhenMissing(SettingsPath, SettingsTemplate);
		WriteWhenMissing(ReadmePath, ReadmeTemplate);
		WriteWhenMissing(CSharpPath, CSharpTemplate);
		WriteWhenMissing(Path.Combine(RootFolderPath, CSharpProjectFileName), CSharpProjectTemplate());
		WriteWhenMissing(VisualBasicPath, VisualBasicTemplate);
		WriteWhenMissing(Path.Combine(RootFolderPath, CharacterMarksFileName), CharacterMarksTemplate);
		WriteWhenMissing(Path.Combine(RootFolderPath, "merge", "base.txt"), MergeBaseTemplate);
		WriteWhenMissing(Path.Combine(RootFolderPath, "merge", "current.txt"), MergeCurrentTemplate);
		WriteWhenMissing(Path.Combine(RootFolderPath, "merge", "incoming.txt"), MergeIncomingTemplate);
	}

	internal string RootFolderPath { get; }

	/// <summary>
	/// What the explorer and the file list show of the folder, which the "show all files" command switches.
	/// </summary>
	internal SampleFileVisibility Visibility { get; } = new();

	internal string LuaPath { get; }

	internal string SettingsPath { get; }

	internal string ReadmePath { get; }

	internal string CSharpPath { get; }

	internal string VisualBasicPath { get; }

	/// <summary>The local path of the key-binding overrides, which does not exist until a binding changes.</summary>
	internal string KeyBindingsPath { get; }

	/// <summary>
	/// The local path of the recently accepted items of the quick pick, which does not exist until the user
	/// accepts one.
	/// </summary>
	internal string QuickPickRecentsPath { get; }

	/// <summary>
	/// The state of the folder: the bookmarks of its documents and its open tabs.
	/// </summary>
	/// <remarks>The state is kept in a hidden folder below the folder, which the explorer, the file list, the search and the file watching leave out.</remarks>
	internal WorkspaceStateStore State { get; }

	/// <summary>
	/// The folder of the drafts of this folder's unsaved documents, in the application data of the user.
	/// </summary>
	internal string DraftsFolderPath { get; }

	/// <summary>
	/// Whether a path lies in the state folder, whose files change with every save of the sample's own state.
	/// </summary>
	internal bool IsInStateFolder(string path)
	{
		return LocalPath.TryNormalize(path, out string normalized)
			&& LocalPath.IsFolderOrDescendant(normalized, State.StateFolderPath, State.PathComparison);
	}

	/// <summary>
	/// The folder a command line names, such as a project to try the editor on, or the default folder of the sample.
	/// </summary>
	internal static SampleFiles FromCommandLine(IReadOnlyList<string> args)
	{
		return args.Count > 0
			? new SampleFiles(args[0], writeStarterFiles: !Directory.Exists(args[0]) || !Directory.EnumerateFileSystemEntries(args[0]).Any())
			: CreateDefault();
	}

	/// <summary>The default folder of the sample under the user's temporary folder.</summary>
	internal static SampleFiles CreateDefault() => new(Path.Combine(Path.GetTempPath(), "Nickelony.Samples"));

	/// <summary>
	/// The language of a file: the languages of the sample name Lua by their files, and the extension names the others.
	/// </summary>
	internal static SampleDocumentKind KindOf(string path)
	{
		if (string.Equals(SampleLanguages.Shared.FindByPath(path)?.Id, SampleLanguages.LuaId, StringComparison.OrdinalIgnoreCase))
			return SampleDocumentKind.Lua;

		return Path.GetExtension(path).ToLowerInvariant() switch
		{
			".json" => SampleDocumentKind.Json,
			".cs" => SampleDocumentKind.CSharp,
			".vb" => SampleDocumentKind.VisualBasic,
			".md" => SampleDocumentKind.Markdown,
			_ => SampleDocumentKind.PlainText,
		};
	}

	private static void WriteWhenMissing(string path, string content)
	{
		if (!File.Exists(path))
			File.WriteAllText(path, content.ReplaceLineEndings("\n"));
	}
}
