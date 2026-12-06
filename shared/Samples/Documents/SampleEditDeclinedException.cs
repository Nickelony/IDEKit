namespace Nickelony.Samples;

/// <summary>The exception of an edit that needs a confirmation the user declined, so the edit changed nothing.</summary>
internal sealed class SampleEditDeclinedException() : InvalidOperationException("The user did not confirm the edit, so it changed nothing.");
