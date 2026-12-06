using System.Text.Json;
using Nickelony.CodeKit.Text;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// The complete input of one server-specific request about a document, which a language package sends
/// through the provider.
/// </summary>
/// <typeparam name="TResult">The type of the parsed answer.</typeparam>
/// <remarks>
/// <para>
/// <c>LanguageServerFeatureProvider.SendDocumentRequestAsync</c> sends the request as it sends a hover
/// or a rename: it starts the server, asks <see cref="SupportsRequest"/>, synchronizes the document in the order
/// of the host's other calls about it, applies the request timeout and the restart policy, and releases the temporary
/// lease on the document. A request that cannot be sent, that the server rejects, or whose answer is JSON <c>null</c>
/// returns <see cref="FallbackValue"/>.
/// </para>
/// <para>
/// The request is sent as a repeatable read: each attempt runs under the request timeout, which counts toward the
/// restart threshold, and a connection boundary earns one resend. It is not for a request that changes server state,
/// because a second send could repeat the change, and the type has no way to send a request once.
/// </para>
/// <para>
/// A delegate that throws propagates its exception to the caller, because a language
/// package supplies it. The record compares its delegates by reference.
/// </para>
/// </remarks>
public sealed record DocumentRequest<TResult>
{
	/// <summary>Creates a request for one method of one document, which the pipeline sends and parses.</summary>
	/// <param name="documentUri">The URI of the document the request is about.</param>
	/// <param name="documentText">The current text of the document, which the server learns before it answers.</param>
	/// <param name="method">The method of the request, such as an extension that the language server defines.</param>
	/// <param name="buildParameters">
	/// Builds the parameters of the request from the document and the position of <see cref="Offset"/>.
	/// The result is serialized as the parameters of the request with lower-camel member names, so an anonymous object
	/// or a record serves.
	/// </param>
	/// <param name="parseResponse">Parses the JSON result of the request against the document.</param>
	/// <param name="fallbackValue">
	/// The answer when the request cannot be sent, the server rejects it or does not support it, or the result
	/// is JSON <c>null</c>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/>, <paramref name="documentText"/>, <paramref name="method"/>,
	/// <paramref name="buildParameters"/> or <paramref name="parseResponse"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="method"/> is blank.</exception>
	public DocumentRequest(
		DocumentUri documentUri,
		string documentText,
		string method,
		Func<RequestedDocument, TextPosition, object> buildParameters,
		Func<JsonElement, RequestedDocument, TResult> parseResponse,
		TResult fallbackValue
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		ArgumentException.ThrowIfNullOrWhiteSpace(method);

		ArgumentNullException.ThrowIfNull(buildParameters);
		ArgumentNullException.ThrowIfNull(parseResponse);

		DocumentUri = documentUri;
		DocumentText = documentText;
		Method = method;
		BuildParameters = buildParameters;
		ParseResponse = parseResponse;
		FallbackValue = fallbackValue;
	}

	/// <summary>The URI of the document the request is about.</summary>
	public DocumentUri DocumentUri { get; }

	/// <summary>The current text of the document.</summary>
	public string DocumentText { get; }

	/// <summary>The method of the request.</summary>
	public string Method { get; }

	/// <summary>Builds the parameters of the request from the document and its position.</summary>
	public Func<RequestedDocument, TextPosition, object> BuildParameters { get; }

	/// <summary>Parses the JSON result of the request against the document.</summary>
	public Func<JsonElement, RequestedDocument, TResult> ParseResponse { get; }

	/// <summary>The answer when the request yields none.</summary>
	public TResult FallbackValue { get; }

	/// <summary>
	/// The zero-based offset into <see cref="DocumentText"/> that <see cref="BuildParameters"/> receives as a position,
	/// or <see langword="null"/> for a request about the whole document, which receives the first position.
	/// </summary>
	/// <remarks>
	/// An offset outside the text is clamped to it. The position counts lines the way
	/// the server does, as <see cref="RequestedDocument.LineMap"/> does.
	/// </remarks>
	public int? Offset { get; init; }

	/// <summary>
	/// Reports whether the capabilities the server negotiated allow the request,
	/// or <see langword="null"/> to always attempt it.
	/// </summary>
	/// <remarks>
	/// The gate runs after the server started and before the document is synchronized, so a request the server
	/// cannot answer opens no document on it.
	/// </remarks>
	public Func<NegotiatedServerCapabilities, bool>? SupportsRequest { get; init; }

	/// <summary>Creates the descriptor through which the request pipeline sends this request.</summary>
	/// <returns>
	/// The descriptor, which carries the raw JSON result of the server to <see cref="ParseResponse"/>.
	/// </returns>
	internal DocumentRequestDescriptor<JsonElement, TResult> ToDescriptor()
	{
		return new DocumentRequestDescriptor<JsonElement, TResult>(
			buildRequest: (_, position, document) =>
			{
				string method = Method;
				object parameters = BuildParameters(document, new TextPosition(position.Line, position.Character));

				return ServerRequest.Create(
					method,
					parameters,
					(client, sent, cancellationToken) => client.SendRequestAsync<JsonElement>(method, sent, cancellationToken)
				);
			},

			parseResponse: (response, document) =>
				response.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? FallbackValue : ParseResponse(response, document),

			FallbackValue,
			supportsRequest: SupportsRequest is { } supports ? client => supports(client.NegotiatedCapabilities) : null,
			Offset
		);
	}
}
