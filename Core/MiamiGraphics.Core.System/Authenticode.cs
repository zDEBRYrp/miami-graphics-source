using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;

namespace MiamiGraphics.Core.System;

public static class Authenticode
{
	[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
	private struct WINTRUST_FILE_INFO
	{
		public uint cbStruct;

		public string pcwszFilePath;

		public nint hFile;

		public nint pgKnownSubject;
	}

	private struct WINTRUST_DATA
	{
		public uint cbStruct;

		public nint pPolicyCallbackData;

		public nint pSIPClientData;

		public uint dwUIChoice;

		public uint fdwRevocationChecks;

		public uint dwUnionChoice;

		public nint pFile;

		public uint dwStateAction;

		public nint hWVTStateData;

		public nint pwszURLReference;

		public uint dwProvFlags;

		public uint dwUIContext;

		public nint pSignatureSettings;
	}

	private static readonly Guid GenericVerifyV2 = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

	private const uint WTD_UI_NONE = 2u;

	private const uint WTD_REVOKE_NONE = 0u;

	private const uint WTD_CHOICE_FILE = 1u;

	private const uint WTD_STATEACTION_VERIFY = 1u;

	private const uint WTD_STATEACTION_CLOSE = 2u;

	private const uint WTD_CACHE_ONLY_URL_RETRIEVAL = 4096u;

	private const uint WTD_REVOCATION_CHECK_NONE = 16u;

	public static bool IsSignedBy(string? path, params string[] publishers)
	{
		if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || publishers.Length == 0)
		{
			return false;
		}
		try
		{
			if (!VerifyTrust(path))
			{
				return false;
			}
			using X509Certificate2 x509Certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
			string text = OrganizationOf(x509Certificate.SubjectName);
			if (text == null)
			{
				return false;
			}
			foreach (string b in publishers)
			{
				if (string.Equals(text, b, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
			}
			return false;
		}
		catch
		{
			return false;
		}
	}

	private static string? OrganizationOf(X500DistinguishedName name)
	{
		foreach (X500RelativeDistinguishedName item in name.EnumerateRelativeDistinguishedNames())
		{
			if (item.GetSingleElementType().Value == "2.5.4.10")
			{
				return item.GetSingleElementValue();
			}
		}
		return null;
	}

	[DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
	private static extern int WinVerifyTrust(nint hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref WINTRUST_DATA pWVTData);

	private static bool VerifyTrust(string path)
	{
		WINTRUST_FILE_INFO structure = new WINTRUST_FILE_INFO
		{
			cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(),
			pcwszFilePath = path
		};
		nint num = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
		try
		{
			Marshal.StructureToPtr(structure, num, fDeleteOld: false);
			WINTRUST_DATA pWVTData = new WINTRUST_DATA
			{
				cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
				dwUIChoice = 2u,
				fdwRevocationChecks = 0u,
				dwUnionChoice = 1u,
				pFile = num,
				dwStateAction = 1u,
				dwProvFlags = 4112u
			};
			int num2 = WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref pWVTData);
			pWVTData.dwStateAction = 2u;
			WinVerifyTrust(IntPtr.Zero, GenericVerifyV2, ref pWVTData);
			return num2 == 0;
		}
		finally
		{
			Marshal.DestroyStructure<WINTRUST_FILE_INFO>(num);
			Marshal.FreeHGlobal(num);
		}
	}
}
