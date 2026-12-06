using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.KeyBindings;

/// <summary>Resolves key chords to commands in a context.</summary>
/// <remarks>
/// <para>
/// A dispatcher needs only this part of <see cref="IKeyBindingService"/>, so a host that dispatches
/// against its own binding source implements this interface alone; the bundled <see cref="KeyBindingService"/>
/// implements the larger service contract, which extends it.
/// </para>
/// <para>
/// Each member has an overload that answers about one <see cref="KeyBindingTier"/>, which the dispatcher
/// asks so that it can probe the context before the always-active claims for each reading of a key press.
/// The members that take no tier answer the context tier and then the always-active tier.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a resolver that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IKeyBindingResolver
{
	/// <summary>Looks up the id of the command currently bound to a key chord in a context.</summary>
	/// <param name="keyChord">The key chord to look up.</param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context.
	/// A host with no contexts passes <see langword="null"/>. Use <see cref="IKeyBindingService.Contexts"/> to validate
	/// a token against the catalog.
	/// </param>
	/// <param name="commandId">
	/// The id of the command bound to the chord
	/// when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the chord is bound to a command; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// Each chord identifies at most one command per context: a binding of the requested
	/// context takes precedence over an always-active binding, and a binding from an override entry takes precedence
	/// over another command's catalog default. A single stroke is a one-stroke chord, so a <see cref="KeyStroke"/>
	/// can be passed directly.
	/// </remarks>
	bool TryGetCommandId(KeyChord keyChord, string? context, [NotNullWhen(true)] out string? commandId);

	/// <summary>
	/// Determines whether a chord is a strict prefix of a bound chord, in a context, whose command a predicate accepts.
	/// </summary>
	/// <param name="keyChord">The chord to test.</param>
	/// <param name="context">
	/// The active context token, or <see langword="null"/> for the always-active context. A host with no contexts
	/// passes <see langword="null"/>.
	/// </param>
	/// <param name="commandPredicate">
	/// Decides whether a command counts, from its id. The probe calls it on the caller's thread
	/// for the commands of the bound chords that start with <paramref name="keyChord"/>, at most once per command,
	/// and stops at the first command it accepts.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a longer bound chord
	/// that is active in <paramref name="context"/> starts with <paramref name="keyChord"/> and belongs to a command
	/// that <paramref name="commandPredicate"/> accepts; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A predicate that accepts every command asks about the bindings alone.
	/// The probe is scoped exactly like <see cref="TryGetCommandId(KeyChord, string?, out string?)"/>,
	/// so a prefix declared only in another context is not reported, and an always-active command
	/// is not offered when <paramref name="context"/> claims every chord of it under the prefix, because those chords
	/// resolve to the command of the context. A bound chord is never itself reported as a prefix, because the catalog
	/// and the override validation reject a bound chord that is a strict prefix of a co-active bound chord.
	/// </remarks>
	bool IsChordPrefix(KeyChord keyChord, string? context, Func<string, bool> commandPredicate);

	/// <summary>Looks up the id of the command that one tier of claims binds to a key chord in a context.</summary>
	/// <param name="keyChord">The key chord to look up.</param>
	/// <param name="context">The active context token, or <see langword="null"/> for the always-active context.</param>
	/// <param name="tier">The group of claims to ask.</param>
	/// <param name="commandId">
	/// The id of the command bound to the chord
	/// when the method returns <see langword="true"/>; otherwise, <see langword="null"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the tier binds the chord to a command; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The <see cref="KeyBindingTier.Context"/> tier answers <see langword="false"/>
	/// when <paramref name="context"/> is <see langword="null"/>. The <see cref="KeyBindingTier.AlwaysActive"/> tier
	/// answers <see langword="false"/> for a chord that the context claims itself, because the claim
	/// of the context shadows it, so a chord that the context binds to a command that cannot run is not left
	/// to an always-active command.
	/// </remarks>
	bool TryGetCommandId(KeyChord keyChord, string? context, KeyBindingTier tier, [NotNullWhen(true)] out string? commandId);

	/// <summary>
	/// Determines whether a chord is a strict prefix of a bound chord of one tier, in a context,
	/// whose command a predicate accepts.
	/// </summary>
	/// <param name="keyChord">The chord to test.</param>
	/// <param name="context">The active context token, or <see langword="null"/> for the always-active context.</param>
	/// <param name="tier">The group of claims to ask.</param>
	/// <param name="commandPredicate">
	/// Decides whether a command counts, from its id. The probe calls it on the caller's thread
	/// for the commands of the bound chords that start with <paramref name="keyChord"/>, at most once per command,
	/// and stops at the first command it accepts.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when a longer chord bound in the tier starts with <paramref name="keyChord"/> and belongs
	/// to a command that <paramref name="commandPredicate"/> accepts; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The <see cref="KeyBindingTier.Context"/> tier answers <see langword="false"/>
	/// when <paramref name="context"/> is <see langword="null"/>. The <see cref="KeyBindingTier.AlwaysActive"/> tier
	/// leaves out the always-active commands that the context shadows under the prefix.
	/// </remarks>
	bool IsChordPrefix(KeyChord keyChord, string? context, KeyBindingTier tier, Func<string, bool> commandPredicate);
}
