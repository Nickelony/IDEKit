namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class NegotiatedServerCapabilitiesTests
{
	[TestMethod]
	public void None_AdvertisesNothing()
	{
		NegotiatedServerCapabilities none = NegotiatedServerCapabilities.None;

		Assert.AreEqual(TextDocumentSyncKind.None, none.TextDocumentSyncKind);
		Assert.IsNull(none.SupportsDidOpenClose);
		Assert.IsEmpty(none.SemanticTokenTypes);
		Assert.IsEmpty(none.SemanticTokenModifiers);
		Assert.IsFalse(none.SupportsCompletion);
		Assert.IsFalse(none.SupportsCompletionResolve);
		Assert.IsFalse(none.SupportsDocumentSymbols);
		Assert.IsFalse(none.SupportsWorkspaceSymbols);
		Assert.IsFalse(none.SupportsWorkspaceSymbolResolve);
		Assert.IsFalse(none.SupportsCodeActions);
		Assert.IsFalse(none.SupportsCodeActionResolve);
		Assert.IsEmpty(none.CodeActionKinds);
		Assert.IsEmpty(none.ExecuteCommandNames);
		Assert.IsFalse(none.SupportsReferences);
		Assert.IsFalse(none.SupportsDocumentHighlights);
		Assert.IsFalse(none.SupportsSelectionRanges);
		Assert.IsFalse(none.SupportsDocumentLinks);
		Assert.IsFalse(none.SupportsDocumentLinkResolve);
		Assert.IsFalse(none.SupportsInlayHints);
		Assert.IsFalse(none.SupportsInlayHintResolve);
		Assert.IsFalse(none.SupportsInlineCompletions);
		Assert.IsFalse(none.SupportsCodeLenses);
		Assert.IsFalse(none.SupportsCodeLensResolve);
		Assert.IsFalse(none.SupportsDocumentColors);
		Assert.IsFalse(none.SupportsLinkedEditing);
		Assert.IsFalse(none.SupportsInlineValues);
		Assert.IsFalse(none.SupportsCallHierarchy);
		Assert.IsFalse(none.SupportsTypeHierarchy);
		Assert.IsFalse(none.SupportsRename);
		Assert.IsFalse(none.SupportsPrepareRename);
		Assert.IsFalse(none.SupportsFormatting);
		Assert.IsFalse(none.SupportsRangeFormatting);
		Assert.IsFalse(none.SupportsOnTypeFormatting);
		Assert.IsEmpty(none.OnTypeFormattingTriggerCharacters);
		Assert.IsFalse(none.SupportsHover);
		Assert.IsFalse(none.SupportsDefinition);
		Assert.IsFalse(none.SupportsTypeDefinition);
		Assert.IsFalse(none.SupportsDeclaration);
		Assert.IsFalse(none.SupportsImplementation);
		Assert.IsFalse(none.SupportsSignatureHelp);
		Assert.IsFalse(none.SupportsFoldingRanges);
		Assert.IsFalse(none.SupportsSemanticTokensFull);
		Assert.IsFalse(none.SupportsPullDiagnostics);
	}

	[TestMethod]
	public void None_IsOneSharedInstance()
	{
		NegotiatedServerCapabilities first = NegotiatedServerCapabilities.None;
		NegotiatedServerCapabilities second = NegotiatedServerCapabilities.None;

		Assert.AreSame(first, second);
	}

	private static NegotiatedServerCapabilities Everything()
	{
		return new()
		{
			TextDocumentSyncKind = TextDocumentSyncKind.Incremental,
			SupportsDidOpenClose = true,
			SupportsDidSave = true,
			DidSaveIncludesText = true,
			SemanticTokenTypes = ["variable", "function"],
			SemanticTokenModifiers = ["declaration"],
			SupportsCompletion = true,
			SupportsCompletionResolve = true,
			CompletionTriggerCharacters = [".", ":"],
			SupportsDocumentSymbols = true,
			SupportsWorkspaceSymbols = true,
			SupportsWorkspaceSymbolResolve = true,
			SupportsCodeActions = true,
			SupportsCodeActionResolve = true,
			CodeActionKinds = ["quickfix"],
			ExecuteCommandNames = ["lua.run"],
			SupportsReferences = true,
			SupportsDocumentHighlights = true,
			SupportsSelectionRanges = true,
			SupportsDocumentLinks = true,
			SupportsDocumentLinkResolve = true,
			SupportsInlayHints = true,
			SupportsInlayHintResolve = true,
			SupportsInlineCompletions = true,
			SupportsCodeLenses = true,
			SupportsCodeLensResolve = true,
			SupportsDocumentColors = true,
			SupportsLinkedEditing = true,
			SupportsInlineValues = true,
			SupportsCallHierarchy = true,
			SupportsTypeHierarchy = true,
			SupportsRename = true,
			SupportsPrepareRename = true,
			SupportsFormatting = true,
			SupportsRangeFormatting = true,
			SupportsOnTypeFormatting = true,
			OnTypeFormattingTriggerCharacters = ["}", ";"],
			SupportsHover = true,
			SupportsDefinition = true,
			SupportsTypeDefinition = true,
			SupportsDeclaration = true,
			SupportsImplementation = true,
			SupportsSignatureHelp = true,
			SignatureHelpTriggerCharacters = ["("],
			SignatureHelpRetriggerCharacters = [","],
			SupportsFoldingRanges = true,
			SupportsSemanticTokensFull = true,
			SupportsPullDiagnostics = true,
		};
	}

	[TestMethod]
	public void Equality_ComparesTheListsByContent()
	{
		NegotiatedServerCapabilities first = Everything();

		NegotiatedServerCapabilities second = Everything() with
		{
			SemanticTokenTypes = ["variable", "function"],
			SemanticTokenModifiers = ["declaration"],
			CompletionTriggerCharacters = [".", ":"],
			CodeActionKinds = ["quickfix"],
			ExecuteCommandNames = ["lua.run"],
			SignatureHelpTriggerCharacters = ["("],
			SignatureHelpRetriggerCharacters = [","],
		};

		Assert.AreNotSame(first.SemanticTokenTypes, second.SemanticTokenTypes);
		Assert.AreEqual(first, second);
		Assert.IsTrue(first == second);
		Assert.IsFalse(first != second);
		Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
	}

	[TestMethod]
	public void None_StatesNoServerIdentity()
	{
		Assert.IsNull(NegotiatedServerCapabilities.None.ServerName);
		Assert.IsNull(NegotiatedServerCapabilities.None.ServerVersion);
	}

	[TestMethod]
	public void Equality_ComparesTheNameAndTheVersionOfTheServer()
	{
		NegotiatedServerCapabilities named = NegotiatedServerCapabilities.None with { ServerName = "demo-ls", ServerVersion = "1.0" };

		Assert.AreEqual(named, NegotiatedServerCapabilities.None with { ServerName = "demo-ls", ServerVersion = "1.0" });
		Assert.AreEqual(named.GetHashCode(), (NegotiatedServerCapabilities.None with { ServerName = "demo-ls", ServerVersion = "1.0" }).GetHashCode());
		Assert.AreNotEqual(named, NegotiatedServerCapabilities.None);
		Assert.AreNotEqual(named, named with { ServerName = "other-ls" });
		Assert.AreNotEqual(named, named with { ServerVersion = "2.0" });
	}

	[TestMethod]
	public void Equality_ComparesTheLegendInOrder()
	{
		NegotiatedServerCapabilities baseline = Everything();

		Assert.AreNotEqual(baseline, baseline with { SemanticTokenTypes = ["function", "variable"] });
		Assert.AreNotEqual(baseline, baseline with { SemanticTokenTypes = ["variable"] });
		Assert.AreNotEqual(baseline, baseline with { SemanticTokenTypes = ["variable", "function", "type"] });
		Assert.AreNotEqual(baseline, baseline with { SemanticTokenModifiers = [] });
	}

	[TestMethod]
	public void Equality_ComparesEveryList()
	{
		NegotiatedServerCapabilities baseline = Everything();

		Assert.AreNotEqual(baseline, baseline with { CompletionTriggerCharacters = ["."] });
		Assert.AreNotEqual(baseline, baseline with { CodeActionKinds = [] });
		Assert.AreNotEqual(baseline, baseline with { ExecuteCommandNames = [] });
		Assert.AreNotEqual(baseline, baseline with { SignatureHelpTriggerCharacters = ["[", "("] });
		Assert.AreNotEqual(baseline, baseline with { SignatureHelpRetriggerCharacters = [";"] });
	}

	[TestMethod]
	public void Equality_ComparesEveryScalarMember()
	{
		NegotiatedServerCapabilities baseline = Everything();

		NegotiatedServerCapabilities[] changed =
		[
			baseline with
			{
				TextDocumentSyncKind = TextDocumentSyncKind.Full,
			},

			baseline with
			{
				SupportsDidOpenClose = false,
			},

			baseline with
			{
				SupportsDidOpenClose = null,
			},

			baseline with
			{
				SupportsDidSave = false,
			},

			baseline with
			{
				DidSaveIncludesText = false,
			},

			baseline with
			{
				SupportsCompletionResolve = false,
			},

			baseline with
			{
				SupportsDocumentSymbols = false,
			},

			baseline with
			{
				SupportsWorkspaceSymbols = false,
			},

			baseline with
			{
				SupportsWorkspaceSymbolResolve = false,
			},

			baseline with
			{
				SupportsCompletion = false,
			},

			baseline with
			{
				SupportsCodeActions = false,
			},

			baseline with
			{
				SupportsCodeActionResolve = false,
			},

			baseline with
			{
				SupportsReferences = false,
			},

			baseline with
			{
				SupportsDocumentHighlights = false,
			},

			baseline with
			{
				SupportsSelectionRanges = false,
			},

			baseline with
			{
				SupportsDocumentLinks = false,
			},

			baseline with
			{
				SupportsDocumentLinkResolve = false,
			},

			baseline with
			{
				SupportsInlayHints = false,
			},

			baseline with
			{
				SupportsInlayHintResolve = false,
			},

			baseline with
			{
				SupportsInlineCompletions = false,
			},

			baseline with
			{
				SupportsCodeLenses = false,
			},

			baseline with
			{
				SupportsCodeLensResolve = false,
			},

			baseline with
			{
				SupportsDocumentColors = false,
			},

			baseline with
			{
				SupportsLinkedEditing = false,
			},

			baseline with
			{
				SupportsInlineValues = false,
			},

			baseline with
			{
				SupportsCallHierarchy = false,
			},

			baseline with
			{
				SupportsTypeHierarchy = false,
			},

			baseline with
			{
				SupportsRename = false,
			},

			baseline with
			{
				SupportsPrepareRename = false,
			},

			baseline with
			{
				SupportsFormatting = false,
			},

			baseline with
			{
				SupportsRangeFormatting = false,
			},

			baseline with
			{
				SupportsOnTypeFormatting = false,
			},

			baseline with
			{
				OnTypeFormattingTriggerCharacters = ["}"],
			},

			baseline with
			{
				SupportsHover = false,
			},

			baseline with
			{
				SupportsDefinition = false,
			},

			baseline with
			{
				SupportsTypeDefinition = false,
			},

			baseline with
			{
				SupportsDeclaration = false,
			},

			baseline with
			{
				SupportsImplementation = false,
			},

			baseline with
			{
				SupportsSignatureHelp = false,
			},

			baseline with
			{
				SupportsFoldingRanges = false,
			},

			baseline with
			{
				SupportsSemanticTokensFull = false,
			},

			baseline with
			{
				SupportsPullDiagnostics = false,
			},
		];

		foreach (NegotiatedServerCapabilities member in changed)
		{
			Assert.AreNotEqual(baseline, member);
			Assert.IsFalse(baseline == member);
		}
	}

	[TestMethod]
	public void Equality_DoesNotMoveAnEntryFromOneListToAnother()
	{
		NegotiatedServerCapabilities types = NegotiatedServerCapabilities.None with { SemanticTokenTypes = ["x"] };
		NegotiatedServerCapabilities modifiers = NegotiatedServerCapabilities.None with { SemanticTokenModifiers = ["x"] };
		NegotiatedServerCapabilities commands = NegotiatedServerCapabilities.None with { ExecuteCommandNames = ["x"] };

		Assert.AreNotEqual(types, modifiers);
		Assert.AreNotEqual(modifiers, commands);
		Assert.AreNotEqual(types, commands);
	}

	[TestMethod]
	public void Equality_OfSeparatelyBuiltEmptyLists_IsEqualToNone()
	{
		NegotiatedServerCapabilities empty = new()
		{
			SemanticTokenTypes = [],
			SemanticTokenModifiers = [],
			CompletionTriggerCharacters = [],
			ExecuteCommandNames = [],
			SignatureHelpTriggerCharacters = [],
			SignatureHelpRetriggerCharacters = [],
		};

		Assert.AreEqual(NegotiatedServerCapabilities.None, empty);
		Assert.AreEqual(NegotiatedServerCapabilities.None.GetHashCode(), empty.GetHashCode());
	}

	[TestMethod]
	public void Equality_AgainstNull_IsFalse()
	{
		Assert.IsFalse(NegotiatedServerCapabilities.None.Equals(null));
		Assert.IsFalse(NegotiatedServerCapabilities.None.Equals((object?)null));
		Assert.IsFalse(NegotiatedServerCapabilities.None == null);
	}

	[TestMethod]
	public void With_ChangesOneFlagAndKeepsTheRest()
	{
		NegotiatedServerCapabilities hover = NegotiatedServerCapabilities.None with { SupportsHover = true };

		Assert.IsTrue(hover.SupportsHover);
		Assert.IsFalse(hover.SupportsDefinition);
		Assert.AreNotEqual(NegotiatedServerCapabilities.None, hover);
	}
}
