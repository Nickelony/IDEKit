using System.Globalization;
using Nickelony.CodeKit.LanguageFeatures.Controllers.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Hierarchy;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Pins the numeric value of every member of the enums of the package, because a host can persist or log them.
/// </summary>
[TestClass]
public sealed class EnumValueStabilityTests
{
	[TestMethod]
	public void CodeActionExecutionOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(CodeActionExecutionOutcome.Unknown, 0),
			(CodeActionExecutionOutcome.Completed, 1),
			(CodeActionExecutionOutcome.Stale, 2),
			(CodeActionExecutionOutcome.NotResolved, 3),
			(CodeActionExecutionOutcome.AlreadyRunning, 4),
			(CodeActionExecutionOutcome.HookFailed, 5),
			(CodeActionExecutionOutcome.CommandFailed, 6),
			(CodeActionExecutionOutcome.Disposed, 7)
		);
	}

	[TestMethod]
	public void CompletionScopesValues_AreStable()
	{
		AssertPinnedValues(
			(CompletionScopes.None, 0),
			(CompletionScopes.Code, 1),
			(CompletionScopes.Comment, 2),
			(CompletionScopes.StringLiteral, 4)
		);
	}

	[TestMethod]
	public void HierarchyKindValues_AreStable()
	{
		AssertPinnedValues(
			(HierarchyKind.IncomingCalls, 1),
			(HierarchyKind.OutgoingCalls, 2),
			(HierarchyKind.Supertypes, 3),
			(HierarchyKind.Subtypes, 4)
		);
	}

	/// <summary>
	/// Pins every member of one enum exactly once: an added member, a renumbered member, a duplicated pin,
	/// or (for non-flags enums) a duplicated numeric value all fail the test.
	/// </summary>
	private static void AssertPinnedValues<TEnum>(params (TEnum Member, int Value)[] pinned)
		where TEnum : struct, Enum
	{
		TEnum[] members = Enum.GetValues<TEnum>();

		Assert.HasCount(members.Length, pinned, $"Every {typeof(TEnum).Name} member must be pinned exactly once.");

		var pinnedNames = new HashSet<string>(StringComparer.Ordinal);
		var pinnedValues = new HashSet<int>();

		foreach ((TEnum member, int value) in pinned)
		{
			string name = member.ToString();

			Assert.IsTrue(pinnedNames.Add(name), $"The {typeof(TEnum).Name} member {name} is pinned more than once.");
			Assert.AreEqual(value, Convert.ToInt32(member, CultureInfo.InvariantCulture), $"The value of {typeof(TEnum).Name}.{name} changed.");

			if (!typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false))
				Assert.IsTrue(pinnedValues.Add(value), $"The value {value} is used by more than one {typeof(TEnum).Name} member.");
		}

		foreach (TEnum member in members)
			Assert.Contains(member.ToString(), pinnedNames, $"The {typeof(TEnum).Name} member {member} is not pinned.");
	}
}
