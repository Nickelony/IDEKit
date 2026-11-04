namespace Nickelony.Lsp.Provider.Abstractions.Tests;

[TestClass]
public sealed class LanguageServerFeatureProviderCapabilitiesTests
{
	private static readonly LanguageServerFeatureProviderCapabilities s_everything = new()
	{
		SupportsHover = true,
		SupportsDefinition = true,
		SupportsSignatureHelp = true,
		SupportsReferences = true,
		SupportsRename = true,
	};

	[TestMethod]
	public void None_AdvertisesNoFeature()
	{
		LanguageServerFeatureProviderCapabilities none = LanguageServerFeatureProviderCapabilities.None;

		Assert.IsFalse(none.SupportsHover);
		Assert.IsFalse(none.SupportsDefinition);
		Assert.IsFalse(none.SupportsSignatureHelp);
		Assert.IsFalse(none.SupportsReferences);
		Assert.IsFalse(none.SupportsRename);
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
		Assert.AreNotEqual(s_everything, s_everything with { SupportsSignatureHelp = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsReferences = false });
		Assert.AreNotEqual(s_everything, s_everything with { SupportsRename = false });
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
}
