using Lua;

namespace Nickelony.Toolkit.Commands.Mcp.Lua;

/// <summary>
/// Replaces the library functions that build a string of any size with ones that refuse a string above the bound.
/// </summary>
/// <remarks>
/// <para>
/// <c>string.rep</c> and <c>table.concat</c> allocate their whole result in one call, which the interpreter
/// can neither interrupt nor measure before it happens. Each replacement works out the length of the result
/// from its arguments, raises a Lua error that the script can catch when the result would exceed the bound,
/// and otherwise calls the function it replaces. The concatenation operator is not a library function,
/// so <see cref="LuaMemoryWatcher"/> bounds it.
/// </para>
/// <para>
/// The replacement reads a number argument as the function does, through <c>tonumber</c>, so a count written
/// as the text <c>"1e9"</c> does not slip past the bound.
/// </para>
/// </remarks>
internal static class LuaLimitsInstaller
{
	private const int MaxNumberTextCharacters = 32;

	private const int ItemsBetweenCancellationChecks = 4096;

	/// <summary>The characters a string built by a library function may hold, for a bound on the heap.</summary>
	/// <param name="maxMemoryBytes">The bound on the growth of the heap.</param>
	/// <returns>A sixteenth of the bound, in characters of two bytes.</returns>
	internal static int MaxStringCharacters(long maxMemoryBytes) => (int)Math.Min(int.MaxValue / 2, maxMemoryBytes / 16 / sizeof(char));

	/// <summary>
	/// Replaces <c>string.rep</c> and <c>table.concat</c> of a state whose string and table libraries are open.
	/// </summary>
	/// <param name="state">The state to change.</param>
	/// <param name="maxMemoryBytes">The bound on the growth of the heap, of which a sixteenth bounds a string.</param>
	internal static void Install(LuaState state, long maxMemoryBytes)
	{
		int maxCharacters = MaxStringCharacters(maxMemoryBytes);

		LuaFunction toNumber = state.Environment[new LuaValue("tonumber")].Read<LuaFunction>();

		LuaTable strings = state.Environment[new LuaValue("string")].Read<LuaTable>();
		LuaTable tables = state.Environment[new LuaValue("table")].Read<LuaTable>();

		LuaFunction rep = strings[new LuaValue("rep")].Read<LuaFunction>();
		LuaFunction concat = tables[new LuaValue("concat")].Read<LuaFunction>();

		strings[new LuaValue("rep")] = new LuaValue(
			new LuaFunction("rep", (context, token) => RepAsync(context, rep, toNumber, maxCharacters, cancellationToken: token))
		);

		tables[new LuaValue("concat")] = new LuaValue(
			new LuaFunction("concat", (context, token) => ConcatAsync(context, concat, toNumber, maxCharacters, cancellationToken: token))
		);
	}

	private static async ValueTask<int> RepAsync(
		LuaFunctionExecutionContext context,
		LuaFunction rep,
		LuaFunction toNumber,
		int maxCharacters,
		CancellationToken cancellationToken
	)
	{
		LuaState state = context.State;
		LuaValue[] arguments = context.Arguments.ToArray();

		if (
			arguments.Length >= 2
			&& TextLength(arguments[0]) is { } length
			&& await ToNumberAsync(state, toNumber, value: arguments[1], cancellationToken).ConfigureAwait(false) is { } count
		)
		{
			// A count below one gives the empty string, as the reference implementation does.
			if (count < 1)
				return context.Return(new LuaValue(string.Empty));

			double copies = Math.Floor(count);
			double separatorLength = arguments.Length >= 3 && arguments[2].Type != LuaValueType.Nil ? TextLength(arguments[2]) ?? 0 : 0;

			// Nothing repeated is nothing, whatever the count, and the library function would still loop that many times.
			if (length == 0 && separatorLength == 0)
				return context.Return(new LuaValue(string.Empty));

			if ((copies * length) + ((copies - 1) * separatorLength) > maxCharacters)
				throw Raise(state, $"The string that string.rep would build is longer than {maxCharacters} characters.");
		}

		return context.Return(await state.CallAsync(new LuaValue(rep), arguments, cancellationToken).ConfigureAwait(false));
	}

	private static async ValueTask<int> ConcatAsync(
		LuaFunctionExecutionContext context,
		LuaFunction concat,
		LuaFunction toNumber,
		int maxCharacters,
		CancellationToken cancellationToken
	)
	{
		LuaState state = context.State;
		LuaValue[] arguments = context.Arguments.ToArray();

		if (arguments.Length >= 1 && arguments[0].Type == LuaValueType.Table)
		{
			LuaTable list = arguments[0].Read<LuaTable>();

			long separatorLength = arguments.Length >= 2 && arguments[1].Type != LuaValueType.Nil ? TextLength(arguments[1]) ?? 0 : 0;

			double? first = 1;

			if (arguments.Length >= 3 && arguments[2].Type != LuaValueType.Nil)
				first = await ToNumberAsync(state, toNumber, value: arguments[2], cancellationToken).ConfigureAwait(false);

			double? last;

			if (arguments.Length >= 4 && arguments[3].Type != LuaValueType.Nil)
			{
				last = await ToNumberAsync(state, toNumber, value: arguments[3], cancellationToken).ConfigureAwait(false);
			}
			else
			{
				LuaValue size = await state.LenAsync(arguments[0], cancellationToken).ConfigureAwait(false);
				last = size.Type == LuaValueType.Number ? size.Read<double>() : null;
			}

			// A bound that is no whole number is the function's own error to raise.
			if (first is { } start && last is { } end && start == Math.Floor(start) && end == Math.Floor(end))
				CheckConcat(state, list, first: start, last: end, separatorLength, maxCharacters, cancellationToken);
		}

		return context.Return(await state.CallAsync(new LuaValue(concat), arguments, cancellationToken).ConfigureAwait(false));
	}

	// Stops at the first item that is no string and no number, because the function raises its own error there.
	private static void CheckConcat(
		LuaState state,
		LuaTable list,
		double first,
		double last,
		long separatorLength,
		int maxCharacters,
		CancellationToken cancellationToken
	)
	{
		double total = 0;
		long visited = 0;

		for (double index = first; index <= last; index++)
		{
			if (!list.TryGetValue(new LuaValue(index), out LuaValue item) || TextLength(item) is not { } length)
				return;

			total += length + (index > first ? separatorLength : 0);

			if (total > maxCharacters)
				throw Raise(state, $"The string that table.concat would build is longer than {maxCharacters} characters.");

			if (++visited % ItemsBetweenCancellationChecks == 0)
				cancellationToken.ThrowIfCancellationRequested();
		}
	}

	// The length of a value as the string functions read it, or null for a value they reject.
	private static long? TextLength(LuaValue value)
	{
		return value.Type switch
		{
			LuaValueType.String => value.Read<string>().Length,
			LuaValueType.Number => MaxNumberTextCharacters,
			_ => null,
		};
	}

	private static async ValueTask<double?> ToNumberAsync(LuaState state, LuaFunction toNumber, LuaValue value, CancellationToken cancellationToken)
	{
		if (value.Type == LuaValueType.Number)
			return value.Read<double>();

		if (value.Type != LuaValueType.String)
			return null;

		LuaValue[] converted = await state.CallAsync(new LuaValue(toNumber), [value], cancellationToken).ConfigureAwait(false);

		return converted.Length > 0 && converted[0].Type == LuaValueType.Number ? converted[0].Read<double>() : null;
	}

	private static LuaRuntimeException Raise(LuaState state, string message) => new(state, new LuaValue(message), 0);
}
