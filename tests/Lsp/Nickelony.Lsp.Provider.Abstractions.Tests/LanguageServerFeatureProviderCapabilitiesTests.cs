namespace Nickelony.Lsp.Provider.Abstractions.Tests;

[TestClass]
public sealed class LanguageServerFeatureProviderCapabilitiesTests
{
	private static readonly LanguageServerFeatureProviderCapabilities s_everything = new()
	{
		SupportsHover = true,
		SupportsDefinition = true,
		SupportsTypeDefinition = true,
		SupportsDeclaration = true,
		SupportsImplementation = true,
		SupportsSignatureHelp = true,
		SupportsReferences = true,
		SupportsDocumentHighlights = true,
		SupportsSelectionRanges = true,
		SupportsDocumentLinks = true,
		SupportsInlayHints = true,
		SupportsInlineCompletions = true,
		SupportsCodeLenses = true,
		SupportsDocumentColors = true,
		SupportsLinkedEditing = true,
		SupportsInlineValues = true,
		SupportsCallHierarchy = true,
		SupportsTypeHierarchy = true,
		SupportsRename = true,
		SupportsPrepareRename = true,
		SupportsCompletion = true,
		SupportsCodeActions = true,
		SupportsDocumentSymbols = true,
		SupportsWorkspaceSymbols = true,
		SupportsFormatting = true,
		SupportsRangeFormatting = true,
		SupportsOnTypeFormatting = true,
		SupportsFoldingRanges = true,
		SupportsSemanticTokensFull = true,
		SupportsSemanticTokensRange = true,
	};

	[TestMethod]
	public void None_AdvertisesNoFeature()
	{
		LanguageServerFeatureProviderCapabilities none = LanguageServerFeatureProviderCapabilities.None;

		Assert.IsFalse(none.SupportsHover);
		Assert.IsFalse(none.SupportsDefinition);
		Assert.IsFalse(none.SupportsTypeDefinition);
		Assert.IsFalse(none.SupportsDeclaration);
		Assert.IsFalse(none.SupportsImplementation);
		Assert.IsFalse(none.SupportsSignatureHelp);
		Assert.IsFalse(none.SupportsReferences);
		Assert.IsFalse(none.SupportsDocumentHighlights);
		Assert.IsFalse(none.SupportsSelectionRanges);
		Assert.IsFalse(none.SupportsDocumentLinks);
		Assert.IsFalse(none.SupportsInlayHints);
		Assert.IsFalse(none.SupportsInlineCompletions);
		Assert.IsFalse(none.SupportsCodeLenses);
		Assert.IsFalse(none.SupportsDocumentColors);
		Assert.IsFalse(none.SupportsLinkedEditing);
		Assert.IsFalse(none.SupportsInlineValues);
		Assert.IsFalse(none.SupportsCallHierarchy);
		Assert.IsFalse(none.SupportsTypeHierarchy);
		Assert.IsFalse(none.SupportsRename);
		Assert.IsFalse(none.SupportsPrepareRename);
		Assert.IsFalse(none.SupportsCompletion);
		Assert.IsFalse(none.SupportsCodeActions);
		Assert.IsFalse(none.SupportsDocumentSymbols);
		Assert.IsFalse(none.SupportsWorkspaceSymbols);
		Assert.IsFalse(none.SupportsFormatting);
		Assert.IsFalse(none.SupportsRangeFormatting);
		Assert.IsFalse(none.SupportsOnTypeFormatting);
		Assert.IsEmpty(none.OnTypeFormattingTriggerCharacters);
		Assert.IsFalse(none.SupportsFoldingRanges);
		Assert.IsFalse(none.SupportsSemanticTokensFull);
		Assert.IsFalse(none.SupportsSemanticTokensRange);
	}

	[TestMethod]
	public void None_AdvertisesNoTriggerCharacters()
	{
		LanguageServerFeatureProviderCapabilities none = LanguageServerFeatureProviderCapabilities.None;

		Assert.IsEmpty(none.CompletionTriggerCharacters);
		Assert.IsEmpty(none.SignatureHelpTriggerCharacters);
		Assert.IsEmpty(none.SignatureHelpRetriggerCharacters);
	}

	[TestMethod]
	public void None_IsOneSharedInstance()
	{
		LanguageServerFeatureProviderCapabilities first = LanguageServerFeatureProviderCapabilities.None;
		LanguageServerFeatureProviderCapabilities second = LanguageServerFeatureProviderCapabilities.None;

		Assert.AreSame(first, second);
	}

	[TestMethod]
	public void Equality_ComparesEveryFlag()
	{
		Assert.AreEqual(s_everything, s_everything with { });
		Assert.AreEqual(s_everything.GetHashCode(), (s_everything with { }).GetHashCode());

		Assert.AreNotEqual(s_everything, s_everything with { SupportsHover = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsDefinition = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsTypeDefinition = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsDeclaration = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsImplementation = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsSignatureHelp = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsReferences = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsDocumentHighlights = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsSelectionRanges = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsDocumentLinks = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsInlayHints = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsInlineCompletions = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsCodeLenses = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsDocumentColors = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsLinkedEditing = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsInlineValues = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsCallHierarchy = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsTypeHierarchy = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsRename = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsPrepareRename = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsCompletion = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsCodeActions = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsDocumentSymbols = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsWorkspaceSymbols = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsFormatting = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsRangeFormatting = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsOnTypeFormatting = false });
		Assert.AreNotEqual(s_everything, s_everything with { OnTypeFormattingTriggerCharacters = ["}"] });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsFoldingRanges = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsSemanticTokensFull = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsSemanticTokensRange = false });
		Assert.AreNotEqual(s_everything, LanguageServerFeatureProviderCapabilities.None);
	}

	[TestMethod]
	public void Equality_ComparesEveryTriggerCharacterList()
	{
		LanguageServerFeatureProviderCapabilities withTriggers = s_everything with
		{
			CompletionTriggerCharacters = ["."],
			SignatureHelpTriggerCharacters = ["("],
			SignatureHelpRetriggerCharacters = [","],
		};

		Assert.AreEqual(withTriggers, withTriggers with { });
		Assert.AreEqual(withTriggers.GetHashCode(), (withTriggers with { }).GetHashCode());

		Assert.AreNotEqual(withTriggers, withTriggers with { CompletionTriggerCharacters = [":"] });
		Assert.AreNotEqual(withTriggers, withTriggers with { SignatureHelpTriggerCharacters = ["["] });
		Assert.AreNotEqual(withTriggers, withTriggers with { SignatureHelpRetriggerCharacters = [";"] });
		Assert.AreNotEqual(withTriggers, s_everything);
	}

	[TestMethod]
	public void Equality_ComparesTriggerCharacterListsByContent()
	{
		LanguageServerFeatureProviderCapabilities first = s_everything with
		{
			CompletionTriggerCharacters = [".", ":"],
			SignatureHelpTriggerCharacters = ["("],
			SignatureHelpRetriggerCharacters = [","],
		};

		LanguageServerFeatureProviderCapabilities second = new()
		{
			SupportsHover = true,
			SupportsDefinition = true,
			SupportsTypeDefinition = true,
			SupportsDeclaration = true,
			SupportsImplementation = true,
			SupportsSignatureHelp = true,
			SupportsReferences = true,
			SupportsDocumentHighlights = true,
			SupportsSelectionRanges = true,
			SupportsDocumentLinks = true,
			SupportsInlayHints = true,
			SupportsInlineCompletions = true,
			SupportsCodeLenses = true,
			SupportsDocumentColors = true,
			SupportsLinkedEditing = true,
			SupportsInlineValues = true,
			SupportsCallHierarchy = true,
			SupportsTypeHierarchy = true,
			SupportsRename = true,
			SupportsPrepareRename = true,
			SupportsCompletion = true,
			SupportsCodeActions = true,
			SupportsDocumentSymbols = true,
			SupportsWorkspaceSymbols = true,
			SupportsFormatting = true,
			SupportsRangeFormatting = true,
			SupportsOnTypeFormatting = true,
			SupportsFoldingRanges = true,
			SupportsSemanticTokensFull = true,
			SupportsSemanticTokensRange = true,
			CompletionTriggerCharacters = [".", ":"],
			SignatureHelpTriggerCharacters = ["("],
			SignatureHelpRetriggerCharacters = [","],
		};

		Assert.AreNotSame(first.CompletionTriggerCharacters, second.CompletionTriggerCharacters);
		Assert.AreEqual(first, second);
		Assert.IsTrue(first == second);
		Assert.IsFalse(first != second);
		Assert.IsTrue(first.Equals((object)second));
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void Equality_ComparesTriggerCharacterListsInOrderAndByLength()
	{
		LanguageServerFeatureProviderCapabilities baseline = s_everything with { CompletionTriggerCharacters = [".", ":"] };

		Assert.AreNotEqual(baseline, s_everything with { CompletionTriggerCharacters = [":", "."] });
		Assert.AreNotEqual(baseline, s_everything with { CompletionTriggerCharacters = ["."] });
		Assert.AreNotEqual(baseline, s_everything with { CompletionTriggerCharacters = [".", ":", ";"] });
		Assert.AreNotEqual(baseline, s_everything with { CompletionTriggerCharacters = [".", "::"] });
		Assert.AreNotEqual(baseline, s_everything);
	}

	[TestMethod]
	public void Equality_DoesNotMoveACharacterFromOneListToAnother()
	{
		LanguageServerFeatureProviderCapabilities completion = LanguageServerFeatureProviderCapabilities.None with
		{
			CompletionTriggerCharacters = ["("],
		};

		LanguageServerFeatureProviderCapabilities signatureHelp = LanguageServerFeatureProviderCapabilities.None with
		{
			SignatureHelpTriggerCharacters = ["("],
		};

		LanguageServerFeatureProviderCapabilities retrigger = LanguageServerFeatureProviderCapabilities.None with
		{
			SignatureHelpRetriggerCharacters = ["("],
		};

		Assert.AreNotEqual(completion, signatureHelp);
		Assert.AreNotEqual(signatureHelp, retrigger);
		Assert.AreNotEqual(completion, retrigger);
	}

	[TestMethod]
	public void Equality_OfSeparatelyBuiltEmptyLists_IsEqualToNone()
	{
		LanguageServerFeatureProviderCapabilities empty = new()
		{
			CompletionTriggerCharacters = [],
			SignatureHelpTriggerCharacters = [],
			SignatureHelpRetriggerCharacters = [],
		};

		Assert.AreEqual(LanguageServerFeatureProviderCapabilities.None, empty);
		Assert.AreEqual(LanguageServerFeatureProviderCapabilities.None.GetHashCode(), empty.GetHashCode());
	}

	[TestMethod]
	public void Equality_AgainstNull_IsFalse()
	{
		Assert.IsFalse(s_everything.Equals(null));
		Assert.IsFalse(s_everything.Equals((object?)null));
		Assert.IsFalse(s_everything == null);
	}
}
