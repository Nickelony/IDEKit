using System.Text.Json;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Records the descriptor of each request a feature provider sends, and answers it with a configured response
/// or the descriptor's fallback.
/// </summary>
/// <remarks>
/// A feature test reads the recorded method, offset, position, capability gate and serialized parameters
/// instead of running a language server.
/// </remarks>
internal sealed class RecordingDocumentRequestPipeline : IDocumentRequestPipeline
{
	private const string RecordedUri = "file:///recorded/document.lua";

	private readonly List<RecordedRequest> _requests = [];

	/// <summary>The requests sent so far, in order.</summary>
	internal IReadOnlyList<RecordedRequest> Requests => _requests;

	/// <summary>
	/// The response the next request is answered with, or <see langword="null"/> to answer with the fallback value.
	/// </summary>
	/// <remarks>
	/// A response whose type is not the request's response type is treated as no response.
	/// </remarks>
	internal object? Response { get; set; }

	/// <summary>The only request sent, which fails the test when the provider sent none or several.</summary>
	internal RecordedRequest SingleRequest => Assert.ContainsSingle(_requests);

	/// <inheritdoc/>
	public Task<TResult> SendAsync<TResponse, TResult>(
		DocumentUri documentUri,
		string documentText,
		DocumentRequestDescriptor<TResponse, TResult> request,
		CancellationToken cancellationToken
	)
	{
		string filePath = documentUri.LocalPath ?? documentUri.ToString();

		var document = new RequestedDocument(documentUri, documentText);

		TextPosition position = request.Offset is { } offset ? document.LineMap.GetPosition(offset) : default;

		ServerRequest<TResponse> built = request.BuildRequest(
			new TextDocumentIdentifier(RecordedUri),
			ProtocolPositionConversion.ToProtocolPosition(position),
			document
		);

		_requests.Add(
			new RecordedRequest(
				filePath,
				documentText,
				Method: built.Label,
				Offset: request.Offset,
				position,
				SupportsRequest: request.SupportsRequest,
				SerializeParameters: () => CaptureParameters(built),
				FallbackValue: request.FallbackValue,
				GetUnsupportedValue: request.GetUnsupportedValue is { } unsupportedValue ? client => unsupportedValue(client) : null
			)
		);

		return Task.FromResult(Response is TResponse response ? request.ParseResponse(response, document) : request.FallbackValue);
	}

	// The request sends its parameters under its LSP method through the client, so a fake client that records the first send reads them.
	private static JsonElement CaptureParameters<TResponse>(ServerRequest<TResponse> request)
	{
		object? sent = null;

		using var capture = new FakeLanguageServerClient
		{
			SendRequestHandler = (_, parameters, _) =>
			{
				sent = parameters;
				throw new CapturedRequestException();
			},
		};

		try
		{
			_ = request.SendAsync(capture, CancellationToken.None).GetAwaiter().GetResult();
		}
		catch (CapturedRequestException)
		{
			// The request reached the client, which is all the capture needs.
		}

		return JsonSerializer.SerializeToElement(sent);
	}

	private sealed class CapturedRequestException : Exception;

	/// <summary>One request a feature provider sent through the pipeline.</summary>
	internal sealed record RecordedRequest(
		string FilePath,
		string DocumentText,
		string Method,
		int? Offset,
		TextPosition Position,
		Func<ILanguageServerClient, bool>? SupportsRequest,
		Func<JsonElement> SerializeParameters,
		object? FallbackValue,
		Func<ILanguageServerClient, object?>? GetUnsupportedValue = null
	)
	{
		/// <summary>The serialized request parameters.</summary>
		internal JsonElement Parameters => SerializeParameters();

		/// <summary>The document URI the recorded pipeline gave the parameter builder.</summary>
		internal static string Uri => RecordedUri;
	}
}
