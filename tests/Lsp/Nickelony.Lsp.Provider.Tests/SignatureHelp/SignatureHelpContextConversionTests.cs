using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class SignatureHelpContextConversionTests
{
	[TestMethod]
	public void ToProtocol_WithoutAContext_ReturnsNull() => Assert.IsNull(SignatureHelpContextConversion.ToProtocol(null));

	[TestMethod]
	public void ToProtocol_ForATriggerCharacter_CarriesTheKindTheCharacterAndTheRetriggerFlag()
	{
		var context = new SignatureHelpContext(SignatureHelpTriggerKind.TriggerCharacter, triggerCharacter: ',', isRetrigger: true);

		Protocol.SignatureHelpContextPayload? payload = SignatureHelpContextConversion.ToProtocol(context);

		Assert.IsNotNull(payload);
		Assert.AreEqual(Protocol.SignatureHelpTriggerKind.TriggerCharacter, payload.Value.TriggerKind);
		Assert.AreEqual(",", payload.Value.TriggerCharacter);
		Assert.IsTrue(payload.Value.IsRetrigger);
		Assert.IsNull(payload.Value.ActiveSignatureHelp);
	}

	[TestMethod]
	public void ToProtocol_WithTheVisibleSignatureHelp_RebuildsItAsASpecShapedResponse()
	{
		var active = new SignatureHelpInformation(
			[
				new SignatureInformation("f()"),
				new SignatureInformation("f(a, b)", parameters: [new ParameterInformation("a"), new ParameterInformation("b")]),
			],

			activeSignatureIndex: 1,
			activeParameter: SignatureActiveParameterSelection.At(1)
		);

		Protocol.SignatureHelpContextPayload? payload = SignatureHelpContextConversion.ToProtocol(
			new SignatureHelpContext(SignatureHelpTriggerKind.ContentChange, activeSignatureHelp: active)
		);

		Assert.IsNotNull(payload);

		Protocol.SignatureHelpPayload response =
			payload.Value.ActiveSignatureHelp ?? throw new AssertFailedException("The active signature help should be carried.");

		Assert.AreEqual(1, response.ActiveSignature);
		Assert.AreEqual(Protocol.SignatureHelpActiveParameterPayload.FromIndex(1), response.ActiveParameter);
		Assert.HasCount(2, response.Signatures ?? []);
		Assert.AreEqual("f(a, b)", response.Signatures?[1].Label);
		Assert.HasCount(2, response.Signatures?[1].Parameters ?? []);
	}

	[TestMethod]
	public void ToProtocol_WithoutAnActiveParameter_WritesAnExplicitJsonNull()
	{
		var active = new SignatureHelpInformation([new SignatureInformation("f()")], activeSignatureIndex: 0, SignatureActiveParameterSelection.None);

		Protocol.SignatureHelpContextPayload? payload = SignatureHelpContextConversion.ToProtocol(
			new SignatureHelpContext(SignatureHelpTriggerKind.ContentChange, activeSignatureHelp: active)
		);

		Assert.IsNotNull(payload);

		Protocol.SignatureHelpPayload response =
			payload.Value.ActiveSignatureHelp ?? throw new AssertFailedException("The active signature help should be carried.");

		Assert.AreEqual(Protocol.SignatureHelpActiveParameterPayload.Null, response.ActiveParameter);
	}

	[TestMethod]
	public void ToProtocol_WithTheVisibleSignatureHelp_WritesTheOwnActiveParameterOfEachSignature()
	{
		var parameters = new[] { new ParameterInformation("a"), new ParameterInformation("b") };

		var active = new SignatureHelpInformation(
			[
				new SignatureInformation("f(a, b)", activeParameter: SignatureActiveParameterSelection.At(1), parameters: parameters),
				new SignatureInformation("g(a, b)", activeParameter: SignatureActiveParameterSelection.None, parameters: parameters),
				new SignatureInformation("h(a, b)", parameters: parameters),
			]
		);

		Protocol.SignatureHelpContextPayload? payload = SignatureHelpContextConversion.ToProtocol(
			new SignatureHelpContext(SignatureHelpTriggerKind.ContentChange, activeSignatureHelp: active)
		);

		Assert.IsNotNull(payload);

		IReadOnlyList<Protocol.SignatureInformationPayload> signatures =
			payload.Value.ActiveSignatureHelp?.Signatures ?? throw new AssertFailedException("The signatures should be carried.");

		Assert.AreEqual(Protocol.SignatureHelpActiveParameterPayload.FromIndex(1), signatures[0].ActiveParameter);
		Assert.AreEqual(Protocol.SignatureHelpActiveParameterPayload.Null, signatures[1].ActiveParameter);
		Assert.AreEqual(Protocol.SignatureHelpActiveParameterPayload.Absent, signatures[2].ActiveParameter);
	}
}
