using System.Buffers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using StreamJsonRpc;
using StreamJsonRpc.Protocol;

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
	[DataRow(30)]
	[DataRow(70)]
	[DataRow(400)]
	public void Deserialize_ASelectionRangeAnswerWithADeepChainOfParents_ReadsTheWholeChain(int depth)
	{
		const string range = """{ "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }""";

		string chain = "{ \"range\": " + range + " }";

		for (int level = 1; level < depth; level++)
			chain = "{ \"range\": " + range + ", \"parent\": " + chain + " }";

		TolerantSystemTextJsonFormatter formatter = CreateFormatter(deliver: null);
		byte[] frame = Encoding.UTF8.GetBytes("{\"jsonrpc\":\"2.0\",\"id\":3,\"result\":[" + chain + "]}");

		var result = (JsonRpcResult)((IJsonRpcMessageTextFormatter)formatter).Deserialize(new ReadOnlySequence<byte>(frame), Encoding.UTF8);

		SelectionRangePayload? step = Assert.ContainsSingle(result.GetResult<SelectionRangePayload[]>()!);
		int steps = 0;

		for (; step is not null; step = step.Parent)
			steps++;

		Assert.AreEqual(depth, steps);
	}

	[TestMethod]
	public void Serialize_ARequestWithoutArguments_WritesNoParamsMember()
	{
		JsonRpcRequest[] requests =
		[
			new() { RequestId = new RequestId(3), Method = "shutdown" },
			new() { RequestId = new RequestId(4), Method = "shutdown", ArgumentsList = Array.Empty<object?>() },
			new() { Method = "exit", ArgumentsList = Array.Empty<object?>() },
		];

		foreach (JsonRpcRequest request in requests)
		{
			JsonElement written = Write(request);

			Assert.IsFalse(written.TryGetProperty("params", out _), written.GetRawText());
			Assert.AreEqual(request.Method, written.GetProperty("method").GetString());
		}
	}

	[TestMethod]
	public void Serialize_ARequestWithAnEmptyObjectOfArguments_WritesTheEmptyObject()
	{
		var request = new JsonRpcRequest { Method = "initialized", NamedArguments = new Dictionary<string, object?>() };

		JsonElement written = Write(request);

		Assert.AreEqual(JsonValueKind.Object, written.GetProperty("params").ValueKind);
		Assert.AreEqual(0, written.GetProperty("params").EnumerateObject().Count());
	}

	[TestMethod]
	public void Serialize_ARequestWithArguments_KeepsTheArguments()
	{
		var request = new JsonRpcRequest { Method = "example/ping", ArgumentsList = [1, "two"] };

		JsonElement written = Write(request);

		Assert.AreEqual("[1,\"two\"]", written.GetProperty("params").GetRawText());
	}

	[TestMethod]
	public void Serialize_ARequestWithoutArguments_LeavesTheRequestAsItWas()
	{
		IReadOnlyList<object?> arguments = Array.Empty<object?>();
		var request = new JsonRpcRequest { Method = "exit", ArgumentsList = arguments };

		_ = Write(request);

		Assert.AreSame(arguments, request.ArgumentsList);
	}

	[TestMethod]
	public void Serialize_WithTheHangReport_AllocatesNoCopyOfALargeMessage()
	{
		var message = new JsonRpcRequest { Method = "textDocument/didChange", ArgumentsList = [new { text = new string('x', 2_000_000) }] };

		long baseline = AllocationsOfOneSerialize(CreateFormatter(deliver: null), message);

		using var tracker = new WireTrafficTracker(
			options: HangReportOptions.Default,
			maxLoggedTextCharacters: null,
			connectionGeneration: 1,
			timeProvider: TimeProvider.System,
			logger: NullLogger.Instance
		);

		var recording = new TolerantSystemTextJsonFormatter { JsonSerializerOptions = LspSerialization.ForMessages(NullLogger.Instance), WireTraffic = tracker };
		long recorded = AllocationsOfOneSerialize(recording, message);

		// Recording the head of the message that the report renders costs a few kilobytes, never the 2 MB that the message takes.
		Assert.IsLessThan(baseline + 256 * 1024, recorded, $"Without the report {baseline} bytes, with it {recorded} bytes.");
	}

	private static long AllocationsOfOneSerialize(TolerantSystemTextJsonFormatter formatter, JsonRpcMessage message)
	{
		var sink = new DiscardingBufferWriter();

		// The first writes warm the serializer and its pools, so the measured one reports the steady state of a long session.
		for (int warmUp = 0; warmUp < 3; warmUp++)
			((IJsonRpcMessageFormatter)formatter).Serialize(sink, message);

		long before = GC.GetAllocatedBytesForCurrentThread();
		((IJsonRpcMessageFormatter)formatter).Serialize(sink, message);

		return GC.GetAllocatedBytesForCurrentThread() - before;
	}

	// A sink that reuses one buffer for every write, so the allocations of a measured write are the formatter's own.
	private sealed class DiscardingBufferWriter : IBufferWriter<byte>
	{
		private byte[] _buffer = new byte[64 * 1024];

		public void Advance(int count) { }

		public Memory<byte> GetMemory(int sizeHint = 0) => Buffer(sizeHint);

		public Span<byte> GetSpan(int sizeHint = 0) => Buffer(sizeHint).Span;

		private Memory<byte> Buffer(int sizeHint)
		{
			if (sizeHint > _buffer.Length)
				_buffer = new byte[sizeHint];

			return _buffer;
		}
	}

	private static JsonElement Write(JsonRpcRequest request)
	{
		var buffer = new ArrayBufferWriter<byte>();
		((IJsonRpcMessageFormatter)CreateFormatter(deliver: null)).Serialize(buffer, request);

		using var document = JsonDocument.Parse(buffer.WrittenMemory);

		return document.RootElement.Clone();
	}

	[TestMethod]
	public void Deserialize_WithoutADelivery_ReadsAProgressNotificationAsAnyOther() =>
		Read(CreateFormatter(deliver: null), """{"jsonrpc":"2.0","method":"$/progress","params":{"token":"t","value":[]}}""");
}
