using System.Collections.Immutable;
using System.Globalization;

namespace Nickelony.Toolkit.AsyncCoordination.Callbacks;

/// <summary>
/// The execution context that a component was made in, where it calls back into its host, so a callback never runs in the
/// flow of whoever happened to cause it.
/// </summary>
/// <remarks>
/// <para>
/// An event is raised on the thread and in the flow of the call that changed something. A handler then reads every
/// <see cref="AsyncLocal{T}"/> of that call, such as the name of a caller, and what the handler sets stays in the flow
/// after it returned. A dispatcher that carries the execution context takes both along to its thread. A component that
/// captures its context once and runs its callbacks there has neither fault.
/// </para>
/// <para>
/// The callback still runs on the calling thread, with the synchronization context and the cultures of that thread, and
/// with every <see cref="ReentryMark{TOperation}"/> of the caller, because the caller waits for it.
/// </para>
/// </remarks>
public sealed class CallbackContext
{
	private readonly ExecutionContext _context;

	private CallbackContext(ExecutionContext context) => _context = context;

	/// <summary>Captures the execution context of the caller, also while its flow is suppressed.</summary>
	/// <returns>The context, which can run any number of callbacks, on several threads at once.</returns>
	public static CallbackContext Capture()
	{
		if (ExecutionContext.Capture() is { } context)
			return new CallbackContext(context);

		ExecutionContext.RestoreFlow();

		try
		{
			return Capture();
		}
		finally
		{
			_ = ExecutionContext.SuppressFlow();
		}
	}

	/// <summary>Runs a callback in the context, on the calling thread.</summary>
	/// <param name="callback">The callback to run.</param>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// What the callback sets in an <see cref="AsyncLocal{T}"/> ends with it, and an exception of it reaches the caller.
	/// </remarks>
	public void Run(Action callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		CultureInfo culture = CultureInfo.CurrentCulture;
		CultureInfo uiCulture = CultureInfo.CurrentUICulture;
		ImmutableDictionary<object, object>? marks = ReentryMarks.Current;

		ExecutionContext.Run(
			_context,

			_ =>
			{
				ReentryMarks.Current = marks;
				KeepCultures(culture, uiCulture);
				callback();
			},

			state: null
		);
	}

	/// <summary>Runs a callback that produces a result in the context, on the calling thread.</summary>
	/// <typeparam name="TResult">The callback's result type.</typeparam>
	/// <param name="callback">The callback to run.</param>
	/// <returns>The callback's result.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="callback"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// What the callback sets in an <see cref="AsyncLocal{T}"/> ends with it, and an exception of it reaches the caller.
	/// </remarks>
	public TResult Run<TResult>(Func<TResult> callback)
	{
		ArgumentNullException.ThrowIfNull(callback);

		TResult result = default!;
		Run(() => { result = callback(); });

		return result;
	}

	// The execution context carries the cultures too, and the ones of a language that the user chose later are those of the thread.
	private static void KeepCultures(CultureInfo culture, CultureInfo uiCulture)
	{
		if (!ReferenceEquals(CultureInfo.CurrentCulture, culture))
			CultureInfo.CurrentCulture = culture;

		if (!ReferenceEquals(CultureInfo.CurrentUICulture, uiCulture))
			CultureInfo.CurrentUICulture = uiCulture;
	}
}
