using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Animations;

public static class AnimCatalog
{
	private static readonly Lazy<string> RawJson = new Lazy<string>(() =>
	{
		Assembly assembly = typeof(AnimCatalog).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith("animations.catalog.json", StringComparison.OrdinalIgnoreCase));
		using StreamReader streamReader = new StreamReader(assembly.GetManifestResourceStream(name));
		return streamReader.ReadToEnd();
	});

	private static readonly Lazy<Dictionary<string, AnimItem>> Items = new Lazy<Dictionary<string, AnimItem>>(() => Part("items"));

	private static readonly Lazy<Dictionary<string, AnimItem>> Transitions = new Lazy<Dictionary<string, AnimItem>>(() => Part("tr"));

	public static string Json => RawJson.Value;

	public static IReadOnlyCollection<AnimItem> All => Items.Value.Values;

	private static Dictionary<string, AnimItem> Part(string name)
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(RawJson.Value);
		JsonElement value;
		return (jsonDocument.RootElement.TryGetProperty(name, out value) ? (value.Deserialize<List<AnimItem>>() ?? new List<AnimItem>()) : new List<AnimItem>()).ToDictionary((AnimItem i) => i.Key, StringComparer.OrdinalIgnoreCase);
	}

	public static AnimItem? Find(string key)
	{
		if (!Items.Value.TryGetValue(key, out AnimItem value))
		{
			return null;
		}
		return value;
	}

	public static AnimItem? FindTransition(string key)
	{
		if (!Transitions.Value.TryGetValue(key, out AnimItem value))
		{
			return null;
		}
		return value;
	}
}
