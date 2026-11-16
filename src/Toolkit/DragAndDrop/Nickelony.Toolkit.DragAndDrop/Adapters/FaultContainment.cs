namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>
/// Reports a fault that a coordinator contained to the host's callback without letting a fault of the callback escape.
/// </summary>
internal static class FaultContainment
{
	/// <summary>Hands an exception to the callback.</summary>
	/// <param name="reportFault">The callback, or <see langword="null"/> to drop the exception.</param>
	/// <param name="exception">The contained exception.</param>
	internal static void Report(Action<Exception>? reportFault, Exception exception)
	{
		try
		{
			reportFault?.Invoke(exception);
		}
		catch (Exception)
		{
			// The contract of the callback is that it does not throw, and a fault in the fault report has nowhere to go.
		}
	}
}
