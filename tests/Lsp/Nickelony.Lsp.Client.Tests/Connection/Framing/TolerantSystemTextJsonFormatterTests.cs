using System.Buffers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client.Tests;

[TestClass]
public sealed class TolerantSystemTextJsonFormatterTests
{
	private static TolerantSystemTextJsonFormatter CreateFormatter(Func<string, JsonElement, bool>? deliver) =>
		new() { JsonSerializerOptions = LspSerialization.ForMessages(NullLogger.Instance), PartialResultDelivery = deliver };

	private static void Read(TolerantSystemTextJsonFormatter formatter, string json) =>
		_ = ((IJsonRpcMessageTextFormatter)formatter).Deserialize(new ReadOnlySequence<byte>(Encoding.UTF8.GetBytes(json)), Encoding.UTF8);

	[TestMethod]
	public void Deserialize_AProgressNotification_HandsTheTokenAndTheValueToTheDelivery()
	{
		var delivered = new List<(string Token, string Value)>();

		TolerantSystemTextJsonFormatter formatter = CreateFormatter(
			(token, value) =>
			{
				delivered.Add((token, value.GetRawText()));
				return true;
			}
		);

		Read(formatter, """{"jsonrpc":"2.0","method":"$/progress","params":{"token":"symbols-1","value":[{"name":"a"}]}}""");
		Read(formatter, """{"jsonrpc":"2.0","method":"$/progress","params":{"token":17,"value":{"kind":"report"}}}""");

		Assert.HasCount(2, delivered);
		Assert.AreEqual(("symbols-1", """[{"name":"a"}]"""), delivered[0]);
		Assert.AreEqual(("17", """{"kind":"report"}"""), delivered[1]);
	}

	[TestMethod]
	public void Deserialize_AnythingButAProgressNotification_DeliversNothing()
	{
		int deliveries = 0;
		TolerantSystemTextJsonFormatter formatter = CreateFormatter((_, _) => ++deliveries > 0);

		Read(formatter, """{"jsonrpc":"2.0","method":"window/logMessage","params":{"token":"t","value":[]}}""");
		Read(formatter, """{"jsonrpc":"2.0","id":4,"result":{"token":"t","value":[]}}""");
		Read(formatter, """{"jsonrpc":"2.0","id":5,"method":"$/progress","params":{"token":"t","value":[]}}""");

		Assert.AreEqual(0, deliveries);
	}

	[TestMethod]
	public void Deserialize_AProgressNotificationWithoutATokenOrAValue_DeliversNothing()
	{
		int deliveries = 0;
		TolerantSystemTextJsonFormatter formatter = CreateFormatter((_, _) => ++deliveries > 0);

		Read(formatter, """{"jsonrpc":"2.0","method":"$/progress","params":{"value":[]}}""");
		Read(formatter, """{"jsonrpc":"2.0","method":"$/progress","params":{"token":"t"}}""");
		Read(formatter, """{"jsonrpc":"2.0","method":"$/progress","params":{"token":true,"value":[]}}""");
		Read(formatter, """{"jsonrpc":"2.0","method":"$/progress","params":null}""");

		Assert.AreEqual(0, deliveries);
	}

	[TestMethod]
	public void Deserialize_WithoutADelivery_ReadsAProgressNotificationAsAnyOther() =>
		Read(CreateFormatter(deliver: null), """{"jsonrpc":"2.0","method":"$/progress","params":{"token":"t","value":[]}}""");
}
