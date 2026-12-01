using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services.TracerPreview;

public sealed class TracerCoreResolver
{
	public static readonly string[] QualityArchives = new string[3] { "x64/patch/data/effects/ptfx_lo.rpf", "x64/patch/data/effects/ptfx.rpf", "x64/patch/data/effects/ptfx_hi.rpf" };

	private readonly ITracerPatchSource _patch;

	private readonly Dictionary<string, string> _names;

	private readonly List<string> _normOrder;

	private static readonly Regex WeaponNameRx = new Regex("<Name>(WEAPON_\\w+)</Name>", RegexOptions.Compiled);

	private static readonly Regex TracerFxRx = new Regex("<TracerFx>([^<]*)</TracerFx>|<TracerFx\\s*/>", RegexOptions.Compiled);

	public byte[]?[] Cores { get; } = new byte[3][];

	public int[] VanillaQuality { get; } = new int[3] { 0, 1, 2 };

	public string[] Sources { get; } = new string[3];

	public bool Unreadable { get; private set; }

	public byte[]? Clip { get; private set; }

	public Dictionary<string, string> TracerFx { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

	public List<string> Overlays { get; } = new List<string>();

	public static string Norm(string? p)
	{
		return (p ?? "").Replace('\\', '/').Trim('/').ToLowerInvariant();
	}

	private TracerCoreResolver(ITracerPatchSource patch)
	{
		_patch = patch;
		_names = new Dictionary<string, string>(StringComparer.Ordinal);
		_normOrder = new List<string>();
		foreach (string name in patch.Names)
		{
			string text = Norm(name);
			if (!_names.ContainsKey(text))
			{
				_normOrder.Add(text);
			}
			_names[text] = name;
		}
	}

	public static Dictionary<string, string> ReadActions(string manifestPath)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		if (!File.Exists(manifestPath))
		{
			return dictionary;
		}
		byte[] array = File.ReadAllBytes(manifestPath);
		int start = ((array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191) ? 3 : 0);
		using JsonDocument jsonDocument = JsonDocument.Parse(array.AsMemory(start), new JsonDocumentOptions
		{
			AllowTrailingCommas = true
		});
		if (!jsonDocument.RootElement.TryGetProperty("Actions", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return dictionary;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			string p = ((item.TryGetProperty("TargetPath", out var value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : null);
			string text = ((item.TryGetProperty("Type", out var value3) && value3.ValueKind == JsonValueKind.String) ? value3.GetString() : null);
			dictionary[Norm(p)] = text ?? "";
		}
		return dictionary;
	}

	private string? NameOf(string path)
	{
		if (_names.TryGetValue(path, out string value))
		{
			return value;
		}
		foreach (string item in _normOrder)
		{
			if (item.EndsWith("/" + path, StringComparison.Ordinal))
			{
				return _names[item];
			}
		}
		return null;
	}

	private byte[]? ZGet(string path)
	{
		string text = NameOf(path);
		if (text == null)
		{
			return null;
		}
		return _patch.Read(text);
	}

	private static bool IsSet(IReadOnlyDictionary<string, string> acts, string p)
	{
		bool flag = acts.TryGetValue(p, out string value);
		if (flag)
		{
			bool flag2 = ((value == "Replace" || value == "Import") ? true : false);
			flag = flag2;
		}
		return flag;
	}

	public static TracerCoreResolver Resolve(ITracerPatchSource patch, IReadOnlyDictionary<string, string> acts, ITracerPatchSource? tracersComponent, Action<string>? log = null)
	{
		TracerCoreResolver tracerCoreResolver = new TracerCoreResolver(patch);
		byte[] array = null;
		string text = null;
		if (IsSet(acts, "content.xml"))
		{
			List<string> source = (from p in OverlaysOf(Encoding.UTF8.GetString(tracerCoreResolver.ZGet("content.xml") ?? Array.Empty<byte>()))
				where IsSet(acts, p)
				select p).ToList();
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (string item in tracersComponent?.Names ?? Array.Empty<string>())
			{
				dictionary[Norm(item)] = item;
			}
			List<string> named = source.Where((string p) => Regex.IsMatch(p.Split('/')[^1], "core|effect|ptfx|fx|particle|tracer")).ToList();
			List<string> list = source.Where((string p) => !named.Contains(p)).ToList();
			List<string>[] array2 = new List<string>[2] { named, list };
			for (int num = 0; num < array2.Length; num++)
			{
				foreach (string item2 in array2[num])
				{
					byte[] array3 = null;
					if (dictionary.TryGetValue(item2 + "/core.ypt", out var value))
					{
						array3 = tracersComponent.Read(value);
						tracerCoreResolver.Overlays.Add(item2 + " (core.ypt из компонента tracers)");
					}
					else
					{
						string text2 = tracerCoreResolver.NameOf(item2);
						array3 = ((text2 != null) ? CoreFromRpf(patch, text2) : null);
						tracerCoreResolver.Overlays.Add(item2 + ((array3 != null) ? "" : " (без core.ypt)"));
					}
					if (array3 != null && array3.Length > 0)
					{
						array = array3;
						text = "overlay " + item2;
					}
				}
				if (array != null)
				{
					break;
				}
			}
		}
		if (array != null)
		{
			for (int num2 = 0; num2 < 3; num2++)
			{
				tracerCoreResolver.Cores[num2] = array;
				tracerCoreResolver.Sources[num2] = text;
			}
		}
		else
		{
			for (int num3 = 0; num3 < 3; num3++)
			{
				string text3 = QualityArchives[num3];
				int num4 = num3;
				if (acts.TryGetValue(text3, out string value2) && value2 == "Delete" && num3 != 1)
				{
					text3 = QualityArchives[1];
					num4 = 1;
				}
				string text4 = text3 + "/core.ypt";
				byte[] array4 = null;
				string text5 = "";
				if (IsSet(acts, text4))
				{
					array4 = tracerCoreResolver.ZGet(text4);
					text5 = "patch " + text4;
				}
				else if (IsSet(acts, text3))
				{
					string text6 = tracerCoreResolver.NameOf(text3);
					text5 = "patch rpf " + text3;
					if (text6 != null)
					{
						array4 = CoreFromRpf(patch, text6);
						if (array4 == null && !IsRpf7(patch, text6))
						{
							tracerCoreResolver.Unreadable = true;
							text5 = "unreadable " + text3;
						}
					}
				}
				if (array4 != null && array4.Length > 0)
				{
					tracerCoreResolver.Cores[num3] = array4;
				}
				else if (!text5.StartsWith("unreadable", StringComparison.Ordinal))
				{
					text5 = "vanilla " + text3 + ((acts.TryGetValue(text4, out string value3) && value3 == "Delete") ? " (core.ypt удалён)" : "") + ((acts.TryGetValue(QualityArchives[1], out string value4) && value4 == "Delete" && num4 == 1) ? " (ptfx.rpf удалён)" : "");
					tracerCoreResolver.VanillaQuality[num3] = num4;
				}
				tracerCoreResolver.Sources[num3] = text5;
			}
		}
		tracerCoreResolver.ReadBindings();
		return tracerCoreResolver;
	}

	public static List<string> OverlaysOf(string xml)
	{
		HashSet<string> hashSet = new HashSet<string>(from m in Regex.Matches(xml, "<Item>\\s*([^<>\\s]+\\.rpf)\\s*</Item>", RegexOptions.IgnoreCase)
			select Norm(m.Groups[1].Value), StringComparer.Ordinal);
		List<string> list = new List<string>();
		foreach (Match item in Regex.Matches(xml, "<Item>\\s*<filename>([^<]+)</filename>(.*?)</Item>", RegexOptions.IgnoreCase | RegexOptions.Singleline))
		{
			string text = item.Groups[1].Value.Trim();
			string value = item.Groups[2].Value;
			if (value.Contains("RPF_FILE", StringComparison.Ordinal) && Regex.IsMatch(value, "<overlay\\s+value=\"true\"", RegexOptions.IgnoreCase) && hashSet.Contains(Norm(text)))
			{
				list.Add(Norm(Regex.Replace(text, "^[a-z0-9_]+:/", "", RegexOptions.IgnoreCase).Replace("%PLATFORM%", "x64")));
			}
		}
		return list;
	}

	private static bool IsRpf7(ITracerPatchSource patch, string name)
	{
		try
		{
			byte[] array = new byte[4];
			string text = patch.PhysicalPath(name);
			if (text != null && File.Exists(text))
			{
				using FileStream fileStream = File.OpenRead(text);
				int num = fileStream.Read(array, 0, 4);
				if (num == 0)
				{
					return true;
				}
				if (num < 4)
				{
					return false;
				}
			}
			else
			{
				byte[] array2 = patch.Read(name);
				if (array2 == null || array2.Length == 0)
				{
					return true;
				}
				if (array2.Length < 4)
				{
					return false;
				}
				Array.Copy(array2, array, 4);
			}
			return array[0] == 55 && array[1] == 70 && array[2] == 80 && array[3] == 82;
		}
		catch
		{
			return true;
		}
	}

	private static byte[]? CoreFromRpf(ITracerPatchSource patch, string name)
	{
		try
		{
			string text = patch.PhysicalPath(name);
			if (text != null && File.Exists(text))
			{
				if (new FileInfo(text).Length < 16)
				{
					return null;
				}
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text);
				return FindFile(rageArchiveWrapper.Root, "core.ypt");
			}
			byte[] array = patch.Read(name);
			if (array == null || array.Length < 16)
			{
				return null;
			}
			using MemoryStream stream = new MemoryStream(array, writable: false);
			using RageArchiveWrapper7 rageArchiveWrapper2 = RageArchiveWrapper7.Open(stream, Path.GetFileName(name), leaveOpen: true);
			return FindFile(rageArchiveWrapper2.Root, "core.ypt");
		}
		catch
		{
			return null;
		}
	}

	private static byte[]? FindFile(IArchiveDirectory dir, string fileName)
	{
		IList<IArchiveFile> files;
		try
		{
			files = dir.GetFiles();
		}
		catch
		{
			return null;
		}
		foreach (IArchiveFile item in files)
		{
			if (item.Name.Equals(fileName, StringComparison.OrdinalIgnoreCase))
			{
				using (MemoryStream memoryStream = new MemoryStream())
				{
					item.Export(memoryStream);
					return memoryStream.ToArray();
				}
			}
		}
		foreach (IArchiveFile item2 in files)
		{
			if (!item2.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(item2 is IArchiveBinaryFile archiveBinaryFile))
			{
				continue;
			}
			try
			{
				using Stream stream = archiveBinaryFile.GetStream();
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
				byte[] array = FindFile(rageArchiveWrapper.Root, fileName);
				if (array != null)
				{
					return array;
				}
			}
			catch
			{
			}
		}
		try
		{
			IArchiveDirectory[] directories = dir.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				byte[] array2 = FindFile(directories[i], fileName);
				if (array2 != null)
				{
					return array2;
				}
			}
		}
		catch
		{
		}
		return null;
	}

	private void ReadBindings()
	{
		foreach (string name in _patch.Names)
		{
			string text = name.Replace('\\', '/').ToLowerInvariant();
			if (text.EndsWith("common/data/effects/ptxclipregions.dat", StringComparison.Ordinal))
			{
				Clip = _patch.Read(name);
			}
			else
			{
				if (!text.EndsWith(".meta", StringComparison.Ordinal) || !text.Contains("/ai/", StringComparison.Ordinal))
				{
					continue;
				}
				byte[] array = _patch.Read(name);
				if (array == null)
				{
					continue;
				}
				foreach (KeyValuePair<string, string> item in TracerFxOf(Encoding.UTF8.GetString(array)))
				{
					TracerFx[item.Key] = item.Value;
				}
			}
		}
	}

	public static Dictionary<string, string> TracerFxOf(string metaText)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		string[] array = metaText.Split("<Item type=\"CWeaponInfo\">");
		for (int i = 1; i < array.Length; i++)
		{
			Match match = WeaponNameRx.Match(array[i]);
			Match match2 = TracerFxRx.Match(array[i]);
			if (match.Success && match2.Success)
			{
				dictionary[match.Groups[1].Value.ToUpperInvariant()] = (match2.Groups[1].Success ? match2.Groups[1].Value : "").Trim();
			}
		}
		return dictionary;
	}
}
