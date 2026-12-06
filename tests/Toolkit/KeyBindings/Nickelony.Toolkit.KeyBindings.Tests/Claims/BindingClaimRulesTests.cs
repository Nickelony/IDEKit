using Nickelony.Toolkit.KeyBindings.Testing;

namespace Nickelony.Toolkit.KeyBindings.Tests;

[TestClass]
public sealed class BindingClaimRulesTests
{
	private const string Geometry = "geometry";
	private const string Texture = "texture";

	private static readonly KeyChord s_k = Chord(KeyCode.K);
	private static readonly KeyChord s_kThenS = Chord(KeyCode.K, KeyCode.S);
	private static readonly KeyChord s_kThenSThenX = Chord(KeyCode.K, KeyCode.S, KeyCode.X);
	private static readonly KeyChord s_kThenF = Chord(KeyCode.K, KeyCode.F);
	private static readonly KeyChord s_e = Chord(KeyCode.E);

	[TestMethod]
	public void GetStrictPrefixes_OneStroke_ReturnsNone() => Assert.IsEmpty(BindingClaimRules.GetStrictPrefixes(s_k).ToArray());

	[TestMethod]
	public void GetStrictPrefixes_ThreeStrokes_ReturnsEachLeadingRunShortestFirstWithoutTheWholeChord() =>
		Assert.AreSequenceEqual([s_k, s_kThenS], [.. BindingClaimRules.GetStrictPrefixes(s_kThenSThenX)]);

	[TestMethod]
	public void IsStrictPrefix_ALeadingRunOfALongerChord_ReturnsTrue() => Assert.IsTrue(BindingClaimRules.IsStrictPrefix(s_k, s_kThenS));

	[TestMethod]
	public void IsStrictPrefix_TheSameChord_ReturnsFalse() => Assert.IsFalse(BindingClaimRules.IsStrictPrefix(s_kThenS, s_kThenS));

	[TestMethod]
	public void IsStrictPrefix_ALongerChord_ReturnsFalse() => Assert.IsFalse(BindingClaimRules.IsStrictPrefix(s_kThenS, s_k));

	[TestMethod]
	public void IsStrictPrefix_AShorterChordWithADifferentLeadingStroke_ReturnsFalse() =>
		Assert.IsFalse(BindingClaimRules.IsStrictPrefix(s_e, s_kThenS));

	[TestMethod]
	public void TryGetCoActiveClaim_NoClaimOfTheChord_ReturnsFalse()
	{
		ClaimSet claims = ClaimSetOf(new ContextChord(null, s_e), TestCommand.Save);

		Assert.IsFalse(
			BindingClaimRules.TryGetCoActiveClaim(
				claims,
				candidate: new ContextChord(Geometry, s_k),
				conflictingClaim: out _,
				conflictingOwner: out _
			)
		);
	}

	[TestMethod]
	public void TryGetCoActiveClaim_TheSameContext_ReturnsThatClaimAndItsOwner()
	{
		ClaimSet claims = ClaimSetOf(new ContextChord(Geometry, s_e), TestCommand.Build);

		Assert.IsTrue(
			BindingClaimRules.TryGetCoActiveClaim(
				claims,
				candidate: new ContextChord(Geometry, s_e),
				conflictingClaim: out ContextChord claim,
				conflictingOwner: out string? owner
			)
		);

		Assert.AreEqual(new ContextChord(Geometry, s_e), claim);
		Assert.AreEqual(TestCommand.Build, owner);
	}

	[TestMethod]
	public void TryGetCoActiveClaim_AnAlwaysActiveClaimAgainstAScopedCandidate_ReturnsTheAlwaysActiveClaim()
	{
		ClaimSet claims = ClaimSetOf(new ContextChord(null, s_e), TestCommand.Save);

		Assert.IsTrue(
			BindingClaimRules.TryGetCoActiveClaim(
				claims,
				candidate: new ContextChord(Geometry, s_e),
				conflictingClaim: out ContextChord claim,
				conflictingOwner: out string? owner
			)
		);

		Assert.AreEqual(new ContextChord(null, s_e), claim);
		Assert.AreEqual(TestCommand.Save, owner);
	}

	[TestMethod]
	public void TryGetCoActiveClaim_AScopedClaimAgainstAnAlwaysActiveCandidate_ReturnsTheScopedClaim()
	{
		ClaimSet claims = ClaimSetOf(new ContextChord(Texture, s_e), TestCommand.Find);

		Assert.IsTrue(
			BindingClaimRules.TryGetCoActiveClaim(
				claims,
				candidate: new ContextChord(null, s_e),
				conflictingClaim: out ContextChord claim,
				conflictingOwner: out string? owner
			)
		);

		Assert.AreEqual(new ContextChord(Texture, s_e), claim);
		Assert.AreEqual(TestCommand.Find, owner);
	}

	[TestMethod]
	public void TryGetCoActiveClaim_AClaimOfAnotherContext_ReturnsFalse()
	{
		ClaimSet claims = ClaimSetOf(new ContextChord(Texture, s_e), TestCommand.Find);

		Assert.IsFalse(
			BindingClaimRules.TryGetCoActiveClaim(
				claims,
				candidate: new ContextChord(Geometry, s_e),
				conflictingClaim: out _,
				conflictingOwner: out _
			)
		);
	}

	[TestMethod]
	public void IsPrefixConflict_APrefixClaimedInTheSameContext_ReturnsTrue()
	{
		var claims = new Dictionary<ContextChord, string> { [new ContextChord(Geometry, s_k)] = TestCommand.Build };

		Assert.IsTrue(
			BindingClaimRules.IsPrefixConflict(
				claims,
				contextScopedChords: new HashSet<KeyChord>(),
				claim: new ContextChord(Geometry, s_kThenS),
				prefix: s_k
			)
		);
	}

	[TestMethod]
	public void IsPrefixConflict_APrefixClaimedInTheAlwaysActiveContext_ReturnsTrueForAScopedClaim()
	{
		var claims = new Dictionary<ContextChord, string> { [new ContextChord(null, s_k)] = TestCommand.Save };

		Assert.IsTrue(
			BindingClaimRules.IsPrefixConflict(
				claims,
				contextScopedChords: new HashSet<KeyChord>(),
				claim: new ContextChord(Geometry, s_kThenS),
				prefix: s_k
			)
		);
	}

	[TestMethod]
	public void IsPrefixConflict_AScopedClaimOfThePrefixAgainstAnAlwaysActiveClaim_ReturnsTrue()
	{
		var claims = new Dictionary<ContextChord, string> { [new ContextChord(Geometry, s_k)] = TestCommand.Build };

		Assert.IsTrue(
			BindingClaimRules.IsPrefixConflict(
				claims,
				contextScopedChords: new HashSet<KeyChord> { s_k },
				claim: new ContextChord(null, s_kThenS),
				prefix: s_k
			)
		);
	}

	[TestMethod]
	public void TryGetPrefixClaim_APrefixClaimedInTheSameContext_ReturnsThatClaim()
	{
		var claims = new Dictionary<ContextChord, string> { [new ContextChord(Geometry, s_k)] = TestCommand.Build };

		Assert.IsTrue(
			BindingClaimRules.TryGetPrefixClaim(
				claims,
				contextScopedChords: new HashSet<KeyChord> { s_k },
				claim: new ContextChord(Geometry, s_kThenS),
				prefix: s_k,
				out ContextChord prefixClaim
			)
		);

		Assert.AreEqual(new ContextChord(Geometry, s_k), prefixClaim);
	}

	[TestMethod]
	public void TryGetPrefixClaim_APrefixClaimedInTheAlwaysActiveContext_ReturnsTheAlwaysActiveClaim()
	{
		var claims = new Dictionary<ContextChord, string> { [new ContextChord(null, s_k)] = TestCommand.Save };

		Assert.IsTrue(
			BindingClaimRules.TryGetPrefixClaim(
				claims,
				contextScopedChords: new HashSet<KeyChord>(),
				claim: new ContextChord(Geometry, s_kThenS),
				prefix: s_k,
				out ContextChord prefixClaim
			)
		);

		Assert.AreEqual(new ContextChord(null, s_k), prefixClaim);
	}

	[TestMethod]
	public void TryGetPrefixClaim_AnAlwaysActiveClaimAgainstAScopedClaimOfThePrefix_ReturnsTheScopedClaim()
	{
		var claims = new Dictionary<ContextChord, string>
		{
			[new ContextChord(Texture, s_e)] = TestCommand.Find,
			[new ContextChord(Geometry, s_k)] = TestCommand.Build,
		};

		Assert.IsTrue(
			BindingClaimRules.TryGetPrefixClaim(
				claims,
				contextScopedChords: new HashSet<KeyChord> { s_k, s_e },
				claim: new ContextChord(null, s_kThenS),
				prefix: s_k,
				out ContextChord prefixClaim
			)
		);

		Assert.AreEqual(new ContextChord(Geometry, s_k), prefixClaim);
		Assert.AreEqual(TestCommand.Build, claims[prefixClaim]);
	}

	[TestMethod]
	public void TryGetPrefixClaim_APrefixClaimedInAnotherContext_ReturnsFalse()
	{
		var claims = new Dictionary<ContextChord, string> { [new ContextChord(Texture, s_k)] = TestCommand.Find };

		Assert.IsFalse(
			BindingClaimRules.TryGetPrefixClaim(
				claims,
				contextScopedChords: new HashSet<KeyChord> { s_k },
				claim: new ContextChord(Geometry, s_kThenS),
				prefix: s_k,
				prefixClaim: out _
			)
		);
	}

	[TestMethod]
	public void IsPrefixConflict_APrefixClaimedInAnotherContext_ReturnsFalse()
	{
		var claims = new Dictionary<ContextChord, string> { [new ContextChord(Texture, s_k)] = TestCommand.Find };

		Assert.IsFalse(
			BindingClaimRules.IsPrefixConflict(
				claims,
				contextScopedChords: new HashSet<KeyChord> { s_k },
				claim: new ContextChord(Geometry, s_kThenS),
				prefix: s_k
			)
		);
	}

	[TestMethod]
	public void HasPrefixRelationship_TheProposalIsAPrefixOfAnotherCommandsChord_ReturnsTrue()
	{
		var bound = new Dictionary<ContextChord, string> { [new ContextChord(null, s_kThenS)] = TestCommand.SaveAll };

		Assert.IsTrue(
			BindingClaimRules.HasPrefixRelationship(
				claims: new LayoutClaimIndex(bound, KeyLayout.UsQwerty),
				chord: s_k,
				command: TestCommand.Save,
				context: null,
				layout: KeyLayout.UsQwerty
			)
		);
	}

	[TestMethod]
	public void HasPrefixRelationship_AnotherCommandsChordIsAPrefixOfTheProposal_ReturnsTrue()
	{
		var bound = new Dictionary<ContextChord, string> { [new ContextChord(null, s_k)] = TestCommand.Save };

		Assert.IsTrue(
			BindingClaimRules.HasPrefixRelationship(
				claims: new LayoutClaimIndex(bound, KeyLayout.UsQwerty),
				chord: s_kThenSThenX,
				command: TestCommand.SaveAll,
				context: null,
				layout: KeyLayout.UsQwerty
			)
		);
	}

	[TestMethod]
	public void HasPrefixRelationship_TheOnlyRelatedChordsBelongToTheProposingCommand_ReturnsFalse()
	{
		var bound = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_k)] = TestCommand.Save,
			[new ContextChord(null, s_kThenF)] = TestCommand.Save,
		};

		Assert.IsFalse(
			BindingClaimRules.HasPrefixRelationship(
				claims: new LayoutClaimIndex(bound, KeyLayout.UsQwerty),
				chord: s_kThenS,
				command: TestCommand.Save,
				context: null,
				layout: KeyLayout.UsQwerty
			)
		);

		Assert.IsFalse(
			BindingClaimRules.HasPrefixRelationship(
				claims: new LayoutClaimIndex(bound, KeyLayout.UsQwerty),
				chord: s_k,
				command: TestCommand.Save,
				context: null,
				layout: KeyLayout.UsQwerty
			)
		);
	}

	[TestMethod]
	public void HasPrefixRelationship_TheRelatedChordIsInAnotherContext_ReturnsFalse()
	{
		var bound = new Dictionary<ContextChord, string> { [new ContextChord(Texture, s_kThenS)] = TestCommand.Find };

		Assert.IsFalse(
			BindingClaimRules.HasPrefixRelationship(
				claims: new LayoutClaimIndex(bound, KeyLayout.UsQwerty),
				chord: s_k,
				command: TestCommand.Build,
				context: Geometry,
				layout: KeyLayout.UsQwerty
			)
		);
	}

	[TestMethod]
	public void HasPrefixRelationship_AnAlwaysActiveProposalWhosePrefixIsClaimedInAScopedContext_ReturnsTrue()
	{
		var bound = new Dictionary<ContextChord, string> { [new ContextChord(Geometry, s_k)] = TestCommand.Build };

		Assert.IsTrue(
			BindingClaimRules.HasPrefixRelationship(
				claims: new LayoutClaimIndex(bound, KeyLayout.UsQwerty),
				chord: s_kThenS,
				command: TestCommand.Save,
				context: null,
				layout: KeyLayout.UsQwerty
			)
		);
	}

	[TestMethod]
	public void TryGetOwner_AScopedLookupWithoutAScopedClaim_FallsBackToTheAlwaysActiveClaim()
	{
		var bound = new Dictionary<ContextChord, string> { [new ContextChord(null, s_e)] = TestCommand.Save };

		Assert.IsTrue(BindingClaimRules.TryGetOwner(commandsByChord: bound, chord: s_e, context: Geometry, out string? owner));
		Assert.AreEqual(TestCommand.Save, owner);
	}

	[TestMethod]
	public void TryGetOwner_AScopedClaimAndAnAlwaysActiveClaim_PrefersTheScopedClaim()
	{
		var bound = new Dictionary<ContextChord, string>
		{
			[new ContextChord(null, s_e)] = TestCommand.Save,
			[new ContextChord(Geometry, s_e)] = TestCommand.Build,
		};

		Assert.IsTrue(BindingClaimRules.TryGetOwner(commandsByChord: bound, chord: s_e, context: Geometry, out string? owner));
		Assert.AreEqual(TestCommand.Build, owner);
	}

	[TestMethod]
	public void TryGetOwner_NoActiveContext_ConsidersOnlyTheAlwaysActiveClaim()
	{
		var bound = new Dictionary<ContextChord, string> { [new ContextChord(Geometry, s_e)] = TestCommand.Build };
		Assert.IsFalse(BindingClaimRules.TryGetOwner(commandsByChord: bound, chord: s_e, context: null, owner: out _));
	}

	[TestMethod]
	public void TryGetCoActiveClaim_TwoScopedClaimsOfTheChord_ReturnsTheFirstAdded()
	{
		var claims = new ClaimSet();

		claims.Add(new ContextChord(Texture, s_e), TestCommand.Find);
		claims.Add(new ContextChord(Geometry, s_e), TestCommand.Build);

		Assert.IsTrue(
			BindingClaimRules.TryGetCoActiveClaim(
				claims,
				candidate: new ContextChord(null, s_e),
				conflictingClaim: out ContextChord claim,
				conflictingOwner: out string? owner
			)
		);

		Assert.AreEqual(new ContextChord(Texture, s_e), claim);
		Assert.AreEqual(TestCommand.Find, owner);
	}

	[TestMethod]
	public void TryGetCoActiveClaim_AScopedClaimOfAnotherChord_DoesNotConflictWithAnAlwaysActiveCandidate()
	{
		var claims = new ClaimSet();
		claims.Add(new ContextChord(Texture, s_e), TestCommand.Find);

		Assert.IsFalse(
			BindingClaimRules.TryGetCoActiveClaim(claims, candidate: new ContextChord(null, s_k), conflictingClaim: out _, conflictingOwner: out _)
		);
	}

	private static ClaimSet ClaimSetOf(ContextChord claim, string owner)
	{
		var claims = new ClaimSet();
		claims.Add(claim, owner);

		return claims;
	}

	private static KeyChord Chord(params KeyCode[] keys) => new([.. keys.Select(key => new KeyStroke(key, KeyModifiers.Control))]);
}
