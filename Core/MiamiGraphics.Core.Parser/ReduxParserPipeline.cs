using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.System;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Parser;

public class ReduxParserPipeline
{
	private readonly string _resultBaseDir = WorkDirDefaults.ResultBaseDir;

	public string ParseRedux(string cleanRpfPath, string moddedRpfPath, string reduxName)
	{
		Console.WriteLine();
		Console.WriteLine("[Pipeline] Начинаем разбор редукса: " + reduxName);
		int num = 0;
		int num2 = 0;
		try
		{
			if (GTA5Constants.PC_NG_KEYS != null)
			{
				num2 = GTA5Constants.PC_NG_KEYS.Length;
				for (int i = 0; i < num2; i++)
				{
					byte[] array = GTA5Constants.PC_NG_KEYS[i];
					if (array != null && array.Length != 0)
					{
						num++;
					}
				}
			}
		}
		catch
		{
		}
		Console.WriteLine($"[Pipeline] NG keys loaded: {num}/{num2}");
		if (num == 0)
		{
			Console.WriteLine("[Pipeline] WARNING: NO NG keys loaded. Decryption will be skipped (RpfDiffEngine guard).");
			Console.WriteLine("[Pipeline] Working dir: " + AppDomain.CurrentDomain.BaseDirectory);
		}
		string text = DateTime.Now.ToString("yyyyMMdd_HHmmss");
		string text2 = Path.Combine(_resultBaseDir, "Redux_" + reduxName + "_" + text);
		string patchDir = Path.Combine(text2, "patch_files");
		Directory.CreateDirectory(text2);
		Directory.CreateDirectory(patchDir);
		DiffManifest diffManifest = new DiffManifest
		{
			ReduxName = reduxName,
			ParsedAt = DateTime.Now
		};
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(cleanRpfPath);
		using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(moddedRpfPath);
		ContentXmlInfo contentXmlInfo = new ContentXmlAnalyzer().AnalyzeFromArchive(rageArchiveWrapper2.Root);
		if (!string.IsNullOrEmpty(contentXmlInfo.ParseError))
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[Pipeline] ВНИМАНИЕ: " + contentXmlInfo.ParseError + ". Компоненты редукса не будут обнаружены из content.xml - проверь редукс!");
			Console.ResetColor();
		}
		RpfDiffEngine rpfDiffEngine = new RpfDiffEngine();
		Console.WriteLine("[Pipeline] Запуск движка сравнения...");
		rpfDiffEngine.CompareDirectories(rageArchiveWrapper.Root, rageArchiveWrapper2.Root, "", patchDir, diffManifest.Actions);
		ComponentScanner componentScanner = new ComponentScanner();
		Console.WriteLine("[Pipeline] Сканирование компонентов...");
		ResolvedComponentMap resolvedComponentMap = componentScanner.BuildResolvedComponentMap(rageArchiveWrapper2.Root, contentXmlInfo);
		ComponentInfo componentInfo = ArenaComponentDetector.Detect(rageArchiveWrapper2.Root, contentXmlInfo);
		if (componentInfo.IsFound)
		{
			resolvedComponentMap.Components["arena"] = componentInfo;
			Console.WriteLine("[Pipeline] Компонент 'arena' зарегистрирован: " + string.Join(", ", componentInfo.InternalPaths));
		}
		ComponentInfo componentInfo2 = ArmorComponentDetector.Detect(rageArchiveWrapper2.Root, contentXmlInfo);
		if (componentInfo2.IsFound)
		{
			resolvedComponentMap.Components["armor"] = componentInfo2;
			Console.WriteLine("[Pipeline] Компонент 'armor' зарегистрирован: " + string.Join(", ", componentInfo2.InternalPaths));
		}
		List<string> list = MinimapFontLinker.AttachCustomFonts(resolvedComponentMap, diffManifest.Actions);
		if (list.Count > 0)
		{
			Console.WriteLine($"[Pipeline] К minimap привязаны кастомные шрифты ({list.Count}): {string.Join(", ", list)}");
		}
		diffManifest.TotalPatchSize = diffManifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		VectorMapInfo data;
		try
		{
			Console.WriteLine("[Pipeline] Поиск векторной карты...");
			data = VectorMapDetector.Detect(rageArchiveWrapper2.Root, rageArchiveWrapper.Root, contentXmlInfo, diffManifest.Actions);
		}
		catch (Exception)
		{
			data = new VectorMapInfo();
		}
		ReduxShipsInfo reduxShipsInfo = null;
		try
		{
			Console.WriteLine("[Pipeline] Что везёт редукс...");
			ShipsScanResult shipsScanResult = ReduxShipsScanner.ScanLocalPatch(diffManifest.Actions, patchDir, ReduxShipsScanner.ReadArchiveFile(rageArchiveWrapper2.Root, "content.xml"), ReduxShipsScanner.ReadArchiveFile(rageArchiveWrapper2.Root, "common/data/levels/gta5/images.meta"), contentXmlInfo);
			reduxShipsInfo = shipsScanResult.Ships;
			foreach (string item in shipsScanResult.Errors.Take(10))
			{
				_ = item;
			}
		}
		catch (Exception)
		{
		}
		CoverRiskInfo coverRiskInfo = null;
		try
		{
			Console.WriteLine("[Pipeline] Опасные правки укрытий...");
			CoverRiskScanner.Collector collector = new CoverRiskScanner.Collector();
			coverRiskInfo = CoverRiskScanner.ScanPatch(diffManifest.Actions, (PatchAction a) =>
			{
				string text3 = (a.TargetPath ?? "").Replace('\\', '/').TrimStart('/');
				string path = Path.Combine(patchDir, text3.Replace('/', Path.DirectorySeparatorChar));
				return (!File.Exists(path)) ? null : new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536);
			}, ReduxShipsScanner.ReadArchiveFile(rageArchiveWrapper2.Root, "content.xml"), ReduxShipsScanner.ReadArchiveFile(rageArchiveWrapper2.Root, "common/data/levels/gta5/images.meta"), collector);
			foreach (string item2 in collector.Errors.Take(10))
			{
				_ = item2;
			}
			if (coverRiskInfo.Objects.Count > 0)
			{
				Console.WriteLine("[Pipeline] Опасные правки укрытий: " + string.Join(", ", coverRiskInfo.Objects.Select((CoverRiskObject o) => o.Name + " (" + string.Join("+", o.How) + ")")));
			}
		}
		catch (Exception)
		{
		}
		SaveJson(Path.Combine(text2, "manifest.json"), diffManifest);
		SaveJson(Path.Combine(text2, "content_info.json"), contentXmlInfo);
		SaveJson(Path.Combine(text2, "component_map.json"), resolvedComponentMap);
		SaveJson(Path.Combine(text2, "vector_map.json"), data);
		if (reduxShipsInfo != null)
		{
			SaveJson(Path.Combine(text2, "ships.json"), reduxShipsInfo);
		}
		if (coverRiskInfo != null)
		{
			SaveJson(Path.Combine(text2, "cover_risk.json"), coverRiskInfo);
		}
		Console.WriteLine("[Pipeline] Экспорт компонентов...");
		new ComponentExportService().ExportResolvedComponents(text2, patchDir, rageArchiveWrapper2.Root, resolvedComponentMap);
		try
		{
			TracerComponentTextures.DumpForComponent(text2, resolvedComponentMap);
		}
		catch (Exception)
		{
		}
		try
		{
			if (TracerLodGate.TagComponent(text2, resolvedComponentMap))
			{
				SaveJson(Path.Combine(text2, "component_map.json"), resolvedComponentMap);
			}
		}
		catch (Exception)
		{
		}
		try
		{
			ArmorGlbExporter.TryExportArmorGlb(text2, rageArchiveWrapper2.Root, resolvedComponentMap);
		}
		catch (Exception)
		{
		}
		Console.WriteLine("[Pipeline] Успех! Результат: " + text2);
		Console.WriteLine($"[Pipeline] Изменений: {diffManifest.Actions.Count}, Вес: {diffManifest.TotalPatchSize / 1024 / 1024} MB");
		return text2;
	}

	private void SaveJson(string path, object data)
	{
		string contents = JsonSerializer.Serialize(data, new JsonSerializerOptions
		{
			WriteIndented = true
		});
		File.WriteAllText(path, contents);
	}
}
