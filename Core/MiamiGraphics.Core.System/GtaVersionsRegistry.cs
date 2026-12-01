using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace MiamiGraphics.Core.System;

public sealed class GtaVersionsRegistry
{
	private readonly Dictionary<string, VersionReference> _byVersion;

	public GtaVersionsRegistry()
	{
		_byVersion = LoadEmbedded();
	}

	public VersionReference? GetReferenceForVersion(string exeVersion)
	{
		if (!_byVersion.TryGetValue(exeVersion, out VersionReference value))
		{
			return null;
		}
		return value;
	}

	public bool IsVersionSupported(string exeVersion)
	{
		return _byVersion.ContainsKey(exeVersion);
	}

	private static Dictionary<string, VersionReference> LoadEmbedded()
	{
		Assembly assembly = typeof(GtaVersionsRegistry).Assembly;
		string name = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("gta_versions.json", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidOperationException("Embedded resource gta_versions.json not found");
		using Stream stream = assembly.GetManifestResourceStream(name) ?? throw new InvalidOperationException("Failed to open embedded gta_versions.json");
		using StreamReader streamReader = new StreamReader(stream);
		JsonDocument jsonDocument = JsonDocument.Parse(streamReader.ReadToEnd());
		Dictionary<string, VersionReference> dictionary = new Dictionary<string, VersionReference>(StringComparer.Ordinal);
		foreach (JsonElement item in jsonDocument.RootElement.GetProperty("supportedVersions").EnumerateArray())
		{
			string text = item.GetProperty("exeVersion").GetString();
			JsonElement property = item.GetProperty("updateRpf");
			long @int = property.GetProperty("size").GetInt64();
			string updateRpfSha = property.GetProperty("sha256").GetString();
			dictionary[text] = new VersionReference(text, @int, updateRpfSha);
		}
		return dictionary;
	}
}
