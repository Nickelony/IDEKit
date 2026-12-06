namespace Nickelony.Toolkit.NativeIcons;

/// <summary>
/// An executable with a resource section that the writer cannot rewrite: it is signed, its resource directory is not
/// the whole section, or its layout leaves no place for the new resources.
/// </summary>
/// <remarks>
/// The exception is a <see cref="NotSupportedException"/> to a caller of the public writers, and the application
/// writer tells it from the missing resource section by its type.
/// </remarks>
internal sealed class UnrewritableExecutableException(string message) : NotSupportedException(message);
