namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Reads the result of a view call that must have completed inside the call, as every call of a view that completes
/// synchronously does.
/// </summary>
internal static class ValueTaskTestExtensions
{
	internal static T Completed<T>(this ValueTask<T> call)
	{
		Assert.IsTrue(call.IsCompletedSuccessfully, "The call must complete inside the call.");
		return call.Result;
	}

	internal static void Completed(this ValueTask call) => Assert.IsTrue(call.IsCompletedSuccessfully, "The call must complete inside the call.");
}
