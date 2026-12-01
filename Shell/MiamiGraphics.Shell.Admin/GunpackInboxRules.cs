using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Shell.Admin;

public static class GunpackInboxRules
{
	public const string KeyPrefix = "gunpack-inbox/";

	public const int MaxNameLength = 80;

	public static string CleanText(string? s, int max)
	{
		if (string.IsNullOrWhiteSpace(s))
		{
			return string.Empty;
		}
		StringBuilder stringBuilder = new StringBuilder(s.Length);
		bool flag = false;
		foreach (char c in s)
		{
			if (char.IsControl(c) || char.IsWhiteSpace(c))
			{
				flag = stringBuilder.Length > 0;
				continue;
			}
			if (flag)
			{
				stringBuilder.Append(' ');
				flag = false;
			}
			stringBuilder.Append(c);
		}
		string text = stringBuilder.ToString();
		if (text.Length > max)
		{
			return text.Substring(0, max).TrimEnd();
		}
		return text;
	}

	public static string SuggestName(GunpackInboxItem it)
	{
		string text = CleanText(it.RequestName, 80);
		if (text.Length > 0)
		{
			return text;
		}
		text = CleanText(it.SuggestedName, 80);
		if (text.Length > 0)
		{
			return text;
		}
		text = CleanText(it.FolderName, 80);
		if (text.Length > 0 && !string.Equals(text, "dlcpacks", StringComparison.OrdinalIgnoreCase))
		{
			return text;
		}
		string text2 = CleanText(it.DiscordUserName, 40);
		if (text2.Length <= 0)
		{
			return "Ганпак из Discord";
		}
		return "Ганпак от " + text2;
	}

	public static string SuggestAuthor(GunpackInboxItem it)
	{
		return CleanText(it.DiscordUserName, 80);
	}

	public static bool IsInboxKey(string? key)
	{
		if (string.IsNullOrEmpty(key) || !key.StartsWith("gunpack-inbox/", StringComparison.Ordinal))
		{
			return false;
		}
		if (key.Length > 400 || key.Contains('\\') || key.Contains("//"))
		{
			return false;
		}
		string[] array = key.Split('/');
		foreach (string text in array)
		{
			if (text.Length == 0 || text == "." || text == "..")
			{
				return false;
			}
			string text2 = text;
			for (int j = 0; j < text2.Length; j++)
			{
				if (char.IsControl(text2[j]))
				{
					return false;
				}
			}
		}
		return true;
	}

	public static GunpackInboxCover? FindCover(GunpackInboxItem it, string? key)
	{
		if (string.IsNullOrEmpty(key))
		{
			return null;
		}
		GunpackInboxCover gunpackInboxCover = it.CoverCandidates.FirstOrDefault((GunpackInboxCover x) => string.Equals(x.Key, key, StringComparison.Ordinal));
		if (gunpackInboxCover == null || !IsInboxKey(gunpackInboxCover.Key))
		{
			return null;
		}
		return gunpackInboxCover;
	}

	public static string? PublicUrl(string? publicBase, string? configBucket, string? rowBucket, string key)
	{
		if (string.IsNullOrWhiteSpace(publicBase) || !IsInboxKey(key))
		{
			return null;
		}
		if (!string.IsNullOrWhiteSpace(rowBucket) && !string.Equals(rowBucket.Trim(), (configBucket ?? "").Trim(), StringComparison.Ordinal))
		{
			return null;
		}
		string text = string.Join('/', key.Split('/').Select(Uri.EscapeDataString));
		return publicBase.Trim().TrimEnd('/') + "/" + text;
	}

	public static string? DiscordMessageUrl(GunpackInboxItem it)
	{
		if (!Snowflake(it.DiscordGuildId) || !Snowflake(it.DiscordChannelId) || !Snowflake(it.DiscordMessageId))
		{
			return null;
		}
		return $"https://discord.com/channels/{it.DiscordGuildId}/{it.DiscordChannelId}/{it.DiscordMessageId}";
		static bool Snowflake(string? s)
		{
			if (!string.IsNullOrEmpty(s) && s.Length <= 25)
			{
				return s.All(char.IsAsciiDigit);
			}
			return false;
		}
	}

	public static string LocalDir(string root, Guid id)
	{
		return Path.Combine(root, id.ToString("N"));
	}

	public static string NotesFor(GunpackInboxItem it)
	{
		string text = CleanText(it.DiscordUserName, 60);
		StringBuilder stringBuilder = new StringBuilder("Из Discord");
		if (text.Length > 0)
		{
			stringBuilder.Append(": ").Append(text);
		}
		if (!string.IsNullOrEmpty(it.DiscordUserId))
		{
			stringBuilder.Append(" (").Append(it.DiscordUserId).Append(')');
		}
		string text2 = CleanText(it.SourceUrl, 300);
		if (text2.Length > 0)
		{
			stringBuilder.Append(", ").Append(text2);
		}
		string text3 = CleanText(it.SourcePath, 300);
		if (text3.Length > 0)
		{
			stringBuilder.Append(", ").Append(text3);
		}
		return stringBuilder.ToString();
	}

	public static string? VerifyDownloaded(string path, GunpackInboxItem it)
	{
		FileInfo fileInfo = new FileInfo(path);
		if (!fileInfo.Exists)
		{
			return "файл не скачался";
		}
		if (it.SizeBytes > 0 && fileInfo.Length != it.SizeBytes)
		{
			return $"размер {fileInfo.Length} вместо {it.SizeBytes}";
		}
		using (FileStream fileStream = File.OpenRead(path))
		{
			Span<byte> buffer = stackalloc byte[4];
			if (fileStream.Read(buffer) != 4 || buffer[0] != 55 || buffer[1] != 70 || buffer[2] != 80 || buffer[3] != 82)
			{
				return "это не RPF7";
			}
			fileStream.Position = 0L;
			if (!string.Equals(Convert.ToHexString(SHA256.HashData(fileStream)).ToLowerInvariant(), it.Sha256, StringComparison.OrdinalIgnoreCase))
			{
				return "sha256 не совпал с присланным";
			}
		}
		return null;
	}
}
