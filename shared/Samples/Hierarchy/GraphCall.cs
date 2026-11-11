using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>One call in a <see cref="FunctionCallGraph"/>.</summary>
/// <param name="Caller">The scope that holds the call.</param>
/// <param name="Callee">The function that is called.</param>
/// <param name="Site">The range of the called name.</param>
internal sealed record GraphCall(CallScope Caller, CallScope Callee, TextRange Site);
