using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;

namespace MiamiGraphics.Core.Update;

public static class ReleaseSignature
{
	public const string Product = "MiamiGraphics";

	public const string Domain = "MiamiGraphics release v1\n";

	public static byte[] CanonicalBytes(byte[] payload)
	{
		byte[] bytes = Encoding.ASCII.GetBytes("MiamiGraphics release v1\n");
		byte[] array = new byte[bytes.Length + payload.Length];
		bytes.CopyTo(array, 0);
		payload.CopyTo(array, bytes.Length);
		return array;
	}

	public static ReleaseSigResult Verify(string? envelopeJson, string expectedChannel, string expectedVersion, long installedSequence, IReadOnlyDictionary<string, byte[]>? keys = null, string? installedVersion = null, IReadOnlySet<string>? revoked = null)
	{
		if (keys == null)
		{
			keys = ReleaseKeys.Trusted;
		}
		if (revoked == null)
		{
			revoked = ReleaseKeys.Revoked;
		}
		if (string.IsNullOrWhiteSpace(envelopeJson))
		{
			return Fail(ReleaseSigError.Missing, "release_sig пуст");
		}
		string text;
		byte[] array;
		byte[] array2;
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(envelopeJson);
			JsonElement rootElement = jsonDocument.RootElement;
			if (rootElement.ValueKind != JsonValueKind.Object || Int(rootElement, "v") != 1)
			{
				return Fail(ReleaseSigError.Malformed, "конверт не версии 1");
			}
			text = Str(rootElement, "kid");
			array = Convert.FromBase64String(Str(rootElement, "payload") ?? "");
			array2 = Convert.FromBase64String(Str(rootElement, "sig") ?? "");
		}
		catch (Exception ex) when ((ex is JsonException || ex is FormatException) ? true : false)
		{
			return Fail(ReleaseSigError.Malformed, "конверт не разобран: " + ex.Message);
		}
		if (!string.IsNullOrEmpty(text) && revoked.Contains(text))
		{
			return Fail(ReleaseSigError.RevokedKey, "ключ «" + text + "» отозван");
		}
		if (string.IsNullOrEmpty(text) || !keys.TryGetValue(text, out byte[] value))
		{
			return Fail(ReleaseSigError.UnknownKey, "ключ «" + text + "» не вшит");
		}
		if (array.Length == 0 || !Ed25519.Verify(value, CanonicalBytes(array), array2))
		{
			return Fail(ReleaseSigError.BadSignature, "подпись не сошлась (kid " + text + ")");
		}
		SignedRelease signedRelease;
		try
		{
			using JsonDocument jsonDocument2 = JsonDocument.Parse(array);
			JsonElement rootElement2 = jsonDocument2.RootElement;
			if (Str(rootElement2, "product") != "MiamiGraphics")
			{
				return Fail(ReleaseSigError.WrongChannel, "чужой продукт «" + Str(rootElement2, "product") + "»");
			}
			JsonElement? p = Obj(rootElement2, "installer");
			string text2 = Sha(p, "sha256");
			string text3 = Str(rootElement2, "version");
			string text4 = Str(rootElement2, "channel");
			long? num = Long(rootElement2, "sequence");
			bool flag = text2 == null || string.IsNullOrWhiteSpace(text3) || string.IsNullOrWhiteSpace(text4);
			if (!flag)
			{
				bool flag2 = ((!num.HasValue || num.GetValueOrDefault() <= 0) ? true : false);
				flag = flag2;
			}
			if (flag)
			{
				return Fail(ReleaseSigError.Malformed, "в подписанных данных нет version/channel/sequence/installer.sha256");
			}
			JsonElement? p2 = Obj(rootElement2, "installerAdmin");
			JsonElement? p3 = Obj(rootElement2, "manifest");
			JsonElement? p4 = Obj(rootElement2, "payload");
			if ((p3.HasValue && Sha(p3, "sha256") == null) || (p2.HasValue && Sha(p2, "sha256") == null))
			{
				return Fail(ReleaseSigError.Malformed, "кривой sha256 у manifest/installerAdmin");
			}
			signedRelease = new SignedRelease(text, text4, text3.Trim(), num.Value, rootElement2.TryGetProperty("required", out var value2) && value2.ValueKind == JsonValueKind.True, text2, Long(p, "size"), Sha(p2, "sha256"), Long(p2, "size"), Sha(p3, "sha256"), Sha(p4, "sha256"), Str(rootElement2, "publishedAt"));
		}
		catch (Exception ex2) when ((ex2 is JsonException || ex2 is InvalidOperationException) ? true : false)
		{
			return Fail(ReleaseSigError.Malformed, "подписанные данные не разобраны: " + ex2.Message);
		}
		if (!string.Equals(signedRelease.Channel, expectedChannel, StringComparison.Ordinal))
		{
			return Fail(ReleaseSigError.WrongChannel, $"подписан канал «{signedRelease.Channel}», а ветка «{expectedChannel}»", signedRelease);
		}
		if (!string.Equals(signedRelease.Version, (expectedVersion ?? "").Trim(), StringComparison.Ordinal))
		{
			return Fail(ReleaseSigError.WrongVersion, "подписана версия " + signedRelease.Version + ", а в строке " + expectedVersion, signedRelease);
		}
		if (signedRelease.Sequence <= installedSequence)
		{
			return Fail(ReleaseSigError.NotNewer, $"sequence {signedRelease.Sequence} не больше установленного {installedSequence}", signedRelease);
		}
		if (installedVersion != null && !ReleaseState.IsNewer(signedRelease.Version, installedVersion))
		{
			return Fail(ReleaseSigError.NotNewer, "версия " + signedRelease.Version + " не новее работающей " + installedVersion, signedRelease);
		}
		return new ReleaseSigResult(ReleaseSigError.None, signedRelease, $"{signedRelease.Channel} {signedRelease.Version} #{signedRelease.Sequence}, kid {text}");
	}

	private static ReleaseSigResult Fail(ReleaseSigError e, string detail, SignedRelease? rel = null)
	{
		return new ReleaseSigResult(e, rel, detail);
	}

	private static JsonElement? Obj(JsonElement p, string name)
	{
		if (!p.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
		{
			return null;
		}
		return value;
	}

	private static string? Str(JsonElement? p, string name)
	{
		if (!p.HasValue || !p.GetValueOrDefault().TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String)
		{
			return null;
		}
		return value.GetString();
	}

	private static long? Long(JsonElement? p, string name)
	{
		if (!p.HasValue || !p.GetValueOrDefault().TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var value2))
		{
			return null;
		}
		return value2;
	}

	private static int? Int(JsonElement p, string name)
	{
		if (!p.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var value2))
		{
			return null;
		}
		return value2;
	}

	private static string? Sha(JsonElement? p, string name)
	{
		string text = Str(p, name)?.Trim();
		if (text == null || text.Length != 64)
		{
			return null;
		}
		string text2 = text;
		for (int i = 0; i < text2.Length; i++)
		{
			if (!char.IsAsciiHexDigit(text2[i]))
			{
				return null;
			}
		}
		return text.ToLowerInvariant();
	}
}
