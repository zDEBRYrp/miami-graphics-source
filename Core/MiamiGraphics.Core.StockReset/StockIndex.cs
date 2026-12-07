using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockIndex
{
	public const string Schema = "mg-stock-index/1";

	private static readonly Regex FileRe = new Regex("^[a-z0-9][a-z0-9._-]*\\.json(\\.gz)?$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

	private static readonly Regex Hex64 = new Regex("^[0-9a-f]{64}$", RegexOptions.Compiled);

	[JsonPropertyName("schema")]
	public string SchemaId { get; set; } = "mg-stock-index/1";

	[JsonPropertyName("manifests")]
	public List<StockIndexEntry> Manifests { get; set; } = new List<StockIndexEntry>();

	public static List<StockIndexEntry> Parse(byte[] raw)
	{
		StockIndex stockIndex = JsonSerializer.Deserialize<StockIndex>((raw.Length > 2 && raw[0] == 31 && raw[1] == 139) ? StockManifest.Gunzip(raw) : raw, StockManifest.Json);
		if (stockIndex == null || stockIndex.SchemaId != "mg-stock-index/1")
		{
			throw new InvalidDataException("оглавление описей не того формата");
		}
		return stockIndex.Manifests.Where((StockIndexEntry e) => FileRe.IsMatch(e.File ?? "") && Hex64.IsMatch((e.ExeSha256 ?? "").ToLowerInvariant()) && Enumerable.Contains(StockManifest.Stores, e.Store) && Enumerable.Contains(StockManifest.Editions, e.Edition)).Select((StockIndexEntry e) =>
		{
			e.ExeSha256 = e.ExeSha256.ToLowerInvariant();
			e.Sha256 = e.Sha256?.ToLowerInvariant();
			return e;
		}).ToList();
	}

	public static StockIndexEntry? Pick(IEnumerable<StockIndexEntry> entries, string exeSha256, string? store)
	{
		List<StockIndexEntry> source = entries.Where((StockIndexEntry e) => e.ExeSha256 == exeSha256.ToLowerInvariant()).ToList();
		return source.FirstOrDefault((StockIndexEntry e) => e.Store == store) ?? source.FirstOrDefault();
	}
}
