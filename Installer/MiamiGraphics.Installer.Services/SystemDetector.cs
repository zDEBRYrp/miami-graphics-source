using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace MiamiGraphics.Installer.Services;

public static class SystemDetector
{
	public static SystemSummary Detect()
	{
		bool flag = false;
		string text = null;
		List<string> list = new List<string>();
		string[] array = new string[2]
		{
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
			Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
		};
		foreach (string path in array)
		{
			string[] array2 = new string[2] { "Miami Graphics", "MiamiGraphics" };
			foreach (string path2 in array2)
			{
				string text2 = Path.Combine(path, path2);
				if (Directory.Exists(text2))
				{
					flag = true;
					if (text == null)
					{
						text = text2;
					}
					list.Add("Найдена старая установка: " + text2);
				}
			}
		}
		string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		array = new string[2] { "MiamiGraphics", "Miami Graphics" };
		foreach (string path3 in array)
		{
			string text3 = Path.Combine(folderPath, path3);
			if (Directory.Exists(text3))
			{
				flag = true;
				long num = 0L;
				try
				{
					num = DirectorySize(text3) / 1024 / 1024;
				}
				catch
				{
				}
				list.Add("Найден кэш: " + text3 + ((num > 0) ? $" (~{num} МБ)" : ""));
			}
		}
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Uninstall\\{B5C65F97-79B5-41F2-8F3C-9891146D0632}_is1");
			if (registryKey2 != null)
			{
				flag = true;
				list.Add("Найден реестровый ключ Inno-установки (Add/Remove Programs).");
			}
		}
		catch
		{
		}
		string text4 = FindGta();
		if (text4 != null)
		{
			list.Add("Найдена GTA V: " + text4);
		}
		else
		{
			list.Add("GTA V не найдена - её можно указать позже в настройках лаунчера.");
		}
		string humanText = (flag ? ("Будет снесено: " + string.Join("; ", list)) : ("Чистая система - будем устанавливать с нуля.\n" + string.Join("\n", list)));
		return new SystemSummary(flag, text, humanText);
	}

	private static string? FindGta()
	{
		try
		{
			using RegistryKey registryKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
			using RegistryKey registryKey2 = registryKey.OpenSubKey("Software\\WOW6432Node\\Rockstar Games\\Grand Theft Auto V");
			if (registryKey2?.GetValue("InstallFolder") is string text && Directory.Exists(text))
			{
				return text;
			}
		}
		catch
		{
		}
		return null;
	}

	private static long DirectorySize(string path)
	{
		long num = 0L;
		try
		{
			foreach (string item in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
			{
				try
				{
					num += new FileInfo(item).Length;
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
		return num;
	}
}
