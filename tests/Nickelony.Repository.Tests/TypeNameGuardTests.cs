using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>A type name carries one meaning per role suffix, so a new use forces a naming decision.</summary>
/// <remarks>
/// An enum that classifies is an outcome and never a result, an outcome's zero value is Unknown, an event payload
/// is named after its event, and a hooks record is positional for at most three delegates. A public type
/// takes no product prefix and never its namespace's name, and it sits in a namespace that names its feature.
/// A key-binding type leaves the word Command to the command package.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class TypeNameGuardTests
{
	private const string Guard = nameof(TypeNameGuardTests);

	private const string WireProject = "Nickelony.Lsp.Protocol";

	// The role words that a plain noun could misuse, so a type that ends in one carries its reason here. The other words of the vocabulary table
	// are read from CONVENTIONS.md and need no row.
	private static readonly string[] s_restrictedSuffixes = ["Coordinator", "Gate", "Service", "Lifetime", "Guard", "Teardown"];

	// A product type whose last word the vocabulary retires, keyed by the type name.
	private static readonly AllowList s_retiredTypes = new(
		"retired role words",
		("CompletionPopupInputHandler", "The type derives from a framework type and keeps the framework's word."),
		("SnippetInputHandler", "The type derives from a framework type and keeps the framework's word."),
		("TolerantHeaderDelimitedMessageHandler", "The type derives from a framework type and keeps the framework's word.")
	);

	// A resource-key holder whose name is not the feature segment of its package followed by ResourceKeys, keyed by the holder name.
	private static readonly AllowList s_resourceKeyHolders = new(
		"resource-key holders",

		(
			"DocumentViewsResourceKeys",
			"The package segment Views alone does not say whose views, so the holder names the feature that the segments Documents and Views make together."
		),

		(
			"EditorAvalonDockResourceKeys",
			"The package segment AvalonDock names the library it adapts, so the holder names what the keys style, the docked editor layout, before the library."
		)
	);

	// A [Flags] enum with a singular name, keyed by the enum name.
	private static readonly AllowList s_flagsEnums = new("flags enums");

	// The suffixes of a wire structure. An enum, an identifier structure and a root name of the specification keep the bare name.
	private static readonly string[] s_wireSuffixes = ["Params", "Payload", "Response", "Capability"];

	// A type of the protocol package that is no enum, no serializer converter and takes no wire suffix, keyed by the type name.
	private static readonly AllowList s_wireNames = new(
		"wire names",
		("LspErrorCodes", "Names the error codes of the JSON-RPC and LSP specifications and is no wire structure."),
		("LspMethodNames", "Names the methods of the LSP specification and is no wire structure."),
		("DocumentUriValidation", "A wire helper that validates document URIs, and no wire structure."),

		(
			"JsonElementReader",
			"A wire helper that the converters call, and no wire structure. The Operations row for a public static function group was weighed against it too: the class keeps the name Reader and stays public."
		),

		("LspSerialization", "Creates the serializer options of the wire model, which is no wire structure."),
		("MarkupContentReader", "A wire helper that the converters call, and no wire structure."),
		("WorkspaceEditPayloadCloner", "A wire helper that the converters call, and no wire structure."),
		("CompletionItemDefaultsApplier", "A wire helper that the completion response converter calls, and no wire structure."),
		("OptionalVersionedTextDocumentIdentifier", "An identifier structure, which keeps the bare name of the specification."),
		("TextDocumentIdentifier", "An identifier structure, which keeps the bare name of the specification."),
		("VersionedTextDocumentIdentifier", "An identifier structure, which keeps the bare name of the specification."),
		("WorkspaceFolder", "A root name of the specification, which keeps the bare name.")
	);

	// A library type whose name ends in a suffix that the vocabulary restricts to one meaning, keyed by the type name.
	private static readonly AllowList s_roleTypes = new(
		"role-suffix types",

		("KeyedTurnGate", "Admits one caller at a time on a key and holds the others back in the order they arrived."),

		("UndoLaneGate", "Gives each history to one undo or redo at a time and holds the other calls back in the order they came."),

		("CrossProcessGate", "Admits one process at a time through a section by a named mutex and holds the others back."),

		("WindowCloseGate", "Holds a window open for an asynchronous question and stop, and closes it again once they ran."),

		(
			"EditorContextService",
			"The host-facing facade of the editor context: it captures the snapshot of the open documents and announces when it changed."
		),

		("AutoClosingService", "Applies the auto-closing operation of the Editor package to an engine editor."),

		(
			"FileOperationService",
			"The host-facing facade of the file operations of a tree: it plans an operation, asks the conflict resolver, runs the steps and records the undo entry."
		),

		(
			"FileClipboardService",
			"The host-facing facade of cut, copy and paste of the files of a tree: it fills and reads the clipboard of the system and runs a paste through the file operations."
		),

		(
			"TreeListDragCoordinator",
			"Sequences the controller, the drag and drop policies and the hub through the flow of one drag, and decides which placement, effect and indicator apply."
		),

		(
			"DragSourceCoordinator",
			"Sequences the policy of a source, the hub and the session of one drag out, and decides whether the hub takes the drag and how the drag ended."
		),

		(
			"DropTargetCoordinator",
			"Sequences the policy of a target, the decision gate, the hover timer and the layout of the control through the flow of one drag in, and decides which effect, indicator and work apply."
		),

		(
			"DropDecisionGate",
			"Admits one question to the policy for each place of the pointer, holds a deferred answer and drops it when the place changes."
		),

		("ClientLifetime", "Owns the cancellation token and the disposed state of one client."),
		("ClientTeardown", "Runs the ordered shutdown of the collaborators of one client."),

		(
			"CommandMcpApprovalGate",
			"Admits the run of a command for an agent only after the host approved it, and shares one question between concurrent calls."
		),

		("BaselineGate", "Holds a reconciliation back until the baseline capture of a watcher start ended."),
		("LockedFileGate", "Holds the change of a file back while another program holds the file, until it opens for reading or the wait runs out."),
		("CompletionRequestGate", "Admits a completion decision only while its request generation is current."),
		("SingleInstanceGate", "Admits the first instance of an application as the owner of its name and turns every later instance away."),
		("FileAssociationService", "The host-facing facade of the file associations of the current user, over the platform the host runs on."),
		("FileIconService", "The host-facing facade of the lookup of file icons, over the platform the host runs on."),
		("DialogService", "The host-facing facade of the dialogs of a host: it shows the dialog of a view model and the pickers of the system, over the UI framework the host runs on."),

		(
			"DeleteLeaseCoordinator",
			"Keeps the delete leases of several views consistent through acquisition, rollback and release, and decides which guards an exit path still has to release."
		),

		(
			"DiagnosticsPullCoordinator",
			"Sequences the pull request, the result id and the report mapping of one document and decides that the newest report applies."
		),

		("DisposalGate", "Admits the member calls of an adapter until its disposal is claimed, and translates a failure that disposal caused."),

		(
			"DocumentRenameCoordinator",
			"Keeps the tracked record, the pending close and the server copy of a moved document consistent and decides what a failed send leaves behind."
		),

		("DocumentFormatterService", "Applies formatted document changes to an editor."),
		("FormattingService", "Applies a formatting provider's edits to an editor."),
		("FileReloadCoordinator", "Keeps the queued file changes consistent and decides the reload or conflict path."),
		("ChildProcessLifetimeGuard", "The operating-system guard that ends child processes with their parent."),
		("KeyBindingService", "The host-facing facade of the key bindings, which holds their runtime state."),
		("KeyRepeatGate", "Admits the press of a key once while the key is held, and forgets the key on its release."),
		("LatestRequestGate", "Admits the newest request of one slot, cancels the superseded one and lets only the newest request publish."),
		("KeyedSingleFlightGate", "Admits the work of a key once while it runs and holds back every later caller to share the one result."),
		("BlockCommentService", "Applies the block-comment toggles of the Editor package to an editor."),
		("LineCommentService", "Applies the line-comment edits of the Editor package to an editor."),
		("LineStatusInvalidationGate", "Coalesces the visual invalidation of a line-status margin."),
		("NoOpChildProcessLifetimeGuard", "The guard on a platform without an operating-system process guard."),
		("OperationGate", "Admits operations on tracked documents under the store's lock, holding each one until it completes."),
		("OperationReentrancyGate", "Admits a scheduler call only from outside a queued operation of the same flow."),
		("PointerPressGate", "Admits a press to one gesture of a text area only while no other gesture claims its offset and modifiers."),

		(
			"PerDocumentRequestCoordinator",
			"Keeps the superseding gate, the concurrency bound and the failure policy of one feature's per-document requests consistent and decides that the newest request for a path applies."
		),

		("KeyedLatestRequestGate", "Supersedes the earlier request for a key and rejects every request once it is closed."),
		("PlatformChildProcessGuard", "Selects the operating-system guard for child processes."),

		(
			"PosixChildProcessGuard",
			"Binds a child process to a watchdog that ends it when the host is gone, as the guard contract of the package does."
		),

		("PublicationGate", "Holds a text view's publication back while an earlier one awaits its acknowledgment."),
		("QuickPickAcceptGate", "Holds the accept of a provider back until the earlier accept has ended."),

		(
			"ProviderLifecycleCoordinator",
			"Keeps the startup state, the provider events and the tracked documents consistent through start and restart, and decides which start applies."
		),

		(
			"ProviderLifetime",
			"Owns the cancellation token and the disposed state of a provider's teardown, and releases the callers that wait for it."
		),

		("RedrawGate", "Coalesces queued redraws with an interlocked flag."),
		("RequestLifetime", "Owns the cancellation token and the disposed state of a feature's requests."),
		("SessionTeardown", "Runs the ordered shutdown stages of a connection session."),
		("WindowsChildProcessGuard", "Binds a child process to a kill-on-close job object, as the guard contract of the package does."),

		(
			"StartupCoordinator",
			"Sequences the connect, activation and handshake collaborators of one startup attempt and decides how the attempt ended."
		),

		(
			"StoreTeardown",
			"Runs the ordered shutdown of a document store: it stops admitting work, cancels what is in flight and releases the tracked state."
		),

		(
			"CoordinatorTeardown",
			"Runs the ordered shutdown of a view coordinator: it rejects new operations, waits for the active ones and closes the registered views."
		),

		(
			"StopGate",
			"Admits the flow of an operation and refuses a stop that the operation itself requests, unless it is built for a stop that does not wait."
		),

		("StoreLifetime", "Owns the cancellation that every operation of a store observes until the store is disposed."),

		(
			"WatcherRecoveryCoordinator",
			"Sequences the replacement start and the reconciliation of one root and decides whether the recovery ended, was abandoned or has to be reported."
		),

		(
			"WatcherStartCoordinator",
			"Sequences the claim, the watcher start, the settling and the baseline capture of one root and decides which start installs the watcher."
		),

		("DocumentViewCoordinator", "Keeps the views attached to one document consistent and decides which view applies an edit.")
	);

	// The stems a public type outside the protocol package may begin with after "Text" or "IText": text is the subject, or the
	// type wraps, extends or adapts an engine type, or carries a brand. A type with any other prefixed name drops the prefix.
	private static readonly AllowList s_textStems = new(
		"Text stems",
		("TextArea", "Begins with the engine's TextArea, which the type extends or adapts."),
		("TextChange", "Text is the subject: one replacement of a range of text."),
		("TextCharSource", "Text is the subject: a source of characters."),
		("TextDocumentEdit", "The LSP name of the edits to one text document."),
		("TextDocumentExtensions", "Extends the engine's TextDocument."),
		("TextDocumentLineStateCache", "Caches a state per line of the engine's TextDocument (D211)."),
		("TextDocumentSnapshot", "Wraps the engine's TextDocument."),
		("TextEdit", "Text is the subject: an edit of text."),
		("TextEditor", "Begins with the engine's TextEditor, which the type extends or adapts."),
		("TextEncoding", "Describes the encoding of a text file."),
		("TextFileCodec", "Converts the bytes of a text file to text and back."),
		("TextFileFormat", "Describes the format of a text file."),
		("TextIncrementalEdit", "Text is the subject: an edit of text computed as a difference."),
		("TextLine", "Text is the subject: a line of text."),
		("TextMatchProbe", "Text is the subject: matching text at an offset."),
		("TextMate", "A brand: the TextMate grammar engine."),
		("TextOffsetValidation", "Text is the subject: the validation of an offset in text."),
		("TextPosition", "Text is the subject: a line and character position in text."),
		("TextRange", "Text is the subject: an offset span in text."),
		("TextRunStyle", "Begins with the engine's text run, whose style the type describes."),
		("TextSnapshot", "Text is the subject: an immutable snapshot of text."),
		("TextTruncator", "Text is the subject: the cut of text to a length.")
	);

	// A public type whose name begins with "Lsp" names the protocol as a whole, never a server, a session or a library part.
	private static readonly AllowList s_lspTypes = new(
		"Lsp types",
		("LspErrorCodes", "Names the error codes of the JSON-RPC and LSP specifications, which are the protocol as a whole."),
		("LspMethodNames", "Names the methods of the LSP specification, which is the protocol as a whole."),
		("LspSerialization", "Creates the serializer options for the messages of the LSP specification, which is the protocol as a whole.")
	);

	[TestMethod]
	public void NoProductTypeEndsInARetiredWord()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);

		foreach (BaseTypeDeclarationSyntax type in LibraryNodes().OfType<BaseTypeDeclarationSyntax>())
		{
			string name = type.Identifier.ValueText;
			string last = VocabularyTable.LastWord(name);

			// A delegate named ...Handler is allowed, and a delegate is no type declaration, so only a class, struct, interface or record
			// named ...Handler is retired.
			if (!VocabularyTable.RetiredWords.Contains(last, StringComparer.Ordinal) && last != "Handler")
				continue;

			if (!s_retiredTypes.Allows(name))
			{
				violations.Add(
					s_retiredTypes.Rejection(
						$"{name} ends in the retired word {last}. Name it for what it does, with a last word from the vocabulary table of CONVENTIONS.md.",
						Guard
					)
				);
			}
		}

		foreach (string message in s_retiredTypes.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(
			violations,
			"Retired role words:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void ATryMemberReturnsBool()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);

		foreach (MethodDeclarationSyntax method in LibraryNodes().OfType<MethodDeclarationSyntax>())
		{
			string name = method.Identifier.ValueText;

			if (!name.StartsWith("Try", StringComparison.Ordinal) || name.Length == 3 || !char.IsUpper(name[3]))
				continue;

			string returnType = method.ReturnType.ToString();

			if (returnType is "bool" or "Task<bool>" or "ValueTask<bool>")
				continue;

			violations.Add(
				$"{DeclaringTypeName(method)}.{name} returns {returnType}. A Try member returns bool and its value through out; a member that returns a result object takes no Try prefix."
			);
		}

		Assert.IsEmpty(violations, "Try members:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
	}

	[TestMethod]
	public void AFlagsEnumTakesAPluralName()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);

		foreach (EnumDeclarationSyntax declaration in LibraryNodes().OfType<EnumDeclarationSyntax>())
		{
			bool isFlags = declaration
				.AttributeLists.SelectMany(list => list.Attributes)
				.Any(attribute => attribute.Name.ToString() is "Flags" or "System.Flags" or "FlagsAttribute");

			string name = declaration.Identifier.ValueText;

			if (!isFlags || name.EndsWith('s') || s_flagsEnums.Allows(name))
				continue;

			violations.Add(s_flagsEnums.Rejection($"{name} is a [Flags] enum with a singular name. A flags enum takes a plural noun.", Guard));
		}

		foreach (string message in s_flagsEnums.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(violations, "Flags enums:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
	}

	// A non-flags enum whose last word is none of the classifying words, keyed by the enum name.
	private static readonly AllowList s_enumNames = new(
		"enum names",

		("WindowCloseReason", "Names the property the value sets: why a window is asked to close."),

		(
			"ChatMessageState",
			"A State word of the table: how far one message of a transcript has come, which is its condition and not a classification."
		),

		("ChatRole", "Names the property the value sets: who wrote a message."),
		("ChatToolCallState", "A State word of the table: where one tool call stands, from the approval of the person to its result."),
		("AbortReason", "Names the property the value sets: why an operation stopped."),
		("Claim", "Names the property the value sets: whether a view or its id is already registered."),

		(
			"CommandMcpApprovalDecision",
			"A Decision word of the table: the host's answer to the question the bridge asks before an agent runs a command."
		),

		("CompletionInsertTextFormat", "The LSP names this enumeration, and the model keeps the specification name."),
		("CompletionItemTag", "The LSP names this enumeration, and the model keeps the specification name."),
		("DiagnosticTag", "The LSP names this enumeration, and the model keeps the specification name."),

		(
			"DockedPanelSide",
			"Names the property the value sets: the edge of the editor area that a panel stands on, as the Dock enumeration of Avalonia names it."
		),

		("DocumentSaveReason", "Names the property the value sets: why a host saves a document."),

		("EditorSplitDirection", "Names the property the value sets: which side of a group a new group of a split goes to."),

		(
			"EditorSplitOrientation",
			"Names the property the value sets: whether the children of a split stand side by side or one above the other, as the Orientation enums of WPF and Avalonia do."
		),

		("EditorTabCloseDecision", "A Decision word of the table: the host's answer to the question whether a tab with unsaved text may close."),

		("FileChangeType", "The LSP names this enumeration, and the model keeps the specification name."),
		("FileTreeEntryVisibility", "Names the property the value sets: whether a tree or a file list shows, dims or hides one entry."),
		("HierarchyDirection", "Names the property the value sets: which side of an item a hierarchy lists below it."),
		("InsertTextFormat", "The LSP names this enumeration, and the model keeps the specification name."),

		(
			"MergeConflictState",
			"A State word of the table: where one conflict of a merge view stands, which is its condition and not a classification."
		),

		(
			"MergeResolution",
			"Names the action a merge view offers for a conflict, in the words of a merge editor: accept current, accept incoming, accept both, ignore."
		),

		("MergeSide", "Names which of the three texts of a merge a value addresses, in the words of a merge editor: base, current, incoming."),
		("MessageType", "The LSP names this enumeration, and the model keeps the specification name."),
		("SymbolTag", "The LSP names this enumeration, and the model keeps the specification name."),
		("TextDocumentSaveReason", "The LSP names this enumeration, and the model keeps the specification name."),
		("TraceValue", "The LSP names this enumeration, and the model keeps the specification name."),
		("JobObjectInformationClass", "The Win32 name of the P/Invoke enumeration."),
		("ColorChannel", "Names the property the value sets: the component of a color that a slider edits."),
		("KeyBindingTier", "Names the group of claims that a resolver answers about, the claims of the active context or the always-active ones."),
		("KeyCode", "The key code enumeration, named as the toolkits name theirs."),
		(
			"LineTerminator",
			"Names the property the value sets (SavePassOptions.LineTerminator): the terminator that a save pass, a line edit, a conversion or an end_of_line setting writes."
		),
		("LanguageServerFeatureProviderState", "A State word of the table: the condition of one owner."),

		(
			"OperationState",
			"A State word of the table: where one operation stands, which is its condition and not the classification of a finished call."
		),

		(
			"TaskbarProgressState",
			"A State word of the table, as Windows names the progress state of a taskbar button: what the button shows, which is its condition and not a classification."
		),

		("MessageBoxButtons", "The Windows and Windows Forms name of the preset button sets of a message box."),
		("MessageBoxDefaultButton", "Names the property the value sets: which preset button answers Enter."),
		("MessageBoxIcon", "The Windows and Windows Forms name of the icons of a message box."),
		("MarkdownColumnAlignment", "Names the property the value sets: the alignment of a table column."),
		("MarkdownFlowDirection", "Names the property the value sets: the flow direction of the rendered text."),
		("RoslynLanguage", "Names the property the value sets: the language a Roslyn profile serves."),
		("SampleSaveDecision", "A Decision word of the table: the window's answer to the workbench's question about unsaved changes."),
		("StringState", "A State word of the table: the condition of one scanner."),
		("UiDispatcherPriority", "Names the property the value sets: the priority of a dispatched call.")
	);

	[TestMethod]
	public void AnEnumTakesAClassifyingLastWord()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);
		string[] words = ["Kind", "Mode", "Style", "Outcome", "Policy", "Severity"];

		foreach (EnumDeclarationSyntax declaration in LibraryNodes().OfType<EnumDeclarationSyntax>())
		{
			bool isFlags = declaration
				.AttributeLists.SelectMany(list => list.Attributes)
				.Any(attribute => attribute.Name.ToString() is "Flags" or "System.Flags" or "FlagsAttribute");

			string name = declaration.Identifier.ValueText;

			if (isFlags || words.Contains(VocabularyTable.LastWord(name), StringComparer.Ordinal) || s_enumNames.Allows(name))
				continue;

			violations.Add(
				s_enumNames.Rejection(
					$"{name} is an enum whose last word classifies nothing. End it in Kind, Mode, Style, Outcome, Policy or Severity.",
					Guard
				)
			);
		}

		foreach (string message in s_enumNames.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(violations, "Enum names:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal)));
	}

	// A public ...Outcome enum whose zero value is not Unknown, keyed by the enum name.
	private static readonly AllowList s_outcomeZeroValues = new(
		"outcome zero values",

		(
			"MessageBoxOutcome",
			"A message box that closes without a choice answers None, which is the natural answer for a window nobody answered, and no code reads it as a success."
		),

		(
			"CommandBatchRevertOutcome",
			"A batch that tried no revert answers None, which is the natural answer for a kept batch and for one that never ran, and no code reads it as a revert."
		),

		(
			"KeyStrokeDispatchOutcome",
			"A method returns it directly, and NotHandled, which leaves no trace of the stroke, is the natural answer for a stroke nobody took."
		)
	);

	[TestMethod]
	public void APublicOutcomeEnumStartsWithUnknown()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);

		foreach (EnumDeclarationSyntax declaration in LibraryNodes().OfType<EnumDeclarationSyntax>())
		{
			string name = declaration.Identifier.ValueText;

			if (!name.EndsWith("Outcome", StringComparison.Ordinal) || !IsPublicDeclaration(declaration))
				continue;

			(string? zeroMember, string? unreadableMember) = ZeroMember(declaration);

			if (zeroMember == "Unknown" || s_outcomeZeroValues.Allows(name))
				continue;

			violations.Add(
				s_outcomeZeroValues.Rejection(
					unreadableMember is null
						? $"{name} is an outcome enum whose zero value is not Unknown. Name its zero member Unknown, so that a result built without an outcome never reads as a success."
						: $"{name}.{unreadableMember} has a value that is not a plain decimal literal, so the guard cannot find the zero member. Write the value as a decimal number.",

					Guard
				)
			);
		}

		foreach (string message in s_outcomeZeroValues.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(
			violations,
			"Outcome zero values:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void APublicOutcomeEnumGivesEveryMemberAnExplicitValue()
	{
		List<string> violations = [];

		foreach (EnumDeclarationSyntax declaration in LibraryNodes().OfType<EnumDeclarationSyntax>())
		{
			string name = declaration.Identifier.ValueText;

			if (!name.EndsWith("Outcome", StringComparison.Ordinal) || !IsPublicDeclaration(declaration))
				continue;

			foreach (EnumMemberDeclarationSyntax member in declaration.Members.Where(member => member.EqualsValue is null))
			{
				violations.Add(
					$"{name}.{member.Identifier.ValueText} has no explicit value. Give every member of a public outcome enum its number, so that inserting a member cannot renumber the rest."
				);
			}
		}

		Assert.IsEmpty(
			violations,
			"Implicit outcome values:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void ATypeWithARestrictedRoleSuffixIsListed()
	{
		List<string> violations = [];

		// An interface is listed through the class it describes: IKeyBindingService is covered by the row of KeyBindingService.
		IEnumerable<string> stems = LibraryTypeNames()
			.Select(name => name.Length > 1 && name[0] == 'I' && char.IsUpper(name[1]) ? name[1..] : name)
			.Distinct(StringComparer.Ordinal);

		foreach (string name in stems.Where(name => s_restrictedSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal))))
		{
			if (!s_roleTypes.Allows(name))
				violations.Add(s_roleTypes.Rejection($"{name} ends in a suffix that the vocabulary restricts to one meaning.", Guard));
		}

		violations.AddRange(s_roleTypes.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "Role-suffix types:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AWireTypeTakesAWireSuffixUnlessItIsAnEnumAConverterOrListed()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);
		string suffixes = string.Join(", ", s_wireSuffixes[..^1]) + " or " + s_wireSuffixes[^1];

		IEnumerable<LibraryType> wireTypes = LibraryTypes()
			.Where(type =>
				type.Project == WireProject
				&& type.Namespace == WireProject
				&& type.IsTopLevel
				&& !type.IsEnum
				&& !type.Name.EndsWith("JsonConverter", StringComparison.Ordinal)
			);

		foreach (LibraryType type in wireTypes)
		{
			if (s_wireSuffixes.Any(suffix => type.Name.EndsWith(suffix, StringComparison.Ordinal)) || s_wireNames.Allows(type.Name))
				continue;

			violations.Add(
				s_wireNames.Rejection(
					$"{type.Name} is a wire type that does not end in {suffixes}. A wire structure takes the name of the specification and one suffix.",
					Guard
				)
			);
		}

		foreach (string message in s_wireNames.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(
			violations,
			"Wire type names:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void NoEnumIsNamedResult()
	{
		List<string> violations =
		[
			.. LibraryNodes()
				.OfType<EnumDeclarationSyntax>()
				.Where(declaration => declaration.Identifier.ValueText.EndsWith("Result", StringComparison.Ordinal))
				.Select(declaration =>
					$"{declaration.SyntaxTree.FilePath}: {declaration.Identifier.ValueText} is an enum named ...Result. A ...Result is an envelope around a payload; an enum that classifies what happened is an ...Outcome."
				)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		Assert.IsEmpty(violations, "Result enums:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AnEventIsAnEventHandler()
	{
		List<string> violations =
		[
			.. LibraryEvents()
				.Where(libraryEvent => !IsEventHandler(libraryEvent.Type))
				.Select(libraryEvent =>
					$"{libraryEvent.Path}: {libraryEvent.Name} is typed {libraryEvent.Type}. An event is an EventHandler or an EventHandler<TEventArgs>, never an Action or a custom delegate."
				)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		Assert.IsEmpty(violations, "Event types:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void AnEventPayloadIsNamedAfterItsEvent()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);

		foreach (LibraryEvent libraryEvent in LibraryEvents())
		{
			if (
				SimpleName(libraryEvent.Type)
				is not GenericNameSyntax { Identifier.ValueText: "EventHandler", TypeArgumentList.Arguments: [var payload] }
			)
			{
				continue;
			}

			string payloadName = SimpleName(payload)?.Identifier.ValueText ?? payload.ToString();
			string expected = libraryEvent.EventName + "EventArgs";

			if (!string.Equals(payloadName, expected, StringComparison.Ordinal))
			{
				violations.Add(
					$"{libraryEvent.Path}: {libraryEvent.Name} carries {payloadName}. The payload of an EventHandler<T> event is named {{EventName}}EventArgs, so name it {expected}."
				);
			}
		}

		Assert.IsEmpty(
			violations,
			"Event payloads:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void APublicTypeBeginsWithTextOnlyWhereTextIsTheSubject()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);

		foreach (LibraryType type in LibraryTypes().Where(type => type.IsPublic && type.Project != WireProject && IsTextPrefixed(type.Name)))
		{
			string stem = type.Name.StartsWith("IText", StringComparison.Ordinal) ? type.Name[1..] : type.Name;

			string? entry = s_textStems
				.Entries.Where(candidate => stem.StartsWith(candidate, StringComparison.Ordinal))
				.MaxBy(candidate => candidate.Length);

			if (entry is null || !s_textStems.Allows(entry))
			{
				violations.Add(
					s_textStems.Rejection(
						$"{type.Name} begins with Text, so it names text or an engine type or a brand. Drop the prefix and name the concept, as the LSP does.",
						Guard
					)
				);
			}
		}

		foreach (string message in s_textStems.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(
			violations,
			"Text-prefixed types:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void APublicTypeBeginsWithLspOnlyWhenItNamesTheProtocolAsAWhole()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);

		foreach (
			string name in LibraryTypes()
				.Where(type => type.IsPublic && IsPrefixed(type.Name, "Lsp"))
				.Select(type => type.Name)
				.Distinct(StringComparer.Ordinal)
		)
		{
			if (!s_lspTypes.Allows(name))
			{
				violations.Add(
					s_lspTypes.Rejection(
						$"{name} begins with Lsp, which names the protocol as a whole. A type about the server, its process or a session with it takes LanguageServer.",
						Guard
					)
				);
			}
		}

		foreach (string message in s_lspTypes.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(
			violations,
			"Lsp-prefixed types:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void AResourceKeysHolderIsNamedForTheFeatureOfItsPackage()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);
		HashSet<string> holders = new(StringComparer.Ordinal);

		foreach (LibraryType type in LibraryTypes())
		{
			if (!type.IsPublic || !type.IsTopLevel || !type.Name.EndsWith("ResourceKeys", StringComparison.Ordinal))
				continue;

			holders.Add(type.Name);

			string expected = FeatureSegment(type.Project) + "ResourceKeys";

			if (type.Name != expected && !s_resourceKeyHolders.Allows(type.Name))
			{
				violations.Add(
					s_resourceKeyHolders.Rejection(
						$"{type.Project} declares {type.Name}, which a control of the package reads its keys from, so the holder is named {expected} for the feature segment of the package.",
						Guard
					)
				);
			}
		}

		Assert.Contains(
			"TreeListResourceKeys",
			holders,
			"No resource-key holder named TreeListResourceKeys was found, so the guard reads no holder."
		);

		foreach (string message in s_resourceKeyHolders.UnmatchedMessages(Guard))
			violations.Add(message);

		Assert.IsEmpty(
			violations,
			"Resource-key holders:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void ATypeNamedOperationsIsAStaticClass()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);
		int holders = 0;

		foreach (BaseTypeDeclarationSyntax type in LibraryNodes().OfType<BaseTypeDeclarationSyntax>())
		{
			if (!IsPublicDeclaration(type) || !type.Identifier.ValueText.EndsWith("Operations", StringComparison.Ordinal))
				continue;

			holders++;

			if (type is not ClassDeclarationSyntax || !type.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.StaticKeyword)))
			{
				violations.Add(
					$"{type.SyntaxTree.FilePath}: {type.Identifier.ValueText} ends in Operations, which names a public static function group. Name a type that holds state or a value after what it holds."
				);
			}
		}

		Assert.IsGreaterThan(0, holders, "No public type ends in Operations, so the guard checks nothing.");

		Assert.IsEmpty(
			violations,
			"Operations types:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void NoTypeTakesTheNameOfItsNamespace()
	{
		List<string> violations =
		[
			.. LibraryTypes()
				.Where(type => type.IsTopLevel && type.Namespace is not null && type.Namespace.Split('.')[^1] == type.Name)
				.Select(type =>
					$"{type.Namespace}.{type.Name} takes the name of its namespace, so a sibling namespace sees the namespace and not the type. Name what the type holds, such as an ...Information type for a feature's answer."
				)
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal),
		];

		Assert.IsEmpty(violations, "Types named like their namespace:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	[TestMethod]
	public void APositionalHooksRecordHoldsAtMostThreeDelegates()
	{
		HashSet<string> violations = new(StringComparer.Ordinal);
		int positional = 0;

		foreach (RecordDeclarationSyntax record in LibraryNodes().OfType<RecordDeclarationSyntax>())
		{
			if (!record.Identifier.ValueText.EndsWith("Hooks", StringComparison.Ordinal) || record.ParameterList is not { } parameters)
				continue;

			positional++;

			int delegates = parameters.Parameters.Count(parameter =>
				parameter.Type is { } type && SimpleName(type) is { Identifier.ValueText: "Action" or "Func" }
			);

			if (delegates > 3)
			{
				violations.Add(
					$"{record.SyntaxTree.FilePath}: {record.Identifier.ValueText} is a positional record of {delegates} delegates. A hooks bundle of more than three delegates is a sealed class with init-only properties, required for each required delegate, so a call site names each hook."
				);
			}
		}

		Assert.IsGreaterThan(0, positional, "No positional hooks record was found, so the guard checks nothing.");

		Assert.IsEmpty(
			violations,
			"Hooks records:" + Environment.NewLine + string.Join(Environment.NewLine, violations.Order(StringComparer.Ordinal))
		);
	}

	[TestMethod]
	public void NoPublicTypeOfAKeyBindingsPackageStartsWithCommand()
	{
		string[] baselines =
		[
			.. RepositoryModel
				.PublicApiBaselines()
				.Where(path => path.Replace('\\', '/').Contains("/src/Toolkit/KeyBindings/", StringComparison.Ordinal)),
		];

		Assert.IsNotEmpty(baselines, "No public API baseline sits below src/Toolkit/KeyBindings, so the guard reads no key-binding type.");

		List<string> names = [];

		foreach (string baseline in baselines)
		{
			foreach (string line in File.ReadLines(baseline))
			{
				if (DeclaredTypeName(line) is { } name)
					names.Add(name);
			}
		}

		Assert.IsNotEmpty(names, "The key-binding baselines declare no type, so the guard checks nothing.");
		Assert.Contains("KeyBindingService", names, "The baselines lack the service type of the key bindings, so the guard reads the wrong lines.");

		List<string> violations =
		[
			.. names
				.Where(name => IsPrefixed(name, "Command") || (name.StartsWith('I') && IsPrefixed(name[1..], "Command")))
				.Distinct(StringComparer.Ordinal)
				.Order(StringComparer.Ordinal)
				.Select(name =>
					$"{name} starts with Command, which Nickelony.Toolkit.Commands owns. Name a type of the key bindings after the key binding, such as KeyBindingCatalog."
				),
		];

		Assert.IsEmpty(violations, "Key-binding types named Command:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>
	/// The segment of a package id that names its feature, which is the last one before the engine of a binding,
	/// so <c>Nickelony.Toolkit.DragAndDrop.Wpf</c> yields <c>DragAndDrop</c>.
	/// </summary>
	private static string FeatureSegment(string packageId)
	{
		string[] segments = packageId.Split('.');
		return segments[^1] is "Wpf" or "Avalonia" ? segments[^2] : segments[^1];
	}

	// A type line of a baseline is the declared name with no signature: a member carries "->" or a parameter list, and a modifier precedes the name.
	private static string? DeclaredTypeName(string line)
	{
		if (line.Length == 0 || line[0] == '#' || line.Contains("->", StringComparison.Ordinal) || line.Contains('(', StringComparison.Ordinal))
			return null;

		string declared = line[(line.LastIndexOf(' ') + 1)..];
		int generic = declared.IndexOf('<', StringComparison.Ordinal);

		if (generic >= 0)
			declared = declared[..generic];

		return declared[(declared.LastIndexOf('.') + 1)..];
	}

	private static bool IsTextPrefixed(string name) => IsPrefixed(name, "Text") || (name.StartsWith('I') && IsPrefixed(name[1..], "Text"));

	private static bool IsPrefixed(string name, string prefix) =>
		name.StartsWith(prefix, StringComparison.Ordinal) && (name.Length == prefix.Length || char.IsUpper(name[prefix.Length]));

	private static bool IsEventHandler(TypeSyntax type)
	{
		return SimpleName(type)
			is IdentifierNameSyntax { Identifier.ValueText: "EventHandler" }
				or GenericNameSyntax { Identifier.ValueText: "EventHandler", TypeArgumentList.Arguments.Count: 1 };
	}

	/// <summary>
	/// The last name of a possibly qualified or nullable type, such as <c>EventHandler&lt;X&gt;</c>
	/// from <c>System.EventHandler&lt;X&gt;?</c> or <c>global::System.EventHandler&lt;X&gt;</c>.
	/// </summary>
	private static SimpleNameSyntax? SimpleName(TypeSyntax type)
	{
		return type switch
		{
			NullableTypeSyntax nullable => SimpleName(nullable.ElementType),
			QualifiedNameSyntax qualified => qualified.Right,
			AliasQualifiedNameSyntax aliasQualified => aliasQualified.Name,
			SimpleNameSyntax simple => simple,
			_ => null,
		};
	}

	/// <summary>The events the library projects declare, as a field-like event or one with accessors.</summary>
	private static IEnumerable<LibraryEvent> LibraryEvents()
	{
		foreach (SyntaxNode node in LibraryNodes())
		{
			switch (node)
			{
				case EventFieldDeclarationSyntax field:
					foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
					{
						yield return new LibraryEvent(
							Path: node.SyntaxTree.FilePath,
							Owner: DeclaringTypeName(node),
							EventName: variable.Identifier.ValueText,
							Type: field.Declaration.Type
						);
					}

					break;

				// An explicit interface implementation keeps the delegate type that the interface declares, as INotifyPropertyChanged does.
				case EventDeclarationSyntax { ExplicitInterfaceSpecifier: not null }:
					break;

				case EventDeclarationSyntax declaration:
					yield return new LibraryEvent(
						Path: node.SyntaxTree.FilePath,
						Owner: DeclaringTypeName(node),
						EventName: declaration.Identifier.ValueText,
						Type: declaration.Type
					);

					break;
			}
		}
	}

	/// <summary>Reports whether a type and every type that encloses it is declared <c>public</c>.</summary>
	private static bool IsPublicDeclaration(BaseTypeDeclarationSyntax declaration)
	{
		return declaration.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword))
			&& declaration
				.Ancestors()
				.OfType<BaseTypeDeclarationSyntax>()
				.All(owner => owner.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword)));
	}

	/// <summary>
	/// The name of the member that holds
	/// the value 0, or <see langword="null"/> when no member does, together with the first member whose value
	/// is no plain decimal literal, such as a hexadecimal number or a shift, which ends the search because the later
	/// values cannot be counted.
	/// </summary>
	private static (string? Zero, string? Unreadable) ZeroMember(EnumDeclarationSyntax declaration)
	{
		long next = 0;

		foreach (EnumMemberDeclarationSyntax member in declaration.Members)
		{
			if (
				member.EqualsValue is { } equals
				&& !long.TryParse(s: equals.Value.ToString(), style: NumberStyles.Integer, provider: CultureInfo.InvariantCulture, result: out next)
			)
			{
				return (null, member.Identifier.ValueText);
			}

			if (next == 0)
				return (member.Identifier.ValueText, null);

			next++;
		}

		return (null, null);
	}

	private static string DeclaringTypeName(SyntaxNode node)
	{
		BaseTypeDeclarationSyntax? owner = node.Ancestors().OfType<BaseTypeDeclarationSyntax>().FirstOrDefault();
		return owner?.Identifier.ValueText ?? string.Empty;
	}

	/// <summary>
	/// The names of the types the library projects declare, with the files they link, reading every branch
	/// of each file's conditional blocks.
	/// </summary>
	private static IEnumerable<string> LibraryTypeNames()
	{
		HashSet<string> names = new(StringComparer.Ordinal);

		foreach (SyntaxNode node in LibraryNodes())
		{
			switch (node)
			{
				case BaseTypeDeclarationSyntax type:
					names.Add(type.Identifier.ValueText);
					break;

				case DelegateDeclarationSyntax @delegate:
					names.Add(@delegate.Identifier.ValueText);
					break;
			}
		}

		return names.Order(StringComparer.Ordinal);
	}

	/// <summary>
	/// The types the library projects declare, with the project that compiles them, reading every branch of each file's
	/// conditional blocks.
	/// </summary>
	private static IEnumerable<LibraryType> LibraryTypes()
	{
		foreach (ProjectFile project in RepositoryModel.SourceProjects.Concat(RepositoryModel.SampleProjects))
		{
			foreach (string path in project.Sources)
			{
				foreach (SyntaxTree tree in RepositoryModel.Source(path).TreesOfEveryBranch(project.DefineConstants))
				{
					foreach (BaseTypeDeclarationSyntax type in tree.GetRoot().DescendantNodes().OfType<BaseTypeDeclarationSyntax>())
					{
						yield return new LibraryType(
							Project: project.Name,
							Name: type.Identifier.ValueText,
							Namespace: type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>().FirstOrDefault()?.Name.ToString(),
							IsPublic: type.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword)),
							IsTopLevel: type.Parent is BaseNamespaceDeclarationSyntax or CompilationUnitSyntax,
							IsEnum: type is EnumDeclarationSyntax
						);
					}
				}
			}
		}
	}

	/// <summary>
	/// Every syntax node of the files the library projects compile, reading every branch of each file's
	/// conditional blocks.
	/// </summary>
	private static IEnumerable<SyntaxNode> LibraryNodes()
	{
		foreach (ProjectFile project in RepositoryModel.SourceProjects.Concat(RepositoryModel.SampleProjects))
		{
			foreach (string path in project.Sources)
			{
				foreach (SyntaxTree tree in RepositoryModel.Source(path).TreesOfEveryBranch(project.DefineConstants))
				{
					foreach (SyntaxNode node in tree.GetRoot().DescendantNodes())
						yield return node;
				}
			}
		}
	}

	/// <summary>A type a library project declares, with the namespace that holds it.</summary>
	private readonly record struct LibraryType(string Project, string Name, string? Namespace, bool IsPublic, bool IsTopLevel, bool IsEnum);

	/// <summary>An event of a library type, with the file that declares it.</summary>
	private readonly record struct LibraryEvent(string Path, string Owner, string EventName, TypeSyntax Type)
	{
		/// <summary>The event as a reader names it, <c>Owner.EventName</c>.</summary>
		internal string Name => Owner.Length == 0 ? EventName : Owner + "." + EventName;
	}
}
