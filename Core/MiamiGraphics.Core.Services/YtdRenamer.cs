using System;
using System.Diagnostics;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class YtdRenamer
{
	public static YtdRenameResult RenameInnerTexture(byte[] ytdBytes, string oldName, string newName)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		YtdRenameResult ytdRenameResult = RenameInnerTextureMg(ytdBytes, oldName, newName);
		TexCoreShadow.Rename(ytdBytes, oldName, newName, ytdRenameResult, stopwatch.ElapsedMilliseconds);
		return ytdRenameResult;
	}

	private static YtdRenameResult RenameInnerTextureMg(byte[] ytdBytes, string oldName, string newName)
	{
		if (ytdBytes == null || ytdBytes.Length == 0)
		{
			return YtdRenameResult.Fail("empty input bytes");
		}
		if (string.IsNullOrEmpty(oldName) || string.IsNullOrEmpty(newName))
		{
			return YtdRenameResult.Fail("oldName / newName required");
		}
		if (string.Equals(oldName, newName, StringComparison.Ordinal))
		{
			return YtdRenameResult.Skip(ytdBytes, "old==new - nothing to rename");
		}
		YtdFile ytdFile;
		try
		{
			ytdFile = new YtdFile();
			ytdFile.Load(ytdBytes);
		}
		catch (Exception ex)
		{
			return YtdRenameResult.Fail("YTD parse failed: " + ex.GetType().Name + ": " + ex.Message);
		}
		Texture[] array = ytdFile.TextureDict?.Textures?.data_items;
		if (array == null || array.Length == 0)
		{
			return YtdRenameResult.Fail("YTD has no textures");
		}
		Texture texture = null;
		Texture[] array2 = array;
		foreach (Texture texture2 in array2)
		{
			if (texture2 != null && string.Equals(texture2.Name, oldName, StringComparison.OrdinalIgnoreCase))
			{
				texture = texture2;
				break;
			}
		}
		if (texture == null)
		{
			string text = string.Join(", ", from t in array
				where t != null
				select t.Name);
			return YtdRenameResult.Fail("texture '" + oldName + "' not found inside YTD. Available: " + text);
		}
		texture.Name = newName;
		texture.NameHash = JenkHash.GenHash(newName.ToLowerInvariant());
		try
		{
			ytdFile.TextureDict.BuildFromTextureList(array.ToList());
		}
		catch (Exception ex2)
		{
			return YtdRenameResult.Fail("BuildFromTextureList failed: " + ex2.GetType().Name + ": " + ex2.Message);
		}
		byte[] array3;
		try
		{
			array3 = ytdFile.Save();
		}
		catch (Exception ex3)
		{
			return YtdRenameResult.Fail("YtdFile.Save failed: " + ex3.GetType().Name + ": " + ex3.Message);
		}
		if (array3 == null || array3.Length == 0)
		{
			return YtdRenameResult.Fail("YtdFile.Save produced empty bytes");
		}
		return YtdRenameResult.Ok(array3);
	}
}
