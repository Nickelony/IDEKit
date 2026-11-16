namespace Nickelony.Toolkit.Commands;

/// <summary>One progress report of a running command: how far it is and what it is doing.</summary>
/// <param name="Fraction">
/// The fraction done, from 0 to 1, or <see langword="null"/> while the amount of work is unknown.
/// </param>
/// <param name="Message">The status line, or <see langword="null"/> to keep the previous one.</param>
public sealed record CommandProgress(double? Fraction, string? Message = null);
