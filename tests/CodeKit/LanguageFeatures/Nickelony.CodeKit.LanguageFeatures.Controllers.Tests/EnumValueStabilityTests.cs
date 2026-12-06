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
	public void CodeActionRunOutcomeValues_AreStable()
	{
		AssertPinnedValues(
			(CodeActionRunOutcome.Unknown, 0),
			(CodeActionRunOutcome.Completed, 1),
			(CodeActionRunOutcome.Stale, 2),
			(CodeActionRunOutcome.NotResolved, 3),
			(CodeActionRunOutcome.AlreadyRunning, 4),
			(CodeActionRunOutcome.HookFailed, 5),
			(CodeActionRunOutcome.CommandFailed, 6),
			(CodeActionRunOutcome.Canceled, 7),
			(CodeActionRunOutcome.EditRefused, 8)
		);
	}

	[TestMethod]
	public void CompletionScopeKindsValues_AreStable()
	{
		AssertPinnedValues(
			(CompletionScopeKinds.None, 0),
			(CompletionScopeKinds.Code, 1),
			(CompletionScopeKinds.Comment, 2),
			(CompletionScopeKinds.StringLiteral, 4)
		);
	}

	[TestMethod]
	public void HierarchyDirectionValues_AreStable()
	{
		AssertPinnedValues(
			(HierarchyDirection.IncomingCalls, 1),
			(HierarchyDirection.OutgoingCalls, 2),
			(HierarchyDirection.Supertypes, 3),
			(HierarchyDirection.Subtypes, 4)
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
