using System;
using System.IO;
using Microsoft.Win32;

namespace MiamiGraphics.Shell.Services;

public static class DeviceIdService
{
	private const string KeyPath = "Software\\MiamiGraphics";

	private const string ValueName = "DeviceId";

	private static string FilePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "device_id.txt");

	public static string GetOrCreate()
	{
		string text = ReadRegistry();
		string text2 = ReadFile();
		string text3;
		if (string.IsNullOrWhiteSpace(text))
		{
			text3 = ((!string.IsNullOrWhiteSpace(text2)) ? text2 : Guid.NewGuid().ToString("N"));
		}
		else
		{
			text3 = text;
		}
		if (!string.Equals(text, text3, StringComparison.Ordinal))
		{
			WriteRegistry(text3);
		}
		if (!string.Equals(text2, text3, StringComparison.Ordinal))
		{
			WriteFile(text3);
		}
		return text3;
	}

	private static string? ReadRegistry()
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\MiamiGraphics");
			return registryKey?.GetValue("DeviceId") as string;
		}
		catch
		{
			return null;
		}
	}

	private static void WriteRegistry(string id)
	{
		try
		{
			using RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\MiamiGraphics", writable: true);
			registryKey?.SetValue("DeviceId", id, RegistryValueKind.String);
		}
		catch
		{
		}
	}

	private static string? ReadFile()
	{
		try
		{
			string filePath = FilePath;
			if (!File.Exists(filePath))
			{
				return null;
			}
			string text = File.ReadAllText(filePath).Trim();
			return string.IsNullOrWhiteSpace(text) ? null : text;
		}
		catch
		{
			return null;
		}
	}

	private static void WriteFile(string id)
	{
		try
		{
			string filePath = FilePath;
			Directory.CreateDirectory(Path.GetDirectoryName(filePath));
			File.WriteAllText(filePath, id);
		}
		catch
		{
		}
	}
}
