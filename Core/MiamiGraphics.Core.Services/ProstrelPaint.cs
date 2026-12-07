using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using MiamiGraphics.Core.I18n;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using SharpDX;

namespace MiamiGraphics.Core.Services;

public static class ProstrelPaint
{
	public sealed record BuildReport(int Shells, int Patched, bool AsMod, int MarkersRemoved = 0);

	public const string ShellPrefix = "progmat_";

	public const string SheetName = "red";

	public const string ModColour = "#0000ff";

	public const int ModAlpha = 100;

	public const float ModGlow = 1f;

	public const double MaxGlow = 10.0;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public const string MarkerPrefix = "panika";

	public static string? Serialize(ProstrelLook? look)
	{
		ProstrelLook prostrelLook = Normalize(look);
		if (prostrelLook != null)
		{
			return JsonSerializer.Serialize(prostrelLook, Json);
		}
		return null;
	}

	public static ProstrelLook? Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			return Normalize(JsonSerializer.Deserialize<ProstrelLook>(json, Json));
		}
		catch
		{
			return null;
		}
	}

	public static ProstrelLook? Normalize(ProstrelLook? look)
	{
		if (look == null)
		{
			return null;
		}
		string text = (look.Colour ?? "").Trim().TrimStart('#').ToLowerInvariant();
		string text2 = ((text.Length == 6 && text.All(Uri.IsHexDigit)) ? ("#" + text) : null);
		double? opacity = look.Opacity;
		double? num;
		if (opacity.HasValue)
		{
			double valueOrDefault = opacity.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				num = Math.Round(Math.Clamp(valueOrDefault, 0.0, 100.0), 1);
				goto IL_00b1;
			}
		}
		num = null;
		goto IL_00b1;
		IL_00b1:
		double? opacity2 = num;
		opacity = look.Glow;
		double? num2;
		if (opacity.HasValue)
		{
			double valueOrDefault2 = opacity.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault2))
			{
				num2 = Math.Round(Math.Clamp(valueOrDefault2, 0.0, 10.0), 1);
				goto IL_0105;
			}
		}
		num2 = null;
		goto IL_0105;
		IL_0105:
		double? glow = num2;
		if (text2 == "#0000ff")
		{
			text2 = null;
		}
		if (opacity2.HasValue)
		{
			double valueOrDefault3 = opacity2.GetValueOrDefault();
			if (CaptZonesPaint.AlphaOf(valueOrDefault3) == 100)
			{
				opacity2 = null;
			}
		}
		if (glow.HasValue)
		{
			double valueOrDefault4 = glow.GetValueOrDefault();
			if (Math.Abs(valueOrDefault4 - 1.0) < 0.001)
			{
				glow = null;
			}
		}
		if (text2 != null || opacity2.HasValue || glow.HasValue)
		{
			return new ProstrelLook
			{
				Colour = text2,
				Opacity = opacity2,
				Glow = glow
			};
		}
		return null;
	}

	public static (string Colour, int Alpha, float Glow) Resolve(ProstrelLook? look)
	{
		ProstrelLook prostrelLook = Normalize(look);
		string? item = prostrelLook?.Colour ?? "#0000ff";
		double? num = prostrelLook?.Opacity;
		int item2;
		if (num.HasValue)
		{
			double valueOrDefault = num.GetValueOrDefault();
			item2 = CaptZonesPaint.AlphaOf(valueOrDefault);
		}
		else
		{
			item2 = 100;
		}
		num = prostrelLook?.Glow;
		float item3;
		if (num.HasValue)
		{
			double valueOrDefault2 = num.GetValueOrDefault();
			item3 = (float)valueOrDefault2;
		}
		else
		{
			item3 = 1f;
		}
		return (Colour: item, Alpha: item2, Glow: item3);
	}

	public static (byte[] Pack, BuildReport Report) Build(byte[] packNg, ProstrelLook? look, Func<string, bool>? seal = null, bool withMarkers = false)
	{
		ArgumentNullException.ThrowIfNull(packNg, "packNg");
		ProstrelLook prostrelLook = Normalize(look);
		List<(string, byte[])> list = ReadPack(packNg);
		int num = Enumerable.Count(list, ((string Name, byte[] Bytes) f) => IsShell(f.Name));
		if (num == 0)
		{
			throw new InvalidDataException(Loc.T("errors.prostrel.noShells"));
		}
		if ((prostrelLook == null) & withMarkers)
		{
			return (Pack: packNg, Report: new BuildReport(num, 0, AsMod: true));
		}
		int markersRemoved = 0;
		if (!withMarkers)
		{
			(list, markersRemoved) = StripMarkers(list);
		}
		if (prostrelLook == null)
		{
			return (Pack: Pack(list, seal), Report: new BuildReport(num, 0, AsMod: false, markersRemoved));
		}
		(string Colour, int Alpha, float Glow) tuple2 = Resolve(prostrelLook);
		string item = tuple2.Colour;
		int item2 = tuple2.Alpha;
		float item3 = tuple2.Glow;
		int num2 = 0;
		List<(string, byte[])> list2 = new List<(string, byte[])>(list.Count);
		foreach (var (text, array) in list)
		{
			if (!IsShell(text))
			{
				list2.Add((text, array));
				continue;
			}
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(array);
			ShaderGroup shaderGroup = ydrFile.Drawable?.ShaderGroup ?? throw new InvalidDataException(Loc.T("errors.prostrel.noShaders", ("file", text)));
			PaintSheet(shaderGroup.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, "red", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException(Loc.T("errors.prostrel.noSheet", ("file", text), ("sheet", "red"))), item, item2);
			ShaderFX[] array2 = shaderGroup.Shaders?.data_items ?? Array.Empty<ShaderFX>();
			foreach (ShaderFX shaderFX in array2)
			{
				if (UsesSheet(shaderFX))
				{
					int num4 = EmissiveIndex(shaderFX);
					if (num4 >= 0)
					{
						Vector4 vector = (Vector4)shaderFX.ParametersList.Parameters[num4].Data;
						shaderFX.ParametersList.Parameters[num4].Data = new Vector4(item3, vector.Y, vector.Z, vector.W);
					}
				}
			}
			list2.Add((text, ydrFile.Save()));
			num2++;
		}
		return (Pack: Pack(list2, seal), Report: new BuildReport(num, num2, AsMod: false, markersRemoved));
	}

	private static bool IsMarker(string name)
	{
		if (name.StartsWith("panika", StringComparison.OrdinalIgnoreCase))
		{
			return name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static (List<(string Name, byte[] Bytes)> Files, int Removed) StripMarkers(List<(string Name, byte[] Bytes)> files)
	{
		HashSet<uint> markerHashes = (from f in files
			where IsMarker(f.Name)
			select JenkHash.GenHash(Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant())).ToHashSet();
		if (markerHashes.Count == 0)
		{
			return (Files: files, Removed: 0);
		}
		int num = 0;
		List<(string, byte[])> list = new List<(string, byte[])>(files.Count);
		foreach (var (text, array) in files)
		{
			if (IsMarker(text))
			{
				continue;
			}
			if (text.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase))
			{
				YmapFile ymapFile = new YmapFile();
				ymapFile.Load(array);
				YmapEntityDef[] array2 = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
				if (array2.Any((YmapEntityDef e) => e._CEntityDef.parentIndex >= 0))
				{
					throw new InvalidDataException(Loc.T("errors.prostrel.parentLayout", ("file", text)));
				}
				YmapEntityDef[] array3 = array2.Where((YmapEntityDef e) => !markerHashes.Contains(e._CEntityDef.archetypeName.Hash)).ToArray();
				num += array2.Length - array3.Length;
				if (array3.Length == array2.Length)
				{
					list.Add((text, array));
					continue;
				}
				for (int num2 = 0; num2 < array3.Length; num2++)
				{
					array3[num2].Index = num2;
				}
				ymapFile.AllEntities = array3;
				ymapFile.RootEntities = array3;
				list.Add((text, ymapFile.Save()));
			}
			else if (text.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase))
			{
				YtypFile ytypFile = new YtypFile();
				ytypFile.Load(array);
				List<Archetype> list2 = (ytypFile.AllArchetypes ?? Array.Empty<Archetype>()).Where((Archetype a) => markerHashes.Contains(a.Hash.Hash)).ToList();
				if (list2.Count == 0)
				{
					list.Add((text, array));
					continue;
				}
				foreach (Archetype item in list2)
				{
					ytypFile.RemoveArchetype(item);
				}
				list.Add((text, ytypFile.Save()));
			}
			else
			{
				list.Add((text, array));
			}
		}
		return (Files: list, Removed: num);
	}

	private static bool IsShell(string name)
	{
		if (name.StartsWith("progmat_", StringComparison.OrdinalIgnoreCase))
		{
			return name.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase);
		}
		return false;
	}

	private static bool UsesSheet(ShaderFX sh)
	{
		ShaderParametersBlock parametersList = sh.ParametersList;
		if (parametersList?.Parameters == null)
		{
			return false;
		}
		return parametersList.Parameters.Any((ShaderParameter p) => p?.Data is TextureBase textureBase && string.Equals(textureBase.Name, "red", StringComparison.OrdinalIgnoreCase));
	}

	private static int EmissiveIndex(ShaderFX sh)
	{
		ShaderParametersBlock parametersList = sh.ParametersList;
		if (parametersList?.Parameters == null || parametersList.Hashes == null)
		{
			return -1;
		}
		for (int i = 0; i < parametersList.Parameters.Length; i++)
		{
			if (parametersList.Hashes[i].ToString().Equals("emissivemultiplier", StringComparison.OrdinalIgnoreCase) && parametersList.Parameters[i]?.Data is Vector4)
			{
				return i;
			}
		}
		return -1;
	}

	private static void PaintSheet(Texture tex, string colour, int alpha)
	{
		string text = colour.TrimStart('#');
		byte b = byte.Parse(text.Substring(0, 2), NumberStyles.HexNumber);
		byte b2 = byte.Parse(text.Substring(2, 2), NumberStyles.HexNumber);
		byte b3 = byte.Parse(text.Substring(4, 2), NumberStyles.HexNumber);
		byte b4 = (byte)Math.Clamp(alpha, 0, 255);
		byte[] array = tex.Data?.FullData;
		if (tex.Format == TextureFormat.D3DFMT_DXT5 && array != null && array.Length > 0 && array.Length % 16 == 0)
		{
			ushort num = (ushort)((b >> 3 << 11) | (b2 >> 2 << 5) | (b3 >> 3));
			byte[] array2 = new byte[16];
			array2[0] = b4;
			array2[1] = b4;
			array2[8] = (byte)(num & 0xFF);
			array2[9] = (byte)(num >> 8);
			array2[10] = array2[8];
			array2[11] = array2[9];
			byte[] array3 = new byte[array.Length];
			for (int i = 0; i < array3.Length; i += 16)
			{
				Buffer.BlockCopy(array2, 0, array3, i, 16);
			}
			tex.Data = new TextureData
			{
				FullData = array3
			};
			return;
		}
		byte[] array4 = new byte[64];
		for (int j = 0; j < array4.Length; j += 4)
		{
			array4[j] = b3;
			array4[j + 1] = b2;
			array4[j + 2] = b;
			array4[j + 3] = b4;
		}
		tex.Width = 4;
		tex.Height = 4;
		tex.Depth = 1;
		tex.Levels = 1;
		tex.Stride = 16;
		tex.Format = TextureFormat.D3DFMT_A8R8G8B8;
		tex.Data = new TextureData
		{
			FullData = array4
		};
	}

	public static (string Colour, int Alpha, float Glow)? ReadLook(byte[] packNg)
	{
		(string, byte[]) tuple = ReadPack(packNg).FirstOrDefault(((string Name, byte[] Bytes) f) => IsShell(f.Name));
		if (tuple.Item2 == null)
		{
			return null;
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(tuple.Item2);
		ShaderGroup shaderGroup = ydrFile.Drawable.ShaderGroup;
		byte[] pixels = DDSIO.GetPixels(shaderGroup.TextureDictionary.Textures.data_items.First((Texture x) => string.Equals(x.Name, "red", StringComparison.OrdinalIgnoreCase)), 0);
		ShaderFX shaderFX = shaderGroup.Shaders.data_items.First(UsesSheet);
		int num = EmissiveIndex(shaderFX);
		float item = ((num >= 0) ? ((Vector4)shaderFX.ParametersList.Parameters[num].Data).X : 1f);
		return ($"#{pixels[2]:x2}{pixels[1]:x2}{pixels[0]:x2}", pixels[3], item);
	}

	public static List<(string Name, byte[] Bytes)> ReadPack(byte[] packNg)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_prostrel_read_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "prostrel_cpt.rpf");
			File.WriteAllBytes(text2, packNg);
			List<string> list;
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text2))
			{
				if (rageArchiveWrapper.Root.GetDirectories().Any())
				{
					throw new InvalidDataException(Loc.T("errors.prostrel.folders"));
				}
				list = (from f in rageArchiveWrapper.Root.GetFiles()
					select f.Name).ToList();
			}
			Dictionary<string, byte[]> bytes = PatchCustomizationSupport.ExtractManyFromArchive(text2, list);
			List<string> list2 = list.Where((string x) => !bytes.ContainsKey(x)).ToList();
			if (list2.Count > 0)
			{
				throw new InvalidDataException(Loc.T("errors.prostrel.unreadable", ("files", string.Join(", ", list2))));
			}
			return list.Select((string x) => (x: x, bytes[x])).ToList();
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static byte[] Pack(List<(string Name, byte[] Bytes)> files, Func<string, bool>? seal)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_prostrel_build_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "prostrel_cpt.rpf");
			SyntheticArmorRpfBuilder.BuildRoot(text2, files.Select(((string Name, byte[] Bytes) tuple2) => new SyntheticArmorRpfBuilder.FileEntry
			{
				FileName = tuple2.Name,
				FileBytes = tuple2.Bytes,
				IsResource = (tuple2.Bytes.Length >= 4 && tuple2.Bytes[0] == 82 && tuple2.Bytes[1] == 83 && tuple2.Bytes[2] == 67 && tuple2.Bytes[3] == 55)
			}).ToList());
			if (!(seal ?? new Func<string, bool>(PatchCustomizationSupport.NormalizeArchiveEncryptionToNG))(text2))
			{
				throw new InvalidOperationException(Loc.T("errors.prostrel.sealFailed"));
			}
			byte[] array = File.ReadAllBytes(text2);
			List<(string, byte[])> list = ReadPack(array);
			if (list.Count != files.Count)
			{
				throw new InvalidDataException(Loc.T("errors.prostrel.readCount", ("read", list.Count), ("total", files.Count)));
			}
			foreach (var f in files)
			{
				(string, byte[]) tuple = list.FirstOrDefault(((string Name, byte[] Bytes) x) => x.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase));
				if (tuple.Item2 == null || !tuple.Item2.AsSpan().SequenceEqual(f.Bytes))
				{
					throw new InvalidDataException(Loc.T("errors.prostrel.mismatch", ("file", f.Name)));
				}
			}
			return array;
		}
		finally
		{
			try
			{
				Directory.Delete(text, recursive: true);
			}
			catch
			{
			}
		}
	}
}
