using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using CodeWalker.GameFiles;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class PlaceRpfContent
{
	public sealed record Result(int Entries, int Bytes, int Content, List<string> Diffs);

	public static Result Compare(string mgRpf, string coreRpf, int max = 40)
	{
		Dictionary<string, RpfEntryDigest.Entry> dictionary = RpfEntryDigest.Of(mgRpf).ToDictionary((RpfEntryDigest.Entry e) => e.Path, StringComparer.Ordinal);
		Dictionary<string, RpfEntryDigest.Entry> dictionary2 = RpfEntryDigest.Of(coreRpf).ToDictionary((RpfEntryDigest.Entry e) => e.Path, StringComparer.Ordinal);
		List<string> list = new List<string>();
		int num = 0;
		int num2 = 0;
		foreach (string item in dictionary.Keys.Except(dictionary2.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			list.Add(item + ": у ядра нет");
		}
		foreach (string item2 in dictionary2.Keys.Except(dictionary.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			list.Add(item2 + ": у MG нет");
		}
		List<string> list2 = new List<string>();
		foreach (string item3 in dictionary.Keys.Intersect(dictionary2.Keys).OrderBy((string x) => x, StringComparer.Ordinal))
		{
			RpfEntryDigest.Entry entry = dictionary[item3];
			RpfEntryDigest.Entry entry2 = dictionary2[item3];
			RpfEntryDigest.Entry entry3 = entry;
			if (entry3.Kind != entry2.Kind)
			{
				list.Add($"{item3}: вид MG {entry3.Kind} / ядро {entry2.Kind}");
			}
			else if (entry3.Kind == "binary" && (entry3.Sha != entry2.Sha || entry3.F12 != entry2.F12))
			{
				list.Add($"{item3}: двоичный файл разный (sha256 MG {entry3.Sha.Substring(0, 12)} / ядро {entry2.Sha.Substring(0, 12)})");
			}
			else if (entry3.Sha == entry2.Sha)
			{
				num++;
			}
			else
			{
				list2.Add(item3);
			}
		}
		if (list2.Count > 0)
		{
			Dictionary<string, byte[]> dictionary3 = PatchCustomizationSupport.ExtractManyFromArchive(mgRpf, list2);
			Dictionary<string, byte[]> dictionary4 = PatchCustomizationSupport.ExtractManyFromArchive(coreRpf, list2);
			string text = Path.Combine(Path.GetTempPath(), "mg_place_content", Guid.NewGuid().ToString("N").Substring(0, 10));
			try
			{
				foreach (string item4 in list2)
				{
					if (!dictionary3.TryGetValue(item4, out var value) || !dictionary4.TryGetValue(item4, out var value2))
					{
						list.Add(item4 + ": не прочитан");
						continue;
					}
					string text2 = Digest(item4, value, Path.Combine(text, "mg", item4.Replace('/', '_')));
					string text3 = Digest(item4, value2, Path.Combine(text, "core", item4.Replace('/', '_')));
					if (text2 == null || text3 == null)
					{
						list.Add(item4 + ": ресурс не выгрузился (" + ((text2 == null) ? "MG" : "ядро") + ")");
					}
					else if (text2 == text3)
					{
						num2++;
					}
					else
					{
						list.Add(item4 + ": содержимое разное (" + First(text2, text3) + ")");
					}
				}
			}
			finally
			{
				try
				{
					Directory.Delete(text, recursive: true);
				}
				catch
				{
				}
			}
		}
		return new Result(dictionary.Count, num, num2, list.Take(max).ToList());
	}

	private static string First(string a, string b)
	{
		int i;
		for (i = 0; i < a.Length && i < b.Length && a[i] == b[i]; i++)
		{
		}
		return $"с символа {i}: MG «{At(a)}» / ядро «{At(b)}»";
		string At(string s)
		{
			if (i < s.Length)
			{
				return s.Substring(i, Math.Min(80, s.Length - i)).Replace("\n", "⏎");
			}
			return "(конец)";
		}
	}

	internal static string? Digest(string path, byte[] data, string ddsDir)
	{
		try
		{
			Directory.CreateDirectory(ddsDir);
			string text = Path.GetExtension(path).ToLowerInvariant();
			if (text == null)
			{
				goto IL_019f;
			}
			int length = text.Length;
			string xml;
			string filename;
			if (length != 4)
			{
				if (length != 5)
				{
					goto IL_019f;
				}
				char c = text[2];
				if (c != 'm')
				{
					if (c != 't' || !(text == ".ytyp"))
					{
						goto IL_019f;
					}
					YtypFile ytypFile = new YtypFile();
					ytypFile.Load(data);
					xml = MetaXml.GetXml(ytypFile, out filename);
				}
				else
				{
					if (!(text == ".ymap"))
					{
						goto IL_019f;
					}
					YmapFile ymapFile = new YmapFile();
					ymapFile.Load(data);
					xml = MetaXml.GetXml(ymapFile, out filename);
				}
			}
			else
			{
				switch (text[2])
				{
				case 'd':
					break;
				case 'f':
					goto IL_009b;
				case 't':
					goto IL_00b0;
				case 'b':
					goto IL_00c5;
				default:
					goto IL_019f;
				}
				if (!(text == ".ydr"))
				{
					if (!(text == ".ydd"))
					{
						goto IL_019f;
					}
					YddFile yddFile = new YddFile();
					yddFile.Load(data);
					xml = MetaXml.GetXml(yddFile, out filename, ddsDir);
				}
				else
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(data);
					xml = MetaXml.GetXml(ydrFile, out filename, ddsDir);
				}
			}
			goto IL_01a7;
			IL_019f:
			return null;
			IL_01a7:
			if (string.IsNullOrEmpty(xml))
			{
				return null;
			}
			StringBuilder stringBuilder = new StringBuilder(xml.Replace("\r\n", "\n"));
			foreach (string item in Directory.EnumerateFiles(ddsDir, "*", SearchOption.AllDirectories).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase))
			{
				stringBuilder.Append('\n').Append(Path.GetRelativePath(ddsDir, item).ToLowerInvariant()).Append(' ')
					.Append(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(item))).ToLowerInvariant());
			}
			return stringBuilder.ToString();
			IL_00c5:
			if (!(text == ".ybn"))
			{
				goto IL_019f;
			}
			YbnFile ybnFile = new YbnFile();
			ybnFile.Load(data);
			xml = MetaXml.GetXml(ybnFile, out filename);
			goto IL_01a7;
			IL_009b:
			if (!(text == ".yft"))
			{
				goto IL_019f;
			}
			YftFile yftFile = new YftFile();
			yftFile.Load(data);
			xml = MetaXml.GetXml(yftFile, out filename, ddsDir);
			goto IL_01a7;
			IL_00b0:
			if (!(text == ".ytd"))
			{
				goto IL_019f;
			}
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(data);
			xml = MetaXml.GetXml(ytdFile, out filename, ddsDir);
			goto IL_01a7;
		}
		catch
		{
			return null;
		}
	}
}
