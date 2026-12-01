using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.Overlays;

public static class OverlayCatalog
{
	private static readonly Lazy<string> RawJson = new Lazy<string>(() =>
	{
		Assembly assembly = typeof(OverlayCatalog).Assembly;
		string name = assembly.GetManifestResourceNames().First((string n) => n.EndsWith("overlays.catalog.json", StringComparison.OrdinalIgnoreCase));
		using StreamReader streamReader = new StreamReader(assembly.GetManifestResourceStream(name));
		return streamReader.ReadToEnd();
	});

	private static readonly Lazy<List<OverlayItem>> Items = new Lazy<List<OverlayItem>>(() =>
	{
		using JsonDocument jsonDocument = JsonDocument.Parse(RawJson.Value);
		return jsonDocument.RootElement.GetProperty("items").Deserialize<List<OverlayItem>>() ?? new List<OverlayItem>();
	});

	public static string Json => RawJson.Value;

	public static IReadOnlyList<OverlayItem> All => Items.Value;

	public static OverlayItem? Find(string id, string gender)
	{
		return Items.Value.FirstOrDefault((OverlayItem i) => i.Id.Equals(id, StringComparison.OrdinalIgnoreCase) && (i.Gender == gender || i.Gender == "mf"));
	}
}
