using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class ArmorServerAdapter
{
	private sealed record TargetSlot(string Folder, int Drawable);

	public sealed record AdaptResult(bool Success, string Message, int MeshesWritten, int TexturesWritten, IReadOnlyList<string> Notes);

	private sealed record SourceComponent(byte[] Mesh, IReadOnlyList<byte[]> Textures);

	private static readonly string[] LettersAtoJ = new string[10] { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j" };

	private static readonly Regex SourceMaleRx = new Regex("^mp_m_freemode_01_.*(gta5rp_skins2|clothes_pack0)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex SourceFemaleRx = new Regex("^mp_f_freemode_01_.*(gta5rp_skins2|freemode_mplts|clothes_pack0)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly TargetSlot[] MaleTargets = new TargetSlot[3]
	{
		new TargetSlot("mp_m_freemode_01_mp_m_january2016", 11),
		new TargetSlot("mp_m_freemode_01_mp_m_january2016", 0),
		new TargetSlot("mp_m_freemode_01_male_heist", 0)
	};

	private static readonly TargetSlot[] FemaleTargets = new TargetSlot[4]
	{
		new TargetSlot("mp_f_freemode_01_mp_f_january2016", 8),
		new TargetSlot("mp_f_freemode_01_mp_f_january2016", 0),
		new TargetSlot("mp_f_freemode_01_female_heist", 0),
		new TargetSlot("mp_f_freemode_01_female_heist", 1)
	};

	private static readonly Regex SourceMaleMajRx = new Regex("^mp_m_freemode_01_.*(january2016|_heist)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex SourceFemaleMajRx = new Regex("^mp_f_freemode_01_.*(january2016|_heist)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly TargetSlot[] Male5RpTargets = new TargetSlot[1]
	{
		new TargetSlot("mp_m_freemode_01_mp_m_gta5rp_skins2", 0)
	};

	private static readonly TargetSlot[] Female5RpTargets = new TargetSlot[2]
	{
		new TargetSlot("mp_f_freemode_01_female_freemode_mplts", 0),
		new TargetSlot("mp_f_freemode_01_mp_f_gta5rp_skins2", 0)
	};

	public static AdaptResult AdaptGta5RpToMajesticInPlace(string rpfPath)
	{
		return Adapt(rpfPath, SourceMaleRx, MaleTargets, SourceFemaleRx, FemaleTargets, "Majestic", "5RP-папок (gta5rp_skins2 / female_freemode_mplts)");
	}

	public static AdaptResult AdaptMajesticToGta5RpInPlace(string rpfPath)
	{
		return Adapt(rpfPath, SourceMaleMajRx, Male5RpTargets, SourceFemaleMajRx, Female5RpTargets, "5RP", "Majestic-папок (january2016 / _heist)");
	}

	private static AdaptResult Adapt(string rpfPath, Regex maleSrcRx, TargetSlot[] maleTargets, Regex femaleSrcRx, TargetSlot[] femaleTargets, string dirLabel, string missingLabel)
	{
		if (!File.Exists(rpfPath))
		{
			return new AdaptResult(Success: false, "rpf не найден: " + rpfPath, 0, 0, Array.Empty<string>());
		}
		List<string> list = new List<string>();
		int meshes = 0;
		int textures = 0;
		using (IArchive archive = RageArchiveWrapper7.Open(rpfPath))
		{
			IArchiveDirectory root = archive.Root;
			SourceComponent sourceComponent = ExtractSource(root, maleSrcRx);
			SourceComponent sourceComponent2 = ExtractSource(root, femaleSrcRx);
			if ((object)sourceComponent == null && (object)sourceComponent2 == null)
			{
				return new AdaptResult(Success: true, "Нет " + missingLabel + " - адаптировать нечего.", 0, 0, list);
			}
			if ((object)sourceComponent2 != null && sourceComponent2.Textures.Count == 0 && (object)sourceComponent != null)
			{
				sourceComponent2 = sourceComponent2 with
				{
					Textures = sourceComponent.Textures
				};
				list.Add("у женского источника нет текстур - использованы мужские");
			}
			if ((object)sourceComponent != null)
			{
				FillTargets(root, sourceComponent, maleTargets, ref meshes, ref textures, list);
			}
			if ((object)sourceComponent2 != null)
			{
				FillTargets(root, sourceComponent2, femaleTargets, ref meshes, ref textures, list);
			}
			if (meshes > 0 || textures > 0)
			{
				archive.Flush();
			}
		}
		string message = ((meshes + textures > 0) ? Loc.T("progress.armorAdapter.adapted", ("meshes", meshes), ("textures", textures), ("dirLabel", dirLabel)) : Loc.T("progress.armorAdapter.slotsAlreadyFilled", ("dirLabel", dirLabel)));
		return new AdaptResult(Success: true, message, meshes, textures, list);
	}

	private static SourceComponent? ExtractSource(IArchiveDirectory root, Regex folderRx)
	{
		IArchiveDirectory archiveDirectory = (from d in root.GetDirectories()
			where folderRx.IsMatch(d.Name)
			orderby d.GetFiles().Count((IArchiveFile f) => f.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)) descending, d.GetFiles().Count() descending
			select d).FirstOrDefault();
		if (archiveDirectory == null)
		{
			return null;
		}
		List<IArchiveFile> source = archiveDirectory.GetFiles().ToList();
		(IArchiveFile, Match) tuple = (from f in source
			select (file: f, m: Regex.Match(f.Name, "^task_(\\d+)_u\\.ydd$", RegexOptions.IgnoreCase)) into x
			where x.m.Success
			select x).OrderBy(((IArchiveFile file, Match m) x) => x.file.Name, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
		if (tuple.Item1 == null)
		{
			return null;
		}
		string meshDrawable = tuple.Item2.Groups[1].Value;
		List<IGrouping<string, (IArchiveFile, Match)>> source2 = (from f in source
			select (file: f, m: Regex.Match(f.Name, "^task_diff_(\\d+)_([a-z])_uni\\.ytd$", RegexOptions.IgnoreCase)) into x
			where x.m.Success
			group x by x.m.Groups[1].Value).ToList();
		List<byte[]> textures = (source2.FirstOrDefault((IGrouping<string, (IArchiveFile file, Match m)> g) => g.Key == meshDrawable) ?? source2.OrderByDescending((IGrouping<string, (IArchiveFile file, Match m)> g) => g.Count()).FirstOrDefault())?.OrderBy(((IArchiveFile file, Match m) x) => x.m.Groups[2].Value, StringComparer.OrdinalIgnoreCase).Select(((IArchiveFile file, Match m) x) => Export(x.file)).ToList() ?? new List<byte[]>();
		return new SourceComponent(Export(tuple.Item1), textures);
	}

	private static void FillTargets(IArchiveDirectory root, SourceComponent src, TargetSlot[] targets, ref int meshes, ref int textures, List<string> notes)
	{
		foreach (TargetSlot slot in targets)
		{
			IArchiveDirectory archiveDirectory = root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(slot.Folder, StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				IArchiveDirectory archiveDirectory2 = root.CreateDirectory();
				archiveDirectory2.Name = slot.Folder;
				archiveDirectory = archiveDirectory2;
			}
			HashSet<string> hashSet = (from f in archiveDirectory.GetFiles()
				select f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
			string text = slot.Drawable.ToString("D3");
			string text2 = "task_" + text + "_u.ydd";
			if (!hashSet.Contains(text2))
			{
				WriteResource(archiveDirectory, text2, src.Mesh);
				meshes++;
			}
			if (src.Textures.Count == 0)
			{
				notes.Add(slot.Folder + "/task_" + text + ": без текстур (источник пуст)");
				continue;
			}
			for (int num = 0; num < LettersAtoJ.Length; num++)
			{
				string value = LettersAtoJ[num];
				string text3 = $"task_diff_{text}_{value}_uni.ytd";
				if (!hashSet.Contains(text3))
				{
					byte[] bytes = RetargetYtd(src.Textures[num % src.Textures.Count], $"task_diff_{text}_{value}_uni", notes);
					WriteResource(archiveDirectory, text3, bytes);
					textures++;
				}
			}
		}
	}

	private static byte[] RetargetYtd(byte[] ytdBytes, string newBaseName, List<string> notes)
	{
		YtdFile ytdFile = new YtdFile();
		ytdFile.Load(ytdBytes);
		Texture[] array = ytdFile.TextureDict?.Textures?.data_items;
		if (array == null || array.Length == 0)
		{
			notes.Add(newBaseName + ": ytd без текстур - скопирован как есть");
			return ytdBytes;
		}
		List<Texture> list = new List<Texture>(array.Length);
		Texture[] array2 = array;
		foreach (Texture texture in array2)
		{
			if (texture == null)
			{
				continue;
			}
			if (array.Length != 1)
			{
				string name = texture.Name;
				if (name == null || !name.StartsWith("task_diff_", StringComparison.OrdinalIgnoreCase))
				{
					goto IL_009e;
				}
			}
			texture.Name = newBaseName;
			texture.NameHash = JenkHash.GenHash(newBaseName.ToLowerInvariant());
			goto IL_009e;
			IL_009e:
			list.Add(texture);
		}
		ytdFile.TextureDict.BuildFromTextureList(list);
		return ytdFile.Save();
	}

	private static byte[] Export(IArchiveFile f)
	{
		using MemoryStream memoryStream = new MemoryStream();
		f.Export(memoryStream);
		return memoryStream.ToArray();
	}

	private static void WriteResource(IArchiveDirectory dir, string name, byte[] bytes)
	{
		if (IsRsc7(bytes))
		{
			IArchiveResourceFile archiveResourceFile = dir.CreateResourceFile();
			archiveResourceFile.Name = name;
			using MemoryStream stream = new MemoryStream(bytes);
			archiveResourceFile.Import(stream);
			return;
		}
		IArchiveBinaryFile archiveBinaryFile = dir.CreateBinaryFile();
		archiveBinaryFile.Name = name;
		archiveBinaryFile.IsEncrypted = false;
		archiveBinaryFile.IsCompressed = false;
		archiveBinaryFile.UncompressedSize = bytes.LongLength;
		using MemoryStream stream2 = new MemoryStream(bytes);
		archiveBinaryFile.Import(stream2);
	}

	private static bool IsRsc7(byte[] d)
	{
		if (d.Length >= 4 && d[0] == 82 && d[1] == 83 && d[2] == 67)
		{
			return d[3] == 55;
		}
		return false;
	}
}
