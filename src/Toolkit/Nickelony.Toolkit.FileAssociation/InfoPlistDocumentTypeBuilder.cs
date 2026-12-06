using System.Xml.Linq;

namespace Nickelony.Toolkit.FileAssociation;

/// <summary>
/// Renders the entries of an <c>Info.plist</c> that declare the file types of a macOS application bundle.
/// </summary>
/// <remarks>
/// The bundle declares an association at build time, so a host renders the entries once and pastes them into the plist
/// of its bundle, or its build writes them there. The description and the extension of each request become a document
/// type and an exported type; the executable and the identifier of the request play no part, because the bundle
/// itself is the application.
/// </remarks>
public static class InfoPlistDocumentTypeBuilder
{
	/// <summary>Renders <c>CFBundleDocumentTypes</c> and <c>UTExportedTypeDeclarations</c> for the requests.</summary>
	/// <param name="typeIdentifierPrefix">
	/// The reverse-DNS prefix of the type identifiers, such as <c>com.example.editor</c>; each type appends
	/// its extension.
	/// </param>
	/// <param name="requests">The associations to declare.</param>
	/// <returns>The plist elements as text, to place inside the top-level <c>dict</c> of the plist.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="typeIdentifierPrefix"/> or <paramref name="requests"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The arguments are one of the following:
	/// <list type="bullet">
	/// <item><description><paramref name="typeIdentifierPrefix"/> is blank.</description></item>
	/// <item>
	/// <description>
	/// <paramref name="typeIdentifierPrefix"/> holds a character other than a letter, a digit, <c>.</c> or <c>-</c>.
	/// </description>
	/// </item>
	/// <item>
	/// <description><paramref name="requests"/> is empty or holds a <see langword="null"/> request.</description>
	/// </item>
	/// </list>
	/// </exception>
	public static string Build(string typeIdentifierPrefix, IEnumerable<FileAssociationRequest> requests)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(typeIdentifierPrefix);
		ArgumentNullException.ThrowIfNull(requests);

		if (typeIdentifierPrefix.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '.' or '-')))
			throw new ArgumentException("The prefix holds a character that a type identifier does not allow.", nameof(typeIdentifierPrefix));

		FileAssociationRequest[] list = [.. requests];

		if (list.Length == 0 || list.Any(request => request is null))
			throw new ArgumentException("Declare at least one association, and no null one.", nameof(requests));

		var documentTypes = new XElement("array");
		var exportedTypes = new XElement("array");

		foreach (FileAssociationRequest request in list)
		{
			string extension = request.Extension[1..];
			string identifier = $"{typeIdentifierPrefix}.{extension.ToLowerInvariant()}";

			var documentType = new XElement(
				"dict",
				Entry("CFBundleTypeName", request.Description),
				Entry("CFBundleTypeRole", "Editor"),
				Entry("LSHandlerRank", "Owner"),
				new XElement("key", "LSItemContentTypes"),
				new XElement("array", new XElement("string", identifier))
			);

			if (request.IconPath is { } iconPath)
				documentType.Add(Entry("CFBundleTypeIconFile", Path.GetFileName(iconPath)));

			documentTypes.Add(documentType);

			exportedTypes.Add(
				new XElement(
					"dict",
					Entry("UTTypeIdentifier", identifier),
					Entry("UTTypeDescription", request.Description),
					new XElement("key", "UTTypeConformsTo"),
					new XElement("array", new XElement("string", "public.data")),
					new XElement("key", "UTTypeTagSpecification"),
					new XElement("dict", new XElement("key", "public.filename-extension"), new XElement("array", new XElement("string", extension)))
				)
			);
		}

		return string.Join(
			"\n",
			new XElement("key", "CFBundleDocumentTypes"),
			documentTypes,
			new XElement("key", "UTExportedTypeDeclarations"),
			exportedTypes
		);
	}

	private static XElement[] Entry(string key, string value) => [new XElement("key", key), new XElement("string", value)];
}
