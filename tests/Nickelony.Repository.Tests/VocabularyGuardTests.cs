using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The last word of a product type is a word of the vocabulary table or a concept noun that is listed
/// with its reason, so a new role word reaches a reviewer as a decision: it joins the table with its definition,
/// or it is a concept noun.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class VocabularyGuardTests
{
	private const string Guard = nameof(VocabularyGuardTests);

	// The last word of a product type that the vocabulary table does not name, keyed by the word.
	private static readonly AllowList s_conceptNouns = new(
		"concept nouns",

		[
			.. Nouns("A lock file or a lock that a process holds on a folder, named as the system names it, which no table word names.", "Lock"),

			.. Nouns("What a run will leave, which is no state yet and which no table word names.", "Forecast"),

			.. Nouns("The recycle bin of Windows, named as the system names it, which no table word names.", "Bin"),

			.. Nouns("The characters that end a line of text, named as text files name them, which no table word names.", "Terminator"),

			.. Nouns(
				"The specification's own name for the structure or value that the type models (N4).",
				"Annotation",
				"Capabilities",
				"Configuration",
				"Content",
				"Details",
				"Diagnostic",
				"Draft",
				"Edit",
				"Folder",
				"Highlight",
				"Hint",
				"Lens",
				"Format",
				"Identifier",
				"Item",
				"Location",
				"Modifiers",
				"Names",
				"Position",
				"Presentation",
				"Progress",
				"Range",
				"Ranges",
				"Severity",
				"Symbol",
				"Tag",
				"Tags",
				"Transform",
				"Type",
				"Types",
				"Uri",
				"Value"
			),

			.. Nouns(
				"The caller or the callee of an item of a call hierarchy, named as the LSP's call hierarchy names a call, and a request of the assistant of a chat to run a tool.",
				"Call"
			),

			.. Nouns("The span from the first to the last matched character of a match, which no suffix of the table names.", "Extent"),

			.. Nouns("The case shape that a replacement takes from the text it replaces, named as a find box names its preserve-case switch, which no table word names.", "Case"),

			.. Nouns("The window that owns a dialog, a modal or a message box, named as the toolkits name Window.Owner, which no table word names.", "Owner"),

			.. Nouns(
				"Mapping a UTF-16 unit to the form that an ordinal ignore-case comparison treats as equal, named as Unicode names it, which no table word names.",
				"Folding"
			),

			.. Nouns(
				"The faded text and the proposal of an inline completion, named as editors name them, which no table word names.",
				"Ghost",
				"Suggestion"
			),

			.. Nouns(
				"What a source adds to the row of an item without changing the item, such as a dimmed look, a badge and a tooltip, named as an editor names the decorations of its explorer, which no table word names.",
				"Decoration"
			),

			.. Nouns("Whether a tree or a file list shows, dims or hides one entry, which no table word names.", "Visibility"),

			.. Nouns(
				"The answer to whether something can serve now: whether an entry of an undo history can run in one direction, which is ready, blocked or obsolete, and whether a source of symbols has loaded what its symbols come from, which no table word names.",
				"Readiness"
			),

			.. Nouns(
				"What a step of an undo history changed, named by paths, or by the word for all of them; the plural stands for the set, which no table word names.",
				"Places"
			),

			.. Nouns(
				"The order in which the changes of all histories of an undo tracker were made, with the rules that read it, which no table word names.",
				"Timeline"
			),

			.. Nouns(
				"What goes on in an undo history at one moment: everything in progress, one undo or redo that plays its entries back, the use that keeps a step in its place, the question to an entry whether it takes in a newer one and the entry that takes in another change, which no table word names.",
				"Activity",
				"Amendment",
				"Pin",
				"Playback",
				"Question"
			),

			.. Nouns("Why steps left an undo history for good, as a kind for a program and a clause for a message, which no table word names.", "Loss"),

			.. Nouns(
				"The undo list and the redo list of one context, such as a document, a tree or a level, with its saved point, named as editors name the history of a document, which no table word names.",
				"History"
			),

			.. Nouns(
				"The ready-to-paste text of an agent's setup, named as the setup pages of the agents name it, which no table word names.",
				"Snippet"
			),

			.. Nouns(
				"The sum of the deltas of a mouse wheel that waits for a whole notch, named for what it does, which no table word names.",
				"Accumulator"
			),

			.. Nouns(
				"The parts of a three-way merge view, named as a merge editor names them: the side of a merge, the lines a conflict occupies and what is done to a conflict.",
				"Region",
				"Resolution",
				"Side"
			),

			.. Nouns(
				"The parts of a Windows executable that the icon packages read and rewrite, named as the PE format names them: an icon image, and a directory and a leaf of the resource tree.",
				"Directory",
				"Image",
				"Leaf"
			),

			.. Nouns(
				"A process that holds a file or a folder open, named for what a person asks when a move or a delete is refused: who holds it.",
				"Holder"
			),

			.. Nouns(
				"The part of an operating system that a file association is written for, which the package selects by the platform the host runs on.",
				"Platform"
			),

			.. Nouns(
				"The parts of a chat transcript, named as a conversation with an assistant is: the conversation, who wrote a message, and the Markdown text that streams into the answer.",
				"Markdown",
				"Role",
				"Transcript"
			),

			.. Nouns(
				"The regular expression of a problem matcher with the groups that hold the fields of a problem, named as VS Code names its problem pattern, which no table word names.",
				"Pattern"
			),

			.. Nouns("The parts of an editor area, named as editors name them: a tab of a strip and the split of two groups.", "Split", "Tab"),

			.. Nouns(
				"The parts of an editor layout that a host arranges, named as docking editors name them: an area that holds groups, the arrangement that places the groups, and the orientation of a split.",
				"Area",
				"Arrangement",
				"Orientation"
			),

			.. Nouns(
				"A caret and a selection in a document that a navigation history keeps, named as editors name the places a person went to, which no table word names.",
				"Place"
			),

			.. Nouns("The decision that keeps the end of a scrolled list in view while it grows, which no table word names.", "Follower"),

			.. Nouns(
				"The eased move of a value between 0 and 1 over a duration, with which a drawn surface fades a part of itself in and out, which no table word names.",
				"Transition"
			),

			.. Nouns(
				"What a command that reads the editor answers, named for the act of reading the state that a caller with no screen cannot see, which no table word names.",
				"Reading"
			),

			.. Nouns(
				"The row of segments that shows the symbol path of a caret, named as an editor's breadcrumb bar is, which no table word names.",
				"Bar"
			),

			.. Nouns(
				"The pattern of an .editorconfig section and the values of an .editorconfig file, named as the format names them, which no table word names.",
				"Glob",
				"Settings"
			),

			.. Nouns("The line that opens a scope, named as sticky scroll pins it, which no table word names.", "Header"),
			.. Nouns("The names below a folder that a filter text searches without opening a folder, which no table word names.", "Index"),

			.. Nouns(
				"The strip beside an editor that shows the whole document in miniature, named as VS Code names its overview ruler, which no table word names.",
				"Ruler"
			),

			.. Nouns(
				"A vertical band of an overview ruler, and the marks and the lines of line-status sources that the ruler draws in bands, which no table word names.",
				"Band",
				"Mark",
				"Track"
			),

			.. Nouns(
				"A run of characters of one line that a code minimap paints in one color, named as a syntax highlighter names the stretches of a line, which no table word names.",
				"Run"
			),

			.. Nouns(
				"The marks and the geometry of the minimap that one render pass of an overview ruler draws, which no table word names.",
				"Frame"
			),

			.. Nouns(
				"The rows of pinned header lines that a text view shows over its first lines, named for what a person sees, which no table word names.",
				"Strip"
			),

			.. Nouns(
				"The border, background and padding around the host content of a popup, named as WindowChrome names the frame of a window, which no table word names.",
				"Chrome"
			),

			.. Nouns(
				"The lookless control that shows a quick pick, an input over a list in a frame, named as a framework names a text box, a list box and a combo box.",
				"Box"
			),

			.. Nouns(
				"The template that draws the rows of a quick-pick box and chooses the layout of a row by its kind, named as the frameworks name a template, which no table word names.",
				"Template"
			),

			.. Nouns(
				"The Win32 structures that the shell lookup of a file icon fills or passes, named for the Windows structure: the file information of the shell, the icon information and the header of a bitmap. It also names the client information that the initialize request of the language server protocol carries.",
				"Info"
			),

			.. Nouns(
				"The complete new text of a document that a person reviews before any of it applies, named for what an agent or a tool puts forward, which no table word names.",
				"Proposal"
			),

			.. Nouns("The domain's own term for the lookup of translated strings, as IStringLocalizer names it.", "Localizer"),

			.. Nouns(
				"What the \"define keybinding\" box of a shortcut editor does with the strokes a user presses, which no table word names.",
				"Recorder"
			),

			.. Nouns(
				"What one keyboard event reports of a key: the key that the layout gave it, the place it sits at and the modifiers held, named for the act of pressing a key, which no table word names.",
				"Press"
			),

			.. Nouns(
				"A group of claims that a resolver answers about and a dispatcher probes before the next group, named for the order in which the groups are asked, which no table word names.",
				"Tier"
			),

			.. Nouns(
				"Two bindings of two commands that the active keyboard layout makes name one key, named for what a key binding editor warns about, which no table word names.",
				"Collision"
			),

			.. Nouns(
				"The parts of a tree list that no table word names: the flags of what a drop does, the place of the pointer over the rows, the hub that holds a drag for the trees that share it, the trees of rows and of sizes that the names state, and the structure a hierarchy view binds to, which loads the levels of a call or type hierarchy one at a time.",
				"Effects",
				"Hit",
				"Hub",
				"Tree"
			),

			.. Nouns(
				"The drag of the operating system, which the engine package starts for a session and whose drops it reads, named for the system feature that no table word names.",
				"Drag"
			),

			.. Nouns(
				"The parts of the file operations of a tree: the host's contract that follows each step, the record of the paths that the tree changed itself, the place that holds a deleted item until the delete is undone or the host empties it, and the clipboard of the operating system that cut, copy and paste of files use.",
				"Clipboard",
				"Ledger",
				"Participant",
				"Trash"
			),

			.. Nouns(
				"The parts of a tree list view and of a message box: the neutral form of an event of a toolkit, the layer drawn over the rows or over the owner window of a box, the preview that follows the pointer and the editor term for the changes a rename shows before the edit applies, and the point of the native cursor.",
				"Input",
				"Overlay",
				"Point",
				"Preview"
			),

			.. Nouns(
				"The color model that a color picker edits: a component of a color, named as color editors name it, and a list of color slots, named as painting programs name theirs.",
				"Channel",
				"Palette"
			),

			.. Nouns(
				"The controls of a color picker, named as color editors name theirs: the control that holds the colors, the square that edits two channels and the slider that edits one.",
				"Picker",
				"Slider",
				"Square"
			),

			.. Nouns(
				"The parts of a message box, named as the Windows message box names them: the window, its buttons and icon, and the keys a button answers.",
				"Button",
				"Buttons",
				"Icon",
				"Roles",
				"Window"
			),

			.. Nouns(
				"The WPF layout panels of the spaced panels package, named as the layout panels of WPF and Avalonia are: a grid or a panel with a gap between its children, and the gap itself.",
				"Grid",
				"Panel",
				"Spacing"
			),

			.. Nouns(
				"The WPF numeric field of the numeric up-down package, named as WPF toolkits and Avalonia name it: a number box with a spinner, where the name states the up and the down arrows.",
				"Down"
			),

			.. Nouns(
				"The menus and toolbars of a command catalog, named for what a person sees: a surface, a menu, a toolbar and the separator between two groups.",
				"Menu",
				"Separator",
				"Surface",
				"Toolbar"
			),

			.. Nouns("A check and the report of a check, which the localization package names for what it finds.", "Check", "Report"),

			.. Nouns(
				"A part of the Markdown document model or of its presentation, named for the Markdown term.",
				"Alignment",
				"Block",
				"Break",
				"Cell",
				"Chaining",
				"Checkbox",
				"Direction",
				"Emphasis",
				"Fallback",
				"Heading",
				"Inline",
				"Paragraph",
				"Quote",
				"Resources",
				"Thickness"
			),

			.. Nouns(
				"Keeps the word of the framework or native type that the type derives from or mirrors.",
				"Adorner",
				"Class",
				"Counters",
				"Object",
				"Peer",
				"Popup",
				"Priority",
				"Stream",
				"Viewer"
			),

			.. Nouns(
				"A value or a thing named for its concept, which N1 leaves to the name of the type itself.",
				"Action",
				"Answer",
				"Arguments",
				"Attachment",
				"Batch",
				"Bindings",
				"Bounds",
				"Budget",
				"Callback",
				"Calls",
				"Candidate",
				"Change",
				"Chord",
				"Claim",
				"Closing",
				"Code",
				"Codes",
				"Color",
				"Command",
				"Conflict",
				"Connection",
				"Counts",
				"Definition",
				"Detection",
				"Diagnostics",
				"Document",
				"Edits",
				"Editor",
				"Element",
				"Encoding",
				"Events",
				"Expansion",
				"Extension",
				"File",
				"Group",
				"Gutter",
				"Hash",
				"Hunk",
				"Identity",
				"Indentation",
				"Insertion",
				"Json",
				"Kinds",
				"Language",
				"Layout",
				"Line",
				"Link",
				"List",
				"Map",
				"Match",
				"Merge",
				"Message",
				"Model",
				"Navigation",
				"Node",
				"Notification",
				"Observation",
				"Operation",
				"Overrides",
				"Pair",
				"Path",
				"Piece",
				"Pipe",
				"Placeholder",
				"Placement",
				"Preference",
				"Preparation",
				"Preselection",
				"Reason",
				"Recovery",
				"Reference",
				"Refresh",
				"Retry",
				"Roots",
				"Row",
				"Rule",
				"Rules",
				"Scan",
				"Scope",
				"Search",
				"Section",
				"Segment",
				"Selection",
				"Serialization",
				"Settlement",
				"Sizing",
				"Skip",
				"Slice",
				"Slot",
				"Snapshots",
				"Span",
				"Stamp",
				"Start",
				"States",
				"Step",
				"Stroke",
				"Styles",
				"Synchronization",
				"Syntax",
				"Table",
				"Text",
				"Token",
				"Tracking",
				"Traits",
				"Truncation",
				"Vocabulary"
			),
		]
	);

	[TestMethod]
	public void EveryLastWordOfAProductTypeIsInTheVocabularyTableOrListed()
	{
		Dictionary<string, SortedSet<string>> unlisted = new(StringComparer.Ordinal);

		foreach (ProjectFile project in RepositoryModel.SourceProjects)
		{
			foreach (string path in project.Sources)
			{
				foreach (Microsoft.CodeAnalysis.SyntaxTree tree in RepositoryModel.Source(path).TreesOfEveryBranch(project.DefineConstants))
				{
					foreach (BaseTypeDeclarationSyntax type in tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
					{
						string name = type.Identifier.ValueText;
						string last = VocabularyTable.LastWord(name);

						bool named =
							VocabularyTable.RoleWords.Any(word => name.EndsWith(word, StringComparison.Ordinal))
							|| VocabularyTable.RetiredWords.Contains(last, StringComparer.Ordinal)
							|| last == "Handler";

						if (named)
							continue;

						if (!unlisted.TryGetValue(last, out SortedSet<string>? names))
						{
							names = new SortedSet<string>(StringComparer.Ordinal);
							unlisted[last] = names;
						}

						names.Add(name);
					}
				}
			}
		}

		List<string> violations = [];

		foreach ((string word, SortedSet<string> names) in unlisted.OrderBy(pair => pair.Key, StringComparer.Ordinal))
		{
			if (!s_conceptNouns.Allows(word))
			{
				violations.Add(
					s_conceptNouns.Rejection(
						$"The last word '{word}' of {string.Join(", ", names.Take(4))}{(names.Count > 4 ? ", ..." : string.Empty)} is no word of the vocabulary table of CONVENTIONS.md. Add the word to the table with its definition, or list it as a concept noun.",
						Guard
					)
				);
			}
		}

		violations.AddRange(s_conceptNouns.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Last words outside the vocabulary:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>The entries of one reason, one for each word.</summary>
	private static IEnumerable<(string Entry, string Reason)> Nouns(string reason, params string[] words) => words.Select(word => (word, reason));
}
