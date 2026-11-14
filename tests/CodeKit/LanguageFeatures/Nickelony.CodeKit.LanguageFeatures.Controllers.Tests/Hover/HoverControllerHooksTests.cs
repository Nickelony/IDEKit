using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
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
		static int Original() => 1;
		Func<int> replacement = static () => 2;

		var hooks = new HoverControllerHooks { ShowHover = static (_, _, _) => { }, ContextVersionProvider = Original };

		// Every other init property of the group is set through reflection, so a hook added later is set here too and must come back from the copy.
		PropertyInfo[] hookProperties = GetInitProperties();

		Assert.IsNotEmpty(hookProperties);

		foreach (PropertyInfo property in hookProperties)
		{
			if (property.Name is nameof(HoverControllerHooks.ShowHover) or nameof(HoverControllerHooks.ContextVersionProvider))
				continue;

			property.SetValue(hooks, CreateValue(property));
		}

		HoverControllerHooks copy = hooks.WithContextVersionProvider(replacement);

		foreach (PropertyInfo property in hookProperties)
		{
			object? expected = property.Name == nameof(HoverControllerHooks.ContextVersionProvider) ? replacement : property.GetValue(hooks);

			Assert.IsNotNull(expected, $"The test set no value for {property.Name}.");
			Assert.AreSame(expected, property.GetValue(copy), $"The copy does not carry over {property.Name}.");
		}

		// The source group is not touched.
		Assert.AreSame(Original, hooks.ContextVersionProvider);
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

	private static PropertyInfo[] GetInitProperties()
	{
		return
		[
			.. typeof(HoverControllerHooks)
				.GetProperties(BindingFlags.Public | BindingFlags.Instance)
				.Where(static property => property.SetMethod?.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) == true),
		];
	}

	// A hook is a delegate; a hook of another type needs a value here, and the test fails until it has one.
	private static object CreateValue(PropertyInfo property)
	{
		MethodInfo invoke =
			property.PropertyType.GetMethod("Invoke")
			?? throw new NotSupportedException($"The hook {property.Name} is no delegate; give the test a value for its type.");

		ParameterExpression[] parameters = [.. invoke.GetParameters().Select(static parameter => Expression.Parameter(parameter.ParameterType))];

		return Expression.Lambda(property.PropertyType, Expression.Default(invoke.ReturnType), parameters).Compile();
	}
}
