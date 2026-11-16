namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Adds one binding to a command or removes one, for a remap surface that edits a binding at a time.</summary>
/// <remarks>
/// <see cref="IKeyBindingService.ApplyAsync"/> replaces the whole binding set, so each helper reads
/// the bindings that dispatch now and applies the changed set. The read and the apply are two steps, and another change
/// between them is overwritten, as with any read-modify-write; a host that edits from one surface at a time
/// never meets that.
/// </remarks>
public static class KeyBindingServiceExtensions
{
	/// <summary>Adds a chord to the bindings that dispatch to a command.</summary>
	/// <param name="service">The service to change.</param>
	/// <param name="commandId">The id of the command to rebind.</param>
	/// <param name="binding">The chord to add.</param>
	/// <param name="conflictPolicy">The policy that controls how a chord owned by another command is treated.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>
	/// <see cref="KeyBindingOutcome.Succeeded"/> without a change when the command
	/// already has the chord; otherwise, the outcome of <see cref="IKeyBindingService.ApplyAsync"/> for the set
	/// with the chord appended.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="service"/> or <paramref name="commandId"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="binding"/> is an uninitialized key chord, or <paramref name="conflictPolicy"/> is not a defined
	/// policy value.
	/// </exception>
	public static Task<KeyBindingOutcome> AddBindingAsync(
		this IKeyBindingService service,
		string commandId,
		KeyChord binding,
		KeyBindingConflictPolicy conflictPolicy = KeyBindingConflictPolicy.Reject,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(commandId);

		if (!binding.IsInitialized)
			throw new ArgumentException("The binding to add is an uninitialized key chord.", nameof(binding));

		IReadOnlyList<KeyChord> current = service.GetBindings(commandId);

		if (current.Contains(binding))
			return Task.FromResult(KeyBindingOutcome.Succeeded);

		return service.ApplyAsync(commandId, bindings: [.. current, binding], conflictPolicy, cancellationToken);
	}

	/// <summary>Removes a chord from the bindings that dispatch to a command.</summary>
	/// <param name="service">The service to change.</param>
	/// <param name="commandId">The id of the command to rebind.</param>
	/// <param name="binding">The chord to remove.</param>
	/// <param name="cancellationToken">A token that can cancel the operation.</param>
	/// <returns>
	/// <see cref="KeyBindingOutcome.Succeeded"/> without a change
	/// when the command does not have the chord; otherwise, the outcome of <see cref="IKeyBindingService.ApplyAsync"/>
	/// for the set without it, which unbinds the command when the chord was its last.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="service"/> or <paramref name="commandId"/> is <see langword="null"/>.
	/// </exception>
	public static Task<KeyBindingOutcome> RemoveBindingAsync(
		this IKeyBindingService service,
		string commandId,
		KeyChord binding,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(service);
		ArgumentNullException.ThrowIfNull(commandId);

		IReadOnlyList<KeyChord> current = service.GetBindings(commandId);

		if (!current.Contains(binding))
			return Task.FromResult(KeyBindingOutcome.Succeeded);

		return service.ApplyAsync(
			commandId,
			bindings: [.. current.Where(chord => chord != binding)],
			conflictPolicy: KeyBindingConflictPolicy.Reject,
			cancellationToken
		);
	}
}
