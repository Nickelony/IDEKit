namespace Nickelony.Lsp.Protocol;

/// <summary>Holds the JSON-RPC and LSP error codes that a language server answers a request with.</summary>
/// <remarks>
/// <para>
/// A host compares the <c>ErrorCode</c> of a <c>LanguageServerResponseErrorException</c> with these names instead of
/// a bare number. The client and the provider read their own codes from here, so each code exists once.
/// </para>
/// <para>
/// A server may answer with a code that is not listed, such as one of its own, so a host that branches keeps
/// a branch for every other value.
/// </para>
/// </remarks>
public static class LspErrorCodes
{
	// JSON-RPC codes
	/// <summary>The code of a message that is no valid JSON: <c>-32700</c>.</summary>
	public const int ParseError = -32700;

	/// <summary>The code of a message that is no valid request object: <c>-32600</c>.</summary>
	public const int InvalidRequest = -32600;

	/// <summary>The code of a request for a method that the server does not implement: <c>-32601</c>.</summary>
	public const int MethodNotFound = -32601;

	/// <summary>The code of a request whose parameters are invalid: <c>-32602</c>.</summary>
	public const int InvalidParams = -32602;

	/// <summary>The code of an internal error of the server: <c>-32603</c>.</summary>
	public const int InternalError = -32603;

	// LSP codes
	/// <summary>The code of a request that arrived before the server answered <c>initialize</c>: <c>-32002</c>.</summary>
	public const int ServerNotInitialized = -32002;

	/// <summary>The code of an error that fits no other code: <c>-32001</c>.</summary>
	public const int UnknownErrorCode = -32001;

	/// <summary>The code of a request that was properly handled but failed: <c>-32803</c>.</summary>
	public const int RequestFailed = -32803;

	/// <summary>The code of a request that the server canceled, such as one its state made obsolete: <c>-32802</c>.</summary>
	public const int ServerCancelled = -32802;

	/// <summary>The code of a request whose content changed while the server computed the answer: <c>-32801</c>.</summary>
	public const int ContentModified = -32801;

	/// <summary>The code of a request that the client canceled: <c>-32800</c>.</summary>
	public const int RequestCancelled = -32800;
}
