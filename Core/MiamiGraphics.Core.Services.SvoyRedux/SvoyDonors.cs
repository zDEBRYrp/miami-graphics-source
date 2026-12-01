using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.Services.SvoyRedux;

public static class SvoyDonors
{
	public const string ComposeOp = "redux.compose";

	public const string IdPrefix = "svoy:";

	private static readonly Regex VersionKeyRe = new Regex("^(?<id>[a-z0-9_\\-]{1,64}) v(?<slot>[1-9][0-9]?)$", RegexOptions.CultureInvariant);

	public static bool TryParseVersionKey(string? key, out string reduxId, out int slot)
	{
		reduxId = "";
		slot = 0;
		if (string.IsNullOrEmpty(key))
		{
			return false;
		}
		Match match = VersionKeyRe.Match(key);
		if (!match.Success)
		{
			return false;
		}
		reduxId = match.Groups["id"].Value;
		slot = int.Parse(match.Groups["slot"].Value, CultureInfo.InvariantCulture);
		return true;
	}

	public static string ReduxIdFor(string sanitizedRecipeJson)
	{
		byte[] inArray = SHA256.HashData(Encoding.UTF8.GetBytes(sanitizedRecipeJson ?? ""));
		return "svoy:" + Convert.ToHexString(inArray).ToLowerInvariant().Substring(0, 12);
	}

	public static bool IsSvoyId(string? reduxId)
	{
		return reduxId?.StartsWith("svoy:", StringComparison.Ordinal) ?? false;
	}

	public static Dictionary<string, string> PatchShas(JsonElement index)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		if (index.ValueKind == JsonValueKind.Object && index.TryGetProperty("versions", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty item in value.EnumerateObject())
			{
				if (item.Value.ValueKind == JsonValueKind.Object && item.Value.TryGetProperty("patch_sha256", out var value2) && value2.ValueKind == JsonValueKind.String)
				{
					string text = value2.GetString();
					if (text != null && text.Length == 64)
					{
						dictionary[item.Name] = text.ToLowerInvariant();
					}
				}
			}
		}
		return dictionary;
	}

	public static List<string> Collect(JsonElement recipe, JsonElement index)
	{
		List<string> order = new List<string>();
		HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
		if (recipe.ValueKind != JsonValueKind.Object)
		{
			return order;
		}
		if (recipe.TryGetProperty("parts", out var value) && value.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty item in value.EnumerateObject())
			{
				if (item.Value.ValueKind == JsonValueKind.Object && item.Value.TryGetProperty("src", out var value2) && value2.ValueKind == JsonValueKind.String && value2.GetString() == "redux" && item.Value.TryGetProperty("version", out var value3) && value3.ValueKind == JsonValueKind.String)
				{
					Add(value3.GetString());
				}
			}
		}
		JsonElement value4 = default;
		bool flag = index.ValueKind == JsonValueKind.Object && index.TryGetProperty("settings", out value4) && value4.ValueKind == JsonValueKind.Object;
		if (recipe.TryGetProperty("settings", out var value5) && value5.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty item2 in value5.EnumerateObject())
			{
				JsonElement value6 = item2.Value;
				switch (value6.ValueKind)
				{
				case JsonValueKind.Object:
				{
					if (value6.TryGetProperty("like", out var value10) && value10.ValueKind == JsonValueKind.String)
					{
						Add(value10.GetString());
					}
					break;
				}
				case JsonValueKind.True:
				{
					if (flag && value4.TryGetProperty(item2.Name, out var value11) && value11.ValueKind == JsonValueKind.Object && value11.TryGetProperty("like_default", out var value12) && value12.ValueKind == JsonValueKind.String)
					{
						Add(value12.GetString());
					}
					break;
				}
				case JsonValueKind.String:
				{
					if (flag && value4.TryGetProperty(item2.Name, out var value7) && value7.ValueKind == JsonValueKind.Object && value7.TryGetProperty("choice", out var value8) && value8.ValueKind == JsonValueKind.Object && value8.TryGetProperty(value6.GetString(), out var value9) && value9.ValueKind == JsonValueKind.String)
					{
						Add(value9.GetString());
					}
					break;
				}
				}
			}
		}
		if (index.ValueKind == JsonValueKind.Object && index.TryGetProperty("files", out var files) && files.ValueKind == JsonValueKind.Object && files.EnumerateObject().Any())
		{
			order.RemoveAll((string v) => !files.TryGetProperty(v, out var value13) || value13.ValueKind != JsonValueKind.Array || value13.GetArrayLength() == 0);
		}
		return order;
		void Add(string? v)
		{
			if (v != null && TryParseVersionKey(v, out string _, out int _) && seen.Add(v))
			{
				order.Add(v);
			}
		}
	}

	public static SvoyComposeReport ParseReport(JsonElement result)
	{
		SvoyComposeReport svoyComposeReport = new SvoyComposeReport();
		if (result.ValueKind == JsonValueKind.Object && result.TryGetProperty("result", out var value) && value.ValueKind == JsonValueKind.Object && !result.TryGetProperty("applied", out var _))
		{
			result = value;
		}
		if (result.ValueKind != JsonValueKind.Object)
		{
			return svoyComposeReport;
		}
		svoyComposeReport.Files = Int(result, "files");
		svoyComposeReport.Whole = Int(result, "whole");
		svoyComposeReport.Merged = Int(result, "merged");
		svoyComposeReport.Deleted = Int(result, "deleted");
		svoyComposeReport.Applied = Strings(result, "applied");
		svoyComposeReport.Partial = Issues(result, "partial");
		svoyComposeReport.Skipped = Issues(result, "skipped");
		svoyComposeReport.DonorsUsed = Strings(result, "donors_used");
		if (result.TryGetProperty("extra", out var value3) && value3.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item in value3.EnumerateArray())
			{
				if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var value4) && value4.ValueKind == JsonValueKind.String && item.TryGetProperty("version", out var value5) && value5.ValueKind == JsonValueKind.String)
				{
					svoyComposeReport.Extra.Add(new SvoyComposeIssue(value4.GetString(), value5.GetString()));
				}
			}
		}
		if (result.TryGetProperty("warnings", out var value6) && value6.ValueKind == JsonValueKind.Array)
		{
			foreach (JsonElement item2 in value6.EnumerateArray())
			{
				svoyComposeReport.Warnings.Add((item2.ValueKind == JsonValueKind.String) ? (item2.GetString() ?? "") : item2.GetRawText());
			}
		}
		return svoyComposeReport;
		static int Int(JsonElement o, string name)
		{
			if (!o.TryGetProperty(name, out var value7) || value7.ValueKind != JsonValueKind.Number || !value7.TryGetInt32(out var value8))
			{
				return 0;
			}
			return value8;
		}
		static List<SvoyComposeIssue> Issues(JsonElement o, string name)
		{
			List<SvoyComposeIssue> list = new List<SvoyComposeIssue>();
			if (o.TryGetProperty(name, out var value7) && value7.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item3 in value7.EnumerateArray())
				{
					if (item3.ValueKind == JsonValueKind.Object && item3.TryGetProperty("id", out var value8) && value8.ValueKind == JsonValueKind.String)
					{
						string reason = ((item3.TryGetProperty("reason", out var value9) && value9.ValueKind == JsonValueKind.String) ? (value9.GetString() ?? "") : "");
						list.Add(new SvoyComposeIssue(value8.GetString(), reason));
					}
				}
			}
			return list;
		}
		static List<string> Strings(JsonElement o, string name)
		{
			List<string> list = new List<string>();
			if (o.TryGetProperty(name, out var value7) && value7.ValueKind == JsonValueKind.Array)
			{
				foreach (JsonElement item4 in value7.EnumerateArray())
				{
					if (item4.ValueKind == JsonValueKind.String)
					{
						string text = item4.GetString();
						if (text != null && text.Length > 0)
						{
							list.Add(text);
						}
					}
				}
			}
			return list;
		}
	}
}
