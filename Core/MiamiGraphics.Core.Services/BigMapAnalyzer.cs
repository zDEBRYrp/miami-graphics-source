using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services;

public static class BigMapAnalyzer
{
	public sealed record PlanEntry(string SourceRel, string TargetPath, long SizeBytes, string Sha256);

	public sealed class Analysis
	{
		public string PackFormat { get; set; } = "A";

		public List<PlanEntry> Entries { get; } = new List<PlanEntry>();

		public List<string> Warnings { get; } = new List<string>();

		public List<string> PhotoPaths { get; } = new List<string>();

		public long TotalBytes => Entries.Sum((PlanEntry e) => e.SizeBytes);

		public bool IsInstallable { get; set; }
	}

	public const string MapRpfTarget = "x64/levels/gta5/minimap.rpf";

	public const string SpexRpfTarget = "x64/levels/gta5/spexvector.rpf";

	public const string GenericRpfTarget = "x64/data/cdimages/scaleform_generic.rpf";

	public const string MinimapRpfDir = "x64/patch/data/cdimages/scaleform_minimap.rpf";

	public const string YmtTarget = "x64/data/tune/minimap.ymt";

	public const string ZoomTarget = "common/data/ui/mapzoomdata.meta";

	public const string ImagesMetaTarget = "common/data/levels/gta5/images.meta";

	public const string LegacyImagesMetaTarget = "common/data/images.meta";

	public static readonly string[] CanonTiles = new string[13]
	{
		"minimap_0_0.ytd", "minimap_0_1.ytd", "minimap_1_0.ytd", "minimap_1_1.ytd", "minimap_2_0.ytd", "minimap_2_1.ytd", "minimap_lod_128.ytd", "minimap_sea_0_0.ytd", "minimap_sea_0_1.ytd", "minimap_sea_1_0.ytd",
		"minimap_sea_1_1.ytd", "minimap_sea_2_0.ytd", "minimap_sea_2_1.ytd"
	};

	private static readonly string[] PhotoExts = new string[5] { ".png", ".jpg", ".jpeg", ".webp", ".bmp" };

	private static readonly string[] IgnoreExts = new string[6] { ".txt", ".url", ".lnk", ".db", ".ini", ".md" };

	public static Analysis Analyze(string extractedRoot, string? outPackageDir = null)
	{
		if (!Directory.Exists(extractedRoot))
		{
			throw new DirectoryNotFoundException(extractedRoot);
		}
		Analysis analysis = new Analysis();
		string[] files = Directory.GetFiles(extractedRoot, "*", SearchOption.AllDirectories);
		string text = Directory.GetDirectories(extractedRoot, "minimap.rpf", SearchOption.AllDirectories).FirstOrDefault((string d) => Directory.GetFiles(d, "*.ydd", SearchOption.AllDirectories).Length != 0);
		string text2 = null;
		string text3 = null;
		string text4 = null;
		string text5 = null;
		string text6 = null;
		string text7 = null;
		Dictionary<string, string> tileFiles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string[] array = files;
		foreach (string text8 in array)
		{
			string fileName = Path.GetFileName(text8);
			string text9 = Path.GetExtension(text8).ToLowerInvariant();
			if (Enumerable.Contains(PhotoExts, text9))
			{
				analysis.PhotoPaths.Add(text8);
			}
			else
			{
				if (Enumerable.Contains(IgnoreExts, text9))
				{
					continue;
				}
				if (fileName.Equals("minimap.rpf", StringComparison.OrdinalIgnoreCase))
				{
					byte[] array2 = Read(text8);
					if (array2 != null && IsRpf(array2))
					{
						text2 = text8;
					}
					else
					{
						analysis.Warnings.Add("minimap.rpf найден, но это не RPF7 - пропущен (" + text8 + ")");
					}
				}
				else if (fileName.Equals("spexvector.rpf", StringComparison.OrdinalIgnoreCase))
				{
					text3 = text8;
				}
				else if (fileName.Equals("scaleform_generic.rpf", StringComparison.OrdinalIgnoreCase))
				{
					byte[] array3 = Read(text8);
					if (array3 != null && IsRpf(array3))
					{
						text4 = text8;
					}
					else
					{
						analysis.Warnings.Add("scaleform_generic.rpf найден, но это не RPF7 - пропущен (" + text8 + ")");
					}
				}
				else if (fileName.Equals("minimap.ymt", StringComparison.OrdinalIgnoreCase))
				{
					text5 = text8;
				}
				else if (fileName.Equals("mapzoomdata.meta", StringComparison.OrdinalIgnoreCase))
				{
					text6 = text8;
				}
				else if (fileName.Equals("images.meta", StringComparison.OrdinalIgnoreCase))
				{
					text7 = text8;
				}
				else if (text9 == ".ytd" && fileName.StartsWith("minimap_", StringComparison.OrdinalIgnoreCase))
				{
					tileFiles[fileName] = text8;
				}
				else if (text9 == ".gfx")
				{
					dictionary[fileName] = text8;
				}
			}
		}
		List<(string, string, byte[])> list = new List<(string, string, byte[])>();
		if (text2 != null)
		{
			list.Add((text2, "x64/levels/gta5/minimap.rpf", null));
		}
		else if (text != null)
		{
			byte[] array4 = RepackFolderToOpenRpf(text);
			list.Add((text, "x64/levels/gta5/minimap.rpf", array4));
			analysis.PackFormat = "B";
			analysis.Warnings.Add($"minimap.rpf был распакован папкой - репакнут в RPF7 ({array4.Length:N0} байт)");
		}
		if (text3 != null)
		{
			list.Add((text3, "x64/levels/gta5/spexvector.rpf", null));
			analysis.PackFormat = "E";
			if (text7 == null)
			{
				analysis.Warnings.Add("spexvector.rpf без images.meta - карта НЕ зарегистрируется в игре");
			}
		}
		if (text7 != null)
		{
			if (text3 == null)
			{
				analysis.Warnings.Add("images.meta без spexvector.rpf - вероятно, обрезанный mirz-пак");
			}
			list.Add((text7, "common/data/levels/gta5/images.meta", null));
		}
		string value;
		string key;
		if (text4 != null)
		{
			list.Add((text4, "x64/data/cdimages/scaleform_generic.rpf", null));
			if (analysis.PackFormat == "A")
			{
				analysis.PackFormat = "C";
			}
			if (tileFiles.Count > 0)
			{
				analysis.Warnings.Add("И целый scaleform_generic.rpf, И loose-тайлы: тайлы проигнорированы (целый rpf уже их содержит)");
			}
		}
		else
		{
			foreach (KeyValuePair<string, string> item5 in tileFiles.OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
			{
				item5.Deconstruct(out value, out key);
				string text10 = value;
				string item = key;
				list.Add((item, "x64/data/cdimages/scaleform_generic.rpf/" + text10.ToLowerInvariant(), null));
			}
			List<string> list2 = CanonTiles.Where((string t) => !tileFiles.ContainsKey(t)).ToList();
			if (tileFiles.Count > 0 && list2.Count > 0)
			{
				analysis.Warnings.Add($"Тайлов угловой миникарты {tileFiles.Count}/13, нет: {string.Join(", ", list2)}");
			}
		}
		foreach (KeyValuePair<string, string> item6 in dictionary.OrderBy((KeyValuePair<string, string> kv) => kv.Key, StringComparer.OrdinalIgnoreCase))
		{
			item6.Deconstruct(out key, out value);
			string text11 = key;
			string item2 = value;
			list.Add((item2, "x64/patch/data/cdimages/scaleform_minimap.rpf/" + text11.ToLowerInvariant(), null));
		}
		if (text5 != null)
		{
			list.Add((text5, "x64/data/tune/minimap.ymt", null));
		}
		if (text6 != null)
		{
			list.Add((text6, "common/data/ui/mapzoomdata.meta", null));
		}
		if (!(analysis.IsInstallable = text2 != null || text != null || text3 != null || text4 != null))
		{
			analysis.Warnings.Add("Не найдена сама карта (ни minimap.rpf, ни spexvector.rpf, ни scaleform_generic.rpf) - ставить нечего");
		}
		if (analysis.PackFormat == "A" && dictionary.Count == 0 && tileFiles.Count > 0)
		{
			analysis.PackFormat = "D";
		}
		foreach (var item7 in list)
		{
			string item3 = item7.Item1;
			string item4 = item7.Item2;
			byte[] array5 = item7.Item3 ?? File.ReadAllBytes(item3);
			string text12 = "files/" + item4;
			analysis.Entries.Add(new PlanEntry(text12, item4, array5.LongLength, Sha256Hex(array5)));
			if (outPackageDir != null)
			{
				string path = Path.Combine(outPackageDir, text12.Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllBytes(path, array5);
			}
		}
		if (outPackageDir != null)
		{
			var value2 = new
			{
				schema = 1,
				packFormat = analysis.PackFormat,
				entries = analysis.Entries.Select((PlanEntry e) => new
				{
					sourceRel = e.SourceRel,
					targetPath = e.TargetPath,
					sizeBytes = e.SizeBytes,
					sha256 = e.Sha256
				})
			};
			File.WriteAllText(Path.Combine(outPackageDir, "manifest.json"), JsonSerializer.Serialize(value2, new JsonSerializerOptions
			{
				WriteIndented = true
			}), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		return analysis;
		static bool IsRpf(byte[] b)
		{
			if (b.Length >= 4 && b[0] == 55 && b[1] == 70 && b[2] == 80)
			{
				return b[3] == 82;
			}
			return false;
		}
		static byte[]? Read(string p)
		{
			try
			{
				return File.ReadAllBytes(p);
			}
			catch
			{
				return null;
			}
		}
	}

	public static List<PlanEntry> ReadManifest(string packageDir)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllText(Path.Combine(packageDir, "manifest.json")));
		List<PlanEntry> list = new List<PlanEntry>();
		foreach (JsonElement item in jsonDocument.RootElement.GetProperty("entries").EnumerateArray())
		{
			list.Add(new PlanEntry(item.GetProperty("sourceRel").GetString(), item.GetProperty("targetPath").GetString(), item.GetProperty("sizeBytes").GetInt64(), item.GetProperty("sha256").GetString() ?? ""));
		}
		return list;
	}

	public static byte[] RepackFolderToOpenRpf(string srcFolder)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_bigmap_repack_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Create(text);
			Pack(srcFolder, rageArchiveWrapper.Root);
			rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
			rageArchiveWrapper.Flush();
			rageArchiveWrapper.Dispose();
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
		static void Pack(string fsDir, IArchiveDirectory arcDir)
		{
			foreach (string item in Directory.GetFiles(fsDir).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				byte[] array = File.ReadAllBytes(item);
				if (array.Length >= 4 && array[0] == 82 && array[1] == 83 && array[2] == 67)
				{
					IArchiveResourceFile archiveResourceFile = arcDir.CreateResourceFile();
					archiveResourceFile.Name = Path.GetFileName(item).ToLowerInvariant();
					archiveResourceFile.Import(new MemoryStream(array));
				}
				else
				{
					IArchiveBinaryFile archiveBinaryFile = arcDir.CreateBinaryFile();
					archiveBinaryFile.Name = Path.GetFileName(item).ToLowerInvariant();
					archiveBinaryFile.IsCompressed = true;
					archiveBinaryFile.UncompressedSize = (uint)array.Length;
					archiveBinaryFile.Import(new MemoryStream(array));
				}
			}
			foreach (string item2 in Directory.GetDirectories(fsDir).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				IArchiveDirectory archiveDirectory = arcDir.CreateDirectory();
				archiveDirectory.Name = Path.GetFileName(item2).ToLowerInvariant();
				Pack(item2, archiveDirectory);
			}
		}
	}

	private static string Sha256Hex(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(data));
	}
}
