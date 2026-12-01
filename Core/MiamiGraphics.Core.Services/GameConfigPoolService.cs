using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class GameConfigPoolService
{
	public sealed record RaisedPool(string Pool, int From, int To);

	public const string InternalPath = "common/data/gameconfig.xml";

	public const string FileName = "gameconfig.xml";

	private static readonly Regex PoolRx = new Regex("(?<pre><PoolName>\\s*(?<name>[^<\\s]+)\\s*</PoolName>\\s*<PoolSize\\s+value=\")(?<size>\\d+)(?<post>\")", RegexOptions.Compiled);

	private static readonly Regex LimitRx = new Regex("(?<pre><(?<name>ArchiveCount|Max[A-Za-z]+)\\s+value=\")(?<size>\\d+)(?<post>\")", RegexOptions.Compiled);

	private static readonly Regex StackRx = new Regex("(?<a><StackName>\\s*(?<name>[^<\\s]+)\\s*</StackName>\\s*<SizeOfStack\\s+value=\")(?<size>\\d+)(?<b>\"\\s*/>\\s*<NumberOfStacksOfThisSize\\s+value=\")(?<count>\\d+)(?<c>\")", RegexOptions.Compiled);

	public static Dictionary<string, int> ReadPools(string xml)
	{
		Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in PoolRx.Matches(xml))
		{
			dictionary.TryAdd(item.Groups["name"].Value, int.Parse(item.Groups["size"].Value));
		}
		return dictionary;
	}

	public static string Merge(string live, string clean, List<RaisedPool> raised)
	{
		string live2 = RaiseByOrder(PoolRx, live, clean, raised, firstFallback: true);
		live2 = RaiseByOrder(LimitRx, live2, clean, raised, firstFallback: false);
		Dictionary<string, int> stackSize = Read(StackRx, clean, "size");
		Dictionary<string, int> stackCount = Read(StackRx, clean, "count");
		return StackRx.Replace(live2, (Match m) =>
		{
			string value = m.Groups["name"].Value;
			int num = int.Parse(m.Groups["size"].Value);
			int num2 = int.Parse(m.Groups["count"].Value);
			int num3 = ((stackSize.TryGetValue(value, out var value2) && value2 > num) ? value2 : num);
			int num4 = ((stackCount.TryGetValue(value, out var value3) && value3 > num2) ? value3 : num2);
			if (num3 == num && num4 == num2)
			{
				return m.Value;
			}
			if (num3 != num)
			{
				raised.Add(new RaisedPool("stack " + value, num, num3));
			}
			if (num4 != num2)
			{
				raised.Add(new RaisedPool("stacks " + value, num2, num4));
			}
			return m.Groups["a"].Value + num3 + m.Groups["b"].Value + num4 + m.Groups["c"].Value;
		});
		static Dictionary<string, int> Read(Regex rx, string xml, string group)
		{
			Dictionary<string, int> dictionary = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			foreach (Match item in rx.Matches(xml))
			{
				dictionary.TryAdd(item.Groups["name"].Value, int.Parse(item.Groups[group].Value));
			}
			return dictionary;
		}
	}

	private static string RaiseByOrder(Regex rx, string live, string clean, List<RaisedPool> raised, bool firstFallback)
	{
		Dictionary<string, List<int>> cleanSeq = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
		foreach (Match item in rx.Matches(clean))
		{
			string value = item.Groups["name"].Value;
			if (!cleanSeq.TryGetValue(value, out List<int> value2))
			{
				value2 = (cleanSeq[value] = new List<int>());
			}
			value2.Add(int.Parse(item.Groups["size"].Value));
		}
		Dictionary<string, int> liveCount = rx.Matches(live).GroupBy((Match m) => m.Groups["name"].Value, StringComparer.OrdinalIgnoreCase).ToDictionary((IGrouping<string, Match> g) => g.Key, (IGrouping<string, Match> g) => g.Count(), StringComparer.OrdinalIgnoreCase);
		Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		return rx.Replace(live, (Match m) =>
		{
			string value3 = m.Groups["name"].Value;
			int num = (seen.TryGetValue(value3, out var value4) ? value4 : 0);
			seen[value3] = num + 1;
			if (!cleanSeq.TryGetValue(value3, out List<int> value5))
			{
				return m.Value;
			}
			int num2;
			if (value5.Count == liveCount[value3])
			{
				num2 = value5[num];
			}
			else
			{
				if (!firstFallback)
				{
					return m.Value;
				}
				num2 = value5[0];
			}
			int num3 = int.Parse(m.Groups["size"].Value);
			if (num2 <= num3)
			{
				return m.Value;
			}
			raised.Add(new RaisedPool(value3, num3, num2));
			return m.Groups["pre"].Value + num2 + m.Groups["post"].Value;
		});
	}

	public static IReadOnlyList<RaisedPool> Check(string updateRpfPath, string? cleanUpdateRpfPath)
	{
		List<RaisedPool> list = new List<RaisedPool>();
		Prepare(updateRpfPath, cleanUpdateRpfPath, list);
		return list;
	}

	private static (string Merged, bool Bom)? Prepare(string updateRpfPath, string? cleanUpdateRpfPath, List<RaisedPool> raised)
	{
		if (string.IsNullOrWhiteSpace(cleanUpdateRpfPath) || !File.Exists(cleanUpdateRpfPath) || !File.Exists(updateRpfPath))
		{
			return null;
		}
		byte[] bytesFromArchiveExactPath = PatchCustomizationSupport.GetBytesFromArchiveExactPath(cleanUpdateRpfPath, "common/data/gameconfig.xml");
		byte[] bytesFromArchiveExactPath2 = PatchCustomizationSupport.GetBytesFromArchiveExactPath(updateRpfPath, "common/data/gameconfig.xml");
		if (bytesFromArchiveExactPath == null || bytesFromArchiveExactPath2 == null)
		{
			return null;
		}
		var (live, item) = Decode(bytesFromArchiveExactPath2);
		return (Merge(live, Decode(bytesFromArchiveExactPath).Text, raised), item);
	}

	public static IReadOnlyList<RaisedPool> Heal(string updateRpfPath, string? cleanUpdateRpfPath)
	{
		List<RaisedPool> list = new List<RaisedPool>();
		(string, bool)? tuple = Prepare(updateRpfPath, cleanUpdateRpfPath, list);
		if (!tuple.HasValue || list.Count == 0)
		{
			return list;
		}
		(string, bool) value = tuple.Value;
		string item = value.Item1;
		bool item2 = value.Item2;
		byte[] array = Encode(item, item2);
		using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(updateRpfPath);
		IArchiveBinaryFile obj = ((Descend(Descend(rageArchiveWrapper.Root, "common"), "data") ?? throw new InvalidOperationException("common/data not found in update.rpf")).GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("gameconfig.xml", StringComparison.OrdinalIgnoreCase)) as IArchiveBinaryFile) ?? throw new InvalidOperationException("gameconfig.xml in update.rpf is not a binary file");
		obj.Import(new MemoryStream(array));
		obj.IsCompressed = false;
		obj.IsEncrypted = false;
		obj.UncompressedSize = (uint)array.Length;
		rageArchiveWrapper.Flush();
		return list;
	}

	private static (string Text, bool Bom) Decode(byte[] b)
	{
		bool flag = b.Length >= 3 && b[0] == 239 && b[1] == 187 && b[2] == 191;
		return (Text: Encoding.UTF8.GetString(b, flag ? 3 : 0, b.Length - (flag ? 3 : 0)), Bom: flag);
	}

	private static byte[] Encode(string text, bool bom)
	{
		byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text);
		if (!bom)
		{
			return bytes;
		}
		return new byte[3] { 239, 187, 191 }.Concat(bytes).ToArray();
	}

	private static IArchiveDirectory? Descend(IArchiveDirectory? dir, string name)
	{
		return dir?.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
	}
}
