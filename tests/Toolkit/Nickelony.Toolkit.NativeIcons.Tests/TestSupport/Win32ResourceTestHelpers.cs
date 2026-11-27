using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.NativeIcons.Tests;

/// <summary>
/// Reads and writes the resources of an executable through the resource functions of Windows, the oracle that the managed
/// writer is compared with.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class Win32ResourceTestHelpers
{
	private const uint LoadLibraryAsDataFile = 0x00000002;
	private const uint LoadLibraryAsImageResource = 0x00000020;
	private const uint EnumerateLanguageNeutral = 0x1;

	/// <summary>Reads every resource of the file as the loader maps it as an image, with no MUI file.</summary>
	/// <returns>
	/// Each resource with its bytes, in the order of the resource directory, where named entries come before numbered ones; a
	/// numbered type or name is written <c>#id</c>.
	/// </returns>
	internal static List<KeyValuePair<ResourceName, byte[]>> ReadAll(string path)
	{
		IntPtr module = LoadLibraryExW(path, IntPtr.Zero, LoadLibraryAsDataFile | LoadLibraryAsImageResource);

		if (module == IntPtr.Zero)
			throw new Win32Exception(Marshal.GetLastWin32Error(), $"The loader refuses {path}.");

		List<KeyValuePair<ResourceName, byte[]>> resources = [];

		try
		{
			List<string> typeNames = [];

			EnumResTypeProc onType = (_, type, _) =>
			{
				typeNames.Add(NameOf(type));
				return true;
			};

			_ = EnumResourceTypesExW(module, onType, IntPtr.Zero, EnumerateLanguageNeutral, 0);

			foreach (string type in typeNames)
			{
				List<string> names = [];
				EnumResNameProc onName = (_, _, name, _) =>
				{
					names.Add(NameOf(name));
					return true;
				};

				using var typeHandle = new ResourceId(type);

				_ = EnumResourceNamesExW(module, typeHandle.Pointer, onName, IntPtr.Zero, EnumerateLanguageNeutral, 0);

				foreach (string name in names)
				{
					List<ushort> languages = [];
					EnumResLangProc onLanguage = (_, _, _, language, _) =>
					{
						languages.Add(language);
						return true;
					};

					using var nameHandle = new ResourceId(name);

					_ = EnumResourceLanguagesExW(module, typeHandle.Pointer, nameHandle.Pointer, onLanguage, IntPtr.Zero, EnumerateLanguageNeutral, 0);

					foreach (ushort language in languages)
						resources.Add(new(new ResourceName(type, name, language), Load(module, typeHandle.Pointer, nameHandle.Pointer, language)));
				}
			}
		}
		finally
		{
			_ = FreeLibrary(module);
		}

		return resources;
	}

	/// <summary>Deletes and writes resources of the file in one update of Windows.</summary>
	/// <param name="path">The file.</param>
	/// <param name="deletions">The resources to delete.</param>
	/// <param name="writes">The resources to add or replace, with their bytes.</param>
	internal static void Update(string path, IEnumerable<ResourceName> deletions, IEnumerable<KeyValuePair<ResourceName, byte[]>> writes)
	{
		IntPtr update = BeginUpdateResourceW(path, deleteExistingResources: false);

		if (update == IntPtr.Zero)
			throw new Win32Exception(Marshal.GetLastWin32Error(), $"BeginUpdateResource refuses {path}.");

		bool written = false;

		try
		{
			foreach (ResourceName deletion in deletions)
				Apply(update, deletion, data: null);

			foreach ((ResourceName name, byte[] data) in writes)
				Apply(update, name, data);

			written = true;
		}
		finally
		{
			if (!EndUpdateResourceW(update, discard: !written) && written)
				throw new Win32Exception(Marshal.GetLastWin32Error(), $"EndUpdateResource fails for {path}.");
		}
	}

	private static void Apply(IntPtr update, ResourceName resource, byte[]? data)
	{
		using var type = new ResourceId(resource.Type);
		using var name = new ResourceId(resource.Name);

		if (!UpdateResourceW(update, type.Pointer, name.Pointer, resource.Language, data, (uint)(data?.Length ?? 0)))
			{
			int error = Marshal.GetLastWin32Error();

			throw new Win32Exception(error, $"UpdateResource fails for {resource} with error {error}.");
		}
	}

	private static byte[] Load(IntPtr module, IntPtr type, IntPtr name, ushort language)
	{
		IntPtr found = FindResourceExW(module, type, name, language);

		if (found == IntPtr.Zero)
			throw new Win32Exception(Marshal.GetLastWin32Error(), "FindResourceEx finds no resource that the enumeration listed.");

		uint size = SizeofResource(module, found);
		IntPtr data = LockResource(LoadResource(module, found));
		byte[] bytes = new byte[size];

		Marshal.Copy(data, bytes, 0, (int)size);

		return bytes;
	}

	private static string NameOf(IntPtr value) => (value >> 16) == 0 ? $"#{(ushort)value}" : Marshal.PtrToStringUni(value)!;

	/// <summary>The type, the name and the language of one resource.</summary>
	internal readonly record struct ResourceName(string Type, string Name, ushort Language) : IComparable<ResourceName>
	{
		public int CompareTo(ResourceName other)
		{
			int byType = string.CompareOrdinal(Type, other.Type);

			if (byType != 0)
				return byType;

			int byName = string.CompareOrdinal(Name, other.Name);

			return byName != 0 ? byName : Language.CompareTo(other.Language);
		}

		public override string ToString() => $"{Type}/{Name}/{Language}";
	}

	// A numbered type or name is passed as the number in the pointer, and a named one as a string that lives until the call returns.
	private sealed class ResourceId : IDisposable
	{
		private readonly bool _ownsString;

		internal ResourceId(string text)
		{
			if (text.StartsWith('#'))
			{
				Pointer = (IntPtr)ushort.Parse(text.AsSpan(1));
			}
			else
			{
				Pointer = Marshal.StringToHGlobalUni(text);
				_ownsString = true;
			}
		}

		internal IntPtr Pointer { get; }

		public void Dispose()
		{
			if (_ownsString)
				Marshal.FreeHGlobal(Pointer);
		}
	}

	private delegate bool EnumResTypeProc(IntPtr module, IntPtr type, IntPtr parameter);

	private delegate bool EnumResNameProc(IntPtr module, IntPtr type, IntPtr name, IntPtr parameter);

	private delegate bool EnumResLangProc(IntPtr module, IntPtr type, IntPtr name, ushort language, IntPtr parameter);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr LoadLibraryExW(string fileName, IntPtr file, uint flags);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool FreeLibrary(IntPtr module);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumResourceTypesExW(IntPtr module, EnumResTypeProc callback, IntPtr parameter, uint flags, ushort language);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumResourceNamesExW(IntPtr module, IntPtr type, EnumResNameProc callback, IntPtr parameter, uint flags, ushort language);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EnumResourceLanguagesExW(
		IntPtr module,
		IntPtr type,
		IntPtr name,
		EnumResLangProc callback,
		IntPtr parameter,
		uint flags,
		ushort language
	);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern IntPtr FindResourceExW(IntPtr module, IntPtr type, IntPtr name, ushort language);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern uint SizeofResource(IntPtr module, IntPtr resource);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern IntPtr LoadResource(IntPtr module, IntPtr resource);

	[DllImport("kernel32.dll")]
	private static extern IntPtr LockResource(IntPtr resource);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr BeginUpdateResourceW(string fileName, [MarshalAs(UnmanagedType.Bool)] bool deleteExistingResources);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool UpdateResourceW(IntPtr update, IntPtr type, IntPtr name, ushort language, byte[]? data, uint size);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool EndUpdateResourceW(IntPtr update, [MarshalAs(UnmanagedType.Bool)] bool discard);
}
