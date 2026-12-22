using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Imaging;

/// <summary>How a decode of an image file ended.</summary>
/// <remarks>
/// A host that switches over the outcome keeps a default branch, because a later release may add a member for another
/// way that a legal file gives no image. A damaged file has no outcome: it throws <see cref="InvalidDataException"/>,
/// except a file that is cut short after the data that comes before its pixels, which is
/// <see cref="Incomplete"/>.
/// </remarks>
public enum ImageDecodeOutcome
{
	/// <summary>No decode returns this value, so a result that was never filled in reads as no success.</summary>
	Unknown = 0,

	/// <summary>The file gave an image.</summary>
	Succeeded = 1,

	/// <summary>The data is not a file of this format.</summary>
	Unrecognized = 2,

	/// <summary>The file is of this format, in a form that the decoder does not read, such as a compression it lacks.</summary>
	Unsupported = 3,

	/// <summary>The image has a side longer than <see cref="RasterImage.MaxSize"/> or more pixels than the decode allows.</summary>
	TooLarge = 4,

	/// <summary>The file is a layered document that holds no flattened image, which the program that wrote it can add.</summary>
	NoFlattenedImage = 5,

	/// <summary>
	/// The file is cut short after its header and the data before its pixels, and the image holds the pixels that it had,
	/// with the rest black.
	/// </summary>
	Incomplete = 6,
}

/// <summary>The image that a decode gave, or the outcome that says why it gave none or only part of one.</summary>
/// <remarks>
/// The members that an outcome without an image leaves empty are <see langword="null"/> or zero. <see cref="Width"/> and
/// <see cref="Height"/> come from the header of the file whenever the decoder read it, so a host can tell the user how
/// large an image was that the decode refused.
/// </remarks>
public sealed record ImageDecodeResult
{
	private ImageDecodeResult(ImageDecodeOutcome outcome, RasterImage? image, int width, int height, string? message)
	{
		Outcome = outcome;
		Image = image;
		Width = width;
		Height = height;
		Message = message;
	}

	/// <summary>How the decode ended.</summary>
	public ImageDecodeOutcome Outcome { get; }

	/// <summary>
	/// The image; <see langword="null"/> unless the outcome is <see cref="ImageDecodeOutcome.Succeeded"/> or
	/// <see cref="ImageDecodeOutcome.Incomplete"/>.
	/// </summary>
	public RasterImage? Image { get; }

	/// <summary>The width in pixels that the header states, or 0 where the decoder read no header.</summary>
	public int Width { get; }

	/// <summary>The height in pixels that the header states, or 0 where the decoder read no header.</summary>
	public int Height { get; }

	/// <summary>
	/// A sentence in English for a log that says what the decoder found, or where an incomplete file is cut;
	/// <see langword="null"/> on success.
	/// </summary>
	public string? Message { get; }

	/// <summary>Whether the decode gave the whole image of a file that is not cut short.</summary>
	[MemberNotNullWhen(true, nameof(Image))]
	public bool Succeeded => Outcome == ImageDecodeOutcome.Succeeded;

	/// <summary>Whether the decode gave an image, whole or <see cref="ImageDecodeOutcome.Incomplete"/>.</summary>
	[MemberNotNullWhen(true, nameof(Image))]
	public bool HasImage => Image is not null;

	/// <summary>Creates the result of a decode that gave an image.</summary>
	/// <param name="image">The image.</param>
	/// <returns>A result whose <see cref="Width"/> and <see cref="Height"/> are the size of the image.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
	public static ImageDecodeResult FromImage(RasterImage image)
	{
		ArgumentNullException.ThrowIfNull(image);
		return new ImageDecodeResult(ImageDecodeOutcome.Succeeded, image, image.Width, image.Height, message: null);
	}

	/// <summary>Creates the result of a decode that kept the pixels of a file that is cut short.</summary>
	/// <param name="image">The image, whose pixels past the end of the data are black.</param>
	/// <param name="message">
	/// A sentence in English for a log that says where the file is cut, which <see cref="ImageDecoderOperations.Decode"/>
	/// throws as the message of its <see cref="InvalidDataException"/>.
	/// </param>
	/// <returns>A result whose outcome is <see cref="ImageDecodeOutcome.Incomplete"/>, with the size of the image.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="image"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
	public static ImageDecodeResult FromIncompleteImage(RasterImage image, string message)
	{
		ArgumentNullException.ThrowIfNull(image);
		ArgumentNullException.ThrowIfNull(message);

		return new ImageDecodeResult(ImageDecodeOutcome.Incomplete, image, image.Width, image.Height, message);
	}

	/// <summary>Creates the result of a decode that gave no image.</summary>
	/// <param name="outcome">Why it gave none.</param>
	/// <param name="message">A sentence in English for a log.</param>
	/// <param name="width">The width in pixels that the header states, or 0 where the decoder read no header.</param>
	/// <param name="height">The height in pixels that the header states, or 0 where the decoder read no header.</param>
	/// <returns>The result.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="outcome"/> is <see cref="ImageDecodeOutcome.Succeeded"/>, <see cref="ImageDecodeOutcome.Incomplete"/> or
	/// <see cref="ImageDecodeOutcome.Unknown"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is negative.</exception>
	public static ImageDecodeResult Declined(ImageDecodeOutcome outcome, string? message = null, int width = 0, int height = 0)
	{
		if (outcome is ImageDecodeOutcome.Succeeded or ImageDecodeOutcome.Incomplete or ImageDecodeOutcome.Unknown)
			throw new ArgumentException($"A decode that gave no image cannot end as {outcome}.", nameof(outcome));

		ArgumentOutOfRangeException.ThrowIfNegative(width);
		ArgumentOutOfRangeException.ThrowIfNegative(height);

		return new ImageDecodeResult(outcome, image: null, width, height, message);
	}
}
