using System.Globalization;

namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void CodeActionTriggerKindValues_AreStable() =>
		AssertPinnedValues((CodeActionTriggerKind.Invoked, 1), (CodeActionTriggerKind.Automatic, 2));

	[TestMethod]
	public void CompletionItemKindValues_AreStable()
	{
		AssertPinnedValues(
			(CompletionItemKind.Text, 1),
			(CompletionItemKind.Method, 2),
			(CompletionItemKind.Function, 3),
			(CompletionItemKind.Constructor, 4),
			(CompletionItemKind.Field, 5),
			(CompletionItemKind.Variable, 6),
			(CompletionItemKind.Class, 7),
			(CompletionItemKind.Interface, 8),
			(CompletionItemKind.Module, 9),
			(CompletionItemKind.Property, 10),
			(CompletionItemKind.Unit, 11),
			(CompletionItemKind.Value, 12),
			(CompletionItemKind.Enum, 13),
			(CompletionItemKind.Keyword, 14),
			(CompletionItemKind.Snippet, 15),
			(CompletionItemKind.Color, 16),
			(CompletionItemKind.File, 17),
			(CompletionItemKind.Reference, 18),
			(CompletionItemKind.Folder, 19),
			(CompletionItemKind.EnumMember, 20),
			(CompletionItemKind.Constant, 21),
			(CompletionItemKind.Struct, 22),
			(CompletionItemKind.Event, 23),
			(CompletionItemKind.Operator, 24),
			(CompletionItemKind.TypeParameter, 25)
		);
	}

	[TestMethod]
	public void CompletionItemTagValues_AreStable() => AssertPinnedValues((CompletionItemTag.Deprecated, 1));

	[TestMethod]
	public void CompletionTriggerKindValues_AreStable()
	{
		AssertPinnedValues(
			(CompletionTriggerKind.Invoked, 1),
			(CompletionTriggerKind.TriggerCharacter, 2),
			(CompletionTriggerKind.TriggerForIncompleteCompletions, 3)
		);
	}

	[TestMethod]
	public void DiagnosticSeverityValues_AreStable()
	{
		AssertPinnedValues(
			(DiagnosticSeverity.Error, 1),
			(DiagnosticSeverity.Warning, 2),
			(DiagnosticSeverity.Information, 3),
			(DiagnosticSeverity.Hint, 4)
		);
	}

	[TestMethod]
	public void DiagnosticTagValues_AreStable() => AssertPinnedValues((DiagnosticTag.Unnecessary, 1), (DiagnosticTag.Deprecated, 2));

	[TestMethod]
	public void DocumentHighlightKindValues_AreStable() =>
		AssertPinnedValues((DocumentHighlightKind.Text, 1), (DocumentHighlightKind.Read, 2), (DocumentHighlightKind.Write, 3));

	[TestMethod]
	public void FileChangeTypeValues_AreStable() =>
		AssertPinnedValues((FileChangeType.Created, 1), (FileChangeType.Changed, 2), (FileChangeType.Deleted, 3));

	[TestMethod]
	public void FileOperationPatternKindValues_AreStable() =>
		AssertPinnedValues((FileOperationPatternKind.File, 0), (FileOperationPatternKind.Folder, 1));

	[TestMethod]
	public void InlayHintKindValues_AreStable() => AssertPinnedValues((InlayHintKind.Type, 1), (InlayHintKind.Parameter, 2));

	[TestMethod]
	public void InlineCompletionTriggerKindValues_AreStable() =>
		AssertPinnedValues((InlineCompletionTriggerKind.Invoked, 1), (InlineCompletionTriggerKind.Automatic, 2));

	[TestMethod]
	public void InsertTextFormatValues_AreStable() => AssertPinnedValues((InsertTextFormat.PlainText, 1), (InsertTextFormat.Snippet, 2));

	[TestMethod]
	public void InsertTextModeValues_AreStable() => AssertPinnedValues((InsertTextMode.AsIs, 1), (InsertTextMode.AdjustIndentation, 2));

	[TestMethod]
	public void MarkupKindValues_AreStable() => AssertPinnedValues((MarkupKind.PlainText, 0), (MarkupKind.Markdown, 1));

	[TestMethod]
	public void MessageTypeValues_AreStable() =>
		AssertPinnedValues((MessageType.Error, 1), (MessageType.Warning, 2), (MessageType.Info, 3), (MessageType.Log, 4), (MessageType.Debug, 5));

	[TestMethod]
	public void SignatureHelpTriggerKindValues_AreStable()
	{
		AssertPinnedValues(
			(SignatureHelpTriggerKind.Invoked, 1),
			(SignatureHelpTriggerKind.TriggerCharacter, 2),
			(SignatureHelpTriggerKind.ContentChange, 3)
		);
	}

	[TestMethod]
	public void SymbolKindValues_AreStable()
	{
		AssertPinnedValues(
			(SymbolKind.File, 1),
			(SymbolKind.Module, 2),
			(SymbolKind.Namespace, 3),
			(SymbolKind.Package, 4),
			(SymbolKind.Class, 5),
			(SymbolKind.Method, 6),
			(SymbolKind.Property, 7),
			(SymbolKind.Field, 8),
			(SymbolKind.Constructor, 9),
			(SymbolKind.Enum, 10),
			(SymbolKind.Interface, 11),
			(SymbolKind.Function, 12),
			(SymbolKind.Variable, 13),
			(SymbolKind.Constant, 14),
			(SymbolKind.String, 15),
			(SymbolKind.Number, 16),
			(SymbolKind.Boolean, 17),
			(SymbolKind.Array, 18),
			(SymbolKind.Object, 19),
			(SymbolKind.Key, 20),
			(SymbolKind.Null, 21),
			(SymbolKind.EnumMember, 22),
			(SymbolKind.Struct, 23),
			(SymbolKind.Event, 24),
			(SymbolKind.Operator, 25),
			(SymbolKind.TypeParameter, 26)
		);
	}

	[TestMethod]
	public void SymbolTagValues_AreStable() => AssertPinnedValues((SymbolTag.Deprecated, 1));

	[TestMethod]
	public void TextDocumentSaveReasonValues_AreStable() =>
		AssertPinnedValues((TextDocumentSaveReason.Manual, 1), (TextDocumentSaveReason.AfterDelay, 2), (TextDocumentSaveReason.FocusOut, 3));

	[TestMethod]
	public void TextDocumentSyncKindValues_AreStable() =>
		AssertPinnedValues((TextDocumentSyncKind.None, 0), (TextDocumentSyncKind.Full, 1), (TextDocumentSyncKind.Incremental, 2));

	[TestMethod]
	public void TraceValueValues_AreStable() => AssertPinnedValues((TraceValue.Off, 0), (TraceValue.Messages, 1), (TraceValue.Verbose, 2));

	[TestMethod]
	public void WatchKindsValues_AreStable() =>
		AssertPinnedValues((WatchKinds.None, 0), (WatchKinds.Create, 1), (WatchKinds.Change, 2), (WatchKinds.Delete, 4), (WatchKinds.All, 7));

	/// <summary>
	/// Pins every member of one enum exactly once: an added member, a renumbered member, a duplicated pin,
	/// or (for non-flags enums) a duplicated numeric value all fail the test.
	/// </summary>
	private static void AssertPinnedValues<TEnum>(params (TEnum Member, int Value)[] pinned)
		where TEnum : struct, Enum
	{
		TEnum[] members = Enum.GetValues<TEnum>();

		Assert.HasCount(members.Length, pinned, $"Every {typeof(TEnum).Name} member must be pinned exactly once.");

		var pinnedNames = new HashSet<string>(StringComparer.Ordinal);
		var pinnedValues = new HashSet<int>();

		foreach ((TEnum member, int value) in pinned)
		{
			string name = member.ToString();

			Assert.IsTrue(pinnedNames.Add(name), $"The {typeof(TEnum).Name} member {name} is pinned more than once.");
			Assert.AreEqual(value, Convert.ToInt32(member, CultureInfo.InvariantCulture), $"The value of {typeof(TEnum).Name}.{name} changed.");

			if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
				Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}
