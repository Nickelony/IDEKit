namespace Nickelony.Lsp.Client.Tests;

/// <summary>
/// Covers how a provider capability that carries options writes them, which the merge of a dynamic registration reads
/// when the server also stated the method statically.
/// </summary>
[TestClass]
public sealed class ProviderCapabilityWriteTests
{
	[TestMethod]
	[DataRow(true, null, "true")]
	[DataRow(false, true, "false")]
	[DataRow(true, true, """{"prepareProvider":true}""")]
	[DataRow(true, false, """{"prepareProvider":false}""")]
	public void RenameProvider_Write_KeepsThePrepareFlagAndOtherwiseWritesABoolean(bool isSupported, bool? prepareProvider, string expectedJson) =>
		Assert.AreEqual(expectedJson, WireJsonTestHelpers.Serialize(new RenameProviderCapability(isSupported, prepareProvider)));

	[TestMethod]
	public void SignatureHelpProvider_Write_KeepsTheCharacters_SoReadingTheOutputGivesTheCapabilityBack()
	{
		var capability = new SignatureHelpProviderCapability(IsSupported: true, TriggerCharacters: ["(", ","], RetriggerCharacters: [")"]);

		string json = WireJsonTestHelpers.Serialize(capability);

		Assert.AreEqual("""{"triggerCharacters":["(",","],"retriggerCharacters":[")"]}""", json);

		SignatureHelpProviderCapability read = WireJsonTestHelpers.Deserialize<SignatureHelpProviderCapability>(json);

		Assert.AreSequenceEqual(["(", ","], [.. read.TriggerCharacters]);
		Assert.AreSequenceEqual([")"], [.. read.RetriggerCharacters]);
	}

	[TestMethod]
	[DataRow(true, "true")]
	[DataRow(false, "false")]
	public void SignatureHelpProvider_Write_WithoutCharacters_WritesABoolean(bool isSupported, string expectedJson) =>
		Assert.AreEqual(expectedJson, WireJsonTestHelpers.Serialize(new SignatureHelpProviderCapability(isSupported, [], [])));
}
