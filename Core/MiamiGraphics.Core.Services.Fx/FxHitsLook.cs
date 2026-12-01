using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Fx;

public sealed class FxHitsLook
{
	public const double MinPeak = 0.15;

	public SortedDictionary<string, double> Keys { get; init; } = new SortedDictionary<string, double>(StringComparer.Ordinal);

	public byte[] Dds { get; init; } = Array.Empty<byte>();

	public string TextureId { get; init; } = "";

	public bool OwnKeys { get; init; }

	public bool OwnTexture { get; init; }

	public bool Vanilla { get; init; }

	public bool Off { get; init; }

	public static bool MarksVisible(IReadOnlyDictionary<string, double> keys, int peakRed, string prefix)
	{
		if (K("RampUpDuration") + K("HoldDuration") + K("RampDownDuration") <= 0.0)
		{
			return false;
		}
		if (K("SpriteLength") <= 0.0 || (K("SpriteBaseWidth") <= 0.0 && K("SpriteTipWidth") <= 0.0))
		{
			return false;
		}
		return (double)peakRed / 255.0 * Math.Min(1.0, Math.Max(0.0, Math.Max(K("GlobalAlphaBottom"), K("GlobalAlphaTop")))) >= 0.15;
		double K(string n)
		{
			if (!keys.TryGetValue(prefix + n, out var value))
			{
				return 0.0;
			}
			return value;
		}
	}

	public string Sig()
	{
		StringBuilder stringBuilder = new StringBuilder(TextureId);
		foreach (var (value, num2) in Keys)
		{
			stringBuilder.Append('|').Append(value).Append('=')
				.Append(num2.ToString("R", CultureInfo.InvariantCulture));
		}
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).ToLowerInvariant().Substring(0, 12);
	}

	public static FxHitsLook FromWorkDir(string workDir, Func<string, byte[]?> vanilla)
	{
		Dictionary<string, (string Type, string? Source)> acts = ReadActions(workDir);
		byte[] b = vanilla("common/data/visualsettings.dat") ?? throw new InvalidDataException("нет ванильного visualsettings.dat");
		byte[] ytd = vanilla("x64/textures/graphics.ytd") ?? throw new InvalidDataException("нет ванильного graphics.ytd");
		Dictionary<string, double> dictionary = FxHitsKeys.Read(FxVisualSettings.Decode(b));
		byte[] array = FxHitsTexture.Extract(ytd) ?? throw new InvalidDataException("в ванильном graphics.ytd нет dmg_overlay_fade");
		byte[] array2 = Own("common/data/visualsettings.dat");
		byte[] array3 = Own("x64/textures/graphics.ytd");
		SortedDictionary<string, double> keys = new SortedDictionary<string, double>(StringComparer.Ordinal);
		string key;
		double value;
		foreach (KeyValuePair<string, double> item in dictionary)
		{
			item.Deconstruct(out key, out value);
			string key2 = key;
			double value2 = value;
			keys[key2] = Math.Round(value2, 4, MidpointRounding.AwayFromZero);
		}
		if (array2 != null)
		{
			foreach (KeyValuePair<string, double> item2 in FxHitsKeys.Read(FxVisualSettings.Decode(array2)))
			{
				item2.Deconstruct(out key, out value);
				string key3 = key;
				double value3 = value;
				keys[key3] = Math.Round(value3, 4, MidpointRounding.AwayFromZero);
			}
		}
		byte[] array4 = ((array3 != null) ? (FxHitsTexture.Extract(array3) ?? throw new InvalidDataException("в graphics.ytd версии нет dmg_overlay_fade")) : array);
		bool flag = dictionary.All((KeyValuePair<string, double> kv) => keys.TryGetValue(kv.Key, out var value4) && Math.Abs(value4 - Math.Round(kv.Value, 4, MidpointRounding.AwayFromZero)) < 1E-09);
		int peakRed = FxHitsTexture.PeakRed(array4);
		return new FxHitsLook
		{
			Keys = keys,
			Dds = array4,
			TextureId = FxHitsTextureStore.IdOf(array4),
			OwnKeys = (array2 != null),
			OwnTexture = (array3 != null),
			Vanilla = (flag && FxHitsTexture.Same(array4, array)),
			Off = (!MarksVisible(keys, peakRed, "") && !MarksVisible(keys, peakRed, "FP."))
		};
		byte[]? Own(string target)
		{
			if (!acts.TryGetValue(target, out (string, string) value4) || value4.Item1.Equals("Delete", StringComparison.OrdinalIgnoreCase))
			{
				return null;
			}
			string fullPath = Path.GetFullPath(workDir);
			string[] array5 = new string[2]
			{
				value4.Item2,
				Path.Combine("patch_files", target)
			};
			foreach (string text in array5)
			{
				if (!string.IsNullOrEmpty(text))
				{
					string fullPath2 = Path.GetFullPath(Path.Combine(fullPath, text.Replace('\\', '/')));
					if (fullPath2.StartsWith(fullPath, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath2))
					{
						return File.ReadAllBytes(fullPath2);
					}
				}
			}
			throw new InvalidDataException("версия везёт " + target + ", а файла в рабочей папке нет");
		}
	}

	private static Dictionary<string, (string Type, string? Source)> ReadActions(string workDir)
	{
		string text = Path.Combine(workDir, "manifest.json");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("в рабочей папке версии нет manifest.json", text);
		}
		byte[] array = File.ReadAllBytes(text);
		int start = ((array.Length >= 3 && array[0] == 239 && array[1] == 187 && array[2] == 191) ? 3 : 0);
		Dictionary<string, (string, string)> dictionary = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
		using JsonDocument jsonDocument = JsonDocument.Parse(array.AsMemory(start));
		if (!jsonDocument.RootElement.TryGetProperty("Actions", out var value) || value.ValueKind != JsonValueKind.Array)
		{
			return dictionary;
		}
		foreach (JsonElement item in value.EnumerateArray())
		{
			JsonElement a = item;
			string text2 = (S("TargetPath") ?? "").Replace('\\', '/').Trim('/').ToLowerInvariant();
			if (text2.Length > 0)
			{
				dictionary[text2] = (S("Type") ?? "", S("SourcePath"));
			}
			string? S(string n)
			{
				if (!a.TryGetProperty(n, out var value2) || value2.ValueKind != JsonValueKind.String)
				{
					return null;
				}
				return value2.GetString();
			}
		}
		return dictionary;
	}
}
