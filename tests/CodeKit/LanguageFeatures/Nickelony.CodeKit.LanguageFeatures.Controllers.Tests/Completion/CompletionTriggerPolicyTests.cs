using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class CompletionTriggerPolicyTests
{
	[TestMethod]
	public void Default_SchedulesWordsInCodeAndAdmitsTriggerCharactersEverywhere()
	{
		CompletionTriggerPolicy policy = CompletionTriggerPolicy.Default;

		Assert.AreEqual(CompletionScopeKinds.Code, policy.WordScopes);
		Assert.IsTrue(policy.AllowTriggerCharactersInEveryScope);
	}

	[TestMethod]
	public void Manual_HasNoWordScopesAndNoTriggerCharacters()
	{
		CompletionTriggerPolicy policy = CompletionTriggerPolicy.Manual;

		Assert.AreEqual(CompletionScopeKinds.None, policy.WordScopes);
		Assert.IsFalse(policy.AllowTriggerCharactersInEveryScope);
	}

	[TestMethod]
	[DataRow('a', true)]
	[DataRow('Z', true)]
	[DataRow('_', true)]
	[DataRow('7', false)]
	[DataRow('.', false)]
	[DataRow(' ', false)]
	public void Default_IsWordStart_IsALetterOrAnUnderscore(char character, bool startsAWord) =>
		Assert.AreEqual(startsAWord, CompletionTriggerPolicy.Default.IsWordStart(character));

	[TestMethod]
	public void WordScopes_WithAnUndefinedFlag_Throws()
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			CompletionTriggerPolicy.Default with
			{
				WordScopes = (CompletionScopeKinds)8,
			}
		);

		Assert.AreEqual("WordScopes", exception.ParamName);
	}

	[TestMethod]
	public void WordScopes_EveryDefinedCombination_IsAccepted()
	{
		CompletionScopeKinds all = CompletionScopeKinds.Code | CompletionScopeKinds.Comment | CompletionScopeKinds.StringLiteral;

		Assert.AreEqual(all, (CompletionTriggerPolicy.Default with { WordScopes = all }).WordScopes);
		Assert.AreEqual(CompletionScopeKinds.None, (CompletionTriggerPolicy.Default with { WordScopes = CompletionScopeKinds.None }).WordScopes);
	}

	[TestMethod]
	public void IsWordStart_Null_Throws()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			CompletionTriggerPolicy.Default with
			{
				IsWordStart = null!,
			}
		);

		Assert.AreEqual("IsWordStart", exception.ParamName);
	}

	[TestMethod]
	public void IsWordStart_AHostPredicate_ReplacesTheDefault()
	{
		Func<char, bool> digits = char.IsDigit;

		CompletionTriggerPolicy policy = CompletionTriggerPolicy.Default with { IsWordStart = digits };

		Assert.AreSame(digits, policy.IsWordStart);
		Assert.IsTrue(policy.IsWordStart('7'));
	}

	[TestMethod]
	public void AcceptsTriggerCharacter_Default_AcceptsEveryCharacter()
	{
		Assert.IsTrue(CompletionTriggerPolicy.Default.AcceptsTriggerCharacter('.'));
		Assert.IsTrue(CompletionTriggerPolicy.Default.AcceptsTriggerCharacter(' '));
	}

	[TestMethod]
	public void AcceptsTriggerCharacter_Null_Throws()
	{
		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() =>
			CompletionTriggerPolicy.Default with
			{
				AcceptsTriggerCharacter = null!,
			}
		);

		Assert.AreEqual("AcceptsTriggerCharacter", exception.ParamName);
	}
}
