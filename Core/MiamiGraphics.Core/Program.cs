using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services;
using MiamiGraphics.Core.System;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core;

internal class Program
{
	private static readonly string TracerModelsRoot = ResolveTracerModelsRoot();

	private static readonly string ResultBaseDir = CrossInjectBuilder.ResultBaseDir;

	private static readonly string[] CrossInjectComponentNames = new string[6] { "minimap", "map", "crosshair", "tracers", "bloodfx", "timecycle" };

	private static readonly JsonSerializerOptions ManifestJsonOptions = CreateManifestJsonOptions();

	private static string gtaPath = "";

	private static string lastResultFolder = "";

	private static string ResolveTracerModelsRoot()
	{
		string text = Path.Combine(AppContext.BaseDirectory, "additionals", "tracers");
		if (Directory.Exists(text))
		{
			return text;
		}
		string text2 = AppContext.BaseDirectory;
		for (int i = 0; i < 8; i++)
		{
			if (string.IsNullOrEmpty(text2))
			{
				break;
			}
			string text3 = Path.Combine(text2, "additionals", "tracers");
			if (Directory.Exists(text3))
			{
				return text3;
			}
			text2 = Path.GetDirectoryName(text2);
		}
		string text4 = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "additionals", "tracers");
		if (Directory.Exists(text4))
		{
			return text4;
		}
		return string.Empty;
	}

	private static async Task Main(string[] args)
	{
		ElevatedFolders.AllowDevLookups = true;
		Console.Title = "HUNTER GRAPHICS | Core Engine Pipeline";
		Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
		try
		{
			LoadKeys();
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("\n[FATAL] Программа не может продолжить работу без ключей GTA 5.");
			Console.WriteLine(ex.Message);
			Console.ResetColor();
			Console.ReadKey();
			return;
		}
		if (args.Length >= 3 && args[0] == "render-whitelist")
		{
			await WhitelistRenderTool.RunAsync(args[1], args[2]);
			return;
		}
		if (args.Length >= 3 && args[0] == "render-explicit")
		{
			await WhitelistRenderTool.RunExplicitAsync(args[1], args[2]);
			return;
		}
		if (args.Length >= 3 && args[0] == "render-glb")
		{
			Console.WriteLine((await GlbToPngRenderer.RenderAsync(args[1], args[2])) ? ("OK " + args[2]) : "FAIL");
			return;
		}
		if (args.Length >= 4 && args[0] == "convert-ydr")
		{
			List<string> list = (from p in Directory.EnumerateFiles(args[3], "*.ytd")
				orderby p.Contains("+hi", StringComparison.OrdinalIgnoreCase) ? 1 : 0
				select p).ToList();
			Console.WriteLine($"convert-ydr: {list.Count} ytd");
			Console.WriteLine((await YdrToGltfConverter.ConvertAsync(args[1], args[2], list)) ? ("OK " + args[2]) : "FAIL");
			return;
		}
		while (true)
		{
			Console.Clear();
			DrawHeader();
			DrawSessionStatus();
			Console.WriteLine("--------------------------------------------------");
			Console.WriteLine(" 1. [INIT]   Найти GTA 5 и видеокарту");
			Console.WriteLine(" 2. [BACKUP] Проверить хеши и создать бекапы");
			Console.WriteLine(" 3. [PARSER] Спарсить Redux (создать патч-дифф)");
			Console.WriteLine(" 4. [INJECT] Заинжектить патч в игру");
			Console.WriteLine(" 5. [CLEAN]  Очистить папку с результатами");
			Console.WriteLine(" 6. [LIST]   Список доступных редуксов");
			Console.WriteLine("--------------------------------------------------");
			Console.WriteLine(" 7. [MODS]   Установленные моды (список)");
			Console.WriteLine(" 8. [REBUILD] Пересобрать update.rpf из активных модов");
			Console.WriteLine(" 9. [GUNPACK] Ганпаки (парсинг и установка)");
			Console.WriteLine("10. YDR → GLB (weapon)");
			Console.WriteLine("11. YDR Inspector (диагностика)");
			Console.WriteLine("12. GLB → PNG (preview)");
			Console.WriteLine("13. Применить low-настройки GTA V");
			Console.WriteLine("--------------------------------------------------");
			Console.WriteLine(" 0. Выход");
			Console.Write("\n Выберите действие: ");
			string text = Console.ReadLine()?.Trim() ?? "";
			Console.WriteLine();
			if (text != null)
			{
				switch (text.Length)
				{
				case 1:
					switch (text[0])
					{
					case '1':
						RunInitialization();
						break;
					case '2':
						RunBackupService();
						break;
					case '3':
						RunParserPipeline();
						break;
					case '4':
						RunInjector();
						break;
					case '5':
						ClearResultFolders();
						break;
					case '6':
						PrintAvailableReduxes();
						break;
					case '7':
						RunShowInstalledMods();
						break;
					case '8':
						RunRebuildUpdateRpf();
						break;
					case '9':
						RunGunpackMenu();
						break;
					case '0':
						return;
					}
					break;
				case 2:
					switch (text[1])
					{
					case '0':
						if (text == "10")
						{
							Console.Write("Путь к YDR файлу: ");
							string text5 = Console.ReadLine()?.Trim().Trim('"');
							if (string.IsNullOrWhiteSpace(text5) || !File.Exists(text5))
							{
								Console.WriteLine("Файл не найден.");
								break;
							}
							string text6 = Path.ChangeExtension(text5, ".glb");
							Console.WriteLine("Конвертация: " + text5);
							Console.WriteLine("Вывод:       " + text6);
							Console.WriteLine((await YdrToGltfConverter.ConvertAsync(text5, text6)) ? "✓ Готово" : "✗ Ошибка (см. лог выше)");
						}
						break;
					case '1':
						if (text == "11")
						{
							Console.Write("Путь к YDR файлу для инспекции: ");
							string text7 = Console.ReadLine()?.Trim().Trim('"');
							if (string.IsNullOrWhiteSpace(text7) || !File.Exists(text7))
							{
								Console.WriteLine("Файл не найден.");
							}
							else
							{
								Console.WriteLine("Отчёт: " + await YdrInspector.InspectAndSaveAsync(text7));
							}
						}
						break;
					case '2':
						if (text == "12")
						{
							Console.Write("Путь к GLB файлу: ");
							string text3 = Console.ReadLine()?.Trim().Trim('"');
							if (string.IsNullOrWhiteSpace(text3) || !File.Exists(text3))
							{
								Console.WriteLine("Файл не найден.");
								break;
							}
							string text4 = Path.ChangeExtension(text3, ".png");
							Console.WriteLine("Рендер: " + text3);
							Console.WriteLine("Вывод:  " + text4);
							Console.WriteLine((await GlbToPngRenderer.RenderAsync(text3, text4)) ? "✓ PNG готов" : "✗ Ошибка рендера");
						}
						break;
					case '3':
						if (text == "13")
						{
							Console.WriteLine("Целевой settings.xml: " + GtaSettingsService.GetSettingsPath());
							Console.Write("Путь к source low-XML: ");
							string text2 = Console.ReadLine()?.Trim().Trim('"');
							if (string.IsNullOrWhiteSpace(text2) || !File.Exists(text2))
							{
								Console.WriteLine("Файл не найден.");
							}
							else
							{
								Console.WriteLine((await GtaSettingsService.ApplyLowSettingsAsync(text2)) ? "✓ Применено" : "✗ Ошибка");
							}
						}
						break;
					}
					break;
				}
			}
			Console.WriteLine("\nНажмите любую клавишу для возврата в меню...");
			Console.ReadKey();
		}
	}

	private static void LoadKeys()
	{
		Console.WriteLine("[INIT] Загрузка GTA5 ключей...");
		List<string> list = new List<string>
		{
			Path.Combine(AppContext.BaseDirectory, "additionals", "keys"),
			Path.Combine(AppContext.BaseDirectory, "additionals"),
			Path.Combine(AppContext.BaseDirectory, "keys")
		};
		string text = AppContext.BaseDirectory;
		for (int i = 0; i < 8; i++)
		{
			if (string.IsNullOrEmpty(text))
			{
				break;
			}
			list.Add(Path.Combine(text, "additionals", "keys"));
			list.Add(Path.Combine(text, "additionals"));
			text = Path.GetDirectoryName(text);
		}
		list.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "additionals", "keys"));
		foreach (string item in list)
		{
			try
			{
				GTA5Constants.LoadFromPath(item);
				Console.WriteLine("[INIT] Ключи загружены из " + item);
				return;
			}
			catch
			{
				Console.WriteLine("[WARN] Не удалось загрузить ключи из " + item);
			}
		}
		throw new Exception("Не удалось найти ключи ни по одному из путей: " + string.Join(", ", list));
	}

	private static void DrawHeader()
	{
		Console.ForegroundColor = ConsoleColor.Cyan;
		Console.WriteLine("  _    _ _    _ _   _ _______ ______ _____  ");
		Console.WriteLine(" | |  | | |  | | \\ | |__   __|  ____|  __ \\ ");
		Console.WriteLine(" | |__| | |  | |  \\| |  | |  | |__  | |__) |");
		Console.WriteLine(" |  __  | |  | | . ` |  | |  |  __| |  _  / ");
		Console.WriteLine(" | |  | | |__| | |\\  |  | |  | |____| | \\ \\ ");
		Console.WriteLine(" |_|  |_|\\____/|_| \\_|  |_|  |______|_|  \\_\\");
		Console.ResetColor();
		Console.WriteLine("\n          PROJECT: HUNTER GRAPHICS");
		Console.WriteLine("==================================================");
	}

	private static void DrawSessionStatus()
	{
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine(" [!] Путь к GTA V: НЕ ОПРЕДЕЛЕН (выполните пункт 1)");
		}
		else
		{
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine(" [OK] GTA V: " + gtaPath);
		}
		Console.ResetColor();
		if (!string.IsNullOrWhiteSpace(lastResultFolder))
		{
			Console.WriteLine(" [OK] Последний результат: " + lastResultFolder);
		}
	}

	private static void RunInitialization()
	{
		Console.WriteLine("[INIT] Поиск компонентов системы...");
		HardwareLocator hardwareLocator = new HardwareLocator();
		gtaPath = hardwareLocator.FindGtaPath();
		string text = hardwareLocator.FindGpuName();
		if (!string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("[SUCCESS] Игра найдена: " + gtaPath);
		}
		else
		{
			Console.WriteLine("[ERROR] Не удалось найти GTA 5 автоматически.");
		}
		Console.WriteLine("[INFO] Видеокарта: " + text);
	}

	private static void RunBackupService()
	{
		Console.WriteLine("[BACKUP] CLI backup is no longer supported here. Run the Shell UI.");
	}

	private static void RunParserPipeline()
	{
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("Ошибка: сначала укажите путь к GTA.");
			return;
		}
		Console.Write("Введите название мода (например, Redux_TestMod): ");
		string text = Console.ReadLine();
		if (string.IsNullOrWhiteSpace(text))
		{
			text = "MyReduxMod";
		}
		string text2 = Path.Combine(gtaPath, "update\\update.rpf");
		Console.Write("Введите путь к модифицированному update.rpf: ");
		string text3 = Console.ReadLine();
		if (!File.Exists(text2) || string.IsNullOrWhiteSpace(text3) || !File.Exists(text3))
		{
			Console.WriteLine("[ERROR] Файлы архивов не найдены. Проверьте пути.");
			return;
		}
		Console.WriteLine("[PARSER] Запуск процесса сравнения и анализа...");
		lastResultFolder = new ReduxParserPipeline().ParseRedux(text2, text3, text);
	}

	private static void RunInjector()
	{
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("Ошибка: сначала укажите путь к GTA.");
			return;
		}
		try
		{
			InstalledModsService installedModsService = new InstalledModsService();
			string currentUpdateRpfPath = Path.Combine(gtaPath, "update", "update.rpf");
			string text = installedModsService.CheckManualTamper(currentUpdateRpfPath, 1048576L);
			if (!string.IsNullOrWhiteSpace(text))
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("\n[WARN] " + text);
				Console.ResetColor();
			}
		}
		catch
		{
		}
		ModCustomizations modCustomizations = new ModCustomizations();
		CrossInjectBuilder crossInjectBuilder = new CrossInjectBuilder();
		string text2 = SelectBaseRedux(crossInjectBuilder);
		if (string.IsNullOrWhiteSpace(text2))
		{
			return;
		}
		string patchPathForInject = text2;
		bool hasWorkingCopy = false;
		DiffManifest manifest = null;
		Dictionary<string, string> dictionary = AskCrossInjectSelections(crossInjectBuilder, text2);
		if (dictionary.Count > 0)
		{
			patchPathForInject = crossInjectBuilder.BuildCrossInjectedPatch(text2, dictionary);
			hasWorkingCopy = true;
			manifest = LoadManifest(patchPathForInject);
			Console.WriteLine("[CrossInject] Собран объединенный патч: " + patchPathForInject);
			foreach (KeyValuePair<string, string> item in dictionary)
			{
				modCustomizations.CrossInjectDonors.Add(new CrossInjectDonorRef
				{
					Component = item.Key,
					DonorBasePatchPath = item.Value
				});
			}
		}
		try
		{
			if (AskYesNo("Хотите кастомизировать миникарту? (y/n): "))
			{
				EnsureWorkingPatchCopy(crossInjectBuilder, text2, ref patchPathForInject, ref manifest, ref hasWorkingCopy);
				var (healthR, healthG, healthB) = ReadRgb("Введите RGB для Health (например, 255,0,0): ");
				var (armourR, armourG, armourB) = ReadRgb("Введите RGB для Armour: ");
				Console.Write("Введите путь к PNG/GIF хитмаркеру (Enter = пропустить): ");
				string text3 = Console.ReadLine();
				if (string.IsNullOrWhiteSpace(text3))
				{
					text3 = null;
				}
				if (!string.IsNullOrWhiteSpace(text3) && !File.Exists(text3))
				{
					Console.WriteLine("[MinimapBuilder] Файл хитмаркера не найден. Кастомный хитмаркер будет пропущен.");
					text3 = null;
				}
				new MinimapBuilderService().Customize(patchPathForInject, manifest, gtaPath, healthR, healthG, healthB, armourR, armourG, armourB, text3);
				SaveManifest(patchPathForInject, manifest);
				modCustomizations.Minimap = new MinimapCustomization
				{
					HealthR = healthR,
					HealthG = healthG,
					HealthB = healthB,
					ArmourR = armourR,
					ArmourG = armourG,
					ArmourB = armourB,
					HitmarkerPath = text3
				};
			}
			if (AskYesNo("Хотите кастомизировать трейсеры? (y/n): "))
			{
				string text4 = SelectTracerModelDirectory();
				if (!string.IsNullOrWhiteSpace(text4))
				{
					EnsureWorkingPatchCopy(crossInjectBuilder, text2, ref patchPathForInject, ref manifest, ref hasWorkingCopy);
					var (red, green, blue) = ReadRgb("Введите RGB для трейсера: ");
					new TracerBuilderService().Customize(new TracerCustomizationRequest
					{
						Scenario = TracerScenario.MasterTexture,
						PatchRootDirectory = patchPathForInject,
						Manifest = manifest,
						GtaRootPath = gtaPath,
						Red = red,
						Green = green,
						Blue = blue,
						ModelDirectory = text4
					});
					SaveManifest(patchPathForInject, manifest);
					modCustomizations.Tracers = new TracerCustomization
					{
						Scenario = "MasterTexture",
						ModelDirectory = text4,
						Red = red,
						Green = green,
						Blue = blue
					};
					YptHashDiagnostic.Separator("AFTER TracerBuilder.Customize");
					string physicalPath = Path.Combine(patchPathForInject, "patch_files", "x64", "patch", "data", "effects", "ptfx.rpf", "core.ypt");
					YptHashDiagnostic.DumpPhysicalFile("patch_files/.../core.ypt AFTER TracerBuilder", physicalPath);
				}
			}
			if (AskYesNo("Хотите перенести арену из другого редукса? (y/n): "))
			{
				EnsureWorkingPatchCopy(crossInjectBuilder, text2, ref patchPathForInject, ref manifest, ref hasWorkingCopy);
				string text5 = SelectArenaDonor(crossInjectBuilder, text2);
				if (!string.IsNullOrWhiteSpace(text5))
				{
					ArenaTransferResult arenaTransferResult = new ArenaTransferService().Transfer(new ArenaTransferRequest
					{
						RecipientPatchRoot = patchPathForInject,
						RecipientManifest = manifest,
						DonorPatchRoot = text5
					});
					if (arenaTransferResult.Success)
					{
						Console.ForegroundColor = ConsoleColor.Green;
						Console.WriteLine("[ArenaTransfer] " + arenaTransferResult.Message);
						foreach (string transferredFile in arenaTransferResult.TransferredFiles)
						{
							Console.WriteLine("[ArenaTransfer] + " + transferredFile);
						}
						Console.ResetColor();
						SaveManifest(patchPathForInject, manifest);
						modCustomizations.Arena = new ArenaCustomization
						{
							DonorBasePatchPath = text5
						};
					}
					else
					{
						Console.ForegroundColor = ConsoleColor.Red;
						Console.WriteLine("[ArenaTransfer] " + arenaTransferResult.Message);
						Console.ResetColor();
					}
				}
			}
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("[CUSTOMIZE] Ошибка кастомизации: " + ex.Message);
			Console.ResetColor();
			return;
		}
		Console.ForegroundColor = ConsoleColor.Red;
		Console.WriteLine("!!! ВНИМАНИЕ: Это действие изменит корневые архивы игры. Убедитесь, что сделан бекап. !!!");
		Console.ResetColor();
		if (!AskYesNo("Начать инжект мода? (y/n): "))
		{
			return;
		}
		YptHashDiagnostic.Separator("BEFORE INJECT");
		string physicalPath2 = Path.Combine(patchPathForInject, "patch_files", "x64", "patch", "data", "effects", "ptfx.rpf", "core.ypt");
		YptHashDiagnostic.DumpPhysicalFile("patch_files/.../core.ypt BEFORE inject", physicalPath2);
		Console.WriteLine("\n[INJECT] Вскрытие архивов и применение патча...");
		RpfInjectEngine rpfInjectEngine = new RpfInjectEngine(gtaPath);
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool flag = rpfInjectEngine.InjectPatch(patchPathForInject);
		stopwatch.Stop();
		if (flag)
		{
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine($"\n[SUCCESS] Мод успешно установлен за {stopwatch.ElapsedMilliseconds} мс. Хеши исправлены.");
			YptHashDiagnostic.Separator("AFTER INJECT (inside update.rpf)");
			string updateRpfPath = Path.Combine(gtaPath, "update", "update.rpf");
			YptHashDiagnostic.DumpInsideUpdateRpf("update.rpf/.../core.ypt AFTER inject", updateRpfPath, "x64/patch/data/effects/ptfx.rpf/core.ypt");
			UpdateRpfHealthCheck.Run(Path.Combine(gtaPath, "update", "update.rpf"));
			try
			{
				string text6 = Path.Combine(gtaPath, "update", "update.rpf");
				long updateRpfSizeAfter = (File.Exists(text6) ? new FileInfo(text6).Length : 0);
				string reduxName = Path.GetFileName(text2) ?? "unknown";
				InstalledModRecord record = new InstalledModRecord
				{
					ReduxName = reduxName,
					InstalledAt = DateTime.Now,
					BasePatchPath = text2,
					TotalPatchSizeBytes = (manifest?.TotalPatchSize ?? 0),
					ActionsCount = (manifest?.Actions.Count ?? 0),
					Customizations = modCustomizations
				};
				new InstalledModsService().RecordInstall(record, updateRpfSizeAfter);
			}
			catch (Exception ex2)
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine("[InstalledMods] WARN: не удалось записать журнал: " + ex2.Message);
				Console.ResetColor();
			}
		}
		else
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("\n[FAILED] Ошибка при инжекте.");
		}
		Console.ResetColor();
	}

	private static string? SelectBaseRedux(CrossInjectBuilder builder)
	{
		IReadOnlyList<ReduxPatchInfo> availableReduxes = builder.GetAvailableReduxes();
		if (availableReduxes.Count == 0)
		{
			Console.Write("Путь к папке патча (где лежит manifest.json): ");
			return ValidatePatchFolder(Console.ReadLine());
		}
		Console.WriteLine("[INJECT] Доступные редуксы:");
		for (int i = 0; i < availableReduxes.Count; i++)
		{
			Console.WriteLine($" {i + 1}. {availableReduxes[i].ReduxName} | {availableReduxes[i].FolderName} | {availableReduxes[i].ParsedAt:yyyy-MM-dd HH:mm:ss}");
		}
		Console.Write("Выберите базовый редукс по номеру или введите путь вручную: ");
		string text = Console.ReadLine();
		if (int.TryParse(text, out var result) && result >= 1 && result <= availableReduxes.Count)
		{
			return availableReduxes[result - 1].FolderPath;
		}
		return ValidatePatchFolder(text);
	}

	private static Dictionary<string, string> AskCrossInjectSelections(CrossInjectBuilder builder, string basePatchPath)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		if (!AskYesNo("Хотите импортировать компоненты из другого редукса? (y/n): "))
		{
			return dictionary;
		}
		string[] crossInjectComponentNames = CrossInjectComponentNames;
		foreach (string text in crossInjectComponentNames)
		{
			IReadOnlyList<ReduxPatchInfo> donorCandidates = builder.GetDonorCandidates(basePatchPath, text);
			if (donorCandidates.Count == 0)
			{
				Console.WriteLine("[CrossInject] Для компонента " + text + " доноры не найдены.");
				continue;
			}
			Console.WriteLine("\n[CrossInject] Доноры для " + text + ":");
			for (int j = 0; j < donorCandidates.Count; j++)
			{
				Console.WriteLine($" {j + 1}. {donorCandidates[j].ReduxName} | {donorCandidates[j].FolderName} | {donorCandidates[j].ParsedAt:yyyy-MM-dd HH:mm:ss}");
			}
			Console.WriteLine(" 0. Пропустить");
			Console.Write("Выберите донор для " + text + ": ");
			if (!int.TryParse(Console.ReadLine(), out var result) || result < 0 || result > donorCandidates.Count)
			{
				Console.WriteLine("[CrossInject] Компонент " + text + " пропущен: некорректный выбор.");
			}
			else if (result != 0)
			{
				dictionary[text] = donorCandidates[result - 1].FolderPath;
			}
		}
		return dictionary;
	}

	private static void EnsureWorkingPatchCopy(CrossInjectBuilder builder, string basePatchPath, ref string patchPathForInject, ref DiffManifest? manifest, ref bool hasWorkingCopy)
	{
		if (!hasWorkingCopy || manifest == null)
		{
			patchPathForInject = builder.CreateWorkingPatchCopy(basePatchPath);
			manifest = LoadManifest(patchPathForInject);
			hasWorkingCopy = true;
			Console.WriteLine("[PATCH] Создана рабочая копия патча: " + patchPathForInject);
		}
	}

	private static string? SelectArenaDonor(CrossInjectBuilder builder, string selfPatchRoot)
	{
		IReadOnlyList<ReduxPatchInfo> donorCandidates = builder.GetDonorCandidates(selfPatchRoot, "arena");
		if (donorCandidates.Count == 0)
		{
			Console.WriteLine("[ArenaTransfer] Доноры с компонентом 'arena' не найдены.");
			return null;
		}
		Console.WriteLine("[ArenaTransfer] Доступные редуксы-доноры с ареной:");
		for (int i = 0; i < donorCandidates.Count; i++)
		{
			Console.WriteLine($" {i + 1}. {donorCandidates[i].ReduxName} | {donorCandidates[i].FolderName} | {donorCandidates[i].ParsedAt:yyyy-MM-dd HH:mm:ss}");
		}
		Console.WriteLine(" 0. Отмена");
		Console.Write("Выберите донор: ");
		if (!int.TryParse(Console.ReadLine(), out var result) || result < 0 || result > donorCandidates.Count)
		{
			Console.WriteLine("[ArenaTransfer] Некорректный выбор.");
			return null;
		}
		if (result == 0)
		{
			return null;
		}
		return donorCandidates[result - 1].FolderPath;
	}

	private static string? SelectTracerModelDirectory()
	{
		if (!Directory.Exists(TracerModelsRoot))
		{
			Console.WriteLine("[TracerBuilder] Папка с моделями не найдена: " + TracerModelsRoot);
			return null;
		}
		string[] array = Directory.GetDirectories(TracerModelsRoot).OrderBy((string path) => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase).ToArray();
		if (array.Length == 0)
		{
			Console.WriteLine("[TracerBuilder] В " + TracerModelsRoot + " нет папок с моделями.");
			return null;
		}
		Console.WriteLine("[TracerBuilder] Доступные модели:");
		for (int num = 0; num < array.Length; num++)
		{
			Console.WriteLine($" {num + 1}. {Path.GetFileName(array[num])}");
		}
		int result;
		while (true)
		{
			Console.Write("Выберите модель по номеру (0 = отмена): ");
			if (int.TryParse(Console.ReadLine(), out result))
			{
				if (result == 0)
				{
					return null;
				}
				if (result >= 1 && result <= array.Length)
				{
					break;
				}
			}
			Console.WriteLine("Некорректный выбор. Попробуйте еще раз.");
		}
		return array[result - 1];
	}

	private static (byte R, byte G, byte B) ReadRgb(string prompt)
	{
		byte red;
		byte green;
		byte blue;
		while (true)
		{
			Console.Write(prompt);
			if (TryParseRgb(Console.ReadLine(), out red, out green, out blue))
			{
				break;
			}
			Console.WriteLine("Некорректный RGB. Используйте формат R,G,B.");
		}
		return (R: red, G: green, B: blue);
	}

	private static bool TryParseRgb(string? input, out byte red, out byte green, out byte blue)
	{
		red = 0;
		green = 0;
		blue = 0;
		if (string.IsNullOrWhiteSpace(input))
		{
			return false;
		}
		string[] array = input.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (array.Length != 3)
		{
			return false;
		}
		if (byte.TryParse(array[0], out red) && byte.TryParse(array[1], out green))
		{
			return byte.TryParse(array[2], out blue);
		}
		return false;
	}

	private static bool AskYesNo(string prompt)
	{
		Console.Write(prompt);
		ConsoleKey key = Console.ReadKey().Key;
		Console.WriteLine();
		return key == ConsoleKey.Y;
	}

	private static void ClearResultFolders()
	{
		if (!Directory.Exists(ResultBaseDir))
		{
			Console.WriteLine("Папка результатов не найдена: " + ResultBaseDir);
			return;
		}
		List<string> list = (from path in Directory.GetDirectories(ResultBaseDir)
			where !Path.GetFileName(path).StartsWith("_", StringComparison.OrdinalIgnoreCase)
			select path).ToList();
		if (list.Count == 0)
		{
			Console.WriteLine("Удалять нечего. Служебные папки сохранены.");
			return;
		}
		Console.WriteLine($"Будут удалены {list.Count} папок из {ResultBaseDir}.");
		if (!AskYesNo("Продолжить? (y/n): "))
		{
			return;
		}
		foreach (string item in list)
		{
			Directory.Delete(item, recursive: true);
			Console.WriteLine("[CLEAN] Удалено: " + item);
		}
	}

	private static void PrintAvailableReduxes()
	{
		IReadOnlyList<ReduxPatchInfo> availableReduxes = new CrossInjectBuilder().GetAvailableReduxes();
		if (availableReduxes.Count == 0)
		{
			Console.WriteLine("В " + ResultBaseDir + " пока нет спарсенных редуксов.");
			return;
		}
		Console.WriteLine($"Найдено редуксов: {availableReduxes.Count}");
		foreach (ReduxPatchInfo item in availableReduxes)
		{
			ResolvedComponentMap? componentMap = item.ComponentMap;
			object obj;
			if (componentMap == null)
			{
				obj = null;
			}
			else
			{
				Dictionary<string, ComponentInfo> components = componentMap.Components;
				obj = ((components != null) ? (from kv in components
					where kv.Value != null && kv.Value.IsFound
					select kv.Key).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).DefaultIfEmpty("нет компонентов").Aggregate((string left, string right) => left + ", " + right) : null);
			}
			if (obj == null)
			{
				obj = "нет компонентов";
			}
			string text = (string)obj;
			Console.WriteLine($"- {item.ReduxName} | {item.FolderName} | {item.ParsedAt:yyyy-MM-dd HH:mm:ss}");
			Console.WriteLine("  Путь: " + item.FolderPath);
			Console.WriteLine("  Компоненты: " + text);
		}
	}

	private static string? ValidatePatchFolder(string? patchPath)
	{
		if (string.IsNullOrWhiteSpace(patchPath) || !Directory.Exists(patchPath))
		{
			Console.WriteLine("Ошибка: папка патча не найдена.");
			return null;
		}
		if (!File.Exists(Path.Combine(patchPath, "manifest.json")))
		{
			Console.WriteLine("Ошибка: в папке патча не найден manifest.json.");
			return null;
		}
		return patchPath;
	}

	private static DiffManifest LoadManifest(string patchRootDirectory)
	{
		string text = Path.Combine(patchRootDirectory, "manifest.json");
		return JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(text), ManifestJsonOptions) ?? throw new InvalidOperationException("Не удалось прочитать manifest.json: " + text);
	}

	private static void SaveManifest(string patchRootDirectory, DiffManifest manifest)
	{
		PatchCustomizationSupport.RecalculateTotalPatchSize(manifest);
		string path = Path.Combine(patchRootDirectory, "manifest.json");
		string contents = JsonSerializer.Serialize(manifest, ManifestJsonOptions);
		File.WriteAllText(path, contents);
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

	private static void RunShowInstalledMods()
	{
		Console.Clear();
		DrawHeader();
		Console.WriteLine("--- [MODS] Установленные моды ---\n");
		InstalledModsService installedModsService = new InstalledModsService();
		InstalledModsJournal installedModsJournal = installedModsService.Load();
		Console.WriteLine("Файл журнала: " + installedModsService.JournalPath);
		Console.WriteLine("Чистый update.rpf: " + (installedModsJournal.CleanUpdateRpfPath ?? "НЕ ЗАДАН"));
		Console.WriteLine("Последний rebuild: " + (installedModsJournal.LastRebuiltAt?.ToString("yyyy-MM-dd HH:mm:ss") ?? "-"));
		Console.WriteLine();
		if (installedModsJournal.ActiveGunpack != null)
		{
			Console.ForegroundColor = ConsoleColor.Magenta;
			Console.WriteLine($"Активный ганпак: {installedModsJournal.ActiveGunpack.Name} ({installedModsJournal.ActiveGunpack.Id}) [{installedModsJournal.ActiveGunpack.Mode}] установлен {installedModsJournal.ActiveGunpack.InstalledAt:yyyy-MM-dd HH:mm}");
			Console.ResetColor();
			Console.WriteLine();
		}
		if (installedModsJournal.ActiveMods.Count == 0)
		{
			Console.WriteLine("Активных модов нет.");
		}
		else
		{
			Console.WriteLine($"АКТИВНЫЕ МОДЫ ({installedModsJournal.ActiveMods.Count}):");
			for (int i = 0; i < installedModsJournal.ActiveMods.Count; i++)
			{
				InstalledModRecord installedModRecord = installedModsJournal.ActiveMods[i];
				Console.WriteLine($" [{i + 1}] {installedModRecord.ReduxName}  (id: {installedModRecord.Id})");
				Console.WriteLine($"     Установлен: {installedModRecord.InstalledAt:yyyy-MM-dd HH:mm}");
				Console.WriteLine($"     Вес: {installedModRecord.TotalPatchSizeBytes / 1024 / 1024} МБ, Actions: {installedModRecord.ActionsCount}");
				Console.WriteLine("     Path: " + installedModRecord.BasePatchPath);
				ModCustomizations customizations = installedModRecord.Customizations;
				if (customizations.Minimap != null)
				{
					Console.WriteLine("     + Minimap:");
					Console.WriteLine($"         Health:    RGB({customizations.Minimap.HealthR}, {customizations.Minimap.HealthG}, {customizations.Minimap.HealthB})");
					Console.WriteLine($"         Armour:    RGB({customizations.Minimap.ArmourR}, {customizations.Minimap.ArmourG}, {customizations.Minimap.ArmourB})");
					if (!string.IsNullOrWhiteSpace(customizations.Minimap.HitmarkerPath))
					{
						Console.WriteLine("         Hitmarker: " + customizations.Minimap.HitmarkerPath);
					}
				}
				if (customizations.Tracers != null)
				{
					Console.WriteLine("     + Tracers:");
					Console.WriteLine("         Scenario:  " + customizations.Tracers.Scenario);
					Console.WriteLine($"         Color:     RGB({customizations.Tracers.Red}, {customizations.Tracers.Green}, {customizations.Tracers.Blue})");
					Console.WriteLine("         Model:     " + (customizations.Tracers.ModelDirectory ?? "-"));
				}
				if (customizations.Arena != null)
				{
					Console.WriteLine("     + Arena:");
					Console.WriteLine("         Donor:     " + customizations.Arena.DonorBasePatchPath);
				}
				if (customizations.CrossInjectDonors.Count > 0)
				{
					Console.WriteLine($"     + CrossInject ({customizations.CrossInjectDonors.Count}):");
					foreach (CrossInjectDonorRef crossInjectDonor in customizations.CrossInjectDonors)
					{
						Console.WriteLine($"         {crossInjectDonor.Component,-12} ← {crossInjectDonor.DonorBasePatchPath}");
					}
				}
				Console.WriteLine();
			}
		}
		if (installedModsJournal.InactiveHistory.Count > 0)
		{
			Console.WriteLine($"\nИСТОРИЯ ДЕАКТИВИРОВАННЫХ (последние 5 из {installedModsJournal.InactiveHistory.Count}):");
			foreach (InstalledModRecord item in installedModsJournal.InactiveHistory.TakeLast(5))
			{
				Console.WriteLine($"  {item.InstalledAt:yyyy-MM-dd HH:mm}  {item.ReduxName}  (id: {item.Id})");
			}
		}
		Console.WriteLine("\nДействия:");
		Console.WriteLine(" [D] Деактивировать запись (по номеру или Id)");
		Console.WriteLine(" [P] Задать путь к чистому update.rpf");
		Console.WriteLine(" [Enter] Назад");
		Console.Write("\n> ");
		string text = Console.ReadLine()?.Trim().ToUpperInvariant();
		if (text == "D")
		{
			if (installedModsJournal.ActiveMods.Count == 0)
			{
				Console.WriteLine("Нет активных записей.");
				return;
			}
			Console.Write("Номер из списка (1, 2, ...) ИЛИ 8-значный Id: ");
			string input = Console.ReadLine()?.Trim();
			if (string.IsNullOrWhiteSpace(input))
			{
				Console.WriteLine("Ввод пуст, отмена.");
				return;
			}
			string text2 = null;
			if (int.TryParse(input, out var result) && result >= 1 && result <= installedModsJournal.ActiveMods.Count)
			{
				text2 = installedModsJournal.ActiveMods[result - 1].Id;
				Console.WriteLine($"Выбрано: [{result}] {installedModsJournal.ActiveMods[result - 1].ReduxName}");
			}
			else
			{
				InstalledModRecord installedModRecord2 = installedModsJournal.ActiveMods.FirstOrDefault((InstalledModRecord r) => string.Equals(r.Id, input, StringComparison.OrdinalIgnoreCase));
				if (installedModRecord2 != null)
				{
					text2 = installedModRecord2.Id;
				}
			}
			if (string.IsNullOrWhiteSpace(text2))
			{
				Console.WriteLine("Запись не найдена (ни как номер, ни как Id).");
				return;
			}
			Console.WriteLine(installedModsService.Deactivate(text2) ? "✓ Деактивирована." : "⚠ Запись не найдена (возможно, журнал обновился параллельно).");
			InstalledModsJournal installedModsJournal2 = installedModsService.Load();
			Console.WriteLine($"Осталось активных: {installedModsJournal2.ActiveMods.Count}, в истории: {installedModsJournal2.InactiveHistory.Count}");
			if (string.IsNullOrWhiteSpace(gtaPath))
			{
				Console.ForegroundColor = ConsoleColor.Yellow;
				Console.WriteLine();
				Console.WriteLine("⚠ gtaPath не задан (пункт 1 не выполнялся).");
				Console.WriteLine("  Физически мод всё ещё в update.rpf. Когда будете готовы - сделайте");
				Console.WriteLine("  пункт 1 (INIT), затем пункт 8 (REBUILD) для полного удаления.");
				Console.ResetColor();
				return;
			}
			if (!string.IsNullOrWhiteSpace(installedModsJournal2.CleanUpdateRpfPath) && File.Exists(installedModsJournal2.CleanUpdateRpfPath))
			{
				Console.WriteLine();
				Console.ForegroundColor = ConsoleColor.Cyan;
				Console.WriteLine("▶ Запускаю пересборку update.rpf...");
				Console.WriteLine("  Восстановится чистый update.rpf, затем применятся оставшиеся активные моды.");
				Console.ResetColor();
				Console.WriteLine();
				try
				{
					if (new RebuildUpdateRpfService(installedModsService).Rebuild(gtaPath))
					{
						Console.ForegroundColor = ConsoleColor.Green;
						Console.WriteLine();
						Console.WriteLine("✓ Мод физически удалён из update.rpf.");
						Console.ResetColor();
					}
					else if (installedModsJournal2.ActiveMods.Count == 0)
					{
						Console.ForegroundColor = ConsoleColor.Green;
						Console.WriteLine();
						Console.WriteLine("✓ Последний мод удалён. update.rpf возвращён к чистому состоянию.");
						Console.ResetColor();
					}
					else
					{
						Console.ForegroundColor = ConsoleColor.Yellow;
						Console.WriteLine();
						Console.WriteLine("⚠ Пересборка вернула false. Посмотрите логи выше.");
						Console.ResetColor();
					}
					return;
				}
				catch (Exception ex)
				{
					Console.ForegroundColor = ConsoleColor.Red;
					Console.WriteLine();
					Console.WriteLine("✗ Ошибка при пересборке: " + ex.Message);
					Console.WriteLine("  Запись в журнале уже деактивирована, но update.rpf может быть");
					Console.WriteLine("  в промежуточном состоянии. Попробуйте пункт 8 вручную.");
					Console.ResetColor();
					return;
				}
			}
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine();
			Console.WriteLine("⚠ Чистый update.rpf не задан. Сначала задайте его через [P].");
			Console.WriteLine("  После этого сделайте пункт 8 (REBUILD) - мод физически уйдёт из игры.");
			Console.ResetColor();
		}
		else if (text == "P")
		{
			Console.Write("Полный путь к чистому update.rpf: ");
			string text3 = Console.ReadLine()?.Trim('"', ' ');
			if (!string.IsNullOrWhiteSpace(text3) && File.Exists(text3))
			{
				InstalledModsJournal installedModsJournal3 = installedModsService.Load();
				installedModsJournal3.CleanUpdateRpfPath = text3;
				installedModsService.Save(installedModsJournal3);
				Console.WriteLine("✓ Сохранено.");
			}
			else
			{
				Console.WriteLine("Файл не найден.");
			}
		}
	}

	private static void RunRebuildUpdateRpf()
	{
		Console.Clear();
		DrawHeader();
		Console.WriteLine("--- [REBUILD] Пересборка update.rpf ---\n");
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("Сначала укажите путь к GTA (пункт 1).");
			return;
		}
		InstalledModsService installedModsService = new InstalledModsService();
		InstalledModsJournal installedModsJournal = installedModsService.Load();
		if (string.IsNullOrWhiteSpace(installedModsJournal.CleanUpdateRpfPath) || !File.Exists(installedModsJournal.CleanUpdateRpfPath))
		{
			Console.ForegroundColor = ConsoleColor.Yellow;
			Console.WriteLine("Чистый update.rpf не задан. Задайте его через пункт 7 → [P]");
			Console.ResetColor();
			return;
		}
		Console.WriteLine("Чистый update.rpf: " + installedModsJournal.CleanUpdateRpfPath);
		Console.WriteLine($"Активных модов: {installedModsJournal.ActiveMods.Count}");
		foreach (InstalledModRecord item in installedModsJournal.ActiveMods.OrderBy((InstalledModRecord x) => x.InstalledAt))
		{
			Console.WriteLine($"  • {item.ReduxName} ({item.InstalledAt:yyyy-MM-dd HH:mm})");
		}
		if (AskYesNo("\nНачать пересборку? (y/n): "))
		{
			new RebuildUpdateRpfService(installedModsService).Rebuild(gtaPath);
		}
	}

	private static void RunGunpackMenu()
	{
		while (true)
		{
			Console.Clear();
			DrawHeader();
			Console.WriteLine("--- [GUNPACK] Ганпаки ---\n");
			InstalledModsJournal installedModsJournal = new InstalledModsService().Load();
			Console.WriteLine("Активный ганпак: " + ((installedModsJournal.ActiveGunpack != null) ? (installedModsJournal.ActiveGunpack.Name + " (" + installedModsJournal.ActiveGunpack.Id + ")") : "нет"));
			Console.WriteLine();
			Console.WriteLine(" 1. Спарсить новый ганпак (input: путь к dlc.rpf)");
			Console.WriteLine(" 2. Список спарсенных ганпаков");
			Console.WriteLine(" 3. Установить ганпак целиком (FullPack)");
			Console.WriteLine(" 4. Деактивировать активный ганпак");
			Console.WriteLine(" 5. Вернуть чистый dlc.rpf (force rollback - снести всё)");
			Console.WriteLine(" 6. Выбрать отдельные ганы");
			Console.WriteLine(" 7. Мой список выбранных ганов");
			Console.WriteLine(" 0. Назад");
			Console.Write("\nВыбор: ");
			ConsoleKey key = Console.ReadKey().Key;
			Console.WriteLine("\n");
			switch (key)
			{
			case ConsoleKey.D0:
				return;
			case ConsoleKey.D1:
				RunGunpackParse();
				break;
			case ConsoleKey.D2:
				RunGunpackList();
				break;
			case ConsoleKey.D3:
				RunGunpackInstallFull();
				break;
			case ConsoleKey.D4:
				RunGunpackDeactivate();
				break;
			case ConsoleKey.D5:
				RunGunpackForceRollback();
				break;
			case ConsoleKey.D6:
				RunGunpackSelectGuns();
				break;
			case ConsoleKey.D7:
				RunGunpackMyGunsList();
				break;
			}
			Console.WriteLine("\nНажмите любую клавишу...");
			Console.ReadKey();
		}
	}

	private static void RunGunpackParse()
	{
		Console.WriteLine("Введите путь к dlc.rpf ганпака (drag&drop работает):");
		Console.Write("> ");
		string text = Console.ReadLine();
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		string text2 = text.Trim().Trim('"').Trim();
		if (!File.Exists(text2))
		{
			Console.WriteLine("Файл не найден.");
			return;
		}
		GunpackParserService.ParseResult parseResult = new GunpackParserService().Parse(new GunpackParserService.ParseRequest
		{
			SourceDlcRpfPath = text2
		});
		if (!parseResult.Success)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("Ошибка: " + parseResult.Message);
			Console.ResetColor();
		}
	}

	private static void RunGunpackList()
	{
		List<GunpackInfo> list = GunpackParserService.ListAvailableGunpacks();
		if (list.Count == 0)
		{
			Console.WriteLine("Спарсенных ганпаков нет.");
			return;
		}
		for (int i = 0; i < list.Count; i++)
		{
			GunpackInfo gunpackInfo = list[i];
			Console.WriteLine($"[{i + 1}] {gunpackInfo.Name}");
			Console.WriteLine($"     Parsed: {gunpackInfo.ParsedAt:yyyy-MM-dd HH:mm}");
			Console.WriteLine($"     Категорий ганов: {gunpackInfo.Categories.Count}, weapons: {gunpackInfo.WeaponsRpfSize / 1024 / 1024} МБ");
			Console.WriteLine("     Source: " + gunpackInfo.SourceDlcRpfPath);
			if (gunpackInfo.UnrecognizedFiles.Count > 0)
			{
				Console.WriteLine($"     ⚠ Нераспознанных: {gunpackInfo.UnrecognizedFiles.Count}");
			}
			Console.WriteLine();
		}
	}

	private static void RunGunpackInstallFull()
	{
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("Сначала пункт 1 (INIT).");
			return;
		}
		List<GunpackInfo> list = GunpackParserService.ListAvailableGunpacks();
		if (list.Count == 0)
		{
			Console.WriteLine("Нет спарсенных ганпаков. Сначала пункт 1 (Parse).");
			return;
		}
		for (int i = 0; i < list.Count; i++)
		{
			Console.WriteLine($"[{i + 1}] {list[i].Name}  ({list[i].ParsedAt:yyyy-MM-dd HH:mm})");
		}
		Console.Write("\nНомер ганпака для установки (0 = отмена): ");
		if (!int.TryParse(Console.ReadLine()?.Trim(), out var result) || result < 1 || result > list.Count)
		{
			return;
		}
		GunpackInfo selected = list[result - 1];
		string text = Directory.GetDirectories(Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks")).FirstOrDefault((string d) => File.Exists(Path.Combine(d, "gunpack_info.json")) && TryMatchGunpackDir(d, selected));
		if (text == null)
		{
			Console.WriteLine("Не удалось найти папку выбранного ганпака.");
			return;
		}
		InstalledModsService installedModsService = new InstalledModsService();
		InstalledModsJournal installedModsJournal = installedModsService.Load();
		if (installedModsJournal.ActiveGunpack != null)
		{
			installedModsJournal.GunpackHistory.Add(installedModsJournal.ActiveGunpack);
		}
		installedModsJournal.ActiveGunpack = new GunpackInstallRecord
		{
			Name = selected.Name,
			InstalledAt = DateTime.Now,
			Mode = GunpackMode.FullPack,
			GunpackDir = text
		};
		installedModsService.Save(installedModsJournal);
		if (new GunpackBuilderService().RebuildTargetDlc(gtaPath, installedModsJournal, installedModsService))
		{
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine("\n✓ Ганпак " + selected.Name + " установлен.");
			if (installedModsJournal.Hntgraph.SelectedGuns.Count > 0)
			{
				Console.WriteLine($"  + ваши ганы ({installedModsJournal.Hntgraph.SelectedGuns.Count}) поверх");
			}
			Console.ResetColor();
		}
		else
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("\n✗ Rebuild target dlc.rpf не удался.");
			Console.ResetColor();
		}
	}

	private static void RunGunpackDeactivate()
	{
		InstalledModsService installedModsService = new InstalledModsService();
		InstalledModsJournal installedModsJournal = installedModsService.Load();
		if (installedModsJournal.ActiveGunpack == null)
		{
			Console.WriteLine("Активного ганпака нет.");
			return;
		}
		Console.WriteLine($"Активный ганпак: {installedModsJournal.ActiveGunpack.Name} ({installedModsJournal.ActiveGunpack.Id})");
		if (installedModsJournal.Hntgraph.SelectedGuns.Count > 0)
		{
			Console.WriteLine($"  Выбранные ганы ({installedModsJournal.Hntgraph.SelectedGuns.Count}) СОХРАНЯТСЯ.");
		}
		Console.Write("Деактивировать ганпак? (y/n): ");
		if (!AskYesNo(""))
		{
			return;
		}
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("gtaPath пустой - пункт 1 (INIT) не выполнен. Обновляю только журнал.");
			installedModsJournal.GunpackHistory.Add(installedModsJournal.ActiveGunpack);
			installedModsJournal.ActiveGunpack = null;
			installedModsService.Save(installedModsJournal);
			return;
		}
		installedModsJournal.GunpackHistory.Add(installedModsJournal.ActiveGunpack);
		installedModsJournal.ActiveGunpack = null;
		installedModsService.Save(installedModsJournal);
		if (new GunpackBuilderService().RebuildTargetDlc(gtaPath, installedModsJournal, installedModsService))
		{
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine("✓ Ганпак деактивирован. Выбранные ганы остались (если были).");
			Console.ResetColor();
		}
		else
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("✗ Rebuild target dlc.rpf не удался. Проверьте эталон.");
			Console.ResetColor();
		}
	}

	private static void RunGunpackForceRollback()
	{
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("Сначала пункт 1 (INIT).");
			return;
		}
		InstalledModsService installedModsService = new InstalledModsService();
		InstalledModsJournal installedModsJournal = installedModsService.Load();
		Console.WriteLine("Полный сброс: target dlc.rpf будет возвращён к чистому эталону.");
		if (installedModsJournal.ActiveGunpack != null)
		{
			Console.WriteLine("  Активный ганпак: " + installedModsJournal.ActiveGunpack.Name + " → в историю");
		}
		if (installedModsJournal.Hntgraph.SelectedGuns.Count > 0)
		{
			Console.WriteLine($"  Выбранные ганы: {installedModsJournal.Hntgraph.SelectedGuns.Count} → ОЧИЩАЮТСЯ");
		}
		Console.Write("\nПродолжить? (y/n): ");
		if (AskYesNo(""))
		{
			if (installedModsJournal.ActiveGunpack != null)
			{
				installedModsJournal.GunpackHistory.Add(installedModsJournal.ActiveGunpack);
				installedModsJournal.ActiveGunpack = null;
			}
			installedModsJournal.Hntgraph.SelectedGuns.Clear();
			installedModsJournal.Hntgraph.LastBuiltAt = null;
			installedModsJournal.Hntgraph.LastBuiltSize = 0L;
			installedModsJournal.Hntgraph.LastBuiltSha256 = null;
			installedModsService.Save(installedModsJournal);
			if (new GunpackBuilderService().RollbackToClean(gtaPath, out string errorMessage))
			{
				Console.ForegroundColor = ConsoleColor.Green;
				Console.WriteLine("✓ Полный сброс выполнен.");
				Console.ResetColor();
			}
			else
			{
				Console.ForegroundColor = ConsoleColor.Red;
				Console.WriteLine("Ошибка: " + errorMessage);
				Console.ResetColor();
			}
		}
	}

	private static bool TryMatchGunpackDir(string dir, GunpackInfo info)
	{
		try
		{
			string path = Path.Combine(dir, "gunpack_info.json");
			if (!File.Exists(path))
			{
				return false;
			}
			GunpackInfo gunpackInfo = JsonSerializer.Deserialize<GunpackInfo>(File.ReadAllText(path));
			return gunpackInfo != null && gunpackInfo.Name == info.Name && gunpackInfo.ParsedAt == info.ParsedAt;
		}
		catch
		{
			return false;
		}
	}

	private static void RunGunpackSelectGuns()
	{
		if (string.IsNullOrWhiteSpace(gtaPath))
		{
			Console.WriteLine("Сначала пункт 1 (INIT).");
			return;
		}
		List<GunpackInfo> list = GunpackParserService.ListAvailableGunpacks();
		if (list.Count == 0)
		{
			Console.WriteLine("Нет спарсенных ганпаков. Сначала пункт 1 (Parse).");
			return;
		}
		Console.WriteLine("Выберите ганпак-источник:");
		for (int i = 0; i < list.Count; i++)
		{
			Console.WriteLine($"[{i + 1}] {list[i].Name}  ({list[i].Categories.Count} категорий)");
		}
		Console.Write("\nНомер (0 = отмена): ");
		if (!int.TryParse(Console.ReadLine(), out var result) || result < 1 || result > list.Count)
		{
			return;
		}
		GunpackInfo pack = list[result - 1];
		string text = Directory.GetDirectories(Path.Combine(WorkDirDefaults.ResultBaseDir, "Gunpacks")).FirstOrDefault((string d) =>
		{
			string path = Path.Combine(d, "gunpack_info.json");
			if (!File.Exists(path))
			{
				return false;
			}
			try
			{
				GunpackInfo gunpackInfo = JsonSerializer.Deserialize<GunpackInfo>(File.ReadAllText(path));
				return gunpackInfo != null && gunpackInfo.Name == pack.Name && gunpackInfo.ParsedAt == pack.ParsedAt;
			}
			catch
			{
				return false;
			}
		});
		if (text == null)
		{
			Console.WriteLine("Не удалось найти папку ганпака.");
			return;
		}
		Console.Clear();
		Console.WriteLine("Категории в ганпаке " + pack.Name + ":\n");
		for (int num = 0; num < pack.Categories.Count; num++)
		{
			GunCategory gunCategory = pack.Categories[num];
			Console.WriteLine($"[{num + 1,3}] {gunCategory.DisplayName}  ({gunCategory.Files.Count} файлов)");
		}
		Console.WriteLine("\nВведите номера через запятую (например: 1,3,5) или 'all'. 0 = отмена.");
		Console.Write("> ");
		string text2 = Console.ReadLine()?.Trim();
		if (string.IsNullOrWhiteSpace(text2) || text2 == "0")
		{
			return;
		}
		List<GunCategory> list2 = new List<GunCategory>();
		if (text2.Equals("all", StringComparison.OrdinalIgnoreCase))
		{
			list2.AddRange(pack.Categories);
		}
		else
		{
			string[] array = text2.Split(',');
			for (int num2 = 0; num2 < array.Length; num2++)
			{
				if (int.TryParse(array[num2].Trim(), out var result2) && result2 >= 1 && result2 <= pack.Categories.Count)
				{
					list2.Add(pack.Categories[result2 - 1]);
				}
			}
		}
		if (list2.Count == 0)
		{
			Console.WriteLine("Ничего не выбрано.");
			return;
		}
		InstalledModsService installedModsService = new InstalledModsService();
		InstalledModsJournal installedModsJournal = installedModsService.Load();
		foreach (GunCategory cat in list2)
		{
			installedModsJournal.Hntgraph.SelectedGuns.RemoveAll((SelectedGunRecord g) => g.WeaponPrefix.Equals(cat.WeaponPrefix, StringComparison.OrdinalIgnoreCase) && g.BaseName.Equals(cat.BaseName, StringComparison.OrdinalIgnoreCase));
			installedModsJournal.Hntgraph.SelectedGuns.Add(new SelectedGunRecord
			{
				GunpackDir = text,
				GunpackName = pack.Name,
				BaseName = cat.BaseName,
				WeaponPrefix = cat.WeaponPrefix,
				DisplayName = cat.DisplayName,
				Files = new List<string>(cat.Files),
				AddedAt = DateTime.Now
			});
		}
		installedModsService.Save(installedModsJournal);
		Console.WriteLine($"\nДобавлено/заменено: {list2.Count}. Пересобираю target...");
		if (new GunpackBuilderService().RebuildTargetDlc(gtaPath, installedModsJournal, installedModsService))
		{
			Console.ForegroundColor = ConsoleColor.Green;
			Console.WriteLine("✓ Готово.");
			Console.ResetColor();
		}
		else
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("✗ Rebuild не удался.");
			Console.ResetColor();
		}
	}

	private static void RunGunpackMyGunsList()
	{
		InstalledModsService installedModsService = new InstalledModsService();
		InstalledModsJournal installedModsJournal = installedModsService.Load();
		if (installedModsJournal.Hntgraph.SelectedGuns.Count == 0)
		{
			Console.WriteLine("Список пуст.");
			return;
		}
		Console.WriteLine($"Ваши выбранные ганы ({installedModsJournal.Hntgraph.SelectedGuns.Count}):\n");
		for (int i = 0; i < installedModsJournal.Hntgraph.SelectedGuns.Count; i++)
		{
			SelectedGunRecord selectedGunRecord = installedModsJournal.Hntgraph.SelectedGuns[i];
			Console.WriteLine($"[{i + 1,3}] {selectedGunRecord.DisplayName}");
			Console.WriteLine("       из ганпака: " + selectedGunRecord.GunpackName);
			Console.WriteLine($"       файлов: {selectedGunRecord.Files.Count}, добавлен: {selectedGunRecord.AddedAt:yyyy-MM-dd HH:mm}");
		}
		Console.WriteLine("\nДействия:");
		Console.WriteLine(" [номер]  удалить ган по номеру");
		Console.WriteLine(" [ALL]    удалить все (спросим подтверждение)");
		Console.WriteLine(" [Enter]  назад");
		Console.Write("\n> ");
		string text = Console.ReadLine()?.Trim();
		if (string.IsNullOrWhiteSpace(text))
		{
			return;
		}
		if (text.Equals("ALL", StringComparison.OrdinalIgnoreCase))
		{
			Console.Write($"Точно удалить все {installedModsJournal.Hntgraph.SelectedGuns.Count} ганов? (y/n): ");
			if (!AskYesNo(""))
			{
				return;
			}
			installedModsJournal.Hntgraph.SelectedGuns.Clear();
			installedModsService.Save(installedModsJournal);
			Console.WriteLine("✓ Очищено.");
		}
		else
		{
			if (!int.TryParse(text, out var result) || result < 1 || result > installedModsJournal.Hntgraph.SelectedGuns.Count)
			{
				Console.WriteLine("Не понял команду.");
				return;
			}
			SelectedGunRecord selectedGunRecord2 = installedModsJournal.Hntgraph.SelectedGuns[result - 1];
			installedModsJournal.Hntgraph.SelectedGuns.RemoveAt(result - 1);
			installedModsService.Save(installedModsJournal);
			Console.WriteLine("✓ Удалён: " + selectedGunRecord2.DisplayName);
		}
		if (!string.IsNullOrWhiteSpace(gtaPath))
		{
			if (new GunpackBuilderService().RebuildTargetDlc(gtaPath, installedModsJournal, installedModsService))
			{
				Console.WriteLine("✓ target dlc.rpf пересобран.");
			}
			else
			{
				Console.WriteLine("✗ Rebuild не удался.");
			}
		}
		else
		{
			Console.WriteLine("gtaPath не задан - только журнал обновлён.");
		}
	}
}
