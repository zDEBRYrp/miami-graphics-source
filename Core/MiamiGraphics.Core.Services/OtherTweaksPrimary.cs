using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Native;
using MiamiGraphics.Core.Services.CoreRedux;
using MiamiGraphics.Core.Services.GunSounds;

namespace MiamiGraphics.Core.Services;

public static class OtherTweaksPrimary
{
	public const string RuleFlag = "tweaks_rule";

	public const string SnowFlag = "snow_layout";

	public static readonly IReadOnlyList<string> SnowRules = new string[2] { "snow", "puddles" };

	internal static TimeSpan ProbeTimeout { get; set; } = TimeSpan.FromSeconds(60.0);

	internal static Func<MgCoreLoadResult> Load { get; set; } = CoreReduxDll.Load;

	public static string FlagOf(OtherTweaksService.Tweak t)
	{
		if (!SnowRules.Contains(t.Id, StringComparer.OrdinalIgnoreCase))
		{
			return "tweaks_rule";
		}
		return "snow_layout";
	}

	public static bool OwnedElsewhere(OtherTweaksService.Tweak t, string op)
	{
		bool flag = string.Equals(t.Id, "gates", StringComparison.OrdinalIgnoreCase);
		if (flag)
		{
			bool flag2 = ((op == "patch" || op == "unpatch") ? true : false);
			flag = flag2;
		}
		return flag;
	}

	public static bool On(OtherTweaksService.Tweak t)
	{
		try
		{
			return CorePrimary.On(FlagOf(t));
		}
		catch
		{
			return false;
		}
	}

	public static IReadOnlyDictionary<string, OtherTweaksService.Probe> ProbeAll(string gtaRoot, string stateRoot, IReadOnlyCollection<string>? reduxOwned, string? additionalsRoot, IEnumerable<OtherTweaksService.Tweak> tweaks)
	{
		Dictionary<string, OtherTweaksService.Probe> res = new Dictionary<string, OtherTweaksService.Probe>(StringComparer.OrdinalIgnoreCase);
		List<OtherTweaksService.Tweak> list;
		try
		{
			list = tweaks.Where(On).ToList();
		}
		catch
		{
			return res;
		}
		if (list.Count == 0)
		{
			return res;
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		List<string> list2 = list.Select(FlagOf).Distinct().ToList();
		string result = "error";
		string key = "tweaks.exception";
		string coreMessage = null;
		new Dictionary<string, (string, string, string)>();
		try
		{
			MgCoreLoadResult mgCoreLoadResult = Load();
			MgCore core = mgCoreLoadResult.Core;
			if (core == null)
			{
				result = "unavailable";
				key = CoreReduxDll.ReasonKey(mgCoreLoadResult.Reason);
				coreMessage = mgCoreLoadResult.Message;
				return res;
			}
			string archivePath = OtherTweaksService.ArchivePath(gtaRoot, OtherTweaksService.TweakArchive.Update);
			FileInfo fileInfo = OtherTweaksService.CleanUpdateCopyOverride() ?? OtherTweaksService.CleanUpdateCopy(archivePath);
			FileInfo fileInfo2 = OtherTweaksService.CommonRpfOverride();
			Dictionary<string, object?> args = new Dictionary<string, object>
			{
				["game"] = gtaRoot,
				["state_dir"] = stateRoot,
				["clean"] = fileInfo?.FullName,
				["common"] = fileInfo2?.FullName,
				["redux_owned"] = reduxOwned?.ToArray() ?? Array.Empty<string>(),
				["additionals"] = additionalsRoot,
				["keys"] = KeysDir(),
				["ids"] = list.Select((OtherTweaksService.Tweak tweak2) => tweak2.Id).ToArray()
			};
			Task<MgCoreResult> task = Task.Run(() => core.RunAsync("tweaks.probe", args));
			if (!task.Wait(ProbeTimeout))
			{
				result = "refused";
				key = "tweaks.timeout";
				return res;
			}
			MgCoreResult result2 = task.Result;
			if (!result2.Ok)
			{
				result = "refused";
				key = result2.Error?.Key ?? $"core.code_{result2.Code}";
				coreMessage = result2.Error?.Message;
				return res;
			}
			if (result2.Result.ValueKind != JsonValueKind.Object || !result2.Result.TryGetProperty("probes", out var value) || value.ValueKind != JsonValueKind.Array)
			{
				result = "refused";
				key = "tweaks.bad_output";
				return res;
			}
			foreach (JsonElement item in value.EnumerateArray())
			{
				string id = (item.TryGetProperty("id", out var value2) ? value2.GetString() : null);
				OtherTweaksService.Tweak tweak = ((id == null) ? null : list.FirstOrDefault((OtherTweaksService.Tweak x) => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase)));
				if (tweak == null)
				{
					continue;
				}
				string area = FlagOf(tweak);
				if (item.TryGetProperty("error", out var value3) && value3.ValueKind == JsonValueKind.Object)
				{
					string text = (value3.TryGetProperty("key", out var value4) ? value4.GetString() : null);
					string coreMessage2 = (value3.TryGetProperty("message", out var value5) ? value5.GetString() : null);
					CorePrimary.Log(area, "tweaks.probe:" + tweak.Id, "refused", text ?? "core.unknown", stopwatch.ElapsedMilliseconds, null, coreMessage2);
					continue;
				}
				OtherTweaksService.Probe probe = ToProbe(tweak, item);
				if ((object)probe == null)
				{
					CorePrimary.Log(area, "tweaks.probe:" + tweak.Id, "refused", "tweaks.bad_output", stopwatch.ElapsedMilliseconds);
				}
				else
				{
					res[tweak.Id] = probe;
				}
			}
			foreach (OtherTweaksService.Tweak t in list.Where((OtherTweaksService.Tweak tweak2) => !res.ContainsKey(tweak2.Id)))
			{
				if (!value.EnumerateArray().Any((JsonElement e) => e.TryGetProperty("id", out var value6) && string.Equals(value6.GetString(), t.Id, StringComparison.OrdinalIgnoreCase)))
				{
					CorePrimary.Log(FlagOf(t), "tweaks.probe:" + t.Id, "refused", "tweaks.probe_missing", stopwatch.ElapsedMilliseconds);
				}
			}
			result = "core";
			key = null;
			return res;
		}
		catch (Exception ex)
		{
			result = "error";
			key = "tweaks.exception";
			coreMessage = ex.GetType().Name + ": " + ex.Message;
			res.Clear();
			return res;
		}
		finally
		{
			foreach (string item2 in list2)
			{
				CorePrimary.Log(item2, "tweaks.probe", result, key, stopwatch.ElapsedMilliseconds, null, coreMessage);
			}
		}
	}

	private static string? KeysDir()
	{
		try
		{
			return GunSoundKeys.FindKeysDir();
		}
		catch
		{
			return null;
		}
	}

	internal static OtherTweaksService.Probe? ToProbe(OtherTweaksService.Tweak t, JsonElement e)
	{
		try
		{
			string text = S("state");
			bool flag;
			switch (text)
			{
			case "off":
			case "on":
			case "redux":
			case "foreign":
				flag = true;
				break;
			default:
				flag = false;
				break;
			}
			if (!flag)
			{
				return null;
			}
			bool? flag2 = B("present");
			if (flag2.HasValue)
			{
				bool valueOrDefault = flag2 == true;
				flag2 = B("ours");
				if (flag2.HasValue)
				{
					bool valueOrDefault2 = flag2 == true;
					flag2 = B("vanilla_known");
					if (flag2.HasValue)
					{
						bool valueOrDefault3 = flag2 == true;
						flag2 = B("redux_owned");
						if (flag2.HasValue)
						{
							bool valueOrDefault4 = flag2 == true;
							flag2 = B("readable");
							if (flag2.HasValue)
							{
								bool valueOrDefault5 = flag2 == true;
								List<string> list = new List<string>();
								if (e.TryGetProperty("changed", out var value))
								{
									if (value.ValueKind != JsonValueKind.Array)
									{
										return null;
									}
									foreach (JsonElement item in value.EnumerateArray())
									{
										if (item.ValueKind != JsonValueKind.String)
										{
											return null;
										}
										list.Add(item.GetString());
									}
								}
								string text2 = null;
								if (e.TryGetProperty("detail", out var value2) && value2.ValueKind == JsonValueKind.Object)
								{
									text2 = DetailText(value2);
									if (text2 == null)
									{
										return null;
									}
								}
								else if (e.TryGetProperty("detail", out value2) && value2.ValueKind != JsonValueKind.Null)
								{
									return null;
								}
								return new OtherTweaksService.Probe(t.Id, text, valueOrDefault, text2, valueOrDefault2, valueOrDefault3, list, valueOrDefault4, valueOrDefault5)
								{
									Level = S("level")
								};
							}
						}
					}
				}
			}
			return null;
		}
		catch
		{
			return null;
		}
		bool? B(string n)
		{
			bool flag3 = e.TryGetProperty(n, out var value3);
			if (flag3)
			{
				JsonValueKind valueKind = value3.ValueKind;
				bool flag4 = valueKind - 5 <= JsonValueKind.Object;
				flag3 = flag4;
			}
			if (!flag3)
			{
				return null;
			}
			return value3.ValueKind == JsonValueKind.True;
		}
		string? S(string n)
		{
			if (!e.TryGetProperty(n, out var value3) || value3.ValueKind != JsonValueKind.String)
			{
				return null;
			}
			return value3.GetString();
		}
	}

	internal static string? DetailText(JsonElement d)
	{
		string text = ((d.TryGetProperty("key", out var value) && value.ValueKind == JsonValueKind.String) ? value.GetString() : null);
		if (text == null || !text.StartsWith("otherTweaks.detail.", StringComparison.Ordinal) || !Loc.Has(text))
		{
			return null;
		}
		JsonElement value2;
		if (text == "otherTweaks.detail.noArchive")
		{
			return Loc.T(text, ("file", (d.TryGetProperty("file", out value2) && value2.ValueKind == JsonValueKind.String) ? value2.GetString() : ""));
		}
		List<string> values = ((d.TryGetProperty("files", out var value3) && value3.ValueKind == JsonValueKind.Array) ? (from x in value3.EnumerateArray()
			select x.GetString() ?? "").ToList() : new List<string>());
		int num = ((d.TryGetProperty("more", out var value4) && value4.TryGetInt32(out var value5)) ? value5 : 0);
		string item = string.Join(", ", values) + ((num > 0) ? Loc.T("otherTweaks.detail.more", ("count", num)) : "");
		return Loc.T(text, ("files", item));
	}
}
