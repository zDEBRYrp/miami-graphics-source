using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;

namespace MiamiGraphics.Core.Services;

public static class MinimapMarkersToolService
{
	public sealed record StepResult(byte[] Bytes, byte[] Base, MarkersToolCopy? Copy, string How);

	public static string Sha(byte[] b)
	{
		return Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
	}

	private static bool IsGfx(byte[]? d)
	{
		if (d != null && d.Length > 32 && d[0] == 71 && d[1] == 70)
		{
			return d[2] == 88;
		}
		return false;
	}

	public static bool Requested(MinimapMarkers? markers, MinimapBlipIcons? blips)
	{
		if (!MinimapMarkerService.Requested(markers))
		{
			return MinimapBlipIconService.Requested(blips);
		}
		return true;
	}

	internal static Dictionary<string, string> RadarFingerprints(byte[] d, IEnumerable<string>? only = null)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		List<MgSwf.Tag> top = MgSwf.WalkTop(d, out var _);
		Dictionary<string, (string Name, int Id)> dictionary2 = MinimapBlipIconService.SpriteExports(d, top);
		HashSet<string> hashSet = ((only == null) ? null : new HashSet<string>(only, StringComparer.OrdinalIgnoreCase));
		foreach (var (text2, tuple2) in dictionary2)
		{
			if (!((hashSet != null) ? (!hashSet.Contains(text2)) : (!text2.StartsWith("radar_", StringComparison.OrdinalIgnoreCase))))
			{
				string text3 = MinimapMarkerService.FingerprintIn(d, top, tuple2.Item2);
				if (text3 != null)
				{
					dictionary[text2] = text3;
				}
			}
		}
		return dictionary;
	}

	public static (byte[] Bytes, List<string> Touched, Dictionary<string, string> Fp)? Build(byte[] baseBytes, MinimapMarkers? markers, MinimapBlipIcons? blips, List<string> notes)
	{
		byte[] array = MinimapMarkerService.Decompress(baseBytes);
		if (!IsGfx(array) || !Requested(markers, blips))
		{
			return null;
		}
		byte[] gfx = MinimapMarkerService.Apply(array, markers, notes);
		gfx = MinimapBlipIconService.Apply(gfx, blips, notes);
		if (gfx == array || gfx.AsSpan().SequenceEqual(array))
		{
			return null;
		}
		Dictionary<string, string> before = RadarFingerprints(array);
		Dictionary<string, string> after = RadarFingerprints(gfx);
		List<string> list = (from kv in after
			where !before.TryGetValue(kv.Key, out string value) || value != kv.Value
			select kv.Key).OrderBy((string x) => x, StringComparer.OrdinalIgnoreCase).ToList();
		if (list.Count == 0)
		{
			return null;
		}
		return (gfx, list, list.ToDictionary((string e) => e, (string e) => after[e], StringComparer.OrdinalIgnoreCase));
	}

	public static bool Present(byte[] live, MarkersToolCopy copy)
	{
		if (copy.Touched.Count == 0)
		{
			return false;
		}
		byte[] d = MinimapMarkerService.Decompress(live);
		if (!IsGfx(d))
		{
			return false;
		}
		Dictionary<string, string> fp = RadarFingerprints(d, copy.Touched);
		return copy.Touched.All((string e) => fp.TryGetValue(e, out string value) && copy.OursFp.TryGetValue(e, out string value2) && value == value2);
	}

	public static byte[] Lift(byte[] live, byte[] orig, IEnumerable<string> touched, List<string> notes)
	{
		byte[] array = MinimapMarkerService.Decompress(live);
		byte[] o = MinimapMarkerService.Decompress(orig);
		Dictionary<string, (string, int)> dictionary = MinimapBlipIconService.SpriteExports(array);
		Dictionary<string, (string, int)> dictionary2 = MinimapBlipIconService.SpriteExports(o);
		foreach (string item in touched)
		{
			if (dictionary.TryGetValue(item, out (string Name, int Id) t) && dictionary2.TryGetValue(item, out (string Name, int Id) s))
			{
				array = MinimapMarkerService.Step(array, notes, "вернуть " + item, (byte[] x) => MinimapMarkerService.Transplant(x, new string[1] { t.Name }, o, s.Name));
			}
		}
		return array;
	}

	public static StepResult Step(string path, byte[] live, MarkersToolCopy? prev, Func<string, byte[]?> loadOrig, MinimapMarkers? markers, MinimapBlipIcons? blips, List<string> notes)
	{
		byte[] array = live;
		string text = "основа - живой файл";
		if (prev != null)
		{
			byte[] array2 = loadOrig(prev.OrigSha);
			if (array2 != null)
			{
				if (Sha(live) == prev.OursSha)
				{
					array = array2;
					text = "наш файл - основа как была";
				}
				else if (Present(live, prev))
				{
					array = Lift(live, array2, prev.Touched, notes);
					text = "файл правили после нас - сняли свои символы";
				}
				else
				{
					text = "файл заменили - наших маркеров нет";
				}
			}
		}
		(byte[], List<string>, Dictionary<string, string>)? tuple = Build(array, markers, blips, notes);
		if (!tuple.HasValue)
		{
			return new StepResult(array, array, null, text + "; ставить нечего");
		}
		byte[] item = tuple.Value.Item1;
		return new StepResult(item, array, new MarkersToolCopy
		{
			Path = path,
			OrigSha = Sha(array),
			OursSha = Sha(item),
			Touched = tuple.Value.Item2,
			OursFp = tuple.Value.Item3
		}, text + $"; символов {tuple.Value.Item2.Count}");
	}
}
