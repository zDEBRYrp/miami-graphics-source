using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Mapping;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedGameFiles
{
	public sealed class Hit
	{
		public RpfFileEntry Entry { get; set; }

		public string Source { get; set; } = "";

		public int Order { get; set; }

		public bool Patch { get; set; }

		internal bool Beats(Hit other)
		{
			if (Patch == other.Patch)
			{
				return Order >= other.Order;
			}
			return Patch;
		}
	}

	public const int BaseOrder = -1000;

	private readonly Dictionary<string, Dictionary<string, Hit>> _byFolder = new Dictionary<string, Dictionary<string, Hit>>(StringComparer.OrdinalIgnoreCase);

	private readonly List<string> _scanned = new List<string>();

	private static readonly Regex OrderRx = new Regex("<order\\s+value\\s*=\\s*\"(\\d+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	public IReadOnlyList<string> Scanned => _scanned;

	public static PedGameFiles Open(string gtaRoot, IEnumerable<string> folders, IEnumerable<string> archives, CancellationToken ct = default(CancellationToken), Action<string>? log = null)
	{
		if (string.IsNullOrWhiteSpace(gtaRoot) || !File.Exists(Path.Combine(gtaRoot, "x64v.rpf")))
		{
			throw new DirectoryNotFoundException("Не найдена папка GTA V: " + gtaRoot);
		}
		VanillaGameIndex.EnsureKeys();
		if (log == null)
		{
			log = (string _) =>
			{
			};
		}
		HashSet<string> hashSet = new HashSet<string>(folders, StringComparer.OrdinalIgnoreCase);
		PedGameFiles pedGameFiles = new PedGameFiles();
		foreach (string item in hashSet)
		{
			pedGameFiles._byFolder[item] = new Dictionary<string, Hit>(StringComparer.OrdinalIgnoreCase);
		}
		List<(string, string)> list = new List<(string, string)>();
		foreach (string item2 in archives.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			string text = Path.Combine(gtaRoot, item2.Replace('/', Path.DirectorySeparatorChar));
			if (!File.Exists(text))
			{
				throw new FileNotFoundException("В папке игры нет архива " + item2, text);
			}
			list.Add((item2.Replace('\\', '/'), text));
		}
		foreach (string pack in PatchPacks(gtaRoot))
		{
			if (!list.Any(((string rel, string full) x) => string.Equals(x.full, pack, StringComparison.OrdinalIgnoreCase)))
			{
				list.Add((Path.GetRelativePath(gtaRoot, pack).Replace('\\', '/'), pack));
			}
		}
		foreach (var item3 in list)
		{
			var (rel, full) = item3;
			ct.ThrowIfCancellationRequested();
			RpfFile rpfFile = new RpfFile(full, rel);
			List<string> errors = new List<string>();
			rpfFile.ScanStructure((string _) =>
			{
			}, (string e) =>
			{
				string text3 = ForeignNestedOutsideModels(e, rel);
				if (text3 != null)
				{
					log($"  {rel}: пропущен вложенный архив без файлов педов {text3}: {ScanError(e, full)}");
				}
				else
				{
					errors.Add(e);
					log("  " + rel + ": " + e);
				}
			});
			if (errors.Count > 0)
			{
				throw new IOException("Не удалось прочитать архив игры " + rel + ": " + ScanError(errors[0], full) + ((errors.Count > 1) ? $" (и ещё ошибок: {errors.Count - 1})" : ""));
			}
			int num = (IsBaseArchive(rel) ? (-1000) : ReadOrder(rpfFile, rel));
			bool patch = rel.StartsWith("update/x64/dlcpacks/patch", StringComparison.OrdinalIgnoreCase);
			int num2 = 0;
			foreach (RpfFile item4 in All(rpfFile))
			{
				foreach (RpfFileEntry item5 in (item4.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>())
				{
					if (item5.File != item4 || item5.NameLower.EndsWith(".rpf", StringComparison.Ordinal))
					{
						continue;
					}
					string text2 = FolderOf(item5.Path);
					if (text2 != null && pedGameFiles._byFolder.TryGetValue(text2, out Dictionary<string, Hit> value))
					{
						Hit hit = new Hit
						{
							Entry = item5,
							Source = rel + "\\" + item5.Path.Substring(item5.Path.IndexOf('\\') + 1),
							Order = num,
							Patch = patch
						};
						if (!value.TryGetValue(item5.Name, out var value2) || hit.Beats(value2))
						{
							value[item5.Name] = hit;
							num2++;
						}
					}
				}
			}
			if (num2 > 0)
			{
				log($"  {rel} (order {num}): {num2} файлов в нужных папках");
			}
			pedGameFiles._scanned.Add(rel);
		}
		return pedGameFiles;
	}

	public static IReadOnlyList<string> PatchPacks(string gtaRoot)
	{
		string path = Path.Combine(gtaRoot, "update", "x64", "dlcpacks");
		if (!Directory.Exists(path))
		{
			return Array.Empty<string>();
		}
		return (from d in Directory.EnumerateDirectories(path, "patch*").OrderBy((string d) => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
			select Path.Combine(d, "dlc.rpf")).Where(File.Exists).ToList();
	}

	public static string Fingerprint(string gtaRoot, IEnumerable<string> archives)
	{
		StringBuilder stringBuilder = new StringBuilder();
		foreach (string item in archives.Select((string a) => Path.Combine(gtaRoot, a.Replace('/', Path.DirectorySeparatorChar))).Concat(PatchPacks(gtaRoot)))
		{
			FileInfo fileInfo = new FileInfo(item);
			stringBuilder.Append(Path.GetRelativePath(gtaRoot, item).Replace('\\', '/')).Append(':').Append(fileInfo.Exists ? fileInfo.Length : (-1))
				.Append(':')
				.Append(fileInfo.Exists ? fileInfo.LastWriteTimeUtc.Ticks : 0)
				.Append('\n');
		}
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).Substring(0, 16).ToLowerInvariant();
	}

	public Hit? Find(string folder, string name)
	{
		if (!_byFolder.TryGetValue(folder, out Dictionary<string, Hit> value) || !value.TryGetValue(name, out var value2))
		{
			return null;
		}
		return value2;
	}

	public IReadOnlyList<string> Names(string folder)
	{
		if (!_byFolder.TryGetValue(folder, out Dictionary<string, Hit> value))
		{
			return Array.Empty<string>();
		}
		return value.Keys.OrderBy((string n) => n, StringComparer.OrdinalIgnoreCase).ToList();
	}

	public byte[] Raw(string folder, string name)
	{
		Hit hit = Find(folder, name) ?? throw new FileNotFoundException("В игре нет файла " + folder + "/" + name);
		byte[] array = hit.Entry.File.ExtractFile(hit.Entry) ?? throw new IOException("Не удалось прочитать " + hit.Source + ": " + hit.Entry.File.LastError);
		if (!(hit.Entry is RpfResourceFileEntry entry))
		{
			return array;
		}
		return ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array));
	}

	public YddFile LoadYdd(string folder, string name)
	{
		Hit hit = Find(folder, name) ?? throw new FileNotFoundException("В игре нет файла " + folder + "/" + name);
		return RpfFile.GetFile<YddFile>(hit.Entry) ?? throw new IOException("Не удалось прочитать " + hit.Source);
	}

	public YtdFile LoadYtd(string folder, string name)
	{
		Hit hit = Find(folder, name) ?? throw new FileNotFoundException("В игре нет файла " + folder + "/" + name);
		return RpfFile.GetFile<YtdFile>(hit.Entry) ?? throw new IOException("Не удалось прочитать " + hit.Source);
	}

	private static bool IsBaseArchive(string rel)
	{
		if (!rel.Contains('/'))
		{
			return rel.StartsWith("x64", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static int ReadOrder(RpfFile dlc, string rel)
	{
		List<RpfEntry> allEntries = dlc.AllEntries;
		RpfFileEntry rpfFileEntry = ((allEntries != null) ? allEntries.OfType<RpfFileEntry>().FirstOrDefault((RpfFileEntry e) => e.File == dlc && e.NameLower == "setup2.xml") : null);
		if (rpfFileEntry == null)
		{
			return 0;
		}
		byte[] bytes = dlc.ExtractFile(rpfFileEntry) ?? throw new IOException("Не удалось прочитать setup2.xml в " + rel + ": " + (dlc.LastException?.Message ?? dlc.LastError));
		Match match = OrderRx.Match(Encoding.UTF8.GetString(bytes));
		if (!match.Success || !int.TryParse(match.Groups[1].Value, out var result))
		{
			return 0;
		}
		return result;
	}

	private static string ScanError(string error, string fullPath)
	{
		string text = error.Split('\n')[0].TrimEnd('\r');
		if (!text.StartsWith(fullPath + ": ", StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		string text2 = text;
		int num = fullPath.Length + 2;
		return text2.Substring(num, text2.Length - num);
	}

	internal static string? ForeignNestedOutsideModels(string error, string rel)
	{
		string text = error.Split('\n')[0];
		int num = text.IndexOf(": ", StringComparison.Ordinal);
		if (num <= 0)
		{
			return null;
		}
		string text2 = text.Substring(0, num).Replace('\\', '/');
		if (!text2.StartsWith(rel + "/", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (!text2.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		string text3 = text2;
		int num2 = rel.Length + 1;
		string text4 = text3.Substring(num2, text3.Length - num2);
		if (!text4.StartsWith("x64/models/", StringComparison.OrdinalIgnoreCase) && !text4.StartsWith("models/", StringComparison.OrdinalIgnoreCase) && !text4.Contains("/models/", StringComparison.OrdinalIgnoreCase))
		{
			return text4;
		}
		return null;
	}

	private static string? FolderOf(string path)
	{
		int num = path.LastIndexOf('\\');
		if (num <= 0)
		{
			return null;
		}
		int num2 = path.LastIndexOf('\\', num - 1);
		return path.Substring(num2 + 1, num - num2 - 1);
	}

	private static IEnumerable<RpfFile> All(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(All));
	}
}
