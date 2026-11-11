using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Holds the trace level that the next <c>initialize</c> request carries, which the host can change while the client runs.</summary>
internal sealed class ClientTraceState
{
	private int _value;

	/// <param name="initial">The level from the options of the client.</param>
	internal ClientTraceState(TraceValue initial) => _value = (int)initial;

	/// <summary>The current level, which a restart sends to the new session.</summary>
	internal TraceValue Value
	{
		get => (TraceValue)Volatile.Read(ref _value);
		set => Volatile.Write(ref _value, (int)value);
	}
}
