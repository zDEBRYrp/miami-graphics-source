using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Core.Services.Armor;

public static class ArmorWorkBuilder
{
	public const int Version = 1;

	private const long ResourceLimit = 100663296L;

	public static IReadOnlyList<string> ServersFor(string server)
	{
		if (!(server == "majestic"))
		{
			if (server == "gta5rp")
			{
				return new string[2] { "majestic", "gta5rp" };
			}
			throw new ArgumentOutOfRangeException("server", server, "сервер: majestic или gta5rp");
		}
		return new string[1] { "majestic" };
	}

	public static ArmorWorkBuildResult Build(ArmorWork work, string? worksRoot, string? gtaRoot, string server, string outRpfPath, IProgress<ArmorPreviewProgress>? progress = null, CancellationToken ct = default(CancellationToken), ArmorType type = ArmorType.Light)
	{
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		if (RpfManager.IsGen9)
		{
			throw new InvalidOperationException("Включён формат Gen9 (RpfManager.IsGen9): ped-файлы пишем только в legacy.");
		}
		bool typed = type != ArmorType.Light;
		if (typed && server != "majestic")
		{
			throw new ArgumentOutOfRangeException("server", server, "тип брони «" + ArmorTypes.Key(type) + "» есть только на majestic");
		}
		IReadOnlyList<string> servers = ServersFor(server);
		List<(char, ArmorWorkGender)> list = (from kv in work.Genders.Where((KeyValuePair<string, ArmorWorkGender> kv) =>
			{
				string key = kv.Key;
				bool flag = ((key == "m" || key == "f") ? true : false);
				return flag && kv.Value.Letters.Count > 0 && (!typed || kv.Key == "m");
			}).OrderByDescending((KeyValuePair<string, ArmorWorkGender> kv) => kv.Key, StringComparer.Ordinal)
			select (G: kv.Key[0], Side: kv.Value)).ToList();
		if (list.Count == 0)
		{
			throw new InvalidDataException(typed ? "Для этого типа брони нужен мужской жилет с цветами" : "В работе нет ни одного жилета с цветами");
		}
		List<string> list2 = new List<string>();
		List<ArmorSlot> list3 = (typed ? list.SelectMany(((char G, ArmorWorkGender Side) x) => ArmorSlots.ForType(type, x.G)).ToList() : list.SelectMany(((char G, ArmorWorkGender Side) x) => servers.SelectMany((string s) => ArmorSlots.For(s, x.G))).ToList());
		progress?.Report(new ArmorPreviewProgress("build", 2, "Читаю буквы игры"));
		Dictionary<(string, int), Texture> dictionary = ReadDonors(gtaRoot, list3, list2, ct);
		Dictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>> folders = new Dictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>>(StringComparer.OrdinalIgnoreCase);
		int val = list3.Sum((ArmorSlot s) => s.LetterCount);
		int num = 0;
		int num2 = 0;
		foreach (var item in list)
		{
			var (g, armorWorkGender) = item;
			ct.ThrowIfCancellationRequested();
			byte[] ydd = File.ReadAllBytes(ArmorWorks.YddPath(root, work.Id, g));
			if (work.Gloss != 100)
			{
				ydd = WithGloss(ydd, work.Gloss, g, list2);
			}
			ArmorCharmBuild charms = null;
			if (armorWorkGender.Charms.Count > 0)
			{
				progress?.Report(new ArmorPreviewProgress("build", 3, "Вешаю брелки"));
				(ydd, charms) = WithCharms(ydd, work, root, g, armorWorkGender);
				list2.Add($"{g}: брелков {charms.Charms}, атлас {((charms.Plan.Kind == AtlasKind.FreeRect) ? "на свободном месте" : "удвоенной высоты")} {charms.Plan.Size} px");
			}
			Dictionary<(int Letter, bool Bc3), Texture> encoded = new Dictionary<(int, bool), Texture>();
			Dictionary<int, (byte[] Bgra, int W, int H, bool Alpha)> pixels = new Dictionary<int, (byte[], int, int, bool)>();
			foreach (ArmorSlot item2 in list3.Where((ArmorSlot s) => s.Gender == g))
			{
				ct.ThrowIfCancellationRequested();
				Put(folders, item2, item2.YddBaseName + ".ydd", Retarget(ydd, item2.YddBaseName));
				for (int num3 = 0; num3 < item2.LetterCount; num3++)
				{
					ArmorWorkLetter wl = ArmorWorks.LetterForSlot(armorWorkGender, num3);
					string text = item2.DiffuseBaseName(num3);
					dictionary.TryGetValue((item2.Code, num3), out var value);
					Texture texture = Named(Encoded(wl, num3 == item2.LetterCount - 1), text, value);
					Put(folders, item2, text + ".ytd", PedTextureEncoder.BuildYtd(new Texture[1] { texture }));
					num2++;
					num++;
					progress?.Report(new ArmorPreviewProgress("build", 5 + num * 85 / Math.Max(1, val), item2.Code + ": буква " + item2.Letters[num3]));
				}
			}
			Texture Encoded(ArmorWorkLetter armorWorkLetter, bool lastOfSlot)
			{
				if (!pixels.TryGetValue(armorWorkLetter.Index, out (byte[], int, int, bool) value2))
				{
					byte[] png = File.ReadAllBytes(ArmorWorks.LetterPath(root, work.Id, g, armorWorkLetter.Index));
					(int, int) tuple3 = ArmorWorks.PngSize(png) ?? throw new InvalidDataException($"Цвет {armorWorkLetter.Index + 1} ({g}): картинка не PNG");
					if (tuple3.Item1 > 4096 || tuple3.Item2 > 4096)
					{
						throw new InvalidDataException($"Цвет {armorWorkLetter.Index + 1} ({g}): {tuple3.Item1}×{tuple3.Item2}, больше {4096}");
					}
					var (array, num4, num5) = TextureCodec.PngToBgra(png);
					if (charms != null)
					{
						(array, num4, num5) = ArmorCharms.ComposeLetter(charms, array, num4, num5);
					}
					value2 = (pixels[armorWorkLetter.Index] = (array, num4, num5, HasAlpha(array)));
				}
				bool flag = lastOfSlot || value2.Item4;
				if (!encoded.TryGetValue((armorWorkLetter.Index, flag), out Texture value3))
				{
					value3 = (encoded[(armorWorkLetter.Index, flag)] = PedTextureEncoder.Encode(value2.Item1, value2.Item2, value2.Item3, $"miami_work_{armorWorkLetter.Index:00}", (!flag) ? PedTextureFormat.Bc1 : PedTextureFormat.Bc3));
				}
				return value3;
			}
		}
		progress?.Report(new ArmorPreviewProgress("build", 92, "Пишу архив брони"));
		SyntheticArmorRpfBuilder.BuildMulti(outRpfPath, folders);
		RpfCheck rpfCheck = RpfEncryptionCheck.Inspect(outRpfPath);
		if (!rpfCheck.IsRpf7 || rpfCheck.Actual != RpfTocMode.Plain || !rpfCheck.GameCanRead)
		{
			throw new InvalidDataException("Собранный архив брони не открытый или игра его не прочтёт (" + rpfCheck.Detail + ")");
		}
		long length = new FileInfo(outRpfPath).Length;
		progress?.Report(new ArmorPreviewProgress("build", 100, $"Броня собрана: {(double)length / 1024.0 / 1024.0:0.0} МБ"));
		return new ArmorWorkBuildResult(outRpfPath, length, list3.Count, num2, list2);
	}

	private static Dictionary<(string Code, int Letter), Texture> ReadDonors(string? gtaRoot, IReadOnlyList<ArmorSlot> slots, List<string> notes, CancellationToken ct)
	{
		Dictionary<(string, int), Texture> dictionary = new Dictionary<(string, int), Texture>();
		if (string.IsNullOrWhiteSpace(gtaRoot) || !File.Exists(Path.Combine(gtaRoot, "x64v.rpf")))
		{
			notes.Add("игры нет - служебные поля букв ванильные");
			return dictionary;
		}
		try
		{
			List<ArmorSlot> source = slots.Select(DonorFor).Distinct().ToList();
			PedGameFiles pedGameFiles = PedGameFiles.Open(gtaRoot, source.Select((ArmorSlot s) => s.Folder), source.Select((ArmorSlot s) => s.GameArchive), ct);
			foreach (ArmorSlot slot in slots)
			{
				ArmorSlot armorSlot = DonorFor(slot);
				bool flag = slot.Type == ArmorType.Service;
				for (int num = 0; num < slot.LetterCount && (flag || num < armorSlot.LetterCount); num++)
				{
					string name = armorSlot.DiffuseBaseName((!flag) ? num : 0) + ".ytd";
					if (pedGameFiles.Find(armorSlot.Folder, name) != null)
					{
						YtdFile ytdFile = new YtdFile();
						ytdFile.Load(pedGameFiles.Raw(armorSlot.Folder, name));
						Texture texture = ytdFile.TextureDict?.Textures?.data_items?.FirstOrDefault();
						if (texture != null)
						{
							dictionary[(slot.Code, num)] = texture;
						}
					}
				}
			}
		}
		catch (OperationCanceledException)
		{
			throw;
		}
		catch (Exception ex2)
		{
			notes.Add("буквы игры не прочитались (" + ex2.Message + ") - служебные поля ванильные");
			dictionary.Clear();
		}
		return dictionary;
	}

	private static ArmorSlot DonorFor(ArmorSlot s)
	{
		if (s.GameArchive == null)
		{
			if (s.Type != ArmorType.Service)
			{
				return ArmorSlots.ByCode((s.Gender == 'm') ? "М11" : "Ж08");
			}
			return ArmorSlots.ByCode("М15");
		}
		return s;
	}

	private static byte[] WithGloss(byte[] ydd, int gloss, char g, List<string> notes)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(ydd);
		try
		{
			PedGeometryWriter.SetMaterial(PedGeometryWriter.SingleDrawable(yddFile), new MaterialParams((float)gloss / 100f));
			return yddFile.Save();
		}
		catch (InvalidOperationException ex)
		{
			notes.Add($"{g}: блеск не лёг ({ex.Message})");
			return ydd;
		}
	}

	private static (byte[] Ydd, ArmorCharmBuild Build) WithCharms(byte[] ydd, ArmorWork work, string root, char g, ArmorWorkGender side)
	{
		int num = 0;
		int num2 = 0;
		foreach (ArmorWorkLetter item in ArmorWorks.UsedLetters(side))
		{
			(int, int) tuple = ArmorWorks.PngSize(File.ReadAllBytes(ArmorWorks.LetterPath(root, work.Id, g, item.Index))) ?? throw new InvalidDataException($"Цвет {item.Index + 1} ({g}): картинка не PNG");
			if ((long)tuple.Item1 * (long)tuple.Item2 > (long)num * (long)num2)
			{
				(num, num2) = tuple;
			}
		}
		YddFile yddFile = new YddFile();
		yddFile.Load(ydd);
		return new ValueTuple<byte[], ArmorCharmBuild>(item2: ArmorCharms.Apply(PedGeometryWriter.SingleDrawable(yddFile), side.Charms, (string img) => File.ReadAllBytes(ArmorCharms.ImagePath(root, work.Id, img)), num, num2) ?? throw new InvalidOperationException("брелков нет"), item1: yddFile.Save());
	}

	private static byte[] Retarget(byte[] ydd, string newBaseName)
	{
		YddFile yddFile = new YddFile();
		yddFile.Load(ydd);
		PedGeometryWriter.SingleDrawable(yddFile);
		yddFile.DrawableDict.Hashes = new uint[1] { JenkHash.GenHash(newBaseName) };
		return yddFile.Save();
	}

	private static Texture Named(Texture src, string name, Texture? donor)
	{
		return new Texture
		{
			Name = name,
			NameHash = JenkHash.GenHash(name),
			Width = src.Width,
			Height = src.Height,
			Depth = src.Depth,
			Levels = src.Levels,
			Format = src.Format,
			Stride = src.Stride,
			Data = src.Data,
			VFT = (donor?.VFT ?? src.VFT),
			Unknown_4h = (donor?.Unknown_4h ?? src.Unknown_4h),
			Unknown_30h = (donor?.Unknown_30h ?? src.Unknown_30h),
			Unknown_32h = (donor?.Unknown_32h ?? src.Unknown_32h),
			UsageData = (donor?.UsageData ?? src.UsageData),
			ExtraFlags = (donor?.ExtraFlags ?? src.ExtraFlags)
		};
	}

	private static void Put(Dictionary<string, IList<SyntheticArmorRpfBuilder.FileEntry>> folders, ArmorSlot slot, string name, byte[] bytes)
	{
		if (!folders.TryGetValue(slot.Folder, out IList<SyntheticArmorRpfBuilder.FileEntry> value))
		{
			value = (folders[slot.Folder] = new List<SyntheticArmorRpfBuilder.FileEntry>());
		}
		if (value.Any((SyntheticArmorRpfBuilder.FileEntry e) => e.FileName.Equals(name, StringComparison.OrdinalIgnoreCase)))
		{
			throw new InvalidOperationException(slot.Folder + "/" + name + " записан дважды");
		}
		long num = OversizedResourceShrinker.PayloadSizeFromHeader(bytes);
		if (num >= 100663296)
		{
			throw new InvalidOperationException($"{slot.Folder}/{name}: {(double)num / 1024.0 / 1024.0:0.0} МБ, игра такой ресурс не возьмёт (предел 96 МБ)");
		}
		value.Add(new SyntheticArmorRpfBuilder.FileEntry
		{
			FileName = name,
			FileBytes = bytes,
			IsResource = true
		});
	}

	private static bool HasAlpha(byte[] bgra)
	{
		for (int i = 3; i < bgra.Length; i += 4)
		{
			if (bgra[i] != byte.MaxValue)
			{
				return true;
			}
		}
		return false;
	}
}
