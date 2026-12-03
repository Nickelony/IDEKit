using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

[TestClass]
public sealed class CompletionTriggerResolverTests
{
	private static readonly IReadOnlyList<string> s_dot = ["."];

	[TestMethod]
	[DataRow('a', CompletionScopeKinds.Code, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.Scheduled)]
	[DataRow('a', CompletionScopeKinds.Comment, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.None)]
	[DataRow('a', CompletionScopeKinds.StringLiteral, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.None)]
	[DataRow('a', CompletionScopeKinds.None, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.None)]
	[DataRow('a', CompletionScopeKinds.Comment, CompletionScopeKinds.Code | CompletionScopeKinds.Comment, true, (int)CompletionTriggerMode.Scheduled)]
	[DataRow(
		'a',
		CompletionScopeKinds.StringLiteral,
		CompletionScopeKinds.Code | CompletionScopeKinds.StringLiteral,
		false,
		(int)CompletionTriggerMode.Scheduled
	)]
	[DataRow('a', CompletionScopeKinds.Code, CompletionScopeKinds.None, true, (int)CompletionTriggerMode.None)]
	[DataRow('.', CompletionScopeKinds.Code, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.Immediate)]
	[DataRow('.', CompletionScopeKinds.Comment, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.Immediate)]
	[DataRow('.', CompletionScopeKinds.StringLiteral, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.Immediate)]
	[DataRow('.', CompletionScopeKinds.None, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.None)]
	[DataRow('a', CompletionScopeKinds.None, CompletionScopeKinds.None, true, (int)CompletionTriggerMode.None)]
	[DataRow('.', CompletionScopeKinds.Code, CompletionScopeKinds.Code, false, (int)CompletionTriggerMode.Immediate)]
	[DataRow('.', CompletionScopeKinds.Comment, CompletionScopeKinds.Code, false, (int)CompletionTriggerMode.None)]
	[DataRow('.', CompletionScopeKinds.StringLiteral, CompletionScopeKinds.Code, false, (int)CompletionTriggerMode.None)]
	[DataRow('.', CompletionScopeKinds.Comment, CompletionScopeKinds.Code | CompletionScopeKinds.Comment, false, (int)CompletionTriggerMode.Immediate)]
	[DataRow('.', CompletionScopeKinds.Code, CompletionScopeKinds.None, false, (int)CompletionTriggerMode.None)]
	[DataRow('.', CompletionScopeKinds.Code, CompletionScopeKinds.None, true, (int)CompletionTriggerMode.Immediate)]
	[DataRow(' ', CompletionScopeKinds.Code, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.None)]
	[DataRow('7', CompletionScopeKinds.Code, CompletionScopeKinds.Code, true, (int)CompletionTriggerMode.None)]
	public void Resolve_ByScopeAndPolicy(
		char typed,
		CompletionScopeKinds scope,
		CompletionScopeKinds wordScopes,
		bool allowTriggerCharactersInEveryScope,
		int expected
	)
	{
		CompletionTriggerPolicy policy = CompletionTriggerPolicy.Default with
		{
			WordScopes = wordScopes,
			AllowTriggerCharactersInEveryScope = allowTriggerCharactersInEveryScope,
		};

		Assert.AreEqual((CompletionTriggerMode)expected, CompletionTriggerResolver.Resolve(typed, scope, triggerCharacters: s_dot, policy));
	}

	[TestMethod]
	[DataRow('a', CompletionScopeKinds.Code)]
	[DataRow('.', CompletionScopeKinds.Code)]
	[DataRow('.', CompletionScopeKinds.Comment)]
	public void Resolve_UnderTheManualPolicy_OpensNothing(char typed, CompletionScopeKinds scope)
	{
		Assert.AreEqual(
			CompletionTriggerMode.None,
			CompletionTriggerResolver.Resolve(typed, scope, triggerCharacters: s_dot, policy: CompletionTriggerPolicy.Manual)
		);
	}

	[TestMethod]
	public void Resolve_AHostIsWordStart_DecidesWhichCharactersSchedule()
	{
		Assert.AreEqual(
			CompletionTriggerMode.Scheduled,

			CompletionTriggerResolver.Resolve(
				typed: '7',
				scope: CompletionScopeKinds.Code,
				triggerCharacters: s_dot,

				policy: CompletionTriggerPolicy.Default with
				{
					IsWordStart = char.IsDigit,
				}
			)
		);
	}

	[TestMethod]
	public void Resolve_ATriggerCharacterThatStartsAWord_RequestsAtOnce()
	{
		Assert.AreEqual(
			CompletionTriggerMode.Immediate,

			CompletionTriggerResolver.Resolve(
				typed: 'a',
				scope: CompletionScopeKinds.Code,
				triggerCharacters: ["a"],
				policy: CompletionTriggerPolicy.Default
			)
		);
	}

	[TestMethod]
	public void Resolve_AnEntryOfTwoCharacters_NeverMatches()
	{
		Assert.AreEqual(
			CompletionTriggerMode.None,

			CompletionTriggerResolver.Resolve(
				typed: '-',
				scope: CompletionScopeKinds.Code,
				triggerCharacters: ["->"],
				policy: CompletionTriggerPolicy.Default
			)
		);
	}

	[TestMethod]
	public void Resolve_APolicyThatRejectsTheSpaceAndTheParenthesis_RequestsForTheDotOnly()
	{
		IReadOnlyList<string> announced = [" ", "(", "."];
		CompletionTriggerPolicy policy = CompletionTriggerPolicy.Default with { AcceptsTriggerCharacter = character => character == '.' };

		Assert.AreEqual(
			CompletionTriggerMode.Immediate,
			CompletionTriggerResolver.Resolve(typed: '.', scope: CompletionScopeKinds.Code, triggerCharacters: announced, policy)
		);

		Assert.AreEqual(
			CompletionTriggerMode.None,
			CompletionTriggerResolver.Resolve(typed: ' ', scope: CompletionScopeKinds.Code, triggerCharacters: announced, policy)
		);

		Assert.AreEqual(
			CompletionTriggerMode.None,
			CompletionTriggerResolver.Resolve(typed: '(', scope: CompletionScopeKinds.Code, triggerCharacters: announced, policy)
		);
	}

	[TestMethod]
	public void Resolve_TheDefaultPolicy_RequestsForEveryAnnouncedCharacter()
	{
		IReadOnlyList<string> announced = [" ", "(", "."];

		foreach (char typed in " (.")
		{
			Assert.AreEqual(
				CompletionTriggerMode.Immediate,

				CompletionTriggerResolver.Resolve(
					typed,
					scope: CompletionScopeKinds.Code,
					triggerCharacters: announced,
					policy: CompletionTriggerPolicy.Default
				)
			);
		}
	}

	[TestMethod]
	public void Resolve_ARejectedTriggerCharacterThatStartsAWord_StillSchedulesARequest()
	{
		IReadOnlyList<string> announced = ["_"];
		CompletionTriggerPolicy policy = CompletionTriggerPolicy.Default with { AcceptsTriggerCharacter = static _ => false };

		Assert.AreEqual(
			CompletionTriggerMode.Scheduled,
			CompletionTriggerResolver.Resolve(typed: '_', scope: CompletionScopeKinds.Code, triggerCharacters: announced, policy)
		);
	}
}
