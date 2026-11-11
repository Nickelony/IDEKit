using Nickelony.CodeKit.LanguageFeatures.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Tests;

[TestClass]
public sealed class CompletionContextFromIdentifierTests
{
	[TestMethod]
	public void FromIdentifier_InvokedIdentifier_ReturnsInvokedWhateverTheCase()
	{
		Assert.AreSame(CompletionContext.Invoked, CompletionContext.FromIdentifier(CompletionContext.Invoked.Identifier));
		Assert.AreSame(CompletionContext.Invoked, CompletionContext.FromIdentifier("  invoked "));
	}

	[TestMethod]
	public void FromIdentifier_ACustomIdentifier_ReturnsAnEqualContext()
	{
		CompletionContext custom = CompletionContext.CreateCustom("EmptyLine");
		Assert.AreEqual(custom, CompletionContext.FromIdentifier(custom.Identifier));
	}

	[TestMethod]
	public void FromIdentifier_TheTriggerCharacterIdentifier_IsRefused()
	{
		string identifier = CompletionContext.ForCharacter('.').Identifier;
		Assert.ThrowsExactly<ArgumentException>(() => CompletionContext.FromIdentifier(identifier));
	}

	[TestMethod]
	public void FromIdentifier_ABlankIdentifier_Throws()
	{
		Assert.ThrowsExactly<ArgumentException>(() => CompletionContext.FromIdentifier(" "));
		Assert.ThrowsExactly<ArgumentNullException>(() => CompletionContext.FromIdentifier(null!));
	}
}
