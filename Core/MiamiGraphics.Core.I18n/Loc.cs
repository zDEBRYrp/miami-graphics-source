using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.I18n;

public static class Loc
{
	private static class RageLibHook
	{
		[MethodImpl(MethodImplOptions.NoInlining)]
		internal static void Install()
		{
			RpfArchiveFullException.Describe = (RpfArchiveFullException ex) =>
			{
				CultureInfo cultureInfo = ((_currentLanguage == "en") ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo("ru-RU"));
				string item = ((double)ex.RequiredBytes / 1073741824.0).ToString("0.00", cultureInfo);
				return T("error.rpf.archiveFull", ("file", ex.ArchiveName), ("size", item));
			};
		}
	}

	public const string FallbackLanguage = "ru";

	public static readonly IReadOnlyList<string> SupportedLanguages;

	private static readonly Dictionary<string, IReadOnlyDictionary<string, string>> Catalogs;

	private static readonly IReadOnlyDictionary<string, string> Fallback;

	private static volatile IReadOnlyDictionary<string, string> _current;

	private static volatile string _currentLanguage;

	private static readonly ConcurrentDictionary<string, byte> MissingReported;

	public static string Language => _currentLanguage;

	private static string SavedLanguagePath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "ui_language.txt");

	static Loc()
	{
		SupportedLanguages = new string[5] { "ru", "en", "pl", "de", "uk" };
		Catalogs = LoadAll();
		IReadOnlyDictionary<string, string> fallback;
		if (!Catalogs.TryGetValue("ru", out IReadOnlyDictionary<string, string> value))
		{
			IReadOnlyDictionary<string, string> readOnlyDictionary = new Dictionary<string, string>(StringComparer.Ordinal);
			fallback = readOnlyDictionary;
		}
		else
		{
			fallback = value;
		}
		Fallback = fallback;
		_current = Fallback;
		_currentLanguage = "ru";
		MissingReported = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);
		try
		{
			RageLibHook.Install();
		}
		catch (Exception)
		{
		}
	}

	public static void SetLanguage(string? lang)
	{
		string text = Normalize(lang);
		if (!string.Equals(text, _currentLanguage, StringComparison.Ordinal))
		{
			_current = (Catalogs.TryGetValue(text, out IReadOnlyDictionary<string, string> value) ? value : Fallback);
			_currentLanguage = text;
		}
	}

	public static string T(string key)
	{
		if (string.IsNullOrEmpty(key))
		{
			return string.Empty;
		}
		IReadOnlyDictionary<string, string> current = _current;
		if (current.TryGetValue(key, out var value) && !string.IsNullOrEmpty(value))
		{
			return value;
		}
		if (current != Fallback && Fallback.TryGetValue(key, out string value2) && !string.IsNullOrEmpty(value2))
		{
			return value2;
		}
		ReportMissing(key);
		return key;
	}

	public static string T(string key, params (string Name, object? Value)[] args)
	{
		return Format(T(key), args);
	}

	public static bool Has(string key)
	{
		if (!string.IsNullOrEmpty(key))
		{
			if (!_current.ContainsKey(key))
			{
				return Fallback.ContainsKey(key);
			}
			return true;
		}
		return false;
	}

	public static void InitFromSavedOrSystem()
	{
		try
		{
			string savedLanguagePath = SavedLanguagePath;
			if (File.Exists(savedLanguagePath))
			{
				SetLanguage(File.ReadAllText(savedLanguagePath).Trim());
				return;
			}
		}
		catch (Exception)
		{
		}
		SetLanguage(FromSystemCulture(CultureInfo.CurrentUICulture));
	}

	public static void SaveLanguage(string? lang)
	{
		try
		{
			string text = Normalize(lang);
			string savedLanguagePath = SavedLanguagePath;
			if (!File.Exists(savedLanguagePath) || !string.Equals(File.ReadAllText(savedLanguagePath).Trim(), text, StringComparison.Ordinal))
			{
				Directory.CreateDirectory(Path.GetDirectoryName(savedLanguagePath));
				File.WriteAllText(savedLanguagePath, text);
			}
		}
		catch (Exception)
		{
		}
	}

	public static string FromSystemCulture(CultureInfo culture)
	{
		string text = culture.TwoLetterISOLanguageName.ToLowerInvariant();
		foreach (string supportedLanguage in SupportedLanguages)
		{
			if (string.Equals(text, supportedLanguage, StringComparison.Ordinal))
			{
				return supportedLanguage;
			}
		}
		bool flag;
		switch (text)
		{
		case "tg":
		case "tk":
		case "uz":
		case "kk":
		case "ky":
		case "ka":
		case "mn":
		case "az":
		case "be":
		case "hy":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (!flag)
		{
			return "en";
		}
		return "ru";
	}

	private static string Normalize(string? lang)
	{
		if (string.IsNullOrWhiteSpace(lang))
		{
			return "ru";
		}
		string text = lang.Trim();
		int num = text.IndexOfAny(new char[2] { '-', '_' });
		if (num > 0)
		{
			text = text.Substring(0, num);
		}
		text = text.ToLowerInvariant();
		foreach (string supportedLanguage in SupportedLanguages)
		{
			if (string.Equals(text, supportedLanguage, StringComparison.Ordinal))
			{
				return supportedLanguage;
			}
		}
		return "ru";
	}

	private static string Format(string template, (string Name, object? Value)[] args)
	{
		if (args == null || args.Length == 0 || template.IndexOf('{') < 0)
		{
			return template;
		}
		StringBuilder stringBuilder = new StringBuilder(template.Length + 16);
		for (int i = 0; i < template.Length; i++)
		{
			if (template[i] != '{')
			{
				stringBuilder.Append(template[i]);
				continue;
			}
			int num = template.IndexOf('}', i + 1);
			if (num < 0)
			{
				stringBuilder.Append(template, i, template.Length - i);
				break;
			}
			string b = template.Substring(i + 1, num - i - 1);
			bool flag = false;
			for (int j = 0; j < args.Length; j++)
			{
				var (a, value) = args[j];
				if (string.Equals(a, b, StringComparison.Ordinal))
				{
					stringBuilder.Append(Stringify(value));
					flag = true;
					break;
				}
			}
			if (!flag)
			{
				stringBuilder.Append(template, i, num - i + 1);
			}
			i = num;
		}
		return stringBuilder.ToString();
	}

	private static string Stringify(object? value)
	{
		if (value != null)
		{
			if (!(value is string result))
			{
				if (value is IFormattable formattable)
				{
					return formattable.ToString(null, CultureInfo.InvariantCulture);
				}
				return value.ToString() ?? string.Empty;
			}
			return result;
		}
		return string.Empty;
	}

	private static void ReportMissing(string key)
	{
		MissingReported.TryAdd(key, 0);
	}

	private static Dictionary<string, IReadOnlyDictionary<string, string>> LoadAll()
	{
		Dictionary<string, IReadOnlyDictionary<string, string>> dictionary = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
		Assembly assembly = typeof(Loc).Assembly;
		foreach (string supportedLanguage in SupportedLanguages)
		{
			dictionary[supportedLanguage] = LoadOne(assembly, supportedLanguage);
		}
		return dictionary;
	}

	private static IReadOnlyDictionary<string, string> LoadOne(Assembly asm, string lang)
	{
		Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
		string suffix = "i18n." + lang + ".json";
		try
		{
			string text = asm.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
			if (text == null)
			{
				return result;
			}
			using Stream stream = asm.GetManifestResourceStream(text);
			if (stream == null)
			{
				return result;
			}
			using StreamReader streamReader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
			using JsonDocument jsonDocument = JsonDocument.Parse(streamReader.ReadToEnd());
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (JsonProperty item in jsonDocument.RootElement.EnumerateObject())
			{
				if (item.Value.ValueKind == JsonValueKind.String && (item.Name.Length <= 0 || item.Name[0] != '_'))
				{
					string value = item.Value.GetString();
					if (!string.IsNullOrEmpty(value))
					{
						dictionary[item.Name] = value;
					}
				}
			}
			return dictionary;
		}
		catch (Exception)
		{
			return result;
		}
	}
}
