using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.PcDiag;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public sealed class GtaSettingsApplier
{
	public sealed record ApplyResult(bool Success, string? ErrorMessage, string TargetPath, string? BackupPath, bool GameWasRunning);

	internal enum WriteFailure
	{
		Other,
		Blocked,
		Busy
	}

	public sealed record OwnSettingsInfo(string SourcePath, DateTime SavedAt);

	internal static readonly string[] GameProcessNames = new string[3] { "GTA5", "GTA5_Enhanced", "PlayGTAV" };

	internal const string GameFileVersion = "27";

	private const int KeepSettingsBackups = 5;

	public const string OwnCopySuffix = ".mg-own";

	public Task<ApplyResult> ApplyAsync(string presetXml, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() => Apply(presetXml, null), ct);
	}

	public Task<ApplyResult> ApplyAsync(string presetXml, string? presetId, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() => Apply(presetXml, presetId), ct);
	}

	public Task<ApplyResult> ApplyEditedAsync(string presetXml, string presetId, IReadOnlyDictionary<string, string>? overrides, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() => ApplyEdited(presetXml, presetId, overrides), ct);
	}

	private ApplyResult ApplyEdited(string presetXml, string presetId, IReadOnlyDictionary<string, string>? overrides)
	{
		string settingsPath = GetSettingsPath();
		GtaSettingsPresetMark.Mark state = GtaSettingsPresetMark.LoadState();
		ApplyResult applyResult = ApplyEdited(settingsPath, presetXml, presetId, overrides, state, out GtaSettingsPresetMark.Mark mark);
		if (applyResult.Success)
		{
			GtaSettingsPresetMark.SaveState(mark);
			ForMajesticProfile("пресет с правками", (string p) => ApplyEdited(p, presetXml, presetId, overrides, state, out GtaSettingsPresetMark.Mark _));
		}
		return applyResult;
	}

	public static string? GetMajesticProfileSettingsPath()
	{
		try
		{
			string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
			if (string.IsNullOrEmpty(folderPath))
			{
				return null;
			}
			string text = Path.Combine(folderPath, "majestic-launcher", "Multiplayer", "profile");
			return Directory.Exists(text) ? Path.Combine(text, "settings.xml") : null;
		}
		catch
		{
			return null;
		}
	}

	private static void ForMajesticProfile(string what, Func<string, ApplyResult> step)
	{
		string majesticProfileSettingsPath = GetMajesticProfileSettingsPath();
		if (majesticProfileSettingsPath == null)
		{
			return;
		}
		try
		{
			ApplyResult applyResult = step(majesticProfileSettingsPath);
			FeatureLog.Write("настройки", applyResult.Success ? ("профиль Majestic (" + what + "): " + majesticProfileSettingsPath) : ("профиль Majestic (" + what + ") не записан: " + applyResult.ErrorMessage));
		}
		catch (Exception ex)
		{
			FeatureLog.Write("настройки", $"профиль Majestic ({what}) не записан: {ex.GetType().Name}: {ex.Message}");
		}
	}

	internal static ApplyResult ApplyEdited(string targetPath, string presetXml, string presetId, IReadOnlyDictionary<string, string>? overrides, GtaSettingsPresetMark.Mark? state, out GtaSettingsPresetMark.Mark? mark)
	{
		mark = null;
		XDocument xDocument;
		try
		{
			xDocument = GtaSettingsXml.Parse(presetXml ?? "");
		}
		catch (Exception ex)
		{
			return new ApplyResult(Success: false, Loc.T("error.xmlPresetParseFailed", ("reason", ex.Message)), targetPath, null, GameWasRunning: false);
		}
		if (xDocument.Root == null)
		{
			return new ApplyResult(Success: false, Loc.T("error.xmlPresetNoRoot"), targetPath, null, GameWasRunning: false);
		}
		GtaPresetOverrides.Result result = GtaPresetOverrides.Apply(xDocument, overrides);
		if (!result.Ok)
		{
			FeatureLog.Write("настройки", "правки пресета " + presetId + " отклонены: " + result.Error);
			return new ApplyResult(Success: false, result.Error, targetPath, null, GameWasRunning: false);
		}
		FeatureLog.Write("настройки", (result.Changed > 0) ? $"пресет {presetId} с правками ({result.Changed}): {string.Join(", ", result.Log)}" : ("пресет " + presetId + ": правки совпали с пресетом - ставится как есть"));
		return Apply(targetPath, xDocument.ToString(), presetId, result.Changed > 0, state, out mark, result.VideoEdits);
	}

	private ApplyResult Apply(string presetXml, string? presetId)
	{
		string settingsPath = GetSettingsPath();
		GtaSettingsPresetMark.Mark state = ((presetId == null) ? null : GtaSettingsPresetMark.LoadState());
		ApplyResult applyResult = Apply(settingsPath, presetXml, presetId, edited: false, state, out GtaSettingsPresetMark.Mark mark);
		if (applyResult.Success)
		{
			GtaSettingsPresetMark.SaveState(mark);
			ForMajesticProfile(presetId ?? "настройки", (string p) => Apply(p, presetXml, presetId, edited: false, state, out GtaSettingsPresetMark.Mark _));
		}
		return applyResult;
	}

	public Task<ApplyResult> ApplyModelAsync(GtaSettingsModel model, string? presetId, bool modelScreen, CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			ApplyResult applyResult = ApplyModel(GetSettingsPath(), model, presetId, modelScreen, MonitorMaxRefreshRate(), (presetId == null) ? null : GtaSettingsPresetMark.LoadState(), out GtaSettingsPresetMark.Mark mark);
			if (applyResult.Success)
			{
				GtaSettingsPresetMark.SaveState(mark);
			}
			return applyResult;
		}, ct);
	}

	public Task<ApplyResult> ApplyCustomSettingAsync(CustomGtaSettingsStore.Item item, CancellationToken ct = default(CancellationToken))
	{
		return ApplyModelAsync(item.Model, CustomGtaSettingsStore.MarkId(item.Id), item.ScreenChosen, ct);
	}

	internal static ApplyResult ApplyCustomSetting(string targetPath, CustomGtaSettingsStore.Item item, int? monitorMaxHz, GtaSettingsPresetMark.Mark? state, out GtaSettingsPresetMark.Mark? mark)
	{
		return ApplyModel(targetPath, item.Model, CustomGtaSettingsStore.MarkId(item.Id), item.ScreenChosen, monitorMaxHz, state, out mark);
	}

	internal static ApplyResult ApplyModel(string targetPath, GtaSettingsModel model, string? presetId, bool modelScreen, int? monitorMaxHz, GtaSettingsPresetMark.Mark? state, out GtaSettingsPresetMark.Mark? mark)
	{
		mark = null;
		string text = model.Problem();
		if (text != null)
		{
			FeatureLog.Write("настройки", "модель настроек отклонена (" + (presetId ?? "не каталог") + "): " + text);
			return new ApplyResult(Success: false, text, targetPath, null, GameWasRunning: false);
		}
		XDocument xDocument = null;
		try
		{
			if (File.Exists(targetPath))
			{
				xDocument = GtaSettingsXml.Load(targetPath);
			}
		}
		catch
		{
			xDocument = null;
		}
		XDocument xDocument2 = ((xDocument != null) ? new XDocument(xDocument) : XDocument.Parse(model.ToXml()));
		model.ApplyTo(xDocument2);
		List<string> list = new List<string>();
		List<KeyValuePair<string, string>> videoEdits = ScreenEdits(model, xDocument?.Root?.Element("video"), modelScreen, monitorMaxHz, list);
		return Apply(targetPath, xDocument2.ToString(), presetId, edited: false, state, out mark, videoEdits, list);
	}

	internal static List<KeyValuePair<string, string>> ScreenEdits(GtaSettingsModel model, XElement? playerVideo, bool modelScreen, int? monitorMaxHz, List<string> log)
	{
		List<KeyValuePair<string, string>> list = new List<KeyValuePair<string, string>>();
		int? num;
		if (modelScreen || playerVideo == null)
		{
			if (playerVideo != null)
			{
				list.Add(new KeyValuePair<string, string>("ScreenWidth", S(model.ScreenWidth)));
				list.Add(new KeyValuePair<string, string>("ScreenHeight", S(model.ScreenHeight)));
				list.Add(new KeyValuePair<string, string>("RefreshRate", S(model.RefreshRate)));
				list.Add(new KeyValuePair<string, string>("AspectRatio", S(model.AspectRatio)));
				list.Add(new KeyValuePair<string, string>("Windowed", S(model.Windowed)));
				string text = playerVideo.Element("VSync")?.Attribute("value")?.Value?.Trim();
				List<KeyValuePair<string, string>> list2 = list;
				string value;
				if (model.VSync)
				{
					value = ((text == "2") ? "2" : "1");
				}
				else
				{
					value = "0";
				}
				list2.Add(new KeyValuePair<string, string>("VSync", value));
				log.Add($"экран из сеттинга: {model.ScreenWidth}x{model.ScreenHeight}@{model.RefreshRate}, окно {model.Windowed}, пропорции {model.AspectRatio}");
			}
			num = model.RefreshRate;
		}
		else
		{
			num = (int.TryParse(playerVideo?.Element("RefreshRate")?.Attribute("value")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? new int?(result) : ((int?)null));
		}
		if (num.HasValue)
		{
			int valueOrDefault = num.GetValueOrDefault();
			if (monitorMaxHz.HasValue)
			{
				int valueOrDefault2 = monitorMaxHz.GetValueOrDefault();
				if (valueOrDefault2 > 1 && valueOrDefault > valueOrDefault2 + 1)
				{
					list.RemoveAll((KeyValuePair<string, string> e) => e.Key == "RefreshRate");
					list.Add(new KeyValuePair<string, string>("RefreshRate", S(valueOrDefault2)));
					log.Add($"частота {valueOrDefault} Гц выше максимума монитора {valueOrDefault2} Гц - записано {valueOrDefault2} Гц");
				}
			}
		}
		return list;
		static string S(int v)
		{
			return v.ToString(CultureInfo.InvariantCulture);
		}
	}

	private static int? MonitorMaxRefreshRate()
	{
		try
		{
			return OperatingSystem.IsWindows() ? PcDiagDisplay.MaxHzSingleMonitor() : ((int?)null);
		}
		catch
		{
			return null;
		}
	}

	private static ApplyResult Apply(string targetPath, string presetXml, string? presetId, bool edited, GtaSettingsPresetMark.Mark? state, out GtaSettingsPresetMark.Mark? mark, IReadOnlyList<KeyValuePair<string, string>>? videoEdits = null, IReadOnlyList<string>? videoLog = null)
	{
		mark = null;
		try
		{
			if (string.IsNullOrWhiteSpace(presetXml))
			{
				return Fail(Loc.T("error.emptyXmlPreset"));
			}
			XDocument xDocument;
			try
			{
				xDocument = GtaSettingsXml.Parse(presetXml);
			}
			catch (Exception ex)
			{
				return Fail(Loc.T("error.xmlPresetParseFailed", ("reason", ex.Message)));
			}
			XElement root = xDocument.Root;
			if (root == null)
			{
				return Fail(Loc.T("error.xmlPresetNoRoot"));
			}
			XDocument xDocument2 = LoadExistingSettings(targetPath);
			string text = TryDetectGpu();
			string text2 = xDocument2?.Root?.Element("VideoCardDescription")?.Value;
			string text3 = ((!string.IsNullOrWhiteSpace(text) && text != "Unknown GPU") ? text : text2);
			if (!string.IsNullOrWhiteSpace(text3))
			{
				foreach (XElement item in xDocument.Descendants("VideoCardDescription"))
				{
					item.Value = text3;
				}
			}
			List<string> list = KeepPlayerLocals(root, xDocument2?.Root);
			List<string> list2 = EnsureGameHeader(root, xDocument2?.Root, text3);
			if (list2.Count > 0)
			{
				FeatureLog.Write("настройки", "в файле не было обязательного для игры, дописано: " + string.Join(", ", list2));
			}
			GtaPresetOverrides.ApplyVideoEdits(root, videoEdits);
			FeatureLog.Write("настройки", (list.Count > 0) ? ("из файла игрока сохранено: " + string.Join(", ", list)) : "своего settings.xml нет - пресет применяется целиком, включая экран автора");
			if (videoLog != null)
			{
				foreach (string item2 in videoLog)
				{
					FeatureLog.Write("настройки", item2);
				}
			}
			else if (videoEdits != null && videoEdits.Count > 0)
			{
				FeatureLog.Write("настройки", "экран по правкам игрока: " + string.Join(", ", videoEdits.Select((KeyValuePair<string, string> e) => e.Key + "=" + e.Value)));
			}
			GtaSettingsPresetMark.StripMarks(xDocument);
			GtaSettingsPresetMark.Mark mark2 = ((presetId == null) ? null : GtaSettingsPresetMark.WriteMark(xDocument, presetId, edited));
			string directoryName = Path.GetDirectoryName(targetPath);
			if (!string.IsNullOrEmpty(directoryName) && !Directory.Exists(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			if (presetId != null)
			{
				SaveOwnCopyIfOwn(targetPath, state);
			}
			string backupPath = null;
			if (File.Exists(targetPath))
			{
				FileAttributes attributes = File.GetAttributes(targetPath);
				if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
				{
					File.SetAttributes(targetPath, attributes & ~FileAttributes.ReadOnly);
				}
				backupPath = MakeBackup(targetPath);
			}
			bool flag = IsGameRunning();
			string text4 = targetPath + ".hnt-tmp";
			try
			{
				xDocument.Save(text4);
				if (File.Exists(targetPath))
				{
					File.Delete(targetPath);
				}
				File.Move(text4, targetPath);
			}
			catch (Exception ex2)
			{
				if (File.Exists(text4))
				{
					try
					{
						File.Delete(text4);
					}
					catch
					{
					}
				}
				return new ApplyResult(Success: false, DescribeFailure(ex2, targetPath, "error.settingsXmlWriteFailed"), targetPath, backupPath, flag);
			}
			mark = mark2;
			FeatureLog.Write("настройки", $"записано: пресет {((presetId == null) ? "не каталог" : presetId)}{(((object)mark2 != null && mark2.Edited) ? " с правками" : "")}, файл {targetPath}, игра запущена: {(flag ? "да" : "нет")}");
			return new ApplyResult(Success: true, null, targetPath, backupPath, flag);
		}
		catch (Exception ex3)
		{
			return Fail(DescribeFailure(ex3, targetPath, "error.unexpected"));
		}
		ApplyResult Fail(string message)
		{
			return new ApplyResult(Success: false, message, targetPath, null, GameWasRunning: false);
		}
	}

	internal static string DescribeFailure(Exception ex, string path, string fallbackKey)
	{
		FeatureLog.Write("настройки", $"НЕ записано {path}: {ex.GetType().Name}: {ex.Message}");
		return ClassifyWriteFailure(ex) switch
		{
			WriteFailure.Blocked => Loc.T("error.settingsXmlBlocked", ("path", path), ("reason", ex.Message)), 
			WriteFailure.Busy => Loc.T("error.settingsXmlBusy", ("reason", ex.Message)), 
			_ => Loc.T(fallbackKey, ("reason", ex.Message)), 
		};
	}

	internal static WriteFailure ClassifyWriteFailure(Exception ex)
	{
		if (!(ex is UnauthorizedAccessException) && !(ex is FileNotFoundException) && !(ex is DirectoryNotFoundException))
		{
			if (ex is IOException ex2)
			{
				int num = ex2.HResult & 0xFFFF;
				if ((uint)(num - 32) <= 1u)
				{
					return WriteFailure.Busy;
				}
				if (num == 5)
				{
					return WriteFailure.Blocked;
				}
				return WriteFailure.Other;
			}
			return WriteFailure.Other;
		}
		return WriteFailure.Blocked;
	}

	public static string GetSettingsPath()
	{
		return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "Rockstar Games", "GTA V", "settings.xml");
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

	private static string? TryDetectGpu()
	{
		try
		{
			return new HardwareLocator().FindGpuName();
		}
		catch
		{
			return null;
		}
	}

	private static XDocument? LoadExistingSettings(string path)
	{
		try
		{
			if (!File.Exists(path))
			{
				return null;
			}
			return GtaSettingsXml.Load(path);
		}
		catch
		{
			return null;
		}
	}

	public static Dictionary<string, string> ReadRawValues(string xml)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		try
		{
			foreach (XElement item in GtaSettingsXml.Parse(xml).Descendants())
			{
				XAttribute xAttribute = item.Attribute("value");
				if (xAttribute != null)
				{
					dictionary[item.Name.LocalName] = xAttribute.Value;
				}
			}
		}
		catch
		{
		}
		return dictionary;
	}

	internal static List<string> EnsureGameHeader(XElement root, XElement? playerRoot, string? gpu)
	{
		List<string> list = new List<string>();
		if (root.Element("version") == null)
		{
			string text = playerRoot?.Element("version")?.Attribute("value")?.Value;
			root.AddFirst(new XElement("version", new XAttribute("value", string.IsNullOrWhiteSpace(text) ? "27" : text)));
			list.Add("version");
		}
		if (root.Element("configSource") == null)
		{
			root.Element("version").AddAfterSelf(new XElement("configSource", "SMC_USER"));
			list.Add("configSource");
		}
		if (root.Element("VideoCardDescription") == null && !string.IsNullOrWhiteSpace(gpu))
		{
			root.Add(new XElement("VideoCardDescription", gpu));
			list.Add("VideoCardDescription");
		}
		return list;
	}

	internal static List<string> KeepPlayerLocals(XElement presetRoot, XElement? playerRoot)
	{
		List<string> list = new List<string>();
		if (playerRoot == null)
		{
			return list;
		}
		XElement xElement = playerRoot.Element("version");
		if (xElement != null)
		{
			XElement xElement2 = presetRoot.Element("version");
			if (xElement2 != null)
			{
				string text = xElement2.Attribute("value")?.Value;
				string text2 = xElement.Attribute("value")?.Value;
				if (!string.IsNullOrEmpty(text2) && !string.Equals(text, text2, StringComparison.Ordinal))
				{
					xElement2.SetAttributeValue("value", text2);
					list.Add("version " + text + " → " + text2);
				}
			}
		}
		XElement xElement3 = playerRoot.Element("video");
		if (xElement3 != null)
		{
			XElement xElement4 = presetRoot.Element("video");
			if (xElement4 != null)
			{
				xElement4.ReplaceWith(new XElement(xElement3));
			}
			else
			{
				presetRoot.Add(new XElement(xElement3));
			}
			list.Add($"video {Val(xElement3, "ScreenWidth")}x{Val(xElement3, "ScreenHeight")}@{Val(xElement3, "RefreshRate")}");
		}
		return list;
		static string Val(XElement parent, string name)
		{
			return parent.Element(name)?.Attribute("value")?.Value ?? "?";
		}
	}

	private static string MakeBackup(string filePath)
	{
		string text = DateTime.Now.ToString("yyyyMMdd-HHmmss");
		string text2 = Path.GetDirectoryName(filePath) ?? string.Empty;
		string fileName = Path.GetFileName(filePath);
		string text3 = Path.Combine(text2, fileName + ".backup-" + text);
		if (!File.Exists(text3))
		{
			File.Copy(filePath, text3, overwrite: false);
		}
		try
		{
			foreach (string item in Directory.GetFiles(text2, fileName + ".backup-*").OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Skip(5))
			{
				File.Delete(item);
			}
		}
		catch
		{
		}
		return text3;
	}

	public static OwnSettingsInfo? FindOwnSettings()
	{
		return FindOwnSettings(GetSettingsPath(), GtaSettingsPresetMark.LoadState());
	}

	internal static OwnSettingsInfo? FindOwnSettings(string settingsPath, GtaSettingsPresetMark.Mark? state)
	{
		string text = settingsPath + ".mg-own";
		if (File.Exists(text) && LoadExistingSettings(text) != null)
		{
			return new OwnSettingsInfo(text, File.GetLastWriteTime(text));
		}
		string path = Path.GetDirectoryName(settingsPath) ?? string.Empty;
		string fileName = Path.GetFileName(settingsPath);
		if (!Directory.Exists(path))
		{
			return null;
		}
		foreach (string item in Directory.GetFiles(path, fileName + ".backup-*").OrderByDescending(Path.GetFileName, StringComparer.Ordinal))
		{
			XDocument xDocument = LoadExistingSettings(item);
			if (xDocument?.Root != null && !IsPresetDoc(xDocument, state))
			{
				return new OwnSettingsInfo(item, File.GetLastWriteTime(item));
			}
		}
		return null;
	}

	internal static bool IsPresetDoc(XDocument doc, GtaSettingsPresetMark.Mark? state)
	{
		GtaSettingsPresetMark.Mark mark = GtaSettingsPresetMark.ReadMark(doc) ?? state;
		if ((object)mark == null)
		{
			return false;
		}
		string text = GtaSettingsPresetMark.GraphicsHash(doc.Root);
		if (text != null)
		{
			return string.Equals(text, mark.GraphicsHash, StringComparison.Ordinal);
		}
		return false;
	}

	internal static void SaveOwnCopyIfOwn(string settingsPath, GtaSettingsPresetMark.Mark? state)
	{
		try
		{
			XDocument xDocument = LoadExistingSettings(settingsPath);
			if (xDocument?.Root != null && !IsPresetDoc(xDocument, state))
			{
				File.Copy(settingsPath, settingsPath + ".mg-own", overwrite: true);
				FeatureLog.Write("настройки", "свои настройки сохранены перед пресетом: " + settingsPath + ".mg-own");
			}
		}
		catch (Exception ex)
		{
			FeatureLog.Write("настройки", "свои настройки перед пресетом не сохранены: " + ex.Message);
		}
	}

	public Task<ApplyResult> RestoreOwnAsync(CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			try
			{
				GtaSettingsPresetMark.Mark state = GtaSettingsPresetMark.LoadState();
				ApplyResult applyResult = RestoreOwn(GetSettingsPath(), state);
				if (applyResult.Success)
				{
					GtaSettingsPresetMark.SaveState(null);
					ForMajesticProfile("свои настройки", (string p) => RestoreOwn(p, state));
				}
				return applyResult;
			}
			catch (Exception ex)
			{
				return Fail(DescribeFailure(ex, GetSettingsPath(), "error.unexpected"));
			}
		}, ct);
	}

	internal static ApplyResult RestoreOwn(string settingsPath, GtaSettingsPresetMark.Mark? state)
	{
		OwnSettingsInfo ownSettingsInfo = FindOwnSettings(settingsPath, state);
		if ((object)ownSettingsInfo == null)
		{
			return new ApplyResult(Success: false, Loc.T("error.settingsOwnNotFound"), settingsPath, null, GameWasRunning: false);
		}
		XDocument xDocument = LoadExistingSettings(ownSettingsInfo.SourcePath);
		if (xDocument?.Root == null)
		{
			return new ApplyResult(Success: false, Loc.T("error.settingsOwnNotFound"), settingsPath, null, GameWasRunning: false);
		}
		GtaSettingsPresetMark.StripMarks(xDocument);
		string backupPath = null;
		if (File.Exists(settingsPath))
		{
			FileAttributes attributes = File.GetAttributes(settingsPath);
			if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
			{
				File.SetAttributes(settingsPath, attributes & ~FileAttributes.ReadOnly);
			}
			backupPath = MakeBackup(settingsPath);
		}
		bool gameWasRunning = IsGameRunning();
		string text = settingsPath + ".hnt-tmp";
		try
		{
			xDocument.Save(text);
			if (File.Exists(settingsPath))
			{
				File.Delete(settingsPath);
			}
			File.Move(text, settingsPath);
		}
		catch (Exception ex)
		{
			if (File.Exists(text))
			{
				try
				{
					File.Delete(text);
				}
				catch
				{
				}
			}
			return new ApplyResult(Success: false, DescribeFailure(ex, settingsPath, "error.settingsXmlWriteFailed"), settingsPath, backupPath, gameWasRunning);
		}
		FeatureLog.Write("настройки", "возвращены свои настройки из " + ownSettingsInfo.SourcePath);
		return new ApplyResult(Success: true, null, settingsPath, backupPath, gameWasRunning);
	}

	public Task<ApplyResult> ResetToStockAsync(CancellationToken ct = default(CancellationToken))
	{
		return Task.Run(() =>
		{
			try
			{
				GtaSettingsPresetMark.Mark state = GtaSettingsPresetMark.LoadState();
				ApplyResult applyResult = ResetToStock(GetSettingsPath(), state);
				if (applyResult.Success)
				{
					GtaSettingsPresetMark.SaveState(null);
					ForMajesticProfile("стандартные", (string p) => ResetToStock(p, state));
				}
				return applyResult;
			}
			catch (Exception ex)
			{
				return Fail(DescribeFailure(ex, GetSettingsPath(), "error.unexpected"));
			}
		}, ct);
	}

	internal static ApplyResult ResetToStock(string settingsPath, GtaSettingsPresetMark.Mark? state)
	{
		if (!File.Exists(settingsPath))
		{
			return new ApplyResult(Success: true, null, settingsPath, null, IsGameRunning());
		}
		SaveOwnCopyIfOwn(settingsPath, state);
		FileAttributes attributes = File.GetAttributes(settingsPath);
		if ((attributes & FileAttributes.ReadOnly) == FileAttributes.ReadOnly)
		{
			File.SetAttributes(settingsPath, attributes & ~FileAttributes.ReadOnly);
		}
		string backupPath = MakeBackup(settingsPath);
		bool gameWasRunning = IsGameRunning();
		try
		{
			File.Delete(settingsPath);
		}
		catch (Exception ex)
		{
			return new ApplyResult(Success: false, DescribeFailure(ex, settingsPath, "error.settingsXmlWriteFailed"), settingsPath, backupPath, gameWasRunning);
		}
		FeatureLog.Write("настройки", "settings.xml убран: игра создаст стандартные настройки при запуске");
		return new ApplyResult(Success: true, null, settingsPath, backupPath, gameWasRunning);
	}

	private static ApplyResult Fail(string message)
	{
		return new ApplyResult(Success: false, message, GetSettingsPath(), null, GameWasRunning: false);
	}
}
