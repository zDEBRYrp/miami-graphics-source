using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MiamiGraphics.Installer.Services;

internal static class StartupError
{
	public enum Kind
	{
		Damaged,
		CannotStart
	}

	public const int ExitDamaged = 3;

	public const int ExitCannotStart = 4;

	public const int ExitChildFailed = 5;

	private static volatile bool _shown;

	private const uint MbOk = 0u;

	private const uint MbIconError = 16u;

	private const uint MbSetForeground = 65536u;

	private const uint MbTopmost = 262144u;

	public static bool Shown => _shown;

	public static void MarkShown()
	{
		_shown = true;
	}

	public static void Show(Kind kind, string? detail)
	{
		if (_shown)
		{
			return;
		}
		_shown = true;
		try
		{
			string text = Text("ru", kind, detail);
			string text2 = SystemLanguage();
			if (text2 != "ru")
			{
				text = text + "\n\n- - -\n\n" + Text(text2, kind, detail);
			}
			MessageBoxW(IntPtr.Zero, text, "Miami Setup", 327696u);
		}
		catch
		{
		}
	}

	public static bool IsBrokenAssembly(Exception? ex)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			string text;
			if (ex2 is FileNotFoundException ex3)
			{
				text = ex3.FileName;
			}
			else if (ex2 is FileLoadException ex4)
			{
				text = ex4.FileName;
			}
			else
			{
				text = ((!(ex2 is BadImageFormatException ex5)) ? null : ex5.FileName);
			}
			string text2 = text;
			if (text2 != null && text2.Contains(", Version=", StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	public static string Describe(Exception ex)
	{
		Exception ex2 = ex;
		while (true)
		{
			bool flag = ex2.InnerException != null;
			if (flag)
			{
				bool flag2 = ((ex2 is TypeInitializationException || ex2 is TargetInvocationException) ? true : false);
				flag = flag2;
			}
			if (!flag)
			{
				break;
			}
			ex2 = ex2.InnerException;
		}
		string text = ((ex2 is FileNotFoundException ex3 && !string.IsNullOrEmpty(ex3.FileName)) ? (" (" + ex3.FileName + ")") : "");
		string text2 = (string.IsNullOrWhiteSpace(ex2.Message) ? "" : (": " + ex2.Message.Trim()));
		return ex2.GetType().Name + text2 + text;
	}

	private static string Text(string lang, Kind kind, string? detail)
	{
		string text = (string.IsNullOrWhiteSpace(detail) ? "" : detail);
		switch (lang)
		{
		case "uk":
			if (kind != Kind.Damaged)
			{
				return "Інсталятор Miami Graphics не зміг запуститися. Можливо, антивірус заблокував його файли.\n\nЗавантаж інсталятор заново із сайту Miami Graphics і запусти новий файл. Якщо антивірус на нього лається, додай файл у винятки. Якщо не допоможе, напиши в тікет у Discord Miami Graphics (discord.gg/miamigraphics)." + ((text.Length > 0) ? ("\n\nПомилка: " + text) : "");
			}
			return "Інсталятор Miami Graphics не може запуститися: файл інсталятора пошкоджено. Так буває, якщо він завантажився не до кінця або його змінив антивірус.\n\nВидали цей файл, завантаж інсталятор заново із сайту Miami Graphics і запусти новий. Якщо не допоможе, напиши в тікет у Discord Miami Graphics (discord.gg/miamigraphics).";
		case "pl":
			if (kind != Kind.Damaged)
			{
				return "Instalator Miami Graphics nie mógł się uruchomić. Możliwe, że antywirus zablokował jego pliki.\n\nPobierz instalator ponownie ze strony Miami Graphics i uruchom nowy plik. Jeśli antywirus go blokuje, dodaj plik do wyjątków. Jeśli to nie pomoże, napisz zgłoszenie na Discordzie Miami Graphics (discord.gg/miamigraphics)." + ((text.Length > 0) ? ("\n\nBłąd: " + text) : "");
			}
			return "Instalator Miami Graphics nie może się uruchomić: plik instalatora jest uszkodzony. Tak się dzieje, gdy pobieranie się nie skończyło albo antywirus zmienił plik.\n\nUsuń ten plik, pobierz instalator ponownie ze strony Miami Graphics i uruchom nowy. Jeśli to nie pomoże, napisz zgłoszenie na Discordzie Miami Graphics (discord.gg/miamigraphics).";
		case "de":
			if (kind != Kind.Damaged)
			{
				return "Der Miami Graphics Installer konnte nicht starten. Möglicherweise hat ein Virenscanner seine Dateien blockiert.\n\nLade den Installer erneut von der Miami Graphics Website herunter und starte die neue Datei. Wenn der Virenscanner sie meldet, füg die Datei zu den Ausnahmen hinzu. Wenn das nicht hilft, eröffne ein Ticket im Discord von Miami Graphics (discord.gg/miamigraphics)." + ((text.Length > 0) ? ("\n\nFehler: " + text) : "");
			}
			return "Der Miami Graphics Installer kann nicht starten: Die Installer-Datei ist beschädigt. Das passiert, wenn der Download nicht vollständig war oder ein Virenscanner die Datei verändert hat.\n\nLösch diese Datei, lade den Installer erneut von der Miami Graphics Website herunter und starte die neue Datei. Wenn das nicht hilft, eröffne ein Ticket im Discord von Miami Graphics (discord.gg/miamigraphics).";
		case "en":
			if (kind != Kind.Damaged)
			{
				return "The Miami Graphics installer couldn't start. An antivirus may have blocked its files.\n\nDownload the installer again from the Miami Graphics website and run the new file. If your antivirus flags it, add the file to its exclusions. If that doesn't help, open a ticket on the Miami Graphics Discord (discord.gg/miamigraphics)." + ((text.Length > 0) ? ("\n\nError: " + text) : "");
			}
			return "The Miami Graphics installer can't start: the installer file is damaged. This happens when the download didn't finish or an antivirus changed the file.\n\nDelete this file, download the installer again from the Miami Graphics website and run the new one. If that doesn't help, open a ticket on the Miami Graphics Discord (discord.gg/miamigraphics).";
		default:
			if (kind != Kind.Damaged)
			{
				return "Установщик Miami Graphics не смог запуститься. Возможно, антивирус заблокировал его файлы.\n\nСкачай установщик заново с сайта Miami Graphics и запусти новый файл. Если антивирус на него ругается, добавь файл в исключения. Если не поможет, напиши в тикет в Discord Miami Graphics (discord.gg/miamigraphics)." + ((text.Length > 0) ? ("\n\nОшибка: " + text) : "");
			}
			return "Установщик Miami Graphics не может запуститься: файл установщика повреждён. Так бывает, если он скачался не до конца или его изменил антивирус.\n\nУдали этот файл, скачай установщик заново с сайта Miami Graphics и запусти новый. Если не поможет, напиши в тикет в Discord Miami Graphics (discord.gg/miamigraphics).";
		}
	}

	private static string SystemLanguage()
	{
		try
		{
			return (GetUserDefaultUILanguage() & 0x3FF) switch
			{
				25 => "ru", 
				35 => "ru", 
				63 => "ru", 
				34 => "uk", 
				21 => "pl", 
				7 => "de", 
				_ => "en", 
			};
		}
		catch
		{
			return "ru";
		}
	}

	[DllImport("user32.dll", CharSet = CharSet.Unicode)]
	private static extern int MessageBoxW(nint hWnd, string text, string caption, uint type);

	[DllImport("kernel32.dll")]
	private static extern ushort GetUserDefaultUILanguage();
}
