namespace Nickelony.Lsp.Protocol.Tests;

/// <summary>Pins every named JSON-RPC and LSP error code to the value of the specifications.</summary>
[TestClass]
public sealed class LspErrorCodesTests
{
	[TestMethod]
	public void ErrorCodes_MatchTheSpecificationValues()
	{
		// Each pair is read back through the loop variable, as the method names test does, so the analyzers do not fold the assertion away.
		var expectations = new (int Constant, int Expected)[]
		{
			// JSON-RPC codes
			(LspErrorCodes.ParseError, -32700),
			(LspErrorCodes.InvalidRequest, -32600),
			(LspErrorCodes.MethodNotFound, -32601),
			(LspErrorCodes.InvalidParams, -32602),
			(LspErrorCodes.InternalError, -32603),
			// LSP codes
			(LspErrorCodes.ServerNotInitialized, -32002),
			(LspErrorCodes.UnknownErrorCode, -32001),
			(LspErrorCodes.RequestFailed, -32803),
			(LspErrorCodes.ServerCancelled, -32802),
			(LspErrorCodes.ContentModified, -32801),
			(LspErrorCodes.RequestCancelled, -32800),
		};

		foreach ((int constant, int expected) in expectations)
			Assert.AreEqual(expected, constant);
	}
}
