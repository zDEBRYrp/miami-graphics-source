using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class GunAttachments
{
	private static readonly Lazy<Dictionary<string, string[]>> Table = new Lazy<Dictionary<string, string[]>>(() => Load("weapon_attachments.json"));

	private static readonly Lazy<Dictionary<string, string[]>> OwnTable = new Lazy<Dictionary<string, string[]>>(() => Load("weapon_own_models.json"));

	private static Dictionary<string, string[]> Load(string resource)
	{
		Assembly assembly = typeof(GunAttachments).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith(resource, StringComparison.OrdinalIgnoreCase));
		using Stream utf8Json = assembly.GetManifestResourceStream(name);
		return new Dictionary<string, string[]>(JsonSerializer.Deserialize<Dictionary<string, string[]>>(utf8Json) ?? new Dictionary<string, string[]>(), StringComparer.OrdinalIgnoreCase);
	}

	public static IReadOnlyList<string> Exclusive(string internalName)
	{
		IReadOnlyList<string> readOnlyList = ((!string.IsNullOrWhiteSpace(internalName) && Table.Value.TryGetValue(internalName, out string[] value)) ? value : Array.Empty<string>());
		if (!string.IsNullOrWhiteSpace(internalName))
		{
			GunsmithShadow.Attachments(internalName, readOnlyList);
		}
		return readOnlyList;
	}

	public static IReadOnlyList<string> OwnModels(string internalName)
	{
		if (string.IsNullOrWhiteSpace(internalName) || !OwnTable.Value.TryGetValue(internalName, out string[] value))
		{
			return Array.Empty<string>();
		}
		return value;
	}

	public static IReadOnlyList<string> FromPack(string internalName)
	{
		return Exclusive(internalName).Concat(OwnModels(internalName)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
	}

	public static string? ModelOf(string fileName, IEnumerable<string> models)
	{
		string stem = Path.GetFileNameWithoutExtension(fileName ?? "");
		string extension = Path.GetExtension(fileName ?? "");
		if (!extension.Equals(".ydr", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".ytd", StringComparison.OrdinalIgnoreCase) && !extension.Equals(".ydd", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (stem.EndsWith("_hi", StringComparison.OrdinalIgnoreCase))
		{
			string text = stem;
			stem = text.Substring(0, text.Length - 3);
		}
		return models.FirstOrDefault((string m) => m.Equals(stem, StringComparison.OrdinalIgnoreCase));
	}
}
