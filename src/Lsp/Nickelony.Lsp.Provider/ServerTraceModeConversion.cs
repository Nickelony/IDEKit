namespace Nickelony.Lsp.Provider;

/// <summary>Maps the shared <see cref="ServerTraceMode"/> onto the protocol trace value.</summary>
/// <remarks>
/// The mapping is explicit instead of a cast, so a level the protocol does not define cannot cross.
/// </remarks>
internal static class ServerTraceModeConversion
{
	/// <summary>Resolves a level to the protocol trace value.</summary>
	/// <param name="level">The level of the host.</param>
	/// <returns>The matching trace value.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> is not a defined level.</exception>
	internal static Protocol.TraceValue ToProtocol(ServerTraceMode level)
	{
		return level switch
		{
			ServerTraceMode.Off => Protocol.TraceValue.Off,
			ServerTraceMode.Messages => Protocol.TraceValue.Messages,
			ServerTraceMode.Verbose => Protocol.TraceValue.Verbose,
			_ => throw new ArgumentOutOfRangeException(nameof(level), level, "The trace level must be a defined value."),
		};
	}
}
