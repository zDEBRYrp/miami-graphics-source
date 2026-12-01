using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.System;

namespace MiamiGraphics.Core.Services.CoreRedux;

public static class CoreFallback
{
	public sealed record Notice(string Area, string Group, string Op, string Key, string Message, string? Action);

	private sealed class Scope(string name) : IDisposable
	{
		public readonly string Name = name;

		public readonly ConcurrentDictionary<string, byte> Shown = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

		public void Dispose()
		{
			if (_scope.Value == this)
			{
				_scope.Value = null;
			}
		}
	}

	private sealed class NoOp : IDisposable
	{
		public static readonly NoOp Instance = new NoOp();

		public void Dispose()
		{
		}
	}

	private static readonly AsyncLocal<Scope?> _scope = new AsyncLocal<Scope>();

	private static readonly ConcurrentDictionary<string, DateTime> _lastLoose = new ConcurrentDictionary<string, DateTime>(StringComparer.Ordinal);

	private static readonly bool TestHost = AppDomain.CurrentDomain.GetAssemblies().Any((Assembly a) => a.GetName().Name?.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) ?? false);

	internal static Action<string>? FeatureLogForTests;

	private static readonly Regex PathRx = new Regex("(?:[A-Za-z]:|\\\\\\\\)[\\\\/][^\\s\"'<>|]*", RegexOptions.Compiled);

	public static TimeSpan Cooldown { get; set; } = TimeSpan.FromSeconds(60.0);

	public static CoreShadowJournal Journal => CoreShadowJournal.Fallback;

	private static bool DiskOk
	{
		get
		{
			if (TestHost)
			{
				return Journal.HasPathOverride;
			}
			return true;
		}
	}

	public static event Action<Notice>? Noticed;

	public static IDisposable BeginAction(string name)
	{
		if (_scope.Value != null)
		{
			return NoOp.Instance;
		}
		Scope scope = new Scope(name);
		_scope.Value = scope;
		return scope;
	}

	public static void Refused(string area, string op, string result, string? key, string? coreMessage = null)
	{
		try
		{
			string text = GroupOf(area);
			string text2 = (string.IsNullOrWhiteSpace(key) ? "core.unknown" : key);
			string text3 = Short(coreMessage);
			Scope value = _scope.Value;
			bool flag = result != "input" && ShouldShow(text, value);
			Dictionary<string, object> value2 = new Dictionary<string, object>
			{
				["schema"] = 1,
				["at"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
				["kind"] = "refused",
				["area"] = area,
				["group"] = text,
				["op"] = op,
				["result"] = result,
				["key"] = text2,
				["message"] = text3,
				["action"] = value?.Name,
				["notice"] = flag,
				["dll"] = SafeDll()
			};
			if (DiskOk)
			{
				Journal.Write($"[MgCore] отказ {area} {op}: {result} ({text2}), путь C#" + (flag ? ", плашка" : ""), JsonSerializer.Serialize(value2));
			}
			Feature($"отказ {area} {op}: {result} {text2}" + ((text3 == null) ? "" : (" - " + text3)) + "; сделано путём C#");
			if (!flag)
			{
				return;
			}
			Notice obj = new Notice(area, text, op, text2, NoticeText(text, text2), value?.Name);
			Action<Notice> noticed = Noticed;
			if (noticed == null)
			{
				return;
			}
			Delegate[] invocationList = noticed.GetInvocationList();
			foreach (Delegate obj2 in invocationList)
			{
				try
				{
					((Action<Notice>)obj2)(obj);
				}
				catch
				{
				}
			}
		}
		catch
		{
		}
	}

	public static void ShadowDiff(string journal, string? area, string? op, string? name, string? detail)
	{
		try
		{
			Dictionary<string, object> value = new Dictionary<string, object>
			{
				["schema"] = 1,
				["at"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
				["kind"] = "shadow_diff",
				["journal"] = journal,
				["area"] = area,
				["group"] = GroupOf(area ?? journal),
				["op"] = op,
				["name"] = Short(name),
				["detail"] = Short(detail),
				["action"] = _scope.Value?.Name,
				["dll"] = SafeDll()
			};
			if (DiskOk)
			{
				Journal.Write($"[MgCore] расхождение тени {area} {op} {name} ({journal})", JsonSerializer.Serialize(value));
			}
		}
		catch
		{
		}
	}

	internal static void FromShadowLine(string journalFile, string json)
	{
		try
		{
			if (!json.Contains("\"result\":\"diff\"", StringComparison.Ordinal))
			{
				return;
			}
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement r = jsonDocument.RootElement;
			if (r.ValueKind == JsonValueKind.Object && !(S("result") != "diff"))
			{
				ShadowDiff(journalFile, S("area") ?? journalFile.Replace("core-", "").Replace("-shadow.log", ""), S("op"), S("name"), S("detail") ?? S("note"));
			}
			string? S(string p)
			{
				if (!r.TryGetProperty(p, out var value) || value.ValueKind != JsonValueKind.String)
				{
					return null;
				}
				return value.GetString();
			}
		}
		catch
		{
		}
	}

	private static void Feature(string line)
	{
		try
		{
			Action<string> featureLogForTests = FeatureLogForTests;
			if (featureLogForTests != null)
			{
				featureLogForTests(line);
			}
			else if (!TestHost)
			{
				FeatureLog.Write("ядро", line);
			}
		}
		catch
		{
		}
	}

	private static bool ShouldShow(string group, Scope? scope)
	{
		if (scope != null)
		{
			return scope.Shown.TryAdd(group, 0);
		}
		DateTime now = DateTime.UtcNow;
		bool shown = false;
		_lastLoose.AddOrUpdate(group, (string _) =>
		{
			shown = true;
			return now;
		}, (string _, DateTime last) =>
		{
			if (now - last >= Cooldown)
			{
				shown = true;
				return now;
			}
			shown = false;
			return last;
		});
		return shown;
	}

	public static string GroupOf(string? area)
	{
		if (string.IsNullOrEmpty(area))
		{
			return "other";
		}
		bool flag;
		switch (area)
		{
		case "hud_reticle":
		case "hud_kill_sign":
		case "hud_ammo":
			flag = true;
			break;
		default:
			flag = false;
			break;
		}
		if (flag)
		{
			return "effects";
		}
		switch (area.Split('_', '.', '-')[0].ToLowerInvariant())
		{
		case "minimap":
		case "hud":
			return "minimap";
		case "place":
		case "world":
		case "arena":
		case "scene":
		case "gates":
		case "casino":
		case "places":
		case "mall":
			return "places";
		case "roads":
		case "road":
			return "roads";
		case "veg":
		case "vegetation":
			return "vegetation";
		case "billboards":
		case "bb":
		case "billboard":
			return "billboards";
		case "weapons":
		case "gunpack":
		case "gun":
		case "weapon":
		case "gunsmith":
			return "weapons";
		case "sound":
		case "sounds":
			return "sound";
		case "armor":
		case "wear":
		case "clothing":
			return "wear";
		case "puddles":
		case "sky":
		case "opt":
		case "studio":
		case "tweaks":
		case "snow":
		case "tc":
		case "timecycle":
			return "studio";
		case "publish":
		case "legit":
			return "publish";
		case "res":
		case "tex":
			return "textures";
		case "fx":
			return "effects";
		default:
			return "other";
		}
	}

	public static string NoticeText(string group, string key)
	{
		string key2 = "core.area." + group;
		string item = (Loc.Has(key2) ? Loc.T(key2) : Loc.T("core.area.other"));
		string text;
		if (!key.StartsWith("core.", StringComparison.Ordinal))
		{
			text = key;
		}
		else
		{
			text = key.Substring(5, key.Length - 5);
		}
		string key3 = "core.reason." + text;
		string item2 = (Loc.Has(key3) ? Loc.T(key3) : key);
		return Loc.T("core.fallback.notice", ("area", item), ("key", item2));
	}

	private static string? Short(string? s)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return null;
		}
		string text = PathRx.Replace(s.Trim(), (Match m) =>
		{
			string text2 = m.Value.TrimEnd('.', ',', ';', ':', ')');
			string value = m.Value;
			int length = text2.Length;
			string text3 = value.Substring(length, value.Length - length);
			string text4 = text2.Replace('/', '\\').TrimEnd('\\');
			int num = text4.LastIndexOf('\\');
			string text5;
			if (num < 0)
			{
				text5 = text4;
			}
			else
			{
				value = text4;
				length = num + 1;
				text5 = value.Substring(length, value.Length - length);
			}
			return "…\\" + text5 + text3;
		});
		text = text.Replace('\r', ' ').Replace('\n', ' ');
		if (text.Length > 160)
		{
			return text.Substring(0, 159) + "…";
		}
		return text;
	}

	private static string? SafeDll()
	{
		try
		{
			return CoreReduxDll.StampCommit;
		}
		catch
		{
			return null;
		}
	}

	internal static void ResetForTests()
	{
		_lastLoose.Clear();
		FeatureLogForTests = null;
		_scope.Value = null;
		Cooldown = TimeSpan.FromSeconds(60.0);
	}
}
