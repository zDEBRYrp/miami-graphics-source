using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MiamiGraphics.Core.I18n;

namespace MiamiGraphics.Core.Services;

public static class MinimapFontCatalog
{
	public sealed record Entry(string Id, string Title, string Symbol, string Face, string? Blob = null, int Cap = 892);

	public const string StockId = "stock";

	public const int StockCap = 892;

	private static readonly Entry[] All = new Entry[5]
	{
		new Entry("chalet", "minimap.fontChalet", "$Font2", "Chalet-LondonNineteenSixty", null, 980),
		new Entry("fixednum", "minimap.fontFixedNum", "$FixedWidthNumbers", "ChaletLondonNineteenSixtyNumbers", "FixedWidthNumbers", 980),
		new Entry("pricedown", "minimap.fontPricedown", "$gtaCash", "PricedownGTAVInt", "gtaCash", 808),
		new Entry("script", "minimap.fontScript", "$Font5", "SignPainter-HouseScript", "Font5", 780),
		new Entry("tag", "minimap.fontTag", "$RockstarTAG", "RockstarTAG", "RockstarTAG")
	};

	private static readonly ConcurrentDictionary<string, byte[]?> BlobCache = new ConcurrentDictionary<string, byte[]>(StringComparer.Ordinal);

	public static double HeightScale(Entry entry)
	{
		if (entry.Cap <= 0)
		{
			return 1.0;
		}
		return 892.0 / (double)entry.Cap;
	}

	public static IReadOnlyList<Entry> Available()
	{
		return All.Select((Entry e) => e with
		{
			Title = Loc.T(e.Title)
		}).ToList();
	}

	public static Entry? Find(string? id)
	{
		if (string.IsNullOrWhiteSpace(id) || string.Equals(id, "stock", StringComparison.OrdinalIgnoreCase))
		{
			return null;
		}
		if (MinimapOwnFont.IsOwn(id))
		{
			string text = MinimapOwnFont.HashOf(id);
			if (text == null || !MinimapOwnFont.Exists(text))
			{
				return null;
			}
			string text2 = "own:" + text;
			return new Entry(text2, text2, "$own_" + text, "", text2);
		}
		return All.FirstOrDefault((Entry x) => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));
	}

	public static string? ResolveSymbol(string? id)
	{
		return Find(id)?.Symbol;
	}

	public static byte[]? LoadBlob(Entry entry)
	{
		if (string.IsNullOrEmpty(entry.Blob))
		{
			return null;
		}
		if (MinimapOwnFont.IsOwn(entry.Blob))
		{
			return MinimapOwnFont.Load(entry.Blob);
		}
		return BlobCache.GetOrAdd(entry.Blob, (string name) =>
		{
			Assembly assembly = typeof(MinimapFontCatalog).Assembly;
			string text = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("minimapfonts." + name + ".bin", StringComparison.OrdinalIgnoreCase));
			if (text == null)
			{
				return (byte[]?)null;
			}
			using Stream stream = assembly.GetManifestResourceStream(text);
			if (stream != null)
			{
				using MemoryStream memoryStream = new MemoryStream();
				stream.CopyTo(memoryStream);
				return memoryStream.ToArray();
			}
			return (byte[]?)null;
		});
	}
}
