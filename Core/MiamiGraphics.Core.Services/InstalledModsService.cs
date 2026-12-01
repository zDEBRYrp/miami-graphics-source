using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MiamiGraphics.Core.Services;

public class InstalledModsService
{
	private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
	{
		PropertyNameCaseInsensitive = true,
		WriteIndented = true,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public string JournalPath { get; }

	public InstalledModsService(string? customPath = null)
	{
		if (!string.IsNullOrWhiteSpace(customPath))
		{
			JournalPath = customPath;
			return;
		}
		string path = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;
		JournalPath = Path.Combine(path, "installed_mods.json");
	}

	public InstalledModsJournal Load()
	{
		try
		{
			if (!File.Exists(JournalPath))
			{
				return new InstalledModsJournal();
			}
			string text = File.ReadAllText(JournalPath);
			if (string.IsNullOrWhiteSpace(text))
			{
				return new InstalledModsJournal();
			}
			return JsonSerializer.Deserialize<InstalledModsJournal>(text, JsonOpts) ?? new InstalledModsJournal();
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine("[InstalledMods] Не удалось прочитать " + JournalPath + ": " + ex.Message);
			Console.WriteLine("[InstalledMods] Создаю пустой журнал.");
			Console.ResetColor();
			return new InstalledModsJournal();
		}
	}

	public void Save(InstalledModsJournal journal)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(JournalPath);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			string contents = JsonSerializer.Serialize(journal, JsonOpts);
			File.WriteAllText(JournalPath, contents);
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[InstalledMods] ОШИБКА сохранения " + JournalPath + ": " + ex.Message);
			Console.ResetColor();
		}
	}

	public void RecordInstall(InstalledModRecord record, long updateRpfSizeAfter)
	{
		InstalledModsJournal installedModsJournal = Load();
		installedModsJournal.ActiveMods.Add(record);
		installedModsJournal.LastRebuiltAt = DateTime.Now;
		installedModsJournal.LastUpdateRpfSize = updateRpfSizeAfter;
		Save(installedModsJournal);
		Console.ForegroundColor = ConsoleColor.Cyan;
		Console.WriteLine($"[InstalledMods] + Записано: {record.ReduxName} ({record.Id})");
		Console.ResetColor();
	}

	public bool Deactivate(string id)
	{
		InstalledModsJournal installedModsJournal = Load();
		InstalledModRecord installedModRecord = installedModsJournal.ActiveMods.FirstOrDefault((InstalledModRecord r) => string.Equals(r.Id, id, StringComparison.OrdinalIgnoreCase));
		if (installedModRecord == null)
		{
			return false;
		}
		installedModsJournal.ActiveMods.Remove(installedModRecord);
		installedModsJournal.InactiveHistory.Add(installedModRecord);
		Save(installedModsJournal);
		return true;
	}

	public string? CheckManualTamper(string currentUpdateRpfPath, long toleranceBytes = 1048576L)
	{
		if (!File.Exists(currentUpdateRpfPath))
		{
			return null;
		}
		InstalledModsJournal installedModsJournal = Load();
		if (installedModsJournal.LastUpdateRpfSize <= 0)
		{
			return null;
		}
		long length = new FileInfo(currentUpdateRpfPath).Length;
		long num = Math.Abs(length - installedModsJournal.LastUpdateRpfSize);
		if (num <= toleranceBytes)
		{
			return null;
		}
		return $"Размер update.rpf изменился с момента последней установки.\n  Было:   {installedModsJournal.LastUpdateRpfSize:N0} байт ({(double)installedModsJournal.LastUpdateRpfSize / 1024.0 / 1024.0:F1} МБ)\n  Сейчас: {length:N0} байт ({(double)length / 1024.0 / 1024.0:F1} МБ)\n  Разница: {num:N0} байт. Возможно, были ручные изменения.\n  При пересборке они будут затёрты.";
	}
}
