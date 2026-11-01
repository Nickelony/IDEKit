namespace Nickelony.LanguageServer.Provider.Tests;

[TestClass]
public sealed class SignatureHelpTriggerKindConversionTests
{
	private static readonly (SignatureHelpTriggerKind Model, Protocol.SignatureHelpTriggerKind Protocol)[] s_pairs =
	[
		(SignatureHelpTriggerKind.Invoked, Protocol.SignatureHelpTriggerKind.Invoked),
		(SignatureHelpTriggerKind.TriggerCharacter, Protocol.SignatureHelpTriggerKind.TriggerCharacter),
		(SignatureHelpTriggerKind.ContentChange, Protocol.SignatureHelpTriggerKind.ContentChange),
	];

	[TestMethod]
	public void ToProtocol_MapsEveryMemberOfBothEnums()
	{
		Assert.AreSequenceEqual(
			expected: [.. s_pairs.Select(pair => pair.Model)],
			actual: Enum.GetValues<SignatureHelpTriggerKind>(),
			order: Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder,
			message: "A model member without a row is unmapped."
		);

		Assert.AreSequenceEqual(
			expected: [.. s_pairs.Select(pair => pair.Protocol)],
			actual: Enum.GetValues<Protocol.SignatureHelpTriggerKind>(),
			order: Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder,
			message: "A protocol member without a row is never produced."
		);

		foreach ((SignatureHelpTriggerKind model, Protocol.SignatureHelpTriggerKind protocol) in s_pairs)
			Assert.AreEqual(protocol, SignatureHelpTriggerKindConversion.ToProtocol(model), $"{model} must map to {protocol}.");
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(4)]
	[DataRow(-1)]
	public void ToProtocol_UndefinedValue_IsSentAsInvoked(int value) =>
		Assert.AreEqual(Protocol.SignatureHelpTriggerKind.Invoked, SignatureHelpTriggerKindConversion.ToProtocol((SignatureHelpTriggerKind)value));
}
