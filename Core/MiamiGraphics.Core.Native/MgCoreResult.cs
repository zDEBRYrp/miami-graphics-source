using System.Collections.Generic;
using System.Text.Json;

namespace MiamiGraphics.Core.Native;

public sealed class MgCoreResult
{
	public bool Ok { get; init; }

	public int Code { get; init; }

	public JsonElement Result { get; init; }

	public MgCoreError? Error { get; init; }

	public string Json { get; init; } = "";

	public T? ResultAs<T>(JsonSerializerOptions? options = null)
	{
		if (Result.ValueKind != JsonValueKind.Undefined)
		{
			return Result.Deserialize<T>(options);
		}
		return default;
	}

	public MgCoreResult ThrowIfFailed()
	{
		if (!Ok)
		{
			throw new MgCoreException(this);
		}
		return this;
	}

	internal static MgCoreResult Failure(int code, string key, string message, string json = "", string errorCode = "internal", IReadOnlyDictionary<string, string>? ps = null)
	{
		return new MgCoreResult
		{
			Ok = false,
			Code = code,
			Json = json,
			Error = new MgCoreError(errorCode, code, key, ps ?? new Dictionary<string, string>(), message)
		};
	}

	internal static MgCoreResult Parse(int code, string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.TryGetProperty("ok", out var value) && value.ValueKind == JsonValueKind.True)
			{
				rootElement.TryGetProperty("result", out var value2);
				return new MgCoreResult
				{
					Ok = true,
					Code = code,
					Result = ((value2.ValueKind == JsonValueKind.Undefined) ? default(JsonElement) : value2.Clone()),
					Json = json
				};
			}
			return new MgCoreResult
			{
				Ok = false,
				Code = code,
				Error = ParseError(rootElement, code),
				Json = json
			};
		}
		catch (JsonException ex)
		{
			return Failure(code, "core.bad_result", "ответ ядра не JSON: " + ex.Message, json);
		}
	}

	private static MgCoreError ParseError(JsonElement root, int code)
	{
		if (!root.TryGetProperty("error", out var e) || e.ValueKind != JsonValueKind.Object)
		{
			return new MgCoreError("internal", code, "core.unknown", new Dictionary<string, string>(), "в ответе нет error");
		}
		int codeNum = ((e.TryGetProperty("code_num", out var value) && value.TryGetInt32(out var value2)) ? value2 : code);
		Dictionary<string, string> dictionary = new Dictionary<string, string>();
		if (e.TryGetProperty("params", out var value3) && value3.ValueKind == JsonValueKind.Object)
		{
			foreach (JsonProperty item in value3.EnumerateObject())
			{
				dictionary[item.Name] = ((item.Value.ValueKind == JsonValueKind.String) ? (item.Value.GetString() ?? "") : item.Value.GetRawText());
			}
		}
		return new MgCoreError(Str("code"), codeNum, Str("key"), dictionary, Str("message"));
		string Str(string name)
		{
			if (!e.TryGetProperty(name, out var value4) || value4.ValueKind != JsonValueKind.String)
			{
				return "";
			}
			return value4.GetString() ?? "";
		}
	}
}
