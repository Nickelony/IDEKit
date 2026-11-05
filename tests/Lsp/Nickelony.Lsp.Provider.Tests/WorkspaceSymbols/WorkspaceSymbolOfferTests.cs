using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class WorkspaceSymbolOfferTests
{
	private static WorkspaceSymbolPayload PayloadOf(string name) => new() { Name = name };

	[TestMethod]
	public void Equality_ComparesThePayloadTheOwnerAndTheConnectionGeneration()
	{
		object owner = new();
		WorkspaceSymbolPayload payload = PayloadOf("Util");

		var offer = new WorkspaceSymbolOffer(payload, owner, ConnectionGeneration: 3);
		var same = new WorkspaceSymbolOffer(payload, owner, ConnectionGeneration: 3);

		Assert.AreEqual(offer, same);
		Assert.AreEqual(offer.GetHashCode(), same.GetHashCode());

		Assert.AreNotEqual(offer, offer with { Payload = PayloadOf("Other") });
		Assert.AreNotEqual(offer, offer with { Owner = new object() });
		Assert.AreNotEqual(offer, offer with { ConnectionGeneration = 4 });
	}
}
