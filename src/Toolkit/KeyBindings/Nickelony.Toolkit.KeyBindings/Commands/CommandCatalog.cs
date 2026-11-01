using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Catalog of the commands that can participate in key bindings.</summary>
/// <remarks>
/// Two default bindings conflict only when their <see cref="CommandDescriptor.Context"/> tokens can be co-active (the same token,
/// or either <see langword="null"/>). The same chord in two contexts is legal, but a chord claimed twice within one context - or by a context-scoped
/// and an always-active command - is rejected. Command ids compare ordinally.
/// </remarks>
public sealed class CommandCatalog
{
	private readonly Dictionary<string, CommandDescriptor> _descriptorsByCommand;
	private readonly ReadOnlyCollection<CommandDescriptor> _descriptors;

	/// <param name="descriptors">The descriptors to include in the catalog.</param>
	/// <exception cref="ArgumentNullException"><paramref name="descriptors"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The list contains a <see langword="null"/> entry, a command id is duplicated, a context token, title or category is empty or whitespace-only,
	/// two descriptors claim the same default chord in co-active contexts, or one default chord is a strict prefix of another chord
	/// in a co-active context.
	/// </exception>
	public CommandCatalog(IReadOnlyList<CommandDescriptor> descriptors)
	{
		ArgumentNullException.ThrowIfNull(descriptors);

		_descriptorsByCommand = new Dictionary<string, CommandDescriptor>(descriptors.Count, StringComparer.Ordinal);

		var catalogedDescriptors = new List<CommandDescriptor>(descriptors.Count);
		var defaultClaims = new Dictionary<ContextChord, string>();
		var contextScopedChords = new HashSet<KeyChord>();

		foreach (CommandDescriptor descriptor in descriptors)
		{
			if (descriptor is null)
				throw new ArgumentException("The descriptor list must not contain null entries.", nameof(descriptors));

			if (_descriptorsByCommand.ContainsKey(descriptor.CommandId))
				throw new ArgumentException($"Duplicate command id in catalog: {descriptor.CommandId}.", nameof(descriptors));

			// An empty token is rejected rather than normalized: a silently normalized token
			// would never match the token the host publishes.
			if (descriptor.Context is not null && string.IsNullOrWhiteSpace(descriptor.Context))
			{
				throw new ArgumentException(
					$"The context of command '{descriptor.CommandId}' must be null or a non-empty, non-whitespace token.",
					nameof(descriptors)
				);
			}

			if (descriptor.Title is not null && string.IsNullOrWhiteSpace(descriptor.Title))
			{
				throw new ArgumentException(
					$"The title of command '{descriptor.CommandId}' must be null or a non-empty, non-whitespace string.",
					nameof(descriptors)
				);
			}

			if (descriptor.Category is not null && string.IsNullOrWhiteSpace(descriptor.Category))
			{
				throw new ArgumentException(
					$"The category of command '{descriptor.CommandId}' must be null or a non-empty, non-whitespace string.",
					nameof(descriptors)
				);
			}

			string? context = descriptor.Context;

			foreach (KeyChord binding in descriptor.DefaultBindings)
			{
				// A chord two commands claim in co-active contexts can never resolve to one of them, so
				// the declaration is rejected. Different tokens never overlap, which is what makes the
				// same chord in two host modes legal.
				if (
					BindingClaimRules.TryGetCoActiveClaim(
						claims: defaultClaims,
						candidate: new ContextChord(context, binding),
						out ContextChord conflictingClaim,
						conflictingOwner: out _
					)
				)
				{
					throw new ArgumentException(DescribeDuplicateDefaultBinding(context, conflictingClaim.Context, binding), nameof(descriptors));
				}

				defaultClaims[new ContextChord(context, binding)] = descriptor.CommandId;

				if (context is not null)
					contextScopedChords.Add(binding);
			}

			_descriptorsByCommand[descriptor.CommandId] = descriptor;
			catalogedDescriptors.Add(descriptor);
		}

		_descriptors = catalogedDescriptors.AsReadOnly();

		// A chord that is a strict prefix of a co-active chord can never dispatch: the shorter chord
		// always resolves first and the longer one becomes unreachable, so the declaration is rejected
		// instead of being silently shadowed. A prefix shared by chords in different contexts stays
		// legal, because those chords are never active at the same time.
		foreach (ContextChord claim in defaultClaims.Keys)
		{
			foreach (KeyChord prefix in BindingClaimRules.GetStrictPrefixes(claim.Chord))
			{
				if (BindingClaimRules.IsPrefixConflict(claims: defaultClaims, contextScopedChords, claim, prefix))
					throw new ArgumentException(DescribePrefixConflict(claim.Context, prefix, claim.Chord), nameof(descriptors));
			}
		}
	}

	/// <summary>The descriptors in the catalog, in the order the constructor received them.</summary>
	public IReadOnlyList<CommandDescriptor> Descriptors => _descriptors;

	/// <summary>Tries to get the descriptor for a command id.</summary>
	/// <param name="commandId">The command id to resolve, compared ordinally.</param>
	/// <param name="descriptor">The matching descriptor when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the command is cataloged; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An empty or whitespace-only id is never cataloged, so the lookup returns <see langword="false"/> for it.
	/// </remarks>
	public bool TryGetDescriptor(string commandId, [NotNullWhen(true)] out CommandDescriptor? descriptor)
	{
		ArgumentNullException.ThrowIfNull(commandId);

		return _descriptorsByCommand.TryGetValue(commandId, out descriptor);
	}

	/// <summary>Finds the cataloged commands whose id a set of known ids does not contain.</summary>
	/// <param name="knownIds">The ids of the commands the host can run, compared ordinally.</param>
	/// <returns>
	/// The ids of the cataloged commands with no match in <paramref name="knownIds"/>, in catalog order; an empty list when every cataloged
	/// command has a match.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="knownIds"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host calls it at startup, or in a test, with the ids of the commands it can run, so a mistyped id fails there instead of binding
	/// a key that runs nothing. A command counts whether or not it has a default binding, because a user can bind it.
	/// </remarks>
	public IReadOnlyList<string> FindUnknownCommands(IEnumerable<string> knownIds)
	{
		ArgumentNullException.ThrowIfNull(knownIds);

		var known = new HashSet<string>(knownIds, StringComparer.Ordinal);
		var unknown = new List<string>();

		foreach (CommandDescriptor descriptor in _descriptors)
		{
			if (!known.Contains(descriptor.CommandId))
				unknown.Add(descriptor.CommandId);
		}

		return unknown;
	}

	private static string DescribeDuplicateDefaultBinding(string? context, string? coActiveContext, KeyChord chord)
	{
		string describedChord = DescribeChord(chord);

		if (coActiveContext is null)
			return $"The default key binding {describedChord} is declared in context '{context}' and always.";

		if (context is null)
			return $"The default key binding {describedChord} is declared in context '{coActiveContext}' and always.";

		return $"Duplicate default key binding in context '{context}': {describedChord}.";
	}

	private static string DescribePrefixConflict(string? context, KeyChord prefix, KeyChord chord)
	{
		if (context is null)
			return $"A default key binding is a prefix of another: {DescribeChord(prefix)} and {DescribeChord(chord)}.";

		return $"A default key binding is a prefix of another in context '{context}': {DescribeChord(prefix)} and {DescribeChord(chord)}.";
	}

	private static string DescribeChord(KeyChord chord) => KeyDisplayTextFormatter.Default.GetDisplayText(chord);
}
