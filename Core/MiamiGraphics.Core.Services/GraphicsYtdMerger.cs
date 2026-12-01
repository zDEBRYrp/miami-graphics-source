using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.CoreRedux;

namespace MiamiGraphics.Core.Services;

public static class GraphicsYtdMerger
{
	public sealed class MergeResult
	{
		public byte[] Bytes { get; init; }

		public List<string> Applied { get; init; } = new List<string>();

		public List<string> Missing { get; init; } = new List<string>();

		public string Error { get; init; }

		public bool Success
		{
			get
			{
				if (Bytes != null)
				{
					return Error == null;
				}
				return false;
			}
		}
	}

	public static MergeResult Overlay(byte[] baseYtd, byte[] overlayYtd, IReadOnlyList<string> textureNames)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		MergeResult mergeResult = OverlayMg(baseYtd, overlayYtd, textureNames);
		if (textureNames != null)
		{
			TexCoreShadow.Overlay(baseYtd, overlayYtd, textureNames, mergeResult, stopwatch.ElapsedMilliseconds);
		}
		return mergeResult;
	}

	private static MergeResult OverlayMg(byte[] baseYtd, byte[] overlayYtd, IReadOnlyList<string> textureNames)
	{
		if (baseYtd == null || baseYtd.Length == 0)
		{
			return new MergeResult
			{
				Error = "base ytd empty"
			};
		}
		if (overlayYtd == null || overlayYtd.Length == 0)
		{
			return new MergeResult
			{
				Error = "overlay ytd empty"
			};
		}
		YtdFile ytdFile;
		try
		{
			ytdFile = new YtdFile();
			ytdFile.Load(baseYtd);
		}
		catch (Exception ex)
		{
			return new MergeResult
			{
				Error = "base parse: " + ex.Message
			};
		}
		YtdFile ytdFile2;
		try
		{
			ytdFile2 = new YtdFile();
			ytdFile2.Load(overlayYtd);
		}
		catch (Exception ex2)
		{
			return new MergeResult
			{
				Error = "overlay parse: " + ex2.Message
			};
		}
		List<Texture> list = ytdFile.TextureDict?.Textures?.data_items?.Where((Texture t) => t != null).ToList();
		if (list == null || list.Count == 0)
		{
			return new MergeResult
			{
				Error = "base has no textures"
			};
		}
		Texture[] source = ytdFile2.TextureDict?.Textures?.data_items?.Where((Texture t) => t != null).ToArray() ?? Array.Empty<Texture>();
		List<string> list2 = new List<string>();
		List<string> list3 = new List<string>();
		foreach (string name in textureNames)
		{
			Texture texture = source.FirstOrDefault((Texture t) => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
			if (texture == null)
			{
				list3.Add(name);
				continue;
			}
			int num = list.FindIndex((Texture t) => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
			if (num >= 0)
			{
				list[num] = texture;
			}
			else
			{
				list.Add(texture);
			}
			list2.Add(name);
		}
		if (list2.Count == 0)
		{
			return new MergeResult
			{
				Error = "no overlay textures matched (" + string.Join(",", list3) + ")",
				Missing = list3
			};
		}
		try
		{
			ytdFile.TextureDict.BuildFromTextureList(list);
		}
		catch (Exception ex3)
		{
			return new MergeResult
			{
				Error = "rebuild: " + ex3.Message,
				Applied = list2,
				Missing = list3
			};
		}
		byte[] array;
		try
		{
			array = ytdFile.Save();
		}
		catch (Exception ex4)
		{
			return new MergeResult
			{
				Error = "save: " + ex4.Message,
				Applied = list2,
				Missing = list3
			};
		}
		if (array == null || array.Length == 0)
		{
			return new MergeResult
			{
				Error = "save produced empty bytes",
				Applied = list2,
				Missing = list3
			};
		}
		return new MergeResult
		{
			Bytes = array,
			Applied = list2,
			Missing = list3
		};
	}
}
