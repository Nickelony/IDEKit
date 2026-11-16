namespace Nickelony.Toolkit.KeyBindings;

/// <summary>
/// The outcome of a dry-run validation, and the command and the chord of the collision that caused a conflict.
/// </summary>
/// <param name="Outcome">The outcome that <see cref="IKeyBindingService.Validate"/> would report.</param>
/// <param name="ConflictingCommandId">
/// The id of the command
/// that owns the chord the proposal collides with, or <see langword="null"/> unless <paramref name="Outcome"/>
/// is <see cref="KeyBindingOutcome.Conflict"/> and a command owns the chord. A context-scoped claim
/// that an always-active proposal collides with has no single owner here.
/// </param>
/// <param name="ConflictingChord">
/// The chord of the collision, or <see langword="null"/> when <paramref name="ConflictingCommandId"/> is.
/// </param>
public readonly record struct KeyBindingValidationResult(
	KeyBindingOutcome Outcome,
	string? ConflictingCommandId = null,
	KeyChord? ConflictingChord = null
);
