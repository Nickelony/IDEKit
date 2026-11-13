using System.Reflection;
using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed class DocumentSymbolKindConversionTests
{
	[TestMethod]
	public void FromProtocol_MapsEveryProtocolKindToItsWellKnownMember()
	{
		// The full LSP 3.17 SymbolKind set in protocol order (ordinal values 1-26): every defined
		// protocol value resolves one-to-one.
		DocumentSymbolKind[] expectedKinds =
		[
			DocumentSymbolKind.File,
			DocumentSymbolKind.Module,
			DocumentSymbolKind.Namespace,
			DocumentSymbolKind.Package,
			DocumentSymbolKind.Class,
			DocumentSymbolKind.Method,
			DocumentSymbolKind.Property,
			DocumentSymbolKind.Field,
			DocumentSymbolKind.Constructor,
			DocumentSymbolKind.Enum,
			DocumentSymbolKind.Interface,
			DocumentSymbolKind.Function,
			DocumentSymbolKind.Variable,
			DocumentSymbolKind.Constant,
			DocumentSymbolKind.String,
			DocumentSymbolKind.Number,
			DocumentSymbolKind.Boolean,
			DocumentSymbolKind.Array,
			DocumentSymbolKind.Object,
			DocumentSymbolKind.Key,
			DocumentSymbolKind.Null,
			DocumentSymbolKind.EnumMember,
			DocumentSymbolKind.Struct,
			DocumentSymbolKind.Event,
			DocumentSymbolKind.Operator,
			DocumentSymbolKind.TypeParameter,
		];

		Assert.HasCount(expectedKinds.Length, Enum.GetValues<Protocol.SymbolKind>(), "A protocol member without a row is unmapped.");

		for (int protocolValue = 1; protocolValue <= expectedKinds.Length; protocolValue++)
		{
			DocumentSymbolKind kind = DocumentSymbolKindConversion.FromProtocol((Protocol.SymbolKind)protocolValue);
			Assert.AreSame(expectedKinds[protocolValue - 1], kind, $"LSP kind {protocolValue} must map one-to-one.");
		}
	}

	[TestMethod]
	public void FromProtocol_NeverProducesTheKindsThatTheProtocolLacks()
	{
		// A well-known member that no protocol value maps to is a library kind, and the two that the model declares for that are listed here, so a
		// member added without a conversion row fails this test instead of being silently unreachable from a server.
		DocumentSymbolKind[] declared =
		[
			.. typeof(DocumentSymbolKind)
				.GetProperties(BindingFlags.Public | BindingFlags.Static)
				.Where(property => property.PropertyType == typeof(DocumentSymbolKind))
				.Select(property => (DocumentSymbolKind)property.GetValue(null)!),
		];

		DocumentSymbolKind[] produced =
		[
			.. Enum.GetValues<Protocol.SymbolKind>().Select(DocumentSymbolKindConversion.FromProtocol).Distinct(),
		];

		Assert.AreSequenceEqual(
			["Generic", "Section"],
			[.. declared.Except(produced).Select(kind => kind.Identifier)],
			SequenceOrder.InAnyOrder
		);
	}

	[TestMethod]
	[DataRow(-2)]
	[DataRow(0)]
	[DataRow(27)]
	[DataRow(int.MinValue)]
	[DataRow(int.MaxValue)]
	public void FromProtocol_OutOfProtocolRange_ReadsAsGeneric(int protocolValue) =>
		Assert.AreSame(DocumentSymbolKind.Generic, DocumentSymbolKindConversion.FromProtocol((Protocol.SymbolKind)protocolValue));
}
