using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CorePrimary
{
	public sealed record Area(string Name, string Op, string Match, string Measure);

	public const string SoundPreview = "sound_preview";

	public const string PlaceBuild = "place_build";

	public const string SoundLayers = "sound_layers";

	public const string SceneCache = "scene_cache";

	public const string ResShrink = "res_shrink";

	public const string ResShrinkModels = "res_shrink_models";

	public const string FxSlot = "fx_slot";

	public const string FxHit = "fx_hit";

	public const string FxFire = "fx_fire";

	public const string FxLamp = "fx_lamp";

	public const string MinimapPreview = "minimap_preview";

	public const string MinimapTweaks = "minimap_tweaks";

	public const string ProfileKey = "profile";

	public const string TrustedProfile = "trusted";

	public const string MatchBytes = "bytes";

	public const string MatchContent = "content";

	public static readonly IReadOnlyList<Area> Trusted = new Area[35]
	{
		new Area("sound_preview", "weapons.sound_preview", "bytes", "байт в байт: WAV превью 18 из 18 тенью, 8 из 8 тестом основного пути (CoreSoundShadowTests)"),
		new Area("sound_layers", "weapons.sound_layers", "content", "записи: 7 разборов слоёв поле в поле как у C#, и на банках-основе"),
		new Area("place_build", "place.build", "bytes", "байт в байт: архив места из кэша ядра (подъёмник, 226 мс); шаг work - по отпечатку исходников, сторож версии шага"),
		new Area("scene_cache", "scene.get", "bytes", "файл в файл: сцена «Расписания» 324 файла из scene.materialize (106 мс); промах - сборка C# как раньше"),
		new Area("res_shrink", "res.shrink", "content", "пиксели: решение, размер по флагам, текстуры (имя, размеры, формат, уровни) и пиксели всех уровней каждой текстуры как у C# (like_csharp: pixels) - 8 из 8 тенью на словарях update.rpf и тестом основного пути; раскладка блоков своя; unsupported и любой отказ - ужатие C#"),
		new Area("fx_slot", "fx.slot_core", "content", "записи: оба core.ypt выгружены CodeWalker в XML и сверены по записям (FxCoreDigest, у листов - sha256 DDS) и отчёт как у C# (unchanged, slots, donor_from_base, base_tracer_stubbed): чистое ядро и повтор поверх своей сборки - тенью и тестом основного пути"),
		new Area("fx_hit", "fx.hit_core", "content", "записи: оба core.ypt выгружены CodeWalker в XML и сверены по записям (FxCoreDigest, у листов - sha256 DDS) и отчёт как у C# (built, missing, серые листы); bloodfx.dat по-прежнему пишет план C#"),
		new Area("fx_fire", "fx.fire_core", "content", "записи: оба core.ypt выгружены CodeWalker в XML и сверены по записям (FxCoreDigest, у листов - sha256 DDS) и отчёт как у C# (built, missing, серые листы, листы доноров): граната и машина; поверх своей сборки ядро на e16ede6c отказывает (fx.deep_unknown_block, недоработка Э6) - тогда C#, записи те же; без заказа - C#"),
		new Area("minimap_parts", "minimap.parts.*", "content", "бинарные части миникарты (север, подложка, альфа заливок, анимация полос, вспышка, блипы, рамка, логотип, шаблон полос, шрифты, круги, дальность, отдаление паузы, листы значков) против сервисов C#: теги байт в байт, у картинок DefineBitsLossless - пиксели (zlib свой); тень 132 сошлось, 0 расхождений, 4 отказа (сток и миникарта редукса; CoreMinimapPartsTests, область а f824377d); операция в журнале - minimap.parts.<часть>"),
		new Area("world_place_files", "world.place_files", "content", "архив места файл в файл (RpfEntryDigest) как у C#: 10 из 10 - подъёмник (3 рецепта и повтор поверх своей), ангар, молл без основы и с mall_base, остановки, ганшоп; предупреждения тем же набором (CorePlacePrimaryTests, область б 03b900e6)"),
		new Area("mall_base", "place.mall_base", "content", "основа Мега Молла целая, обшивка байт в байт (CorePlacePrimaryTests, область б)"),
		new Area("mall_wall_overlay", "world.mall_wall_overlay", "bytes", "файлы обшивки байт в байт как MappingMall.WallOverlay (CorePlacePrimaryTests, область б)"),
		new Area("gates_patch", "tweaks.rule", "bytes", "ворота байт в байт 5 из 5: ваниль с паком и без, повтор поверх своей, снятие с образцом и без (область б)"),
		new Area("armor_works", "armor.*", "content", "хранилище брони (armor.works_*, armor.source_open/preview): work.json и превью как у C#; тень на уличном жилете игры 26 равны, 5 отказов (4 - ошибка ввода, где C# падает тем же; jpg - armor.store_letter_magick, C# переводит), 0 расхождений (CoreWearPrimaryTests, область е 590be3de6); операция в журнале - своя у каждого шага"),
		new Area("veg_build", "veg.build", "content", "файлы пакета: имена и тело ресурса (разжатое, флаги) - 1919 из 1919 на игре машины (3 облика, 1917 байт в байт), отпечатки источников, манифест и отчёт как у C#; пакеты, пропись и откат - C#, в update.rpf ядро не пишет"),
		new Area("bb_build", "bb.apply", "content", "файлы работы bb.apply без записи: имена, маршрут и место, тело ресурса - 1562 из 1562 на игре машины (4 работы, в том числе полный план 763 файла; dt1_lod_slod3.ydr - раскладка своя, по содержимому модели равно); упаковка и запись - C#"),
		new Area("tweaks_rule", "tweaks.rule", "content", "поле правила «Прочего» (действует, снять, поставить, чтение уровня): 181 из 181 как у C# на копии чистого update.rpf (байт в байт, у .ytd - по устройству словаря), пробы экрана tweaks.probe 32 из 32 как Detect; отказ и ошибка формата - делегат C#; пишет C#, в update.rpf ядро не пишет"),
		new Area("tc_swap", "sky.swap_plan", "content", "план сброса таймцикла, шапки облаков и ванильный дождь: синтетика 8 из 8, погоды редукса 6 из 6 как у C#; без корня донора и с неверным именем погоды - отказ, путь C#; пишет C#"),
		new Area("sky_studio", "sky.studio_apply", "content", "файлы установки студии таймцикла и основа редактора (sky.studio_base): 33 работы в сценах игра / свой дождь / ванильная основа и основа редактора - 34 из 34 по значению JSON как у C#, фигура RGBA и палитра как у C#; фигура больше 1024 - отказ (sky.studio_figure_resize), путь C#; пишет C#"),
		new Area("opt_mod", "opt.mod_state", "content", "вариант каждой группы «mod» (ключи, @regex по правилам .NET, @restore, эталон редукса): 95 групп в 5 сценах на копии update.rpf и 30 тестов резолвера с флагом (22 вызова) как у C#; только чтение, запись opt.mod_apply - C#"),
		new Area("legit_redux", "legit.redux", "content", "поле в поле: вердикт, заголовок, текст, причины, счётчики, непроверенные, каждая находка (подпись, заметка, размер, флаги) и каждое отличие поля как у CheckFromManifest C# - 22 из 22 редуксов машины (16 топ-10, 4 корпуса, 2 из данных лаунчера в копиях), отказов 0; только чтение, плашку «Проверенный» ставит мост"),
		new Area("legit_update", "legit.update_rpf", "content", "поле в поле, как legit_redux: «свой апдейт» 666 v4 (664 находки, 49 372 отличия полей) как у CheckUpdateRpf C#; только чтение"),
		new Area("hud_reticle", "hud.reticle_build", "content", "мерка Э9 (таблица тегов, класс HUD_RETICLE по методам): 9 из 9 тестом основного пути (8 наборов и поверх своей сборки, FxHudPrimaryTests), тень 8 + 1; Java не нужна; отказ - ffdec (область и df6b3578)"),
		new Area("hud_kill_sign", "hud.kill_sign_bridge", "content", "мерка Э9: 5 из 5 (4 места и поверх своего мостика); без знака (снять старый счётчик в прицеле) - C#"),
		new Area("hud_ammo", "hud.hud_build", "content", "мерка Э9: 5 из 5 (счётчик два раза, знак, счётчик и знак, снять своё); знак с ужатием - отказ hud.kill_sign_resize, ffdec"),
		new Area("fx_killfx", "fx.killfx_*", "bytes", "fx.killfx_apply/scan: текст таблиц, журнал правок, копии и статус поле в поле - 45 из 45 (таблицы чистой игры и синтетика, 9 видов вспышки)"),
		new Area("fx_preview", "fx.preview_*", "content", "fx.preview_fire/tracer: fx.json и JSON пакета трейсера байт в байт, листы по пикселям (PNG свой deflate): огонь 6 из 6, трейсер 12 из 12; только показ в лаунчере"),
		new Area("gunsmith_extrude", "gunsmith.extrude", "bytes", "сетка MGEX бит в бит: 7 из 7 форм, в том числе два случая «сетки нет» (CoreWeaponsPrimaryTests, область д 96598fff)"),
		new Area("sound_custom_preview", "weapons.sound_custom_preview", "bytes", "WAV байт в байт: 8 из 8 (одиночный и очередь с хвостом, 32 кГц моно и 44,1 кГц стерео), с кэшем разбора на диске (CoreSoundPreviewShadowTests, область д 96598fff)"),
		new Area("minimap_preview", "hud.minimap_shot", "content", "кадр по мерке превью (как preview_oracle.rs ядра: средняя |Δ| предумноженного RGBA не больше 2 из 255 и не больше 1 % пикселей с |Δ| больше 32), рамка, число кадров и заметки как у ffdec: 12 из 12 тенью, превью маркеров и пара обычная/большая тестом основного пути; только показ в лаунчере, в игру не пишет"),
		new Area("fx_lamp", "fx.lamp_core", "content", "записи: оба core.ypt выгружены CodeWalker в XML и сверены по записям (FxCoreDigest, у листов - sha256 DDS) и отчёт как у C# (built, missing): снег и бабочки, повтор поверх своей сборки; без части - C#"),
		new Area("armor_build", "armor.build", "content", "архив брони по записям как у C#: 76 случаев (жилеты игры и набор Э10д, все основы, gta5rp/majestic, с игрой и без) - равны 71, оба отказали одним 5, расхождений 0; ядро в 3-4 раза быстрее (28 с против 106 с, замер медленных случаев: холодное 0,5-2,3 с против 0,8-8 с)"),
		new Area("wear_clothing_build", "wear.clothing_build", "content", "паки замененок по записям как у C# на вещах игры: 14 из 14 (модель, цвета, варианты, скин BC), расхождений 0; ядро быстрее (246 мс против 682 мс)"),
		new Area("minimap_tweaks", "minimap.tweaks", "content", "теги без класса MINIMAP, класс по методам как у ffdec (локальные по имени и регистры сведены) и вставные блоки твиков по методам с обеих сторон: основной путь 84 из 84 - 6 наборов (и пустые твики, и стоковая вспышка в поле автора: HitTint, AuthHud) на 14 миникартах: сток, update.rpf игры, 12 редуксов (812 x2, allegri_v3, ashes, deku, gucci_v2 x2, kiroki, neverxisted, panamera_v3, panamera_v4, tuller); тень 9 из 9 на стоке (CoreMinimapTweaksShadowTests)"),
		new Area("minimap_apply", "minimap.apply", "content", "«Применить» миникарты целиком, без Java (пишет в update.rpf с журналом ядра, откат minimap.undo / rpf.recover при запуске, обрыв - байт в байт): тень 392 из 392 копий - 14 наборов на тех же 14 миникартах, мерка ffdec (таблица тегов, класс MINIMAP по методам, блоки твиков) и файл как у C# со скриптом ядра (у картинок пиксели), отказов 0 (CoreMinimapApplyTests)")
	};

	private static string? _pathOverride;

	public const string OffProfile = "off";

	private static readonly AsyncLocal<Tuple<string?>?> _defaultOverride = new AsyncLocal<Tuple<string>>();

	public const string BuildDefaultProfile = "trusted";

	private static Tuple<string?>? _processDefaultOverride;

	public static readonly IReadOnlyList<Area> Extra = new Area[12]
	{
		new Area("res_shrink_models", "res.shrink", "content", "текстуры моделей (.ydr, .ydd) по правилам C#; не в профиле: модели - после DLL с вершиной Э7"),
		new Area("weapons_mutate", "weapons.mutate", "content", "записи miami_weapon.rpf как у C# на MGC_GUNPACK_RPF: установка, без заглушек, замена пушек, кэш ужатия, потолок 4 МиБ (CoreWeaponsPrimaryTests); не в профиле: один пак машины, ужатие на рабочем потолке не проверено"),
		new Area("wear_nest_recover", "wear.nest_recover", "content", "не в профиле: MG не пишет метку wear.nest_tx, восстанавливать нечего; вызов при старте без метки ядро не зовёт"),
		new Area("bb_far", "bb.apply", "content", "дальние модели с квадами, разделённые ядром (с bb_build): 58 из 58 по содержимому разбора (BbFarContent); без флага квады делит C#; не в профиле: своей строки журнала нет, это часть bb.apply"),
		new Area("snow_layout", "tweaks.rule", "content", "снег и лужи (раскладка update2.rpf) тем же tweaks.rule: поля как у C# на чистом update.rpf; не в профиле: на машине сверки нет update2.rpf, пробы видели только «нет архива»"),
		new Area("publish_file", "redux.parse", "content", "папка разбора файл в файл как у ReduxParserPipeline.ParseRedux C# (байт в байт, armor.glb - по содержимому) на 20 из 20 update.rpf машины (6 696 файлов), отказов 0; не в профиле: публикует только админка"),
		new Area("fx_install", "rpf.apply", "bytes", "запись установки мастерской эффектов ядром (тот же список файлов, FxVerify чтением назад): синтетика и копия чистого update.rpf 5 из 5 = C#, откат, падение и обрыв посреди записи байт в байт, отмена 9 из 9 цел (FxInstallCoreTests); не в профиле: ApplyAsync целиком на копии игры не гонялся"),
		new Area("wear_nest_tx", "wear.nest_tx", "content", "вшивка замененок в оба пака одним целым: по записям как MergeNestedRpf/Unmerge на копиях паков, сбой второго пака оставляет первый, обрыв - откат при запуске (CoreWearPrimaryTests); не в профиле: пишет в паки игрока, в приложении не проверена"),
		new Area("roads_place", "roads.build", "content", "паки дорог ядром в кеш C# (ставит C#): словари, раскладка и паки как у C#, листы - мерка BC (средняя и PSNR), 6 листов последнего мипа 4x4 по PSNR; все три вида на игре машины сошлись (f53a22a02); не в профиле до проверки в игре (решение ведущего 13.11)"),
		new Area("weapons_selected", "weapons.selected", "content", "записи miami_guns_selected.rpf и счётчики как у C# (CoreWeaponsPrimaryTests); не в профиле: один пак машины"),
		new Area("hud_fonts", "hud.font_build", "content", "свой шрифт без ffdec: CFF и часть TrueType байт в байт, остальной TrueType - той же длины, контуры в допуске 5 px (решение 13.11); по глифам не сверено - вне профиля"),
		new Area("world_arena_build", "world.arena_build", "content", "арена v1 и казино v4 по двум рецептам Majestic (ядро 3a7c6094): архивы, записи, files, pack_ityps и предупреждения как у C# (CorePlacePrimaryTests). Снято с профиля 24.11.2026: сверено только на двух рецептах без своих моделей, замен и видео, а у игроков на 2.3.3 места с ними в игре с чужими текстурами (bug-001202 правительство, bug-001204 казино - казино собрано ядром). Вернуть - после сверки на рецептах игроков (arena_works/*_state.json из «Собрать лог»)")
	};

	public static string FilePath => _pathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MiamiGraphics", "config", "core_primary.json");

	public static bool KilledByEnv
	{
		get
		{
			if (!ShadowEnv.CoreOff)
			{
				return ShadowEnv.Off("MG_CORE_PRIMARY");
			}
			return true;
		}
	}

	public static string? DefaultProfile
	{
		get
		{
			Tuple<string> value = _defaultOverride.Value;
			if (value == null)
			{
				Tuple<string> processDefaultOverride = _processDefaultOverride;
				if (processDefaultOverride == null)
				{
					return "trusted";
				}
				return processDefaultOverride.Item1;
			}
			return value.Item1;
		}
	}

	public static bool On(string name)
	{
		try
		{
			if (KilledByEnv)
			{
				return false;
			}
			string text = Environment.GetEnvironmentVariable("MG_CORE_PRIMARY_" + name.ToUpperInvariant())?.Trim();
			if (text != null)
			{
				if (text == "1" || text.Equals("true", StringComparison.OrdinalIgnoreCase) || text.Equals("on", StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
				if (ShadowEnv.IsOff(text))
				{
					return false;
				}
			}
			string filePath = FilePath;
			if (!File.Exists(filePath))
			{
				return DefaultProfile == "trusted" && Trusted.Any((Area a) => a.Name == name);
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(filePath));
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return false;
			}
			if (rootElement.TryGetProperty("primary", out var value) && value.ValueKind == JsonValueKind.False)
			{
				return false;
			}
			if (rootElement.TryGetProperty(name, out var value2))
			{
				if (value2.ValueKind == JsonValueKind.True)
				{
					return true;
				}
				if (value2.ValueKind == JsonValueKind.False)
				{
					return false;
				}
			}
			return EffectiveProfile(rootElement) == "trusted" && Trusted.Any((Area a) => a.Name == name);
		}
		catch
		{
			return false;
		}
	}

	private static string? ProfileOf(JsonElement root)
	{
		if (!root.TryGetProperty("profile", out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString()?.Trim().ToLowerInvariant();
	}

	internal static void UseDefaultProfileForTests(string? profile, bool reset = false)
	{
		_defaultOverride.Value = (reset ? null : Tuple.Create(profile));
	}

	internal static void UseProcessDefaultProfileForTests(string? profile)
	{
		_processDefaultOverride = Tuple.Create(profile);
	}

	private static string? EffectiveProfile(JsonElement root)
	{
		if (!root.TryGetProperty("profile", out var _))
		{
			return DefaultProfile;
		}
		return ProfileOf(root);
	}

	public static string? Profile()
	{
		try
		{
			string filePath = FilePath;
			if (!File.Exists(filePath))
			{
				return DefaultProfile;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(filePath));
			return (jsonDocument.RootElement.ValueKind == JsonValueKind.Object) ? EffectiveProfile(jsonDocument.RootElement) : null;
		}
		catch
		{
			return null;
		}
	}

	public static void SetProfile(string? profile)
	{
		string filePath = FilePath;
		Dictionary<string, JsonElement> dictionary = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
		try
		{
			if (File.Exists(filePath))
			{
				using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(filePath));
				if (jsonDocument.RootElement.ValueKind == JsonValueKind.Object)
				{
					foreach (JsonProperty item in jsonDocument.RootElement.EnumerateObject())
					{
						dictionary[item.Name] = item.Value.Clone();
					}
				}
			}
		}
		catch
		{
			dictionary.Clear();
		}
		dictionary.Remove("profile");
		if (profile == null && DefaultProfile != null)
		{
			profile = "off";
		}
		if (profile != null)
		{
			dictionary["profile"] = JsonSerializer.SerializeToElement(profile);
		}
		Directory.CreateDirectory(Path.GetDirectoryName(filePath));
		string text = filePath + ".tmp";
		File.WriteAllText(text, JsonSerializer.Serialize(dictionary, new JsonSerializerOptions
		{
			WriteIndented = true
		}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		File.Move(text, filePath, overwrite: true);
	}

	public static void Log(string area, string op, string result, string? key, long ms, string? likeCsharp = null, string? coreMessage = null)
	{
		if (result != "core")
		{
			CoreFallback.Refused(area, op, result, key, coreMessage);
		}
		try
		{
			Dictionary<string, object> value = new Dictionary<string, object>
			{
				["schema"] = 1,
				["at"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
				["area"] = area,
				["op"] = op,
				["result"] = result,
				["key"] = key,
				["ms"] = ms,
				["match"] = ((result == "core") ? MatchOf(area) : null),
				["like_csharp"] = likeCsharp,
				["profile"] = Profile(),
				["dll"] = CoreReduxDll.StampCommit,
				["dll_sha256"] = CoreReduxDll.ExpectedSha256
			};
			CoreShadowJournal.Primary.Write($"[MgCore] primary {area} {op}: {result}" + ((key == null) ? "" : (" (" + key + ")")) + $" {ms} мс", JsonSerializer.Serialize(value));
		}
		catch
		{
		}
	}

	public static string? MatchOf(string area)
	{
		return Trusted.Concat(Extra).FirstOrDefault((Area a) => a.Name == area)?.Match;
	}

	internal static void Log(string area, WorldShadowRecord rec)
	{
		string op = rec.Op;
		Log(area, op, rec.Result switch
		{
			"primary" => "core", 
			"core_refused" => "refused", 
			"core_unavailable" => "unavailable", 
			_ => "error", 
		}, (rec.Result == "primary") ? null : rec.Key, rec.CoreMs, null, (rec.Result == "primary") ? null : rec.Detail);
	}

	internal static void UsePathForTests(string? path)
	{
		_pathOverride = path;
	}
}
