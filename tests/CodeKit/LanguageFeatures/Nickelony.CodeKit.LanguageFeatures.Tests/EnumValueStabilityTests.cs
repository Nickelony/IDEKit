using System.Globalization;
using Nickelony.CodeKit.LanguageFeatures.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Formatting;
using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.LanguageFeatures.Refresh;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.CodeKit.LanguageFeatures.Synchronization;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void CodeActionTriggerKindValues_AreStable() =>
		AssertPinnedValues((CodeActionTriggerKind.Invoked, 0), (CodeActionTriggerKind.Automatic, 1));

	[TestMethod]
	public void CompletionInsertTextFormatValues_AreStable() =>
		AssertPinnedValues((CompletionInsertTextFormat.PlainText, 1), (CompletionInsertTextFormat.Snippet, 2));

	[TestMethod]
	public void CompletionInsertTextModeValues_AreStable() =>
		AssertPinnedValues((CompletionInsertTextMode.AsIs, 1), (CompletionInsertTextMode.AdjustIndentation, 2));

	[TestMethod]
	public void CompletionItemTagValues_AreStable() => AssertPinnedValues((CompletionItemTag.Deprecated, 1));

	[TestMethod]
	public void DocumentHighlightKindValues_AreStable() =>
		AssertPinnedValues((DocumentHighlightKind.Text, 0), (DocumentHighlightKind.Read, 1), (DocumentHighlightKind.Write, 2));

	[TestMethod]
	public void DocumentSaveReasonValues_AreStable() =>
		AssertPinnedValues((DocumentSaveReason.Manual, 1), (DocumentSaveReason.AfterDelay, 2), (DocumentSaveReason.FocusOut, 3));

	[TestMethod]
	public void TextEditConversionOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(TextEditConversionOutcome.Unknown, 0),
			(TextEditConversionOutcome.Converted, 1),
			(TextEditConversionOutcome.InvalidRange, 2),
			(TextEditConversionOutcome.Conflict, 3)
		);
	}

	[TestMethod]
	public void FormattingOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(FormattingOutcome.Unknown, 0),
			(FormattingOutcome.Applied, 1),
			(FormattingOutcome.NothingToApply, 2),
			(FormattingOutcome.Stale, 3),
			(FormattingOutcome.Rejected, 4),
			(FormattingOutcome.Canceled, 5)
		);
	}

	[TestMethod]
	public void InlayHintKindValues_AreStable() =>
		AssertPinnedValues((InlayHintKind.Other, 0), (InlayHintKind.Type, 1), (InlayHintKind.Parameter, 2));

	[TestMethod]
	public void InlineCompletionTriggerKindValues_AreStable() =>
		AssertPinnedValues((InlineCompletionTriggerKind.Invoked, 0), (InlineCompletionTriggerKind.Automatic, 1));

	[TestMethod]
	public void InlineValueKindValues_AreStable() =>
		AssertPinnedValues((InlineValueKind.Text, 0), (InlineValueKind.VariableLookup, 1), (InlineValueKind.EvaluatableExpression, 2));

	[TestMethod]
	public void MarkupKindValues_AreStable() => AssertPinnedValues((MarkupKind.PlainText, 0), (MarkupKind.Markdown, 1));

	[TestMethod]
	public void FeatureRefreshKindValues_AreStable()
	{
		AssertPinnedValues((FeatureRefreshKind.InlayHints, 1), (FeatureRefreshKind.CodeLenses, 2), (FeatureRefreshKind.InlineValues, 3));
	}

	[TestMethod]
	public void RenamePreparationOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(RenamePreparationOutcome.Unknown, 0),
			(RenamePreparationOutcome.Renameable, 1),
			(RenamePreparationOutcome.NotRenameable, 2),
			(RenamePreparationOutcome.Unsupported, 3),
			(RenamePreparationOutcome.Failed, 4),
			(RenamePreparationOutcome.Canceled, 5)
		);
	}

	[TestMethod]
	public void RenameOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(RenameOutcome.Unknown, 0),
			(RenameOutcome.Edited, 1),
			(RenameOutcome.NothingToChange, 2),
			(RenameOutcome.Rejected, 3),
			(RenameOutcome.Unsupported, 4),
			(RenameOutcome.Failed, 5),
			(RenameOutcome.Canceled, 6),
			(RenameOutcome.FileOperationsWithheld, 7)
		);
	}

	[TestMethod]
	public void SignatureHelpTriggerKindValues_AreStable()
	{
		AssertPinnedValues(
			(SignatureHelpTriggerKind.Invoked, 1),
			(SignatureHelpTriggerKind.TriggerCharacter, 2),
			(SignatureHelpTriggerKind.ContentChange, 3)
		);
	}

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
