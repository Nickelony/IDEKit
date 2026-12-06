using System.Diagnostics.CodeAnalysis;
#if AVALONIA
namespace Nickelony.Toolkit.Dialogs.Avalonia;

#else
namespace Nickelony.Toolkit.Dialogs.Wpf;

#endif // AVALONIA

/// <summary>
/// Finds the view of a dialog view model: the factory that a host registered for its type, and else the data template of the
/// application.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A registration maps the type of a view model to a factory of its view, so the view is created for each dialog.
/// The lookup takes the registration of the exact type, then of the nearest base type, then of an interface the type implements.
/// </description>
/// </item>
/// <item>
/// <description>
/// A view model with no registration is shown through the data template that the application defines for its type, and
/// a type that has neither fails with <see cref="InvalidOperationException"/>, so a missing view is found when the dialog
/// opens.
/// </description>
/// </item>
/// <item>
/// <description>
/// A view is the content of the dialog frame, which adds the accept and cancel buttons. A view that has buttons of its own
/// registers with <c>framed</c> cleared, and the dialog shows it as it is. A view is content, never a window or a top level,
/// because the dialog supplies the window or the overlay, so a factory that returns one fails with
/// <see cref="InvalidOperationException"/>.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DialogViewLocator
{
	private const string OverloadJustification =
		"The two overloads differ by generic arity, so a call binds by its type arguments and never to the wrong one.";

	private readonly Dictionary<Type, ViewEntry> _registrations = [];

	/// <summary>Registers the factory of the view of a view model type, and replaces an earlier one.</summary>
	/// <typeparam name="TViewModel">The type of the view model, or a base type or interface that several view models share.</typeparam>
	/// <param name="factory">Creates the view, which a dialog sets the view model on as its data context.</param>
	/// <param name="framed">
	/// Whether the dialog frame wraps the view and supplies the accept and cancel buttons; <see langword="true"/> by default.
	/// </param>
	/// <returns>This locator, so registrations chain.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="factory"/> is <see langword="null"/>.</exception>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public DialogViewLocator Register<TViewModel>(Func<object> factory, bool framed = true)
		where TViewModel : class
	{
		ArgumentNullException.ThrowIfNull(factory);

		_registrations[typeof(TViewModel)] = new ViewEntry(factory, framed);

		return this;
	}

	/// <summary>Registers a view type that has a public constructor with no parameters.</summary>
	/// <typeparam name="TViewModel">The type of the view model.</typeparam>
	/// <typeparam name="TView">The type of the view.</typeparam>
	/// <param name="framed">
	/// Whether the dialog frame wraps the view and supplies the accept and cancel buttons; <see langword="true"/> by default.
	/// </param>
	/// <returns>This locator, so registrations chain.</returns>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public DialogViewLocator Register<TViewModel, TView>(bool framed = true)
		where TViewModel : class
		where TView : class, new() => Register<TViewModel>(() => new TView(), framed);

	/// <summary>Whether the locator can find a view for a view model type.</summary>
	/// <param name="viewModelType">The type of the view model.</param>
	/// <returns>
	/// <see langword="true"/> when a registration matches the type, or the application defines a data template for it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="viewModelType"/> is <see langword="null"/>.</exception>
	public bool CanLocate(Type viewModelType)
	{
		ArgumentNullException.ThrowIfNull(viewModelType);

		return FindViewEntry(viewModelType) is not null || DialogSeam.HasDataTemplate(viewModelType);
	}

	/// <summary>Creates the view of a view model.</summary>
	/// <param name="viewModel">The view model of the dialog.</param>
	/// <returns>
	/// The view that the registered factory created, or <paramref name="viewModel"/> itself when the data template of the
	/// application gives it its look.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="viewModel"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// No view is registered for the type and the application has no data template for it, or the registered factory returned
	/// <see langword="null"/> or a window.
	/// </exception>
	public object Locate(object viewModel)
	{
		ArgumentNullException.ThrowIfNull(viewModel);

		return LocateCore(viewModel).View;
	}

	/// <summary>Whether the dialog frame wraps the view of a view model.</summary>
	/// <param name="viewModelType">The type of the view model.</param>
	/// <returns>
	/// <see langword="false"/> when the registration of the type cleared <c>framed</c>, and <see langword="true"/> otherwise.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="viewModelType"/> is <see langword="null"/>.</exception>
	public bool IsFramed(Type viewModelType)
	{
		ArgumentNullException.ThrowIfNull(viewModelType);

		return FindViewEntry(viewModelType)?.Framed ?? true;
	}

	internal (object View, bool IsFramed) LocateCore(object viewModel)
	{
		Type type = viewModel.GetType();

		if (FindViewEntry(type) is { } registration)
		{
			object view = registration.Factory() ?? throw new InvalidOperationException($"The view factory registered for {type.FullName} returned null.");

			if (DialogSeam.IsWindow(view))
			{
				throw new InvalidOperationException(
					$"The view factory registered for {type.FullName} returned {view.GetType().FullName}, which is a window. The view of a dialog is its content, such as a UserControl, because the dialog shows it in a window or an overlay of its own."
				);
			}

			return (view, registration.Framed);
		}

		if (DialogSeam.HasDataTemplate(type))
			return (viewModel, true);

		throw new InvalidOperationException(
			$"No dialog view is registered for {type.FullName}, and the application has no data template for it."
		);
	}

	private ViewEntry? FindViewEntry(Type viewModelType)
	{
		for (Type? type = viewModelType; type is not null; type = type.BaseType)
		{
			if (_registrations.TryGetValue(type, out ViewEntry? found))
				return found;
		}

		foreach (Type contract in viewModelType.GetInterfaces())
		{
			if (_registrations.TryGetValue(contract, out ViewEntry? found))
				return found;
		}

		return null;
	}

	private sealed record ViewEntry(Func<object> Factory, bool Framed);
}
