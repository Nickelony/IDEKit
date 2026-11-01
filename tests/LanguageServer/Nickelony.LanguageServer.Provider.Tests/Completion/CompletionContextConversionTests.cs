using Nickelony.IDEKit.LanguageFeatures.Completion;

namespace Nickelony.LanguageServer.Provider.Tests;

[TestClass]
public sealed class CompletionContextConversionTests
{
	[TestMethod]
	public void ToProtocol_ForATypedCharacter_ReportsATriggerCharacterContext()
	{
		Protocol.CompletionContextPayload context = CompletionContextConversion.ToProtocol(CompletionContext.ForCharacter('.'));

		Assert.AreEqual(Protocol.CompletionTriggerKind.TriggerCharacter, context.TriggerKind);
		Assert.AreEqual(".", context.TriggerCharacter);
	}

	[TestMethod]
	public void ToProtocol_ForAnInvokedRequest_ReportsAnInvokedContextWithoutACharacter()
	{
		Protocol.CompletionContextPayload context = CompletionContextConversion.ToProtocol(CompletionContext.Invoked);

		Assert.AreEqual(Protocol.CompletionTriggerKind.Invoked, context.TriggerKind);
		Assert.IsNull(context.TriggerCharacter);
	}

	[TestMethod]
	public void ToProtocol_ForAHostDefinedTrigger_ReadsAsInvoked()
	{
		Protocol.CompletionContextPayload context = CompletionContextConversion.ToProtocol(CompletionContext.CreateCustom("Snippet"));

		Assert.AreEqual(Protocol.CompletionTriggerKind.Invoked, context.TriggerKind);
		Assert.IsNull(context.TriggerCharacter);
	}
}
