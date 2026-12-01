using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Arena;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Archives;

namespace MiamiGraphics.Core.Services.Mapping;

public static class MappingModelLevels
{
	private const ulong SystemBase = 1342177280uL;

	private const int LodDistHighOffset = 112;

	private static readonly HashSet<string> PlaceProps = new HashSet<string>(MappingLocations.All.Where((MappingLocation l) => l.View == "studio").SelectMany((MappingLocation l) => l.Core), StringComparer.OrdinalIgnoreCase);

	public static byte[] HighToFar(byte[] open, MappingLocation? loc, out List<string> changed)
	{
		changed = new List<string>();
		string text = Path.Combine(Path.GetTempPath(), "mg_mapping_levels_" + Guid.NewGuid().ToString("N") + ".rpf");
		try
		{
			File.WriteAllBytes(text, open);
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(text))
			{
				changed = HighToFarIn(rageArchiveWrapper.Root, (string name) => IsPlaceProp(loc, name));
				if (changed.Count == 0)
				{
					return open;
				}
				rageArchiveWrapper.archive_.Encryption = RageArchiveEncryption7.None;
				rageArchiveWrapper.Flush();
			}
			return File.ReadAllBytes(text);
		}
		finally
		{
			try
			{
				if (File.Exists(text))
				{
					File.Delete(text);
				}
			}
			catch
			{
			}
		}
	}

	internal static List<string> HighToFarIn(IArchiveDirectory root, Func<string, bool?> highOnly, bool lodAtlases = false)
	{
		List<(IArchiveDirectory dir, IArchiveFile file, byte[] bytes)> todo = new List<(IArchiveDirectory, IArchiveFile, byte[])>();
		Walk(root);
		List<string> list = new List<string>();
		foreach (var item4 in todo)
		{
			IArchiveDirectory item = item4.dir;
			IArchiveFile item2 = item4.file;
			byte[] item3 = item4.bytes;
			string name = item2.Name;
			item.DeleteFile(item2);
			IArchiveResourceFile archiveResourceFile = item.CreateResourceFile();
			archiveResourceFile.Name = name;
			archiveResourceFile.Import(new MemoryStream(item3));
			list.Add(name);
		}
		return list;
		void Walk(IArchiveDirectory dir)
		{
			IArchiveFile[] files = dir.GetFiles();
			foreach (IArchiveFile archiveFile in files)
			{
				string text = Path.GetExtension(archiveFile.Name ?? "").ToLowerInvariant();
				bool flag = ((text == ".yft" || text == ".ydr") ? true : false);
				if (flag && archiveFile is IArchiveResourceFile)
				{
					bool? flag2 = highOnly(archiveFile.Name);
					if (flag2.HasValue)
					{
						bool valueOrDefault = flag2 == true;
						byte[] array = null;
						try
						{
							array = Patch(archiveFile.Name, PatchCustomizationSupport.GetRealFileBytes(archiveFile), valueOrDefault, lodAtlases);
						}
						catch
						{
						}
						if (array != null)
						{
							todo.Add((dir, archiveFile, array));
						}
					}
				}
			}
			IArchiveDirectory[] directories = dir.GetDirectories();
			for (int i = 0; i < directories.Length; i++)
			{
				Walk(directories[i]);
			}
		}
	}

	internal static bool IsPlaceProp(MappingLocation? loc, string name)
	{
		if (loc != null && loc.View == "studio")
		{
			return loc.Core.Contains(Path.GetFileNameWithoutExtension(name), StringComparer.OrdinalIgnoreCase);
		}
		return false;
	}

	public static bool IsReduxPlaceProp(string name)
	{
		string text = Path.GetExtension(name).ToLowerInvariant();
		if ((text == ".yft" || text == ".ydr") ? true : false)
		{
			return PlaceProps.Contains(Path.GetFileNameWithoutExtension(name));
		}
		return false;
	}

	public static byte[]? ReduxPlaceProp(string name, byte[] rsc)
	{
		if (!IsReduxPlaceProp(name))
		{
			return null;
		}
		try
		{
			return Patch(name, rsc, highOnly: true, lodAtlases: true);
		}
		catch
		{
			return null;
		}
	}

	public static List<string> ReduxPlacePropsIn(IArchiveDirectory root)
	{
		return HighToFarIn(root, (string name) => (!IsReduxPlaceProp(name)) ? ((bool?)null) : new bool?(true), lodAtlases: true);
	}

	internal static byte[]? Patch(string name, byte[] rsc, bool highOnly = false, bool lodAtlases = false)
	{
		if (rsc.Length < 16 || BitConverter.ToUInt32(rsc, 0) != 927159122)
		{
			return null;
		}
		DrawableBase drawableBase;
		ulong num;
		if (name.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
		{
			YftFile yftFile = new YftFile();
			yftFile.Load(rsc);
			drawableBase = yftFile.Fragment?.Drawable;
			num = yftFile.Fragment?.DrawablePointer ?? 0;
		}
		else
		{
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(rsc);
			drawableBase = ydrFile.Drawable;
			num = 1342177280uL;
		}
		if (drawableBase != null)
		{
			float? num2 = StaleFar(drawableBase, highOnly, lodAtlases);
			if (num2.HasValue)
			{
				float valueOrDefault = num2.GetValueOrDefault();
				if (num >= 1342177280)
				{
					byte[] array = rsc.AsSpan(0, 16).ToArray();
					byte[] data = rsc.AsSpan(16).ToArray();
					RpfResourceFileEntry rpfResourceFileEntry = RpfFile.CreateResourceFileEntry(ref rsc, 0u);
					byte[] array2 = ResourceBuilder.Decompress(data);
					long num3 = (long)(num - 1342177280 + 112);
					if (num3 + 4 > rpfResourceFileEntry.SystemSize || num3 + 4 > array2.Length || BitConverter.ToSingle(array2, (int)num3) != drawableBase.LodDistHigh)
					{
						return null;
					}
					BitConverter.TryWriteBytes(array2.AsSpan((int)num3, 4), valueOrDefault);
					byte[] array3 = ResourceBuilder.Compress(array2);
					byte[] array4 = new byte[16 + array3.Length];
					array.CopyTo(array4, 0);
					array3.CopyTo(array4, 16);
					return array4;
				}
			}
		}
		return null;
	}

	internal static float? StaleFar(DrawableBase d, bool highOnly = false, bool lodAtlases = false)
	{
		DrawableModel[] array = ArenaBuilder.LevelModels(d, 0);
		if (array == null || array.Length <= 0)
		{
			return null;
		}
		float[] array2 = new float[4] { d.LodDistHigh, d.LodDistMed, d.LodDistLow, d.LodDistVlow };
		int num = 0;
		for (int i = 1; i < array2.Length; i++)
		{
			array = ArenaBuilder.LevelModels(d, i);
			if (array != null && array.Length > 0)
			{
				num = i;
			}
		}
		if (num == 0)
		{
			float num2 = array2.Skip(1).Max();
			if (!highOnly || !(num2 > d.LodDistHigh))
			{
				return null;
			}
			return num2;
		}
		if (!(array2[num] > d.LodDistHigh))
		{
			return null;
		}
		HashSet<string> top = Diffuse(d, 0);
		for (int j = 1; j <= num; j++)
		{
			if (Diffuse(d, j).Any((string t) => !top.Contains(t) && (!lodAtlases || !t.Contains("_lod", StringComparison.OrdinalIgnoreCase))))
			{
				return array2[num];
			}
		}
		return null;
	}

	private static HashSet<string> Diffuse(DrawableBase d, int level)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		ShaderFX[] array = d.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
		DrawableModel[] array2 = ArenaBuilder.LevelModels(d, level) ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array2.Length; i++)
		{
			DrawableGeometry[] array3 = array2[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry drawableGeometry in array3)
			{
				if (drawableGeometry.ShaderID < array.Length)
				{
					string text = ArenaSceneExporter.ShaderParams(array[drawableGeometry.ShaderID]).Tex("DiffuseSampler");
					if (text != null)
					{
						hashSet.Add(text);
					}
				}
			}
		}
		return hashSet;
	}
}
