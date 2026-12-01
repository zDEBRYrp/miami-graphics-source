using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace MiamiGraphics.Core.Services;

public sealed class OptimizationBaselineStore
{
	private readonly string _dir;

	public OptimizationBaselineStore(string dir)
	{
		_dir = dir;
	}

	public static string Owner(string reduxId, Guid? versionId)
	{
		return reduxId + "|" + (versionId?.ToString() ?? "legacy");
	}

	public void Save(string owner, string archive, string target, byte[] bytes)
	{
		string text = OwnerDir(owner);
		Directory.CreateDirectory(text);
		string[] directories = Directory.GetDirectories(_dir);
		foreach (string path in directories)
		{
			if (!string.Equals(Path.GetFileName(path), Path.GetFileName(text), StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					Directory.Delete(path, recursive: true);
				}
				catch
				{
				}
			}
		}
		string text2 = FilePath(text, archive, target);
		string text3 = text2 + "." + Guid.NewGuid().ToString("N") + ".part";
		try
		{
			File.WriteAllBytes(text3, bytes);
			File.Move(text3, text2, overwrite: true);
		}
		finally
		{
			try
			{
				if (File.Exists(text3))
				{
					File.Delete(text3);
				}
			}
			catch
			{
			}
		}
	}

	public byte[]? Load(string owner, string archive, string target)
	{
		try
		{
			string path = FilePath(OwnerDir(owner), archive, target);
			return File.Exists(path) ? File.ReadAllBytes(path) : null;
		}
		catch
		{
			return null;
		}
	}

	private string OwnerDir(string owner)
	{
		return Path.Combine(_dir, "redux_" + new string(owner.Select((char c) =>
		{
			bool flag = char.IsLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '_') ? true : false);
				flag = flag2;
			}
			return (!flag) ? '_' : c;
		}).ToArray()));
	}

	private static string FilePath(string ownerDir, string archive, string target)
	{
		string text = target.Replace('\\', '/').TrimStart('/');
		string s = (archive.Replace('/', '\\') + "|" + text).ToLowerInvariant();
		string text2 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s))).Substring(0, 16).ToLowerInvariant();
		return Path.Combine(ownerDir, text2 + "_" + Path.GetFileName(text));
	}
}
