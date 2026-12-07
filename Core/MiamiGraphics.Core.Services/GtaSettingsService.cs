using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Xml.Linq;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public static class GtaSettingsService
{
	private static readonly string[] GameProcessNames = new string[3] { "GTA5", "GTA5_Enhanced", "PlayGTAV" };

	public static string GetSettingsPath()
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Rockstar Games", "GTA V", "settings.xml");
	}

	public static int? ReadTextureQuality()
	{
		try
		{
			string settingsPath = GetSettingsPath();
			if (!File.Exists(settingsPath))
			{
				return null;
			}
			string text = File.ReadAllText(settingsPath);
			int num = text.IndexOf("<Settings", StringComparison.OrdinalIgnoreCase);
			if (num < 0)
			{
				return null;
			}
			int result;
			return int.TryParse(XDocument.Parse(text.Substring(num)).Root?.Element("graphics")?.Element("TextureQuality")?.Attribute("value")?.Value, out result) ? new int?(result) : ((int?)null);
		}
		catch
		{
			return null;
		}
	}

	public static bool IsGameRunning()
	{
		string[] gameProcessNames = GameProcessNames;
		foreach (string processName in gameProcessNames)
		{
			try
			{
				if (Process.GetProcessesByName(processName).Length != 0)
				{
					return true;
				}
			}
			catch
			{
			}
		}
		return false;
	}

	public static Task<bool> ApplyLowSettingsAsync(string sourceXmlPath)
	{
		return Task.Run(() => ApplyCore(sourceXmlPath));
	}

	private static bool ApplyCore(string sourceXmlPath)
	{
		try
		{
			Log("Источник: " + sourceXmlPath);
			if (!File.Exists(sourceXmlPath))
			{
				Log("ERROR: source XML не найден");
				return false;
			}
			string text;
			try
			{
				text = new HardwareLocator().FindGpuName();
			}
			catch (Exception ex)
			{
				Log("ERROR при определении GPU: " + ex.Message);
				return false;
			}
			Log("Реальная видеокарта: " + text);
			if (string.IsNullOrWhiteSpace(text) || text == "Unknown GPU")
			{
				Log("ВНИМАНИЕ: видеокарта не определена. Применяем XML без подмены VideoCardDescription.");
			}
			XDocument xDocument;
			try
			{
				xDocument = XDocument.Load(sourceXmlPath);
			}
			catch (Exception ex2)
			{
				Log("ERROR парсинга XML: " + ex2.Message);
				return false;
			}
			if (xDocument.Root == null)
			{
				Log("ERROR: пустой XML");
				return false;
			}
			int num = 0;
			if (!string.IsNullOrWhiteSpace(text) && text != "Unknown GPU")
			{
				foreach (XElement item in xDocument.Descendants("VideoCardDescription"))
				{
					Log("VideoCardDescription было: '" + item.Value + "'");
					item.Value = text;
					num++;
				}
				Log("VideoCardDescription заменено на: '" + text + "' (тегов: " + num + ")");
				if (num == 0)
				{
					Log("ВНИМАНИЕ: тег VideoCardDescription не найден в XML - настройки могут не примениться.");
				}
			}
			string settingsPath = GetSettingsPath();
			Log("Целевой путь: " + settingsPath);
			string directoryName = Path.GetDirectoryName(settingsPath);
			if (!Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
				Log("Создана папка: " + directoryName);
			}
			if (IsGameRunning())
			{
				Log("ВНИМАНИЕ: GTA V запущена, settings.xml может не примениться. Рекомендую закрыть игру.");
			}
			if (File.Exists(settingsPath))
			{
				string text2 = MakeBackup(settingsPath);
				Log("Бэкап: " + text2);
			}
			if (File.Exists(settingsPath))
			{
				FileAttributes attributes = File.GetAttributes(settingsPath);
				if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
				{
					File.SetAttributes(settingsPath, attributes & ~FileAttributes.ReadOnly);
					Log("Снят атрибут ReadOnly");
				}
			}
			xDocument.Save(settingsPath);
			Log("✓ settings.xml применён.");
			string majesticProfileSettingsPath = GtaSettingsApplier.GetMajesticProfileSettingsPath();
			if (majesticProfileSettingsPath != null)
			{
				try
				{
					if (File.Exists(majesticProfileSettingsPath))
					{
						Log("Бэкап профиля Majestic: " + MakeBackup(majesticProfileSettingsPath));
						File.SetAttributes(majesticProfileSettingsPath, File.GetAttributes(majesticProfileSettingsPath) & ~FileAttributes.ReadOnly);
					}
					xDocument.Save(majesticProfileSettingsPath);
					Log("✓ профиль Majestic: " + majesticProfileSettingsPath);
				}
				catch (Exception ex3)
				{
					Log("ВНИМАНИЕ: профиль Majestic не записан: " + ex3.Message);
				}
			}
			return true;
		}
		catch (Exception ex4)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Settings] EXCEPTION: " + ex4);
			Console.ResetColor();
			return false;
		}
	}

	private static string MakeBackup(string filePath)
	{
		string text = DateTime.Now.ToString("yyyyMMdd-HHmmss");
		string? directoryName = Path.GetDirectoryName(filePath);
		string fileName = Path.GetFileName(filePath);
		string text2 = Path.Combine(directoryName, fileName + ".backup-" + text);
		File.Copy(filePath, text2, overwrite: false);
		return text2;
	}

	private static void Log(string msg)
	{
		Console.WriteLine("[Settings] " + msg);
	}
}
