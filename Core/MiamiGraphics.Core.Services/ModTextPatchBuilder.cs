using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;

namespace MiamiGraphics.Core.Services;

public sealed class ModTextPatchBuilder
{
	public sealed record Edit(string Key, string Value);

	public sealed record FilePlan(string TargetPath, IReadOnlyList<Edit> Edits, string? ReplacementText = null, (string Pattern, string Replacement)? Regex = null);

	public sealed record Result(bool Success, string? ErrorMessage, string? PatchDirectory, IReadOnlyList<string> Changed, IReadOnlyList<string> Skipped, IReadOnlyList<Skip>? Skips = null);

	public enum SkipReason
	{
		NoEntry,
		Unreadable,
		NoKey
	}

	public sealed record Skip(string TargetPath, SkipReason Reason, string? Key = null);

	private readonly string _gtaRoot;

	public ModTextPatchBuilder(string gtaRoot)
	{
		_gtaRoot = gtaRoot;
	}

	public Result Build(string archiveRelPath, IReadOnlyList<FilePlan> plans, string workDir, string? readFrom = null)
	{
		List<string> list = new List<string>();
		List<string> list2 = new List<string>();
		List<Skip> list3 = new List<Skip>();
		List<PatchAction> list4 = new List<PatchAction>();
		string text = readFrom ?? Path.Combine(_gtaRoot, archiveRelPath);
		if (!File.Exists(text))
		{
			return new Result(Success: false, Loc.T("error.optMod.archiveNotFound", ("path", text)), null, list, list2, list3);
		}
		Directory.CreateDirectory(workDir);
		string text2 = Path.Combine(workDir, "patch_files");
		Directory.CreateDirectory(text2);
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text);
			foreach (FilePlan plan in plans)
			{
				IArchiveFile archiveFile = FindFile(rageArchiveWrapper.Root, plan.TargetPath);
				if (archiveFile == null)
				{
					list2.Add(plan.TargetPath + ": записи нет в архиве");
					list3.Add(new Skip(plan.TargetPath, SkipReason.NoEntry));
					continue;
				}
				byte[] array = ReadBytes(archiveFile);
				if (array == null)
				{
					list2.Add(plan.TargetPath + ": не удалось прочитать");
					list3.Add(new Skip(plan.TargetPath, SkipReason.Unreadable));
					continue;
				}
				(string, string)? regex = plan.Regex;
				byte[] array2;
				int applied;
				if (regex.HasValue)
				{
					(string, string) valueOrDefault = regex.GetValueOrDefault();
					string text3 = Encoding.Latin1.GetString(array);
					string text4 = Regex.Replace(text3, valueOrDefault.Item1, valueOrDefault.Item2, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(10.0));
					array2 = Encoding.Latin1.GetBytes(text4);
					applied = ((!string.Equals(text4, text3, StringComparison.Ordinal)) ? 1 : 0);
				}
				else
				{
					string replacementText = plan.ReplacementText;
					if (replacementText != null)
					{
						array2 = Encoding.Latin1.GetBytes(replacementText);
						applied = 1;
					}
					else
					{
						array2 = ApplyEdits(array, plan.Edits, out applied, out List<string> missing);
						foreach (string item2 in missing)
						{
							list2.Add(plan.TargetPath + ": ключа '" + item2 + "' в файле нет");
							list3.Add(new Skip(plan.TargetPath, SkipReason.NoKey, item2));
						}
					}
				}
				if (applied == 0)
				{
					list2.Add(plan.TargetPath + ": нечего менять");
					continue;
				}
				if (array2.Length == array.Length && array2.AsSpan().SequenceEqual(array))
				{
					list2.Add(plan.TargetPath + ": значения уже стоят");
					continue;
				}
				string path = Path.Combine(text2, RpfDiffEngine.DiskSafePath(plan.TargetPath).Replace('/', Path.DirectorySeparatorChar));
				Directory.CreateDirectory(Path.GetDirectoryName(path));
				File.WriteAllBytes(path, array2);
				list4.Add(new PatchAction
				{
					Type = ActionType.Replace,
					TargetPath = plan.TargetPath,
					SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(plan.TargetPath),
					Size = array2.Length,
					Sha256 = Sha256(array2),
					IsWholeReplaceNestedRpf = false
				});
				List<string> list5 = list;
				string item;
				if (plan.Regex.HasValue)
				{
					item = plan.TargetPath + ": заменено по шаблону";
				}
				else
				{
					item = ((plan.ReplacementText == null) ? $"{plan.TargetPath}: {applied} {Plural(applied)}" : (plan.TargetPath + ": файл заменён целиком"));
				}
				list5.Add(item);
			}
		}
		catch (Exception ex)
		{
			return new Result(Success: false, Loc.T("error.optMod.archiveReadFailed", ("reason", ex.GetType().Name + ": " + ex.Message)), null, list, list2, list3);
		}
		if (list4.Count == 0)
		{
			return new Result(Success: true, null, null, list, list2, list3);
		}
		string contents = JsonSerializer.Serialize(new DiffManifest
		{
			ReduxName = "optimization",
			ParsedAt = DateTime.UtcNow,
			TotalPatchSize = list4.Sum((PatchAction a) => a.Size),
			Actions = list4
		}, new JsonSerializerOptions
		{
			WriteIndented = true,
			Converters = { (JsonConverter)new JsonStringEnumConverter() }
		});
		File.WriteAllText(Path.Combine(workDir, "manifest.json"), contents);
		return new Result(Success: true, null, workDir, list, list2, list3);
	}

	private static string Plural(int n)
	{
		int num = n % 10;
		int num2 = n % 100;
		if (num == 1 && num2 != 11)
		{
			return "строка";
		}
		if (num >= 2 && num <= 4 && (num2 < 12 || num2 > 14))
		{
			return "строки";
		}
		return "строк";
	}

	internal static byte[] ApplyEdits(byte[] original, IReadOnlyList<Edit> edits, out int applied, out List<string> missing)
	{
		Encoding latin = Encoding.Latin1;
		string text = latin.GetString(original);
		Dictionary<string, string> dictionary = edits.ToDictionary((Edit e) => e.Key, (Edit e) => e.Value, StringComparer.OrdinalIgnoreCase);
		HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		StringBuilder stringBuilder = new StringBuilder(text.Length + 64);
		applied = 0;
		int num = 0;
		while (num < text.Length)
		{
			int num2 = text.IndexOf('\n', num);
			int num3 = ((num2 < 0) ? text.Length : (num2 + 1));
			string text2 = text.Substring(num, num3 - num);
			num = num3;
			string text3 = text2.TrimEnd('\r', '\n');
			string value = text2.Substring(text3.Length);
			string text4 = text3.TrimStart();
			if (text4.Length == 0 || text4.StartsWith("#"))
			{
				stringBuilder.Append(text2);
				continue;
			}
			int num4 = text4.IndexOfAny(new char[2] { ' ', '\t' });
			string text5 = ((num4 < 0) ? text4 : text4.Substring(0, num4));
			if (!dictionary.TryGetValue(text5, out var value2))
			{
				stringBuilder.Append(text2);
				continue;
			}
			string value3 = text3.Substring(0, text3.Length - text4.Length);
			string text6 = ((num4 < 0) ? "\t" : text4.Substring(num4, text4.Length - num4 - text4.Substring(num4).TrimStart().Length));
			string obj = ((num4 < 0) ? "" : text4.Substring(num4 + text6.Length));
			string value4 = obj.Substring(obj.TrimEnd(' ', '\t').Length);
			stringBuilder.Append(value3).Append(text5).Append((text6.Length > 0) ? text6 : "\t")
				.Append(value2)
				.Append(value4)
				.Append(value);
			applied++;
			seen.Add(text5);
		}
		missing = dictionary.Keys.Where((string k) => !seen.Contains(k)).ToList();
		return latin.GetBytes(stringBuilder.ToString());
	}

	public static string? TryReadText(IArchiveDirectory root, string path)
	{
		IArchiveFile archiveFile = FindFile(root, path);
		if (archiveFile == null)
		{
			return null;
		}
		byte[] array = ReadBytes(archiveFile);
		if (array != null)
		{
			return Encoding.Latin1.GetString(array);
		}
		return null;
	}

	public static Dictionary<string, string> ParseKeyValues(string text)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string[] array = text.Split('\n');
		for (int i = 0; i < array.Length; i++)
		{
			string text2 = array[i].TrimEnd('\r').Trim();
			if (text2.Length == 0 || text2.StartsWith("#"))
			{
				continue;
			}
			int num = text2.IndexOfAny(new char[2] { ' ', '\t' });
			if (num >= 0)
			{
				string key = text2.Substring(0, num);
				string text3 = text2.Substring(num).Trim();
				if (text3.Length > 0)
				{
					dictionary[key] = text3;
				}
			}
		}
		return dictionary;
	}

	private static IArchiveFile? FindFile(IArchiveDirectory dir, string path)
	{
		string[] parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = dir;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			if (archiveDirectory == null)
			{
				break;
			}
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => string.Equals(d.Name, parts[i], StringComparison.OrdinalIgnoreCase));
		}
		return archiveDirectory?.GetFiles().FirstOrDefault((IArchiveFile f) => string.Equals(f.Name, parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	private static byte[]? ReadBytes(IArchiveFile file)
	{
		if (!(file is IArchiveBinaryFile archiveBinaryFile))
		{
			return null;
		}
		using MemoryStream memoryStream = new MemoryStream();
		archiveBinaryFile.Export(memoryStream);
		byte[] array = memoryStream.ToArray();
		if (archiveBinaryFile.IsEncrypted)
		{
			uint num = (uint)((int)GTA5Hash.CalculateHash(archiveBinaryFile.Name) + (int)archiveBinaryFile.UncompressedSize + 61) % 101u;
			byte[][] pC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
			if (pC_NG_KEYS != null && pC_NG_KEYS.Length > 0 && pC_NG_KEYS.Length > num)
			{
				byte[] array2 = pC_NG_KEYS[num];
				if (array2 != null && array2.Length > 0)
				{
					array = GTA5Crypto.Decrypt(array, array2);
				}
			}
		}
		if (!archiveBinaryFile.IsCompressed)
		{
			return array;
		}
		try
		{
			using MemoryStream stream = new MemoryStream(array);
			using DeflateStream deflateStream = new DeflateStream(stream, CompressionMode.Decompress);
			using MemoryStream memoryStream2 = new MemoryStream((int)Math.Max(archiveBinaryFile.UncompressedSize, 1024L));
			deflateStream.CopyTo(memoryStream2);
			return memoryStream2.ToArray();
		}
		catch
		{
			return array;
		}
	}

	private static string Sha256(byte[] data)
	{
		using SHA256 sHA = SHA256.Create();
		return Convert.ToHexString(sHA.ComputeHash(data)).ToLowerInvariant();
	}
}
