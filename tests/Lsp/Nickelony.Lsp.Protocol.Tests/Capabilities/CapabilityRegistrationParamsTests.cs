using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class CapabilityRegistrationParamsTests
{
	[TestMethod]
	public void Deserialize_ReadsTheRegistrationsProperty()
	{
		CapabilityRegistrationParams parameters = JsonSerializer.Deserialize<CapabilityRegistrationParams>(
			"""
			{
			  "registrations": [
			    { "id": "1", "method": "textDocument/rename" }
			  ]
			}
			"""
		);

		Assert.IsNotNull(parameters.Registrations);
		Assert.HasCount(1, parameters.Registrations);
		Assert.AreEqual("1", parameters.Registrations[0].Id);
		Assert.AreEqual("textDocument/rename", parameters.Registrations[0].Method);
	}

	[TestMethod]
	public void Deserialize_WithTheMessageOptions_SkipsANullEntryAndReadsAReadOnlyList()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		CapabilityRegistrationParams parameters = JsonSerializer.Deserialize<CapabilityRegistrationParams>(
			"""{ "registrations": [ null, { "id": "1", "method": "textDocument/hover" } ] }""",
			LspSerialization.ForMessages(logger)
		);

		Assert.IsNotNull(parameters.Registrations);
		Assert.AreEqual("textDocument/hover", Assert.ContainsSingle(parameters.Registrations).Method);
		Assert.IsTrue(((IList<CapabilityRegistrationPayload>)parameters.Registrations).IsReadOnly);
		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void Deserialize_WithDefaultOptions_ThrowsOnANullEntry() =>
		Assert.Throws<JsonException>(() =>
			JsonSerializer.Deserialize<CapabilityRegistrationParams>("""{ "registrations": [ null, { "id": "1", "method": "textDocument/hover" } ] }""")
		);
}
