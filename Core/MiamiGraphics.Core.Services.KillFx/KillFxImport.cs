using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using MiamiGraphics.Core.Injector;
using MiamiGraphics.Core.Services.Fx;

namespace MiamiGraphics.Core.Services.KillFx;

public static class KillFxImport
{
	private static readonly Regex Unsafe = new Regex("<!\\s*(?:DOCTYPE|ENTITY)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex ModsNumber = new Regex("timecycle_mods_(?<n>[0-9]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

	private static readonly Regex ModifierBlock = new Regex("<modifier\\s+name=\"(?<name>[^\"]+)\"[^>]*?(?:/>|>[\\s\\S]*?</modifier>)", RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static KillFxImportResult FromFiles(IEnumerable<(string Name, string Text)> files)
	{
		KillFxImportResult killFxImportResult = new KillFxImportResult();
		List<(string, string)> list = files.ToList();
		if (list.Count == 0)
		{
			return Fail(killFxImportResult, "empty");
		}
		foreach (var item2 in list)
		{
			string item = item2.Item2;
			if (item.Length > 8388608)
			{
				return Fail(killFxImportResult, "tooBig");
			}
			if (Unsafe.IsMatch(item))
			{
				return Fail(killFxImportResult, "unsafe");
			}
		}
		List<(string, string)> list2 = list.Where(((string Name, string Text) f) => IsTable(f.Name, f.Text)).OrderByDescending(((string Name, string Text) f) => Number(f.Name)).ThenBy(((string Name, string Text) f) => f.Name, StringComparer.OrdinalIgnoreCase)
			.ToList();
		string text = null;
		string text2 = null;
		foreach (var (name, input) in list2)
		{
			foreach (Match item3 in ModifierBlock.Matches(input))
			{
				string value = item3.Groups["name"].Value;
				if (text == null && string.Equals(value, "hud_def_desat_cold_kill", StringComparison.OrdinalIgnoreCase))
				{
					text = item3.Value;
					killFxImportResult.Source = Short(name);
				}
				else if (text2 == null && string.Equals(value, "hud_def_lensdistortion_subtle", StringComparison.OrdinalIgnoreCase))
				{
					text2 = item3.Value;
				}
			}
			if (text != null && text2 != null)
			{
				break;
			}
		}
		foreach (var item4 in list.Where(((string Name, string Text) f) => Short(f.Name).Equals("visualsettings.dat", StringComparison.OrdinalIgnoreCase)))
		{
			string text3 = FxVisualSettings.Tokens(item4.Item2, "misc.PedKillOverlay.duration").FirstOrDefault();
			if (text3 == null)
			{
				continue;
			}
			double? num = FxVisualSettings.Parse(text3);
			if (num.HasValue)
			{
				double valueOrDefault = num.GetValueOrDefault();
				var (num2, num3) = KillFxLinesComposer.DurationMs;
				if (valueOrDefault >= num2 && valueOrDefault <= num3)
				{
					killFxImportResult.DurationMs = FxDoc.GridMs(valueOrDefault, KillFxLinesComposer.DurationMs);
				}
				else
				{
					killFxImportResult.DurationSkipped = text3;
				}
			}
		}
		if (text == null && text2 == null)
		{
			if (!killFxImportResult.DurationMs.HasValue)
			{
				return Fail(killFxImportResult, "noKill");
			}
			return killFxImportResult;
		}
		killFxImportResult.Fx = KillFxLinesComposer.FromBlocks(text, text2, out var dropped);
		killFxImportResult.Dropped = dropped;
		killFxImportResult.EmptyFlash = text != null && killFxImportResult.Fx.Flash.Count == 0;
		return killFxImportResult;
	}

	private static bool IsTable(string name, string text)
	{
		if (!TimecycleModsMerger.IsModsFile(Short(name)))
		{
			if (Short(name).EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
			{
				return text.Contains("<modifier", StringComparison.OrdinalIgnoreCase);
			}
			return false;
		}
		return true;
	}

	private static int Number(string name)
	{
		Match match = ModsNumber.Match(Short(name));
		if (!match.Success || !int.TryParse(match.Groups["n"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var result))
		{
			return -1;
		}
		return result;
	}

	private static string Short(string name)
	{
		return name.Replace('\\', '/').Split('/').Last();
	}

	private static KillFxImportResult Fail(KillFxImportResult r, string key)
	{
		r.Error = key;
		r.Fx = null;
		return r;
	}
}
