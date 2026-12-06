using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Catalog of the commands that have key bindings, found by command id.</summary>
/// <remarks>
/// Two default bindings conflict only when their <see cref="KeyBindingDescriptor.Context"/>
/// tokens can be co-active (the same token, or either <see langword="null"/>). The same chord in two contexts is legal,
/// but a chord claimed twice within one context - or by a context-scoped and an always-active command - is rejected.
/// Command ids compare ordinally. The defaults are checked under US QWERTY, where a stroke by position
/// names its own key, so a default <c>Control+[K]</c> beside <c>Control+K</c> is rejected, because the catalog ships
/// to every layout and must not rely on the dispatcher's tie-break between the two readings of a press.
/// </remarks>
public sealed class KeyBindingCatalog
{
	private readonly Dictionary<string, KeyBindingDescriptor> _descriptorsByCommand;
	private readonly Dictionary<string, KeyBindingDescriptor> _descriptorsByFormerId = new(StringComparer.Ordinal);

	private readonly ReadOnlyCollection<KeyBindingDescriptor> _descriptors;

	/// <param name="descriptors">The descriptors to include in the catalog.</param>
	/// <exception cref="ArgumentNullException"><paramref name="descriptors"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// The list is not valid, because one of these holds:
	/// <list type="bullet">
	/// <item><description>The list contains a <see langword="null"/> entry.</description></item>
	/// <item><description>A command id is duplicated.</description></item>
	/// <item><description>A former id is the id or a former id of another command.</description></item>
	/// <item><description>A context token is empty or whitespace-only.</description></item>
	/// <item><description>Two descriptors claim the same default chord in co-active contexts.</description></item>
	/// <item>
	/// <description>One default chord is a strict prefix of another chord in a co-active context.</description>
	/// </item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// The message of a refused shared chord or prefix names both commands and the contexts of their claims.
	/// </remarks>
	public KeyBindingCatalog(IReadOnlyList<KeyBindingDescriptor> descriptors)
	{
		ArgumentNullException.ThrowIfNull(descriptors);

		_descriptorsByCommand = new Dictionary<string, KeyBindingDescriptor>(descriptors.Count, StringComparer.Ordinal);

		var catalogedDescriptors = new List<KeyBindingDescriptor>(descriptors.Count);

		// The claims are keyed by the chord as US QWERTY reads it, and each keeps the chord as the descriptor spells it for the messages.
		var defaultClaims = new ClaimSet();
		var spellings = new Dictionary<ContextChord, KeyChord>();

		foreach (KeyBindingDescriptor descriptor in descriptors)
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

			string? context = descriptor.Context;

			foreach (KeyChord binding in descriptor.DefaultBindings)
			{
				var claim = new ContextChord(context, LayoutPairingRules.Normalize(binding, KeyLayout.UsQwerty));

				// A chord two commands claim in co-active contexts can never resolve to one of them, so
				// the declaration is rejected. Different tokens never overlap, which is what makes the
				// same chord in two host modes legal.
				if (
					BindingClaimRules.TryGetCoActiveClaim(
						claims: defaultClaims,
						candidate: claim,
						out ContextChord conflictingClaim,
						out string? conflictingOwner
					)
				)
				{
					throw new ArgumentException(
						DescribeDuplicateDefaultBinding(
							owner: conflictingOwner,
							ownerContext: conflictingClaim.Context,
							ownerChord: spellings[conflictingClaim],
							command: descriptor.CommandId,
							context,
							chord: binding
						),

						nameof(descriptors)
					);
				}

				defaultClaims.Add(claim, descriptor.CommandId);
				spellings[claim] = binding;
			}

			_descriptorsByCommand[descriptor.CommandId] = descriptor;
			catalogedDescriptors.Add(descriptor);
		}

		foreach (KeyBindingDescriptor descriptor in catalogedDescriptors)
		{
			foreach (string formerId in descriptor.FormerCommandIds)
			{
				if (_descriptorsByCommand.ContainsKey(formerId) || !_descriptorsByFormerId.TryAdd(formerId, descriptor))
				{
					throw new ArgumentException(
						$"The former id '{formerId}' of command '{descriptor.CommandId}' already names another command.",
						nameof(descriptors)
					);
				}
			}
		}

		_descriptors = catalogedDescriptors.AsReadOnly();

		// A chord that is a strict prefix of a co-active chord can never dispatch: the shorter chord
		// always resolves first and the longer one becomes unreachable, so the declaration is rejected
		// instead of being silently shadowed. A prefix shared by chords in different contexts stays
		// legal, because those chords are never active at the same time.
		foreach (ContextChord claim in defaultClaims.Owners.Keys)
		{
			foreach (KeyChord prefix in BindingClaimRules.GetStrictPrefixes(claim.Chord))
			{
				if (
					BindingClaimRules.TryGetPrefixClaim(
						claims: defaultClaims.Owners,
						contextScopedChords: defaultClaims.ScopedChords,
						claim,
						prefix,
						out ContextChord prefixClaim
					)
				)
				{
					throw new ArgumentException(
						DescribePrefixConflict(
							prefixOwner: defaultClaims.Owners[prefixClaim],
							prefixContext: prefixClaim.Context,
							prefix: spellings[prefixClaim],
							owner: defaultClaims.Owners[claim],
							context: claim.Context,
							chord: spellings[claim]
						),

						nameof(descriptors)
					);
				}
			}
		}
	}

	/// <summary>The descriptors in the catalog, in the order the constructor received them.</summary>
	public IReadOnlyList<KeyBindingDescriptor> Descriptors => _descriptors;

	/// <summary>Tries to get the descriptor for a command id.</summary>
	/// <param name="commandId">The command id to resolve, compared ordinally.</param>
	/// <param name="descriptor">
	/// The matching descriptor when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.
	/// </param>
	/// <returns><see langword="true"/> when the command is cataloged; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="commandId"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// An empty or whitespace-only id is never cataloged, so the lookup returns <see langword="false"/> for it.
	/// </remarks>
	public bool TryGetDescriptor(string commandId, [NotNullWhen(true)] out KeyBindingDescriptor? descriptor)
	{
		ArgumentNullException.ThrowIfNull(commandId);
		return _descriptorsByCommand.TryGetValue(commandId, out descriptor);
	}

	/// <summary>Tells whether any command in the catalog has a former id.</summary>
	internal bool HasFormerCommandIds => _descriptorsByFormerId.Count > 0;

	/// <summary>Tries to get the command that now has a former id.</summary>
	/// <param name="formerId">The id a stored override may still name.</param>
	/// <param name="descriptor">
	/// The command that lists the id as a former id; otherwise, <see langword="null"/>.
	/// </param>
	/// <returns><see langword="true"/> when a command lists the id; otherwise, <see langword="false"/>.</returns>
	internal bool TryGetDescriptorByFormerId(string formerId, [NotNullWhen(true)] out KeyBindingDescriptor? descriptor) =>
		_descriptorsByFormerId.TryGetValue(formerId, out descriptor);

	/// <summary>Finds the cataloged commands whose id a set of known ids does not contain.</summary>
	/// <param name="knownIds">The ids of the commands the host can run, compared ordinally.</param>
	/// <returns>
	/// The ids of the cataloged commands with no match in <paramref name="knownIds"/>, in catalog order; an empty list
	/// when every cataloged command has a match.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="knownIds"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host calls it at startup, or in a test, with the ids of the commands it can run, so a mistyped id fails
	/// there instead of binding a key that runs nothing. A command counts whether or not it has a default binding,
	/// because a user can bind it.
	/// </remarks>
	public IReadOnlyList<string> FindUnknownCommands(IEnumerable<string> knownIds)
	{
		ArgumentNullException.ThrowIfNull(knownIds);

		var known = new HashSet<string>(knownIds, StringComparer.Ordinal);
		var unknown = new List<string>();

		foreach (KeyBindingDescriptor descriptor in _descriptors)
		{
			if (!known.Contains(descriptor.CommandId))
				unknown.Add(descriptor.CommandId);
		}

		return unknown;
	}

	// The two claims name one key under US QWERTY, but a descriptor may spell it two ways, so the message gives both spellings.
	private static string DescribeDuplicateDefaultBinding(
		string owner,
		string? ownerContext,
		KeyChord ownerChord,
		string command,
		string? context,
		KeyChord chord
	)
	{
		string ownerText = DescribeChord(ownerChord);
		string text = DescribeChord(chord);

		string subject = string.Equals(owner, command, StringComparison.Ordinal)
			? $"Command '{command}' claims"
			: $"Commands '{owner}' and '{command}' both claim";

		string binding = string.Equals(ownerText, text, StringComparison.Ordinal)
			? $"the default key binding {text}"
			: $"the default key bindings {ownerText} and {text}, which name one key on US QWERTY";

		return $"{subject} {binding} ({DescribeContexts(ownerContext, context)}).";
	}

	private static string DescribePrefixConflict(
		string prefixOwner,
		string? prefixContext,
		KeyChord prefix,
		string owner,
		string? context,
		KeyChord chord
	)
	{
		string prefixText = DescribeChord(prefix);
		string text = DescribeChord(chord);
		string contexts = DescribeContexts(prefixContext, context);

		if (string.Equals(prefixOwner, owner, StringComparison.Ordinal))
			return $"Command '{owner}' claims the default key bindings {prefixText} and {text}, and the first is a prefix of the second ({contexts}).";

		return $"The default key binding {prefixText} of command '{prefixOwner}' is a prefix of {text} of command '{owner}' ({contexts}).";
	}

	// The contexts of two claims that can be active together: the same token, or an always-active claim and any other.
	private static string DescribeContexts(string? first, string? second)
	{
		if (string.Equals(first, second, StringComparison.Ordinal))
			return first is null ? "both always active" : $"both in context '{first}'";

		return $"contexts {DescribeContext(first)} and {DescribeContext(second)}";
	}

	private static string DescribeContext(string? context) => context is null ? "always" : $"'{context}'";
	private static string DescribeChord(KeyChord chord) => KeyDisplayTextFormatter.Default.GetDisplayText(chord);
}
