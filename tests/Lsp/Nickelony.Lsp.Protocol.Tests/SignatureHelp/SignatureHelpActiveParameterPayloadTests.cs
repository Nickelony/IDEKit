using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class SignatureHelpActiveParameterPayloadTests
{
	[TestMethod]
	public void TheDefaultValue_IsAbsent_AndDiffersFromNullAndFromIndexZero()
	{
		SignatureHelpActiveParameterPayload absent = default;

		Assert.IsTrue(absent.IsAbsent);
		Assert.IsFalse(absent.IsNull);
		Assert.IsNull(absent.Index);
		Assert.AreEqual(SignatureHelpActiveParameterPayload.Absent, absent);
		Assert.AreNotEqual(SignatureHelpActiveParameterPayload.Null, absent);
		Assert.AreNotEqual(SignatureHelpActiveParameterPayload.FromIndex(0), absent);
		Assert.AreNotEqual(SignatureHelpActiveParameterPayload.FromIndex(0), SignatureHelpActiveParameterPayload.Null);
	}

	[TestMethod]
	public void FromIndex_KeepsTheIndexAsGiven()
	{
		SignatureHelpActiveParameterPayload index = SignatureHelpActiveParameterPayload.FromIndex(-1);

		Assert.IsFalse(index.IsAbsent);
		Assert.IsFalse(index.IsNull);
		Assert.AreEqual(-1, index.Index);
	}

	[TestMethod]
	[DataRow("{ }", "Absent")]
	[DataRow("""{ "activeParameter": null }""", "Null")]
	[DataRow("""{ "activeParameter": 0 }""", "0")]
	[DataRow("""{ "activeParameter": 3 }""", "3")]
	[DataRow("""{ "activeParameter": -1 }""", "-1")]
	public void Deserialize_ReadsEachWireForm(string json, string expected)
	{
		SignatureHelpPayload? payload = JsonSerializer.Deserialize<SignatureHelpPayload>(json);

		Assert.IsNotNull(payload);
		Assert.AreEqual(expected, Describe(payload.ActiveParameter));
	}

	[TestMethod]
	[DataRow("""{ "activeParameter": 1.5 }""")]
	[DataRow("""{ "activeParameter": 2147483648 }""")]
	[DataRow("""{ "activeParameter": "1" }""")]
	[DataRow("""{ "activeParameter": true }""")]
	[DataRow("""{ "activeParameter": [ 1 ] }""")]
	public void Deserialize_AValueThatIsNoIndexAndNoNull_ReadsAsAbsentAndLogsAWarning(string json)
	{
		using var logger = new RecordingLogger(LogLevel.Debug);
		var converter = new SignatureHelpPayloadJsonConverter(logger.CreateLogger<SignatureHelpPayloadJsonConverter>());
		var options = new JsonSerializerOptions { Converters = { converter } };

		SignatureHelpPayload? payload = JsonSerializer.Deserialize<SignatureHelpPayload>(json, options);

		Assert.IsNotNull(payload);
		Assert.IsTrue(payload.ActiveParameter.IsAbsent);
		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Warning), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void Deserialize_ASignatureValue_IsReadApartFromTheResponseValue()
	{
		SignatureHelpPayload? payload = JsonSerializer.Deserialize<SignatureHelpPayload>(
			"""
			{
			  "activeParameter": 1,
			  "signatures": [
			    { "label": "a" },
			    { "label": "b", "activeParameter": null },
			    { "label": "c", "activeParameter": 0 }
			  ]
			}
			"""
		);

		Assert.IsNotNull(payload?.Signatures);
		Assert.AreEqual(SignatureHelpActiveParameterPayload.FromIndex(1), payload.ActiveParameter);
		Assert.IsTrue(payload.Signatures[0].ActiveParameter.IsAbsent);
		Assert.AreEqual(SignatureHelpActiveParameterPayload.Null, payload.Signatures[1].ActiveParameter);
		Assert.AreEqual(SignatureHelpActiveParameterPayload.FromIndex(0), payload.Signatures[2].ActiveParameter);
	}

	[TestMethod]
	public void Serialize_WritesAnAbsentValueAsNoMember_NullAsAJsonNull_AndAnIndexAsANumber()
	{
		Assert.AreEqual("{}", JsonSerializer.Serialize(new SignatureHelpPayload()));
		Assert.AreEqual("""{"activeParameter":null}""", JsonSerializer.Serialize(new SignatureHelpPayload { ActiveParameter = SignatureHelpActiveParameterPayload.Null }));

		Assert.AreEqual(
			"""{"activeParameter":2}""",
			JsonSerializer.Serialize(new SignatureHelpPayload { ActiveParameter = SignatureHelpActiveParameterPayload.FromIndex(2) })
		);

		Assert.AreEqual("{}", JsonSerializer.Serialize(new SignatureInformationPayload()));

		Assert.AreEqual(
			"""{"activeParameter":null}""",
			JsonSerializer.Serialize(new SignatureInformationPayload { ActiveParameter = SignatureHelpActiveParameterPayload.Null })
		);
	}

	private static string Describe(SignatureHelpActiveParameterPayload value)
	{
		if (value.IsAbsent)
			return "Absent";

		return value.IsNull ? "Null" : value.Index!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
	}
}
