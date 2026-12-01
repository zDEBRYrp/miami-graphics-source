using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.StockReset;

public sealed class StockRules
{
	public static class Kinds
	{
		public const string ModsFolder = "modsFolder";

		public const string ArchivePlugin = "archivePlugin";

		public const string AsiLoader = "asiLoader";

		public const string Plugin = "plugin";

		public const string Scripts = "scripts";

		public const string Graphics = "graphics";

		public const string Leftover = "leftover";

		public const string Dlc = "dlc";

		public const string Other = "other";
	}

	public static readonly IReadOnlyList<StockRule> DefaultNonStock = new StockRule[25]
	{
		new StockRule("mods/", "modsFolder"),
		new StockRule("openiv.asi", "archivePlugin"),
		new StockRule("openrpf.asi", "archivePlugin"),
		new StockRule("openiv/", "leftover"),
		new StockRule("dinput8.dll", "asiLoader"),
		new StockRule("version.dll", "asiLoader"),
		new StockRule("dsound.dll", "asiLoader"),
		new StockRule("winmm.dll", "asiLoader"),
		new StockRule("xinput1_4.dll", "asiLoader"),
		new StockRule("*.asi", "plugin"),
		new StockRule("asiloader.log", "leftover"),
		new StockRule("scripthookv.dll", "scripts"),
		new StockRule("scripthookvdotnet*.dll", "scripts"),
		new StockRule("scripts/", "scripts"),
		new StockRule("menyoostuff/", "scripts"),
		new StockRule("dxgi.dll", "graphics"),
		new StockRule("d3d11.dll", "graphics"),
		new StockRule("d3d9.dll", "graphics"),
		new StockRule("d3dcompiler_46e.dll", "graphics"),
		new StockRule("reshade*.ini", "graphics"),
		new StockRule("reshade-shaders/", "graphics"),
		new StockRule("reshade-presets/", "graphics"),
		new StockRule("enbseries/", "graphics"),
		new StockRule("enb*.ini", "graphics"),
		new StockRule("*.log", "leftover")
	};

	public static readonly IReadOnlyList<string> DefaultIgnore = new string[9] { ".egstore/", "installscript.vdf", "steam_appid.txt", "commandline.txt", "**/*.dmp", "crashpad/", "desktop.ini", "thumbs.db", "miami-graphics/" };

	private static readonly string[] MgMarkers = new string[19]
	{
		".preinstall", ".restoring", ".hnt_temp", ".hnt-tmp", ".mgold", ".mgnew", ".mgmerge", ".mgc-", ".mg_", ".mgtmp",
		".mgreturn", ".mgpart", ".mgcundo", ".mgbuild-", ".mg-own", ".mg-exec-dir", ".mgrp-", ".rpf.tmp", ".building"
	};

	private readonly List<(Regex Re, string Kind)> _nonStock;

	private readonly List<Regex> _ignore;

	private static readonly Regex MgDlc = new Regex("^(?:update/)?x64/dlcpacks/miami_[^/]*(?:/|$)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public StockRules(IEnumerable<StockRule>? extraNonStock = null, IEnumerable<string>? extraIgnore = null)
	{
		_nonStock = (from r in DefaultNonStock.Concat(extraNonStock ?? Array.Empty<StockRule>())
			select (Compile(r.Pattern), Kind: r.Kind)).ToList();
		_ignore = DefaultIgnore.Concat(extraIgnore ?? Array.Empty<string>()).Select(Compile).ToList();
	}

	public static StockRules For(StockManifest? manifest)
	{
		return new StockRules(manifest?.NonStock, manifest?.Ignore);
	}

	public static string Normalize(string relative)
	{
		return (relative ?? string.Empty).Replace('\\', '/').Trim('/');
	}

	public static bool IsMgOwn(string relative)
	{
		string text = Normalize(relative).ToLowerInvariant();
		if (MgDlc.IsMatch(text))
		{
			return true;
		}
		string text2 = text;
		int num = text.LastIndexOf('/') + 1;
		string text3 = text2.Substring(num, text2.Length - num);
		string[] mgMarkers = MgMarkers;
		foreach (string value in mgMarkers)
		{
			if (text3.Contains(value, StringComparison.Ordinal))
			{
				return true;
			}
		}
		return false;
	}

	public bool IsIgnored(string relative)
	{
		string input = Normalize(relative).ToLowerInvariant();
		foreach (Regex item in _ignore)
		{
			if (item.IsMatch(input))
			{
				return true;
			}
		}
		return false;
	}

	public string? NonStockKind(string relative)
	{
		string input = Normalize(relative).ToLowerInvariant();
		foreach (var (regex, result) in _nonStock)
		{
			if (regex.IsMatch(input))
			{
				return result;
			}
		}
		return null;
	}

	public static bool IsDlcPath(string relative)
	{
		string text = Normalize(relative).ToLowerInvariant();
		if (!text.StartsWith("update/x64/dlcpacks/", StringComparison.Ordinal))
		{
			return text.StartsWith("x64/dlcpacks/", StringComparison.Ordinal);
		}
		return true;
	}

	public static Regex Compile(string pattern)
	{
		string text = Normalize(pattern ?? string.Empty).ToLowerInvariant();
		bool flag = (pattern ?? string.Empty).Replace('\\', '/').EndsWith('/');
		if (text.Length == 0 || text.Split('/').Any((string p) => p == "..") || text.Contains(':'))
		{
			throw new ArgumentException("плохой шаблон описи: " + pattern);
		}
		string text2 = string.Concat(from part in text.Split('/')
			select (!(part == "**")) ? (Regex.Escape(part).Replace("\\*", "[^/]*") + "/") : "(?:[^/]+/)*");
		string text3;
		if (!text2.EndsWith("/", StringComparison.Ordinal))
		{
			text3 = text2;
		}
		else
		{
			string text4 = text2;
			text3 = text4.Substring(0, text4.Length - 1);
		}
		text2 = text3;
		return new Regex(flag ? ("^" + text2 + "(?:/.*)?$") : ("^" + text2 + "$"), RegexOptions.Compiled | RegexOptions.CultureInvariant);
	}
}
