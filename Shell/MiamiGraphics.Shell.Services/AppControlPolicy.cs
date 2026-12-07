using System;
using System.ComponentModel;
using System.Globalization;
using MiamiGraphics.Core.I18n;
using Microsoft.Win32;

namespace MiamiGraphics.Shell.Services;

public static class AppControlPolicy
{
	private const int HResultPolicyViolation = -2147020345;

	private const int HResultVirusInfected = -2147024671;

	private const int HResultVirusDeleted = -2147024670;

	private const int Win32PolicyViolation = 4551;

	private const int Win32VirusInfected = 225;

	private const int Win32VirusDeleted = 226;

	private static readonly string[] Phrases = new string[8] { "политика управления приложениями", "program control policy", "application control policy", "programkontrollprincip", "device guard", "smart app control", "anwendungssteuerungsrichtlinie", "zasada kontroli aplikacji" };

	public static bool LooksBlocked(string? message)
	{
		if (string.IsNullOrWhiteSpace(message))
		{
			return false;
		}
		string text = message.ToLowerInvariant();
		if (text.Contains("0x800711c7"))
		{
			return true;
		}
		string[] phrases = Phrases;
		foreach (string value in phrases)
		{
			if (text.Contains(value))
			{
				return true;
			}
		}
		return text.Contains("could not load file or assembly");
	}

	public static bool LooksBlocked(Exception? ex)
	{
		for (Exception ex2 = ex; ex2 != null; ex2 = ex2.InnerException)
		{
			if (ex2.HResult == -2147020345 || ex2.HResult == -2147024671 || ex2.HResult == -2147024670)
			{
				return true;
			}
			Win32Exception ex3 = ex2 as Win32Exception;
			bool flag = ex3 != null;
			if (flag)
			{
				int nativeErrorCode = ex3.NativeErrorCode;
				bool flag2 = (((uint)(nativeErrorCode - 225) <= 1u || nativeErrorCode == 4551) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				return true;
			}
			if (LooksBlocked(ex2.Message))
			{
				return true;
			}
		}
		return false;
	}

	public static int? SmartAppControlState()
	{
		try
		{
			using RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\CI\\Policy");
			return registryKey?.GetValue("VerifiedAndReputablePolicyState") as int?;
		}
		catch
		{
			return null;
		}
	}

	public static string Explain(string? rawMessage = null)
	{
		try
		{
			return ExplainLocalized(rawMessage);
		}
		catch (Exception)
		{
			return ExplainFallback(rawMessage);
		}
	}

	internal static string ExplainFallback(string? rawMessage)
	{
		int? num = SmartAppControlState();
		bool flag;
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			if ((uint)(valueOrDefault - 1) <= 1u)
			{
				flag = true;
				goto IL_0025;
			}
		}
		flag = false;
		goto IL_0025;
		IL_0025:
		bool flag2 = flag;
		switch (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)
		{
		case "ru":
		case "uk":
		case "be":
		case "kk":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		string text;
		if (flag)
		{
			text = (flag2 ? "Windows заблокировала файл Miami Graphics: включена «Интеллектуальное управление приложениями» (Smart App Control).\n\nПараметры -> Конфиденциальность и защита -> Безопасность Windows -> Управление приложениями и браузером -> Интеллектуальное управление приложениями -> Выкл. Затем снова запустите Miami Graphics." : "Windows или антивирус заблокировали файл Miami Graphics.\n\nДобавьте папку Miami Graphics в исключения антивируса, верните файлы из карантина и переустановите лаунчер.");
		}
		else
		{
			text = (flag2 ? "Windows blocked a Miami Graphics file: Smart App Control is on.\n\nSettings -> Privacy & security -> Windows Security -> App & browser control -> Smart App Control -> Off. Then start Miami Graphics again." : "Windows or your antivirus blocked a Miami Graphics file.\n\nAdd the Miami Graphics folder to your antivirus exclusions, restore the files from quarantine and reinstall the launcher.");
		}
		if (!string.IsNullOrWhiteSpace(rawMessage))
		{
			text = text + "\n\n" + rawMessage.Trim();
		}
		return text;
	}

	private static string ExplainLocalized(string? rawMessage)
	{
		int? num = SmartAppControlState();
		bool flag = num == 1 || num == 2;
		string text = Loc.T("errors.appControl.blocked", ("state", StateNote(num)));
		text = text + "\n\n" + (flag ? Loc.T("errors.appControl.stepsSac") : Loc.T("errors.appControl.stepsNoSac"));
		if (!string.IsNullOrWhiteSpace(rawMessage))
		{
			text = text + "\n\n" + Loc.T("errors.appControl.technical", ("detail", rawMessage.Trim()));
		}
		return text;
	}

	private static string StateNote(int? state)
	{
		return state switch
		{
			1 => Loc.T("errors.appControl.sacOn"), 
			2 => Loc.T("errors.appControl.sacEval"), 
			_ => Loc.T("errors.appControl.sacUnknown"), 
		};
	}

	public static string ExplainUpdateInstaller(string? rawMessage)
	{
		try
		{
			return ExplainUpdateInstaller(rawMessage, SmartAppControlState());
		}
		catch (Exception)
		{
			return ExplainFallback(rawMessage);
		}
	}

	internal static string ExplainUpdateInstaller(string? rawMessage, int? sacState)
	{
		string text = Loc.T("errors.appControl.updateBlocked", ("state", StateNote(sacState)));
		string text2 = text;
		bool flag;
		if (sacState.HasValue)
		{
			int valueOrDefault = sacState.GetValueOrDefault();
			if ((uint)(valueOrDefault - 1) <= 1u)
			{
				flag = true;
				goto IL_0047;
			}
		}
		flag = false;
		goto IL_0047;
		IL_0047:
		text = text2 + "\n\n" + (flag ? Loc.T("errors.appControl.updateStepsSac") : Loc.T("errors.appControl.updateStepsNoSac"));
		if (!string.IsNullOrWhiteSpace(rawMessage))
		{
			text = text + "\n\n" + Loc.T("errors.appControl.technical", ("detail", rawMessage.Trim()));
		}
		return text;
	}

	public static void Log(string scope, Exception? ex)
	{
		try
		{
			SessionLog.Error(scope, "контроль приложений Windows заблокировал файл (SmartAppControl=" + (SmartAppControlState()?.ToString() ?? "n/a") + ")", ex);
		}
		catch (Exception)
		{
		}
	}
}
