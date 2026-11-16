namespace Nickelony.Lsp.Provider;

/// <summary>A trace message that the language server reports about its own work.</summary>
/// <param name="Message">The trace message.</param>
/// <param name="Details">
/// The details of the message, which a server sends only at <see cref="ServerTraceMode.Verbose"/>,
/// or <see langword="null"/>.
/// </param>
public sealed record ServerTraceMessage(string Message, string? Details = null);
