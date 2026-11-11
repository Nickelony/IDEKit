using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class ClientInfoPayloadTests
{
	[TestMethod]
	public void Deserialize_WithoutAName_Throws() =>
		Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<ClientInfoPayload>("""{"version":"1.2.3"}"""));

	[TestMethod]
	public void Deserialize_WithANameAndAVersion_ReadsBoth()
	{
		ClientInfoPayload? payload = JsonSerializer.Deserialize<ClientInfoPayload>("""{"name":"Example Host","version":"1.2.3"}""");

		Assert.IsNotNull(payload);
		Assert.AreEqual("Example Host", payload.Name);
		Assert.AreEqual("1.2.3", payload.Version);
	}

	[TestMethod]
	public void Serialize_WithoutAVersion_WritesTheNameAndOmitsTheVersion()
	{
		JsonElement wire = JsonSerializer.SerializeToElement(new ClientInfoPayload { Name = "Example Host" });

		Assert.AreEqual("Example Host", wire.GetProperty("name").GetString());
		Assert.IsFalse(wire.TryGetProperty("version", out _));
	}
}
