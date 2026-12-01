using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services;
using SharpDX;

namespace MiamiGraphics.Core.Injector;

public static class GunpackAttachmentsLook
{
	public sealed record Result(string Look, IReadOnlyList<string> Visible, IReadOnlyList<string> Invisible);

	public const string Own = "own";

	public const string Hides = "hides";

	public const string None = "none";

	public const int MinVisibleTriangles = 4;

	public const float MinVisibleDiagonal = 0.01f;

	public static bool IsKnown(string? look)
	{
		switch (look)
		{
		case "own":
		case "hides":
		case "none":
			return true;
		default:
			return false;
		}
	}

	public static bool PackHides(string? look)
	{
		return look == "hides";
	}

	public static Result Classify(IEnumerable<(string Name, long Size)> files, Func<string, byte[]?> read)
	{
		List<(string, long)> list = (from g in files.Where(((string Name, long Size) f) => OverlayStubPolicy.IsAttachment(f.Name) && f.Size > 4096).GroupBy(((string Name, long Size) f) => f.Name, StringComparer.OrdinalIgnoreCase)
			select g.First()).ToList();
		if (list.Count == 0)
		{
			return new Result("none", Array.Empty<string>(), Array.Empty<string>());
		}
		SortedSet<string> sortedSet = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		SortedSet<string> sortedSet2 = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (var item2 in list)
		{
			if (item2.Item1.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				string item = ModelName(item2.Item1);
				bool? flag;
				try
				{
					byte[] array = read(item2.Item1);
					flag = ((array != null) ? IsVisibleModel(array) : ((bool?)null));
				}
				catch
				{
					flag = null;
				}
				if (flag == false)
				{
					sortedSet2.Add(item);
				}
				else
				{
					sortedSet.Add(item);
				}
			}
		}
		sortedSet2.ExceptWith(sortedSet);
		return new Result((sortedSet.Count > 0) ? "own" : "hides", sortedSet.ToList(), sortedSet2.ToList());
	}

	public static string ModelName(string fileName)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(fileName ?? "");
		if (!fileNameWithoutExtension.EndsWith("_hi", StringComparison.OrdinalIgnoreCase))
		{
			return fileNameWithoutExtension;
		}
		string text = fileNameWithoutExtension;
		return text.Substring(0, text.Length - 3);
	}

	public static bool? IsVisibleModel(byte[] ydrBytes)
	{
		if (ydrBytes == null || ydrBytes.Length < 16 || !RpfEntrySanity.IsRsc7(ydrBytes))
		{
			return null;
		}
		try
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(ydrBytes);
			Drawable drawable = ydrFile.Drawable;
			if (drawable == null)
			{
				return null;
			}
			long num = 0L;
			DrawableModel[] array = drawable.DrawableModels?.High ?? Array.Empty<DrawableModel>();
			for (int i = 0; i < array.Length; i++)
			{
				DrawableGeometry[] array2 = array[i]?.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array2)
				{
					if (drawableGeometry != null && drawableGeometry.VerticesCount >= 3)
					{
						num += drawableGeometry.IndicesCount / 3;
					}
				}
			}
			if (num < 4)
			{
				return false;
			}
			Vector3 vector = drawable.BoundingBoxMax - drawable.BoundingBoxMin;
			float num2 = MathF.Sqrt(vector.X * vector.X + vector.Y * vector.Y + vector.Z * vector.Z);
			return num2 == 0f || float.IsNaN(num2) || num2 >= 0.01f;
		}
		catch
		{
			return null;
		}
	}
}
