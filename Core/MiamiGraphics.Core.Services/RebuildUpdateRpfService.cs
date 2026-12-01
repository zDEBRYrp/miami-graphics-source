using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services;

public class RebuildUpdateRpfService
{
	private readonly InstalledModsService _journalService;

	private readonly CrossInjectBuilder _crossInjectBuilder;

	private static readonly JsonSerializerOptions ManifestJsonOptions = CreateManifestJsonOptions();

	public RebuildUpdateRpfService(InstalledModsService journalService)
	{
		_journalService = journalService;
		_crossInjectBuilder = new CrossInjectBuilder();
	}

	public bool Rebuild(string gtaPath)
	{
		InstalledModsJournal installedModsJournal = _journalService.Load();
		if (string.IsNullOrWhiteSpace(installedModsJournal.CleanUpdateRpfPath) || !File.Exists(installedModsJournal.CleanUpdateRpfPath))
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Rebuild] Чистый update.rpf не задан или не найден: " + installedModsJournal.CleanUpdateRpfPath);
			Console.WriteLine("[Rebuild] Задайте его в меню (пункт 7 → [P]).");
			Console.ResetColor();
			return false;
		}
		string text = Path.Combine(gtaPath, "update", "update.rpf");
		if (!TryRestoreCleanUpdateRpf(installedModsJournal.CleanUpdateRpfPath, text))
		{
			return false;
		}
		if (File.Exists(text))
		{
			installedModsJournal.LastUpdateRpfSize = new FileInfo(text).Length;
			installedModsJournal.LastRebuiltAt = DateTime.Now;
			_journalService.Save(installedModsJournal);
		}
		if (installedModsJournal.ActiveMods.Count == 0)
		{
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine("[Rebuild] Активных модов нет - update.rpf возвращён в чистое состояние.");
			Console.ResetColor();
			return true;
		}
		RpfInjectEngine injector = new RpfInjectEngine(gtaPath);
		int num = 0;
		foreach (InstalledModRecord item in installedModsJournal.ActiveMods.OrderBy((InstalledModRecord r) => r.InstalledAt))
		{
			Console.ForegroundColor = ConsoleColor.Cyan;
			Console.WriteLine($"\n[Rebuild] ━━━ Применяю: {item.ReduxName} ({item.Id}) ━━━");
			Console.ResetColor();
			if (!Directory.Exists(item.BasePatchPath))
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("[Rebuild] SKIP: BasePatchPath не существует: " + item.BasePatchPath);
				Console.ResetColor();
				continue;
			}
			if (!File.Exists(Path.Combine(item.BasePatchPath, "manifest.json")))
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("[Rebuild] SKIP: manifest.json не найден в " + item.BasePatchPath);
				Console.ResetColor();
				continue;
			}
			try
			{
				ApplyOneMod(injector, gtaPath, item);
				num++;
			}
			catch (Exception ex)
			{
				Console.ForegroundColor = ConsoleColor.Red;
				Console.WriteLine("[Rebuild] ОШИБКА на моде " + item.ReduxName + ": " + ex.Message);
				Console.WriteLine(ex.StackTrace);
				Console.ResetColor();
			}
		}
		if (installedModsJournal.ActiveGunpack != null || installedModsJournal.Hntgraph.SelectedGuns.Count > 0)
		{
			Console.ForegroundColor = ConsoleColor.Cyan;
			Console.WriteLine("\n[Rebuild] ━━━ Gunpack + Hntgraph ━━━");
			Console.ResetColor();
			if (!new GunpackBuilderService().RebuildTargetDlc(gtaPath, installedModsJournal, _journalService))
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("[Rebuild] WARN: RebuildTargetDlc не удался.");
				Console.ResetColor();
			}
		}
		if (File.Exists(text))
		{
			installedModsJournal.LastUpdateRpfSize = new FileInfo(text).Length;
			installedModsJournal.LastRebuiltAt = DateTime.Now;
			_journalService.Save(installedModsJournal);
		}
		Console.ForegroundColor = ConsoleColor.Green;
		Console.WriteLine($"\n[Rebuild] Готово. Применено: {num}/{installedModsJournal.ActiveMods.Count}");
		Console.ResetColor();
		return num > 0;
	}

	private bool TryRestoreCleanUpdateRpf(string cleanPath, string targetUpdateRpfPath)
	{
		try
		{
			Console.WriteLine("[Rebuild] Восстанавливаю чистый update.rpf из: " + cleanPath);
			if (File.Exists(targetUpdateRpfPath))
			{
				string text = Path.Combine(Path.GetDirectoryName(targetUpdateRpfPath), "_backup_before_rebuild");
				Directory.CreateDirectory(text);
				string text2 = Path.Combine(text, $"{DateTime.Now:yyyyMMdd_HHmmss}_update.rpf");
				File.Copy(targetUpdateRpfPath, text2, overwrite: true);
				Console.WriteLine("[Rebuild] Backup старого: " + text2);
			}
			File.Copy(cleanPath, targetUpdateRpfPath, overwrite: true);
			Console.WriteLine($"[Rebuild] Чистый update.rpf восстановлен ({new FileInfo(targetUpdateRpfPath).Length / 1024 / 1024} МБ).");
			return true;
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Rebuild] ОШИБКА при восстановлении: " + ex.Message);
			Console.ResetColor();
			return false;
		}
	}

	private void ApplyOneMod(RpfInjectEngine injector, string gtaPath, InstalledModRecord record)
	{
		string basePatchPath = record.BasePatchPath;
		string patchPathForInject = basePatchPath;
		DiffManifest manifest = null;
		bool hasWorkingCopy = false;
		if (record.Customizations.CrossInjectDonors.Count > 0)
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			foreach (CrossInjectDonorRef crossInjectDonor in record.Customizations.CrossInjectDonors)
			{
				if (Directory.Exists(crossInjectDonor.DonorBasePatchPath))
				{
					dictionary[crossInjectDonor.Component] = crossInjectDonor.DonorBasePatchPath;
				}
				else
				{
					Console.WriteLine("[Rebuild] WARN: donor недоступен (" + crossInjectDonor.Component + "): " + crossInjectDonor.DonorBasePatchPath);
				}
			}
			if (dictionary.Count > 0)
			{
				patchPathForInject = _crossInjectBuilder.BuildCrossInjectedPatch(basePatchPath, dictionary);
				hasWorkingCopy = true;
				manifest = LoadManifest(patchPathForInject);
			}
		}
		if (record.Customizations.Minimap != null)
		{
			EnsureWorkingCopy(basePatchPath, ref patchPathForInject, ref manifest, ref hasWorkingCopy);
			MinimapCustomization minimap = record.Customizations.Minimap;
			string customHitmarkerPath = ((!string.IsNullOrWhiteSpace(minimap.HitmarkerPath) && File.Exists(minimap.HitmarkerPath)) ? minimap.HitmarkerPath : null);
			new MinimapBuilderService().Customize(patchPathForInject, manifest, gtaPath, minimap.HealthR, minimap.HealthG, minimap.HealthB, minimap.ArmourR, minimap.ArmourG, minimap.ArmourB, customHitmarkerPath);
			SaveManifest(patchPathForInject, manifest);
		}
		if (record.Customizations.Tracers != null)
		{
			TracerCustomization tracers = record.Customizations.Tracers;
			if (string.IsNullOrWhiteSpace(tracers.ModelDirectory) || !Directory.Exists(tracers.ModelDirectory))
			{
				Console.WriteLine("[Rebuild] WARN: Tracers ModelDirectory недоступен: " + tracers.ModelDirectory + ". Skip tracers.");
			}
			else
			{
				EnsureWorkingCopy(basePatchPath, ref patchPathForInject, ref manifest, ref hasWorkingCopy);
				new TracerBuilderService().Customize(new TracerCustomizationRequest
				{
					Scenario = TracerScenario.MasterTexture,
					PatchRootDirectory = patchPathForInject,
					Manifest = manifest,
					GtaRootPath = gtaPath,
					Red = tracers.Red,
					Green = tracers.Green,
					Blue = tracers.Blue,
					ModelDirectory = tracers.ModelDirectory
				});
				SaveManifest(patchPathForInject, manifest);
			}
		}
		if (record.Customizations.Arena != null && Directory.Exists(record.Customizations.Arena.DonorBasePatchPath))
		{
			EnsureWorkingCopy(basePatchPath, ref patchPathForInject, ref manifest, ref hasWorkingCopy);
			if (new ArenaTransferService().Transfer(new ArenaTransferRequest
			{
				RecipientPatchRoot = patchPathForInject,
				RecipientManifest = manifest,
				DonorPatchRoot = record.Customizations.Arena.DonorBasePatchPath
			}).Success)
			{
				SaveManifest(patchPathForInject, manifest);
			}
		}
		Console.WriteLine("[Rebuild] Inject: " + patchPathForInject);
		if (!injector.InjectPatch(patchPathForInject))
		{
			throw new Exception(string.IsNullOrWhiteSpace(injector.LastError) ? Loc.T("error.injectPatchFalseFor", ("reduxName", record.ReduxName)) : injector.LastError);
		}
	}

	private void EnsureWorkingCopy(string basePatchPath, ref string patchPathForInject, ref DiffManifest? manifest, ref bool hasWorkingCopy)
	{
		if (!hasWorkingCopy || manifest == null)
		{
			patchPathForInject = _crossInjectBuilder.CreateWorkingPatchCopy(basePatchPath);
			manifest = LoadManifest(patchPathForInject);
			hasWorkingCopy = true;
			Console.WriteLine("[Rebuild] Создана рабочая копия патча: " + patchPathForInject);
		}
	}

	private static DiffManifest LoadManifest(string patchRootDirectory)
	{
		string text = Path.Combine(patchRootDirectory, "manifest.json");
		return JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(text), ManifestJsonOptions) ?? throw new InvalidOperationException("manifest.json: " + text);
	}

	private static void SaveManifest(string patchRootDirectory, DiffManifest manifest)
	{
		PatchCustomizationSupport.RecalculateTotalPatchSize(manifest);
		File.WriteAllText(Path.Combine(patchRootDirectory, "manifest.json"), JsonSerializer.Serialize(manifest, ManifestJsonOptions));
	}

	private static JsonSerializerOptions CreateManifestJsonOptions()
	{
		return new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		};
	}
}
