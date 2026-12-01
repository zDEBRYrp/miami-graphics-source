using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiamiGraphics.Core.CrashReports;

public static class CrashScrubber
{
	private const RegexOptions Opt = RegexOptions.Compiled | RegexOptions.CultureInvariant;

	private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(250.0);

	private static readonly Regex Url = R("(?<scheme>https?://)(?:[^/\\s\"'<>@]+@)?(?<host>[^/\\s\"'<>?#]+)(?<path>/[^\\s\"'<>?#]*)?(?:[?#](?!<cut>)[^\\s\"'<>]*)?", RegexOptions.IgnoreCase);

	private static readonly Regex Jwt = R("eyJ[A-Za-z0-9_\\-]{8,}\\.[A-Za-z0-9_\\-]{8,}\\.[A-Za-z0-9_\\-]*");

	private static readonly Regex Bearer = R("\\b(?<k>bearer|basic)\\s+[A-Za-z0-9._~+/=\\-]{8,}", RegexOptions.IgnoreCase);

	private static readonly Regex SecretPair = R("(?<k>\\b(?:token|access[_\\-]?token|refresh[_\\-]?token|id[_\\-]?token|session(?:[_\\-]?id)?|x-mg-session|password|passwd|pwd|secret|client[_\\-]?secret|api[_\\-]?key|apikey|authorization|signature|auth|cookie|license|serial)\\b[\"']?\\s*[:=]\\s*[\"']?)(?<v>[^\\s\"'&,;}\\]<>]{3,})", RegexOptions.IgnoreCase);

	private static readonly Regex Email = R("[A-Za-z0-9._%+\\-]+@[A-Za-z0-9\\-]+(?:\\.[A-Za-z0-9\\-]+)*\\.[A-Za-z]{2,}");

	private static readonly Regex Ip4 = R("(?<![\\w.=\\-])(?<!(?i:version|build|v)[ :]?)(?:(?:25[0-5]|2[0-4]\\d|1\\d\\d|[1-9]?\\d)\\.){3}(?:25[0-5]|2[0-4]\\d|1\\d\\d|[1-9]?\\d)(?![\\w.]*\\d)(?!\\.\\d)");

	private static readonly Regex Ip6Full = R("(?<![\\w:])(?:[0-9a-fA-F]{1,4}:){4,7}[0-9a-fA-F]{1,4}(?![\\w:])");

	private static readonly Regex Ip6Short = R("(?<![\\w:])(?:[0-9a-fA-F]{1,4}:){1,6}:(?:[0-9a-fA-F]{1,4}(?::[0-9a-fA-F]{1,4}){0,5})(?![\\w:])");

	private static readonly Regex UserPath = R("(?<pre>(?:[A-Za-z]:)?[\\\\/]+(?:Users|home|Documents and Settings)[\\\\/]+)(?<name>[^\\\\/\\r\\n\"'<>|:*?]+(?=[\\\\/])|[^\\\\/\\s\"'<>|:*?]+)", RegexOptions.IgnoreCase);

	private static readonly Regex Snowflake = R("(?<![\\w.])\\d{17,20}(?![\\w.])");

	private static readonly Regex LongToken = R("(?<![\\w\\-])[A-Za-z0-9_\\-]{32,}(?![\\w\\-])");

	private static readonly HashSet<string> Harmless = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
	{
		"user", "users", "admin", "administrator", "default", "public", "test", "system", "owner", "guest",
		"pc", "desktop"
	};

	private static string[]? _literals;

	private static readonly object Gate = new object();

	private static readonly Regex UrlSecretSegment = R("/(?:[A-Za-z0-9_\\-]{24,}|\\d{17,})(?=/|$)");

	public static IReadOnlyList<string> MachineLiterals
	{
		get
		{
			lock (Gate)
			{
				return _literals ?? (_literals = DefaultLiterals());
			}
		}
	}

	private static Regex R(string pattern, RegexOptions extra = RegexOptions.None)
	{
		return new Regex(pattern, RegexOptions.Compiled | RegexOptions.CultureInvariant | extra, Budget);
	}

	public static void SetMachineLiterals(IEnumerable<string>? values)
	{
		lock (Gate)
		{
			_literals = Filter(values ?? Array.Empty<string>());
		}
	}

	private static string[] DefaultLiterals()
	{
		List<string> list = new List<string>();
		try
		{
			list.Add(Environment.UserName);
		}
		catch
		{
		}
		try
		{
			list.Add(Environment.MachineName);
		}
		catch
		{
		}
		try
		{
			list.Add(Environment.UserDomainName);
		}
		catch
		{
		}
		return Filter(list);
	}

	private static string[] Filter(IEnumerable<string> values)
	{
		return (from v in (from v in values
				select (v ?? "").Trim() into v
				where v.Length >= 3 && !Harmless.Contains(v)
				select v).Distinct(StringComparer.OrdinalIgnoreCase)
			orderby v.Length descending
			select v).ToArray();
	}

	public static string Scrub(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return text ?? "";
		}
		try
		{
			return ScrubCore(text);
		}
		catch (RegexMatchTimeoutException)
		{
			return "<text removed: scrub timeout>";
		}
	}

	public static string ScrubAndClip(string? text, int maxChars)
	{
		string text2 = Scrub(text);
		if (text2.Length <= maxChars)
		{
			return text2;
		}
		return text2.Substring(0, Math.Max(0, maxChars)) + "\n<clipped>";
	}

	private static string ScrubCore(string text)
	{
		string input = text;
		input = Url.Replace(input, (Match m) => m.Groups["scheme"].Value + m.Groups["host"].Value + ScrubUrlPath(m.Groups["path"].Value) + ((m.Value.Contains('?') || m.Value.Contains('#')) ? "?<cut>" : ""));
		input = Jwt.Replace(input, "<token>");
		input = Bearer.Replace(input, (Match m) => m.Groups["k"].Value + " <token>");
		input = SecretPair.Replace(input, (Match m) => m.Groups["k"].Value + "<token>");
		input = Email.Replace(input, "<email>");
		input = Ip4.Replace(input, (Match m) => (!IsHarmlessIp(m.Value)) ? "<ip>" : m.Value);
		input = Ip6Full.Replace(input, "<ip>");
		input = Ip6Short.Replace(input, "<ip>");
		input = UserPath.Replace(input, (Match m) => m.Groups["pre"].Value + "<user>");
		foreach (string machineLiteral in MachineLiterals)
		{
			input = Regex.Replace(input, Regex.Escape(machineLiteral), "<user>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Budget);
		}
		input = Snowflake.Replace(input, "<id>");
		return LongToken.Replace(input, (Match m) => (!LooksLikeSecret(m.Value)) ? m.Value : "<token>");
	}

	private static string ScrubUrlPath(string path)
	{
		if (!string.IsNullOrEmpty(path))
		{
			return UrlSecretSegment.Replace(path, "/<id>");
		}
		return "";
	}

	private static bool IsHarmlessIp(string ip)
	{
		switch (ip)
		{
		case "127.0.0.1":
		case "0.0.0.0":
		case "255.255.255.255":
			return true;
		default:
			return false;
		}
	}

	private static bool LooksLikeSecret(string v)
	{
		bool flag = false;
		bool flag2 = false;
		foreach (char c in v)
		{
			if (char.IsDigit(c))
			{
				flag2 = true;
			}
			else if (char.IsLetter(c))
			{
				flag = true;
			}
		}
		return flag & flag2;
	}
}
