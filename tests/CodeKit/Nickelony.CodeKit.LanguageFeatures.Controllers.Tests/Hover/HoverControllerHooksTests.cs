using Nickelony.CodeKit.LanguageFeatures.Controllers.Hover;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Hover;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>Verifies the copy that a hook group makes with another context version provider.</summary>
[TestClass]
public sealed class HoverControllerHooksTests
{
	[TestMethod]
	public void WithContextVersionProvider_ReplacesTheProviderAndKeepsEveryOtherHook()
	{
		Func<int, HoverDecision> buildDecision = static offset => HoverDecision.ForOffset(offset);
		Func<int, HoverRequest?> buildRequest = static offset => new HoverRequest("document.lua", "text", offset);
		Func<int, int?> resolveRequestOffset = static offset => offset;
		Action<HoverInformation?, Diagnostic?, int?> showHover = static (_, _, _) => { };

		Func<int> original = static () => 1;
		Func<int> replacement = static () => 2;

		var hooks = new HoverControllerHooks
		{
			BuildDecision = buildDecision,
			BuildRequest = buildRequest,
			ResolveRequestOffset = resolveRequestOffset,
			ShowHover = showHover,
			ContextVersionProvider = original,
		};

		HoverControllerHooks copy = hooks.WithContextVersionProvider(replacement);

		Assert.AreSame(buildDecision, copy.BuildDecision);
		Assert.AreSame(buildRequest, copy.BuildRequest);
		Assert.AreSame(resolveRequestOffset, copy.ResolveRequestOffset);
		Assert.AreSame(showHover, copy.ShowHover);
		Assert.AreSame(replacement, copy.ContextVersionProvider);

		// The source group is not touched.
		Assert.AreSame(original, hooks.ContextVersionProvider);
	}

	[TestMethod]
	public void WithContextVersionProvider_UnsetOptionalHooks_StayUnset()
	{
		var hooks = new HoverControllerHooks { ShowHover = static (_, _, _) => { } };

		HoverControllerHooks copy = hooks.WithContextVersionProvider(static () => 3);

		Assert.IsNull(copy.BuildDecision);
		Assert.IsNull(copy.BuildRequest);
		Assert.IsNull(copy.ResolveRequestOffset);
		Assert.IsNotNull(copy.ContextVersionProvider);
	}

	[TestMethod]
	public void WithContextVersionProvider_NullProvider_ThrowsArgumentNullException()
	{
		var hooks = new HoverControllerHooks { ShowHover = static (_, _, _) => { } };
		Assert.ThrowsExactly<ArgumentNullException>(() => hooks.WithContextVersionProvider(null!));
	}
}
