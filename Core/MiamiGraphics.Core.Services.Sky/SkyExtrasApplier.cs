using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Parser;

namespace MiamiGraphics.Core.Services.Sky;

public static class SkyExtrasApplier
{
	public sealed record Extras(string? Hat, bool HatNone, double[]? HatMul, byte[]? FigurePng)
	{
		public bool Any
		{
			get
			{
				if (Hat == null && !HatNone && HatMul == null)
				{
					return FigurePng != null;
				}
				return true;
			}
		}
	}

	public const string CloudsPath = "common/data/clouds.xml";

	public const string KeysPath = "common/data/cloudkeyframes.xml";

	public const string SkydomePath = "x64/textures/skydome.ytd";

	public const string MoonTexture = "moon-new";

	public static readonly string[] ColorChannels = new string[7] { "CloudColor", "CloudLightColor", "CloudAmbientColor", "CloudSkyColor", "CloudBounceColor", "CloudEastColor", "CloudWestColor" };

	private const int MaxFigureSide = 1024;

	private static readonly Regex MaskRx = new Regex("(<mBits\\b[^>]*>\\s*)(0x[0-9A-Fa-f]+|\\d+)", RegexOptions.Compiled);

	private static readonly Regex NumRx = new Regex("-?\\d+(?:\\.\\d+)?(?:[eE][-+]?\\d+)?", RegexOptions.Compiled);

	public static Extras? Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		using JsonDocument jsonDocument = JsonDocument.Parse(json);
		if (jsonDocument.RootElement.ValueKind != JsonValueKind.Object || !jsonDocument.RootElement.TryGetProperty("sky", out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		string text = ((value.TryGetProperty("hat", out var value2) && value2.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value2.GetString())) ? value2.GetString().Trim() : null);
		bool flag = value.TryGetProperty("hatNone", out var value3) && value3.ValueKind == JsonValueKind.True;
		double[] array = null;
		if (value.TryGetProperty("hatMul", out var value4) && value4.ValueKind == JsonValueKind.Array && value4.GetArrayLength() == 3)
		{
			array = (from x in value4.EnumerateArray()
				select (x.ValueKind != JsonValueKind.Number) ? double.NaN : x.GetDouble()).ToArray();
			if (!array.All((double x) => double.IsFinite(x) && x >= 0.0 && x <= 50.0) || array.All((double x) => Math.Abs(x - 1.0) < 1E-06))
			{
				array = null;
			}
		}
		byte[] figurePng = null;
		if (value.TryGetProperty("figure", out var value5) && value5.ValueKind == JsonValueKind.Object && value5.TryGetProperty("png", out var value6) && value6.ValueKind == JsonValueKind.String)
		{
			string text2 = value6.GetString();
			int num = text2.IndexOf(',');
			if (text2.StartsWith("data:", StringComparison.Ordinal) && num > 0)
			{
				string text3 = text2;
				int num2 = num + 1;
				text2 = text3.Substring(num2, text3.Length - num2);
			}
			try
			{
				figurePng = Convert.FromBase64String(text2);
			}
			catch (FormatException)
			{
				figurePng = null;
			}
		}
		Extras extras = new Extras(flag ? null : text, flag, array, figurePng);
		return extras.Any ? extras : null;
	}

	public static List<string> ApplyToPatch(string patchDir, Extras x, Func<string, byte[]?> vanilla)
	{
		List<string> list = new List<string>();
		JsonSerializerOptions jsonSerializerOptions = new JsonSerializerOptions
		{
			PropertyNameCaseInsensitive = true,
			WriteIndented = true
		};
		jsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
		string path = Path.Combine(patchDir, "manifest.json");
		DiffManifest manifest = JsonSerializer.Deserialize<DiffManifest>(File.ReadAllText(path), jsonSerializerOptions) ?? throw new InvalidOperationException("manifest.json");
		string patchFiles = Path.Combine(patchDir, "patch_files");
		if (x.HatNone)
		{
			Put("common/data/clouds.xml", CloudHatPolicy.NoHatsCloudsXml());
			list.Add("шапки: нет");
		}
		else if (x.Hat != null || x.HatMul != null)
		{
			string text = null;
			if (x.Hat != null)
			{
				byte[] array = FromPatch("common/data/clouds.xml");
				int num = ((array == null) ? (-1) : HatIndex(array, x.Hat));
				if (num < 0)
				{
					byte[] array2 = vanilla("common/data/clouds.xml");
					num = ((array2 == null) ? (-1) : HatIndex(array2, x.Hat));
					if (num >= 0)
					{
						Put("common/data/clouds.xml", array2);
					}
				}
				if (num < 0)
				{
					list.Add("шапки: вида «" + x.Hat + "» нет - как у основы");
				}
				else
				{
					text = KeysText(FromPatch("common/data/cloudkeyframes.xml")) ?? KeysText(vanilla("common/data/cloudkeyframes.xml"));
					if (text == null)
					{
						list.Add("шапки: нет cloudkeyframes.xml");
					}
					else
					{
						text = SetHatMask(text, 1L << num, out var sets);
						list.Add($"шапки: «{x.Hat}» (#{num}) во всех наборах ({sets})");
					}
				}
			}
			if (x.HatMul != null)
			{
				if (text == null)
				{
					text = KeysText(FromPatch("common/data/cloudkeyframes.xml")) ?? KeysText(vanilla("common/data/cloudkeyframes.xml"));
				}
				if (text == null)
				{
					list.Add("цвет шапок: нет cloudkeyframes.xml");
				}
				else
				{
					text = TintHatKeys(text, x.HatMul, out var rows);
					list.Add($"цвет шапок: строк ключей {rows}");
				}
			}
			if (text != null)
			{
				Put("common/data/cloudkeyframes.xml", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));
			}
		}
		if (x.FigurePng != null)
		{
			byte[] array3 = FromPatch("x64/textures/skydome.ytd") ?? vanilla("x64/textures/skydome.ytd");
			if (array3 == null)
			{
				list.Add("фигура: нет skydome.ytd");
			}
			else
			{
				byte[] array4 = ReplaceMoon(array3, x.FigurePng, out string why);
				if (array4 == null)
				{
					list.Add("фигура: " + why);
				}
				else
				{
					Put("x64/textures/skydome.ytd", array4);
					list.Add("фигура: " + why);
				}
			}
		}
		manifest.TotalPatchSize = manifest.Actions.Where((PatchAction a) => a.Type != ActionType.Delete).Sum((PatchAction a) => a.Size);
		File.WriteAllText(path, JsonSerializer.Serialize(manifest, jsonSerializerOptions));
		return list;
		string FileOf(string rel)
		{
			return Path.Combine(patchFiles, RpfDiffEngine.DiskSafePath(rel).Replace('/', '\\'));
		}
		byte[]? FromPatch(string rel)
		{
			PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => a.Type != ActionType.Delete && Norm(a.TargetPath) == rel);
			if (patchAction == null)
			{
				return null;
			}
			string path2 = (string.IsNullOrEmpty(patchAction.SourcePath) ? FileOf(rel) : Path.Combine(patchDir, patchAction.SourcePath.Replace('/', '\\')));
			if (!File.Exists(path2))
			{
				return null;
			}
			return File.ReadAllBytes(path2);
		}
		static string Norm(string p)
		{
			return p.Replace('\\', '/').TrimStart('/').ToLowerInvariant();
		}
		void Put(string rel, byte[] data)
		{
			string path2 = FileOf(rel);
			Directory.CreateDirectory(Path.GetDirectoryName(path2));
			File.WriteAllBytes(path2, data);
			PatchAction patchAction = manifest.Actions.FirstOrDefault((PatchAction a) => Norm(a.TargetPath) == rel);
			if (patchAction != null)
			{
				manifest.Actions.Remove(patchAction);
			}
			manifest.Actions.Add(new PatchAction
			{
				Type = ((patchAction != null && patchAction.Type == ActionType.Replace) ? ActionType.Replace : ActionType.Import),
				TargetPath = rel,
				SourcePath = "patch_files/" + RpfDiffEngine.DiskSafePath(rel),
				Size = data.LongLength,
				Sha256 = Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant(),
				IsWholeReplaceNestedRpf = false
			});
		}
	}

	public static int HatIndex(byte[] cloudsXml, string name)
	{
		XElement xElement;
		try
		{
			xElement = SkyPackBuilder.Xml(cloudsXml);
		}
		catch
		{
			return -1;
		}
		int num = 0;
		foreach (XElement item in xElement.Element("mCloudHatFrags")?.Elements("Item") ?? Enumerable.Empty<XElement>())
		{
			int num2 = num++;
			if (string.Equals(item.Element("mName")?.Value?.Trim(), name, StringComparison.OrdinalIgnoreCase))
			{
				if (item.Element("mEnabled")?.Attribute("value")?.Value == "false")
				{
					return -1;
				}
				return ((item.Element("mLayers")?.Elements("Item") ?? Enumerable.Empty<XElement>()).Any((XElement l) =>
				{
					string text = l.Element("mFilename")?.Value;
					return text != null && text != "-";
				}) && num2 < 63) ? num2 : (-1);
			}
		}
		return -1;
	}

	private static string? KeysText(byte[]? b)
	{
		if (b == null)
		{
			return null;
		}
		try
		{
			if (SkyPackBuilder.Xml(b).Element("SettingsMap") == null)
			{
				return null;
			}
		}
		catch
		{
			return null;
		}
		return Encoding.UTF8.GetString(b).TrimStart('\ufeff');
	}

	public static string SetHatMask(string keysXml, long mask, out int sets)
	{
		int n = 0;
		string result = MaskRx.Replace(keysXml, (Match m) =>
		{
			n++;
			return m.Groups[1].Value + "0x" + mask.ToString("X8", CultureInfo.InvariantCulture);
		});
		sets = n;
		return result;
	}

	public static string TintHatKeys(string keysXml, double[] mul, out int rows)
	{
		int total = 0;
		string result = new Regex("<(" + string.Join("|", ColorChannels) + ")>(.*?)</\\1>", RegexOptions.Singleline).Replace(keysXml, (Match ch) =>
		{
			string text = Regex.Replace(ch.Groups[2].Value, "(<keyEntryData\\b[^>]*>)(.*?)(</keyEntryData>)", (Match kd) =>
			{
				int k = 0;
				string text2 = NumRx.Replace(kd.Groups[2].Value, (Match m) =>
				{
					int num = k++ % 5;
					if (num == 0)
					{
						int num2 = total;
						total = num2 + 1;
					}
					return ((num < 1 || num > 3) ? true : false) ? m.Value : (double.Parse(m.Value, NumberStyles.Float, CultureInfo.InvariantCulture) * mul[num - 1]).ToString("0.000000", CultureInfo.InvariantCulture);
				});
				return kd.Groups[1].Value + text2 + kd.Groups[3].Value;
			}, RegexOptions.Singleline);
			return "<" + ch.Groups[1].Value + ">" + text + "</" + ch.Groups[1].Value + ">";
		});
		rows = total;
		return result;
	}

	public static byte[]? ReplaceMoon(byte[] ytdBytes, byte[] png, out string why)
	{
		try
		{
			byte[] data = ytdBytes;
			RpfResourceFileEntry entry = RpfFile.CreateResourceFileEntry(ref data, 0u);
			data = ResourceBuilder.Decompress(data);
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(data, entry);
			Texture texture = (ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>()).FirstOrDefault((Texture t) => string.Equals(t.Name, "moon-new", StringComparison.OrdinalIgnoreCase));
			if (texture == null)
			{
				why = "в skydome.ytd нет текстуры moon-new";
				return null;
			}
			var (fullData, num, num2) = TextureCodec.PngToBgra(png);
			if (Math.Max(num, num2) > 1024)
			{
				(fullData, num, num2) = TextureCodec.PngToBgra(TextureCodec.ResizePng(png, 1024));
			}
			int width = texture.Width;
			texture.Width = (ushort)num;
			texture.Height = (ushort)num2;
			texture.Depth = 1;
			texture.Stride = (ushort)(num * 4);
			texture.Format = TextureFormat.D3DFMT_A8R8G8B8;
			texture.Levels = 1;
			texture.Data = new TextureData
			{
				FullData = fullData
			};
			why = $"луна {width}px -> {num}x{num2}";
			return ytdFile.Save();
		}
		catch (Exception ex)
		{
			why = "skydome.ytd не пересобрался: " + ex.Message;
			return null;
		}
	}
}
