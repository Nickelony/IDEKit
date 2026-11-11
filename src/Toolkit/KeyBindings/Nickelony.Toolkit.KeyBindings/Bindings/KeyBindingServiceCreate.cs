namespace Nickelony.Toolkit.KeyBindings;

/// <summary>How the creation of a <see cref="KeyBindingService"/> from its overrides store ended.</summary>
public enum KeyBindingServiceCreateOutcome
{
	/// <summary>No operation returns this value; a result built without an outcome reads as unknown.</summary>
	Unknown = 0,

	/// <summary>The loaded overrides were applied and the service is ready.</summary>
	Created = 1,

	/// <summary>The loaded document cannot be applied, so no service exists and the result says why.</summary>
	Rejected = 2,

	/// <summary>The token canceled the load.</summary>
	Canceled = 3,
}

/// <summary>The service that <see cref="KeyBindingService.CreateOrReportAsync"/> created, or the reason it created none.</summary>
/// <param name="Outcome">How the creation ended.</param>
/// <param name="Service">The service for <see cref="KeyBindingServiceCreateOutcome.Created"/>; otherwise, <see langword="null"/>.</param>
/// <param name="Message">Why the document was rejected, or <see langword="null"/> for any other outcome.</param>
/// <param name="Exception">The exception that describes the rejection, or <see langword="null"/> for any other outcome.</param>
public sealed record KeyBindingServiceCreateResult(
	KeyBindingServiceCreateOutcome Outcome,
	KeyBindingService? Service = null,
	string? Message = null,
	Exception? Exception = null
);
