using System;
using System.Text.Json;

namespace MiamiGraphics.Core.Services.CoreRedux;

public sealed record ReduxCleanPassport(string Rules, string SourcePatchSha256, string CleanPatchSha256, long CleanPatchSize, string CleanManifestSha256, long CleanManifestSize, int Changed)
{
	public static ReduxCleanPassport? Parse(ReadOnlySpan<byte> json)
	{
		try
		{
			if (json.Length >= 3 && json[0] == 239 && json[1] == 187 && json[2] == 191)
			{
				json = json.Slice(3, json.Length - 3);
			}
			Utf8JsonReader reader = new Utf8JsonReader(json);
			using JsonDocument jsonDocument = JsonDocument.ParseValue(ref reader);
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			if (!rootElement.TryGetProperty("format", out var value) || !value.TryGetInt32(out var value2) || value2 != 1)
			{
				return null;
			}
			if (Str(rootElement, "status") != "written")
			{
				return null;
			}
			string text = Str(rootElement, "rules");
			if (!rootElement.TryGetProperty("source", out var value3) || value3.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			if (!rootElement.TryGetProperty("clean", out var value4) || value4.ValueKind != JsonValueKind.Object)
			{
				return null;
			}
			string text2 = Str(value3, "patch_sha256");
			string text3 = Str(value4, "patch_sha256");
			string text4 = Str(value4, "manifest_sha256");
			if (!value4.TryGetProperty("patch_size", out var value5) || !value5.TryGetInt64(out var value6))
			{
				return null;
			}
			if (!value4.TryGetProperty("manifest_size", out var value7) || !value7.TryGetInt64(out var value8))
			{
				return null;
			}
			if (text == null || text2 == null || text3 == null || text4 == null)
			{
				return null;
			}
			if (!ReduxCleanSet.IsSha256(text3) || !ReduxCleanSet.IsSha256(text4))
			{
				return null;
			}
			if (value6 <= 0 || value8 <= 0)
			{
				return null;
			}
			int changed = ((rootElement.TryGetProperty("changed", out var value9) && value9.ValueKind == JsonValueKind.Array) ? value9.GetArrayLength() : 0);
			return new ReduxCleanPassport(text, text2, text3, value6, text4, value8, changed);
		}
		catch
		{
			return null;
		}
	}

	private static string? Str(JsonElement o, string name)
	{
		if (!o.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}
}
