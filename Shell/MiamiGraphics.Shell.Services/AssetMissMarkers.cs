using System;

namespace MiamiGraphics.Shell.Services;

internal static class AssetMissMarkers
{
	public enum Kind
	{
		NotMarker,
		Legacy,
		Marker
	}

	public const string Suffix = ".gone";

	public const string LegacySuffix = ".404";

	public static readonly TimeSpan Ttl = TimeSpan.FromDays(7.0);

	private static readonly TimeSpan FutureSkew = TimeSpan.FromDays(1.0);

	public static Kind KindOf(string fileName)
	{
		if (!fileName.EndsWith(".gone", StringComparison.Ordinal))
		{
			if (!fileName.EndsWith(".404", StringComparison.Ordinal))
			{
				return Kind.NotMarker;
			}
			return Kind.Legacy;
		}
		return Kind.Marker;
	}

	public static bool IsExpired(DateTime lastWriteUtc, DateTime nowUtc)
	{
		TimeSpan timeSpan = nowUtc - lastWriteUtc;
		if (!(timeSpan > Ttl))
		{
			return timeSpan < -FutureSkew;
		}
		return true;
	}

	public static string KeyOf(string markerFileName)
	{
		string text;
		int length;
		if (!markerFileName.EndsWith(".gone", StringComparison.Ordinal))
		{
			if (!markerFileName.EndsWith(".404", StringComparison.Ordinal))
			{
				return markerFileName;
			}
			text = markerFileName;
			length = ".404".Length;
			return text.Substring(0, text.Length - length);
		}
		text = markerFileName;
		length = ".gone".Length;
		return text.Substring(0, text.Length - length);
	}

	public static string FileNameFor(string key)
	{
		return key + ".gone";
	}
}
