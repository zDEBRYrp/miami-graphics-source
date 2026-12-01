using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services;

public static class GtaSettingsPresetMark
{
	public sealed record Mark(string PresetId, string GraphicsHash, bool Edited = false);

	public sealed record Check(string? PresetId, string Status, string? MarkedPresetId);

	public const string Tag = "miami-preset";

	private static readonly Regex MarkRx = new Regex("^\\s*miami-preset\\s+id=(?<id>[A-Za-z0-9_\\-]+)\\s+graphics=(?<g>[0-9a-f]{16})(?<e>\\s+edited=1)?\\s*$", RegexOptions.CultureInvariant);

	public static string StatePath => Path.Combine(AppDataRoot.DefaultBase, "gta_settings_preset.json");

	public static string? GraphicsHash(XElement? root)
	{
		XElement xElement = root?.Element("graphics");
		if (xElement == null)
		{
			return null;
		}
		StringBuilder stringBuilder = new StringBuilder();
		foreach (XElement item in xElement.Elements().OrderBy((XElement e) => e.Name.LocalName, StringComparer.Ordinal))
		{
			string v = (item.Attribute("value")?.Value ?? item.Value ?? "").Trim();
			stringBuilder.Append(item.Name.LocalName).Append('=').Append(Normalize(v))
				.Append('\n');
		}
		return Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString())), 0, 8).ToLowerInvariant();
	}

	private static string Normalize(string v)
	{
		if (bool.TryParse(v, out var result))
		{
			if (!result)
			{
				return "false";
			}
			return "true";
		}
		if (double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var result2))
		{
			return Math.Round(result2, 5).ToString("R", CultureInfo.InvariantCulture);
		}
		return v;
	}

	public static Mark? ReadMark(XDocument doc)
	{
		foreach (XComment item in doc.DescendantNodes().OfType<XComment>())
		{
			Match match = MarkRx.Match(item.Value);
			if (match.Success)
			{
				return new Mark(match.Groups["id"].Value, match.Groups["g"].Value, match.Groups["e"].Success);
			}
		}
		return null;
	}

	public static void StripMarks(XDocument doc)
	{
		foreach (XComment item in (from c in doc.DescendantNodes().OfType<XComment>()
			where c.Value.TrimStart().StartsWith("miami-preset", StringComparison.Ordinal)
			select c).ToList())
		{
			item.Remove();
		}
	}

	public static Mark? WriteMark(XDocument doc, string presetId, bool edited = false)
	{
		StripMarks(doc);
		if (doc.Root == null || !IsSafeId(presetId))
		{
			return null;
		}
		string text = GraphicsHash(doc.Root);
		if (text == null)
		{
			return null;
		}
		doc.Root.AddFirst(new XComment($" {"miami-preset"} id={presetId} graphics={text}{(edited ? " edited=1" : "")} "));
		return new Mark(presetId, text, edited);
	}

	private static bool IsSafeId(string id)
	{
		int length = id.Length;
		if (length > 0 && length <= 64)
		{
			return id.All((char ch) =>
			{
				bool flag = char.IsAsciiLetterOrDigit(ch);
				if (!flag)
				{
					bool flag2 = ((ch == '-' || ch == '_') ? true : false);
					flag = flag2;
				}
				return flag;
			});
		}
		return false;
	}

	public static Mark? LoadState()
	{
		try
		{
			if (!File.Exists(StatePath))
			{
				return null;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(File.ReadAllBytes(StatePath));
			string text = (jsonDocument.RootElement.TryGetProperty("presetId", out var value) ? value.GetString() : null);
			string text2 = (jsonDocument.RootElement.TryGetProperty("graphics", out var value2) ? value2.GetString() : null);
			bool edited = jsonDocument.RootElement.TryGetProperty("edited", out var value3) && value3.ValueKind == JsonValueKind.True;
			return (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(text2)) ? null : new Mark(text, text2, edited);
		}
		catch
		{
			return null;
		}
	}

	public static void SaveState(Mark? mark)
	{
		try
		{
			if ((object)mark == null)
			{
				if (File.Exists(StatePath))
				{
					File.Delete(StatePath);
				}
			}
			else
			{
				Directory.CreateDirectory(Path.GetDirectoryName(StatePath));
				string text = StatePath + ".tmp";
				File.WriteAllText(text, JsonSerializer.Serialize(new
				{
					presetId = mark.PresetId,
					graphics = mark.GraphicsHash,
					edited = mark.Edited,
					at = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)
				}));
				File.Move(text, StatePath, overwrite: true);
			}
		}
		catch (Exception ex)
		{
			FeatureLog.Write("настройки", "отметка пресета не сохранена: " + ex.Message);
		}
	}

	public static Check Detect(string? settingsPath = null)
	{
		if (settingsPath == null)
		{
			settingsPath = GtaSettingsApplier.GetSettingsPath();
		}
		if (!File.Exists(settingsPath))
		{
			return new Check(null, "no-file", null);
		}
		XDocument xDocument;
		try
		{
			xDocument = GtaSettingsXml.Load(settingsPath);
		}
		catch
		{
			return new Check(null, "unreadable", null);
		}
		Mark mark = ReadMark(xDocument) ?? LoadState();
		if ((object)mark == null)
		{
			return new Check(null, "no-mark", null);
		}
		string text = GraphicsHash(xDocument.Root);
		if (text == null || !string.Equals(text, mark.GraphicsHash, StringComparison.Ordinal))
		{
			return new Check(null, "changed", mark.PresetId);
		}
		if (!mark.Edited)
		{
			return new Check(mark.PresetId, "match", mark.PresetId);
		}
		return new Check(null, "edited", mark.PresetId);
	}
}
