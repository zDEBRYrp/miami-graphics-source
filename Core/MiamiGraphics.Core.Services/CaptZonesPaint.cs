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

public static class CaptZonesPaint
{
	public sealed record BuildReport(int Zones, int Recoloured, int Hidden, int GlowPatched, bool AsMod);

	public const string ModelPrefix = "heix_";

	public const string TxdPrefix = "mgcapt_";

	public const double MaxGlow = 10.0;

	private const int Side = 4;

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	public static string? Serialize(CaptZonesLook? look)
	{
		CaptZonesLook captZonesLook = Normalize(look);
		if (captZonesLook != null)
		{
			return JsonSerializer.Serialize(captZonesLook, Json);
		}
		return null;
	}

	public static CaptZonesLook? Parse(string? json)
	{
		if (string.IsNullOrWhiteSpace(json))
		{
			return null;
		}
		try
		{
			return Normalize(JsonSerializer.Deserialize<CaptZonesLook>(json, Json));
		}
		catch
		{
			return null;
		}
	}

	public static CaptZonesLook? Normalize(CaptZonesLook? look)
	{
		if (look == null)
		{
			return null;
		}
		Dictionary<string, CaptZoneOwnLook> dictionary = new Dictionary<string, CaptZoneOwnLook>(StringComparer.Ordinal);
		foreach (KeyValuePair<string, CaptZoneOwnLook> item in look.Zones ?? new Dictionary<string, CaptZoneOwnLook>())
		{
			var (text2, captZoneOwnLook2) = item;
			if (text2 == null)
			{
				text2 = "";
			}
			string text3 = text2.Trim().ToLowerInvariant();
			if (text3.Length != 0 && text3.Length <= 40 && text3.All((char c) =>
			{
				switch (c)
				{
				case '0':
				case '1':
				case '2':
				case '3':
				case '4':
				case '5':
				case '6':
				case '7':
				case '8':
				case '9':
				case '_':
				case 'a':
				case 'b':
				case 'c':
				case 'd':
				case 'e':
				case 'f':
				case 'g':
				case 'h':
				case 'i':
				case 'j':
				case 'k':
				case 'l':
				case 'm':
				case 'n':
				case 'o':
				case 'p':
				case 'q':
				case 'r':
				case 's':
				case 't':
				case 'u':
				case 'v':
				case 'w':
				case 'x':
				case 'y':
				case 'z':
					return true;
				default:
					return false;
				}
			}))
			{
				string text4 = NormColour(captZoneOwnLook2?.Colour);
				double? opacity = NormOpacity(captZoneOwnLook2?.Opacity);
				if (text4 != null || opacity.HasValue)
				{
					dictionary[text3] = new CaptZoneOwnLook
					{
						Colour = text4,
						Opacity = opacity
					};
				}
			}
		}
		CaptZonesLook captZonesLook = new CaptZonesLook
		{
			Colour = NormColour(look.Colour),
			Opacity = NormOpacity(look.Opacity)
		};
		double? glow = look.Glow;
		double? glow2;
		if (glow.HasValue)
		{
			double valueOrDefault = glow.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				glow2 = Math.Round(Math.Clamp(valueOrDefault, 0.0, 10.0), 1);
				goto IL_018c;
			}
		}
		glow2 = null;
		goto IL_018c;
		IL_018c:
		captZonesLook.Glow = glow2;
		captZonesLook.Zones = ((dictionary.Count > 0) ? dictionary.OrderBy((KeyValuePair<string, CaptZoneOwnLook> z) => z.Key, StringComparer.Ordinal).ToDictionary((KeyValuePair<string, CaptZoneOwnLook> z) => z.Key, (KeyValuePair<string, CaptZoneOwnLook> z) => z.Value) : null);
		CaptZonesLook captZonesLook2 = captZonesLook;
		if (captZonesLook2.Colour != null || captZonesLook2.Opacity.HasValue || captZonesLook2.Glow.HasValue || captZonesLook2.Zones != null)
		{
			return captZonesLook2;
		}
		return null;
	}

	private static string? NormColour(string? c)
	{
		string text = (c ?? "").Trim().TrimStart('#').ToLowerInvariant();
		if (text.Length != 6 || !text.All(Uri.IsHexDigit))
		{
			return null;
		}
		return "#" + text;
	}

	private static double? NormOpacity(double? o)
	{
		if (o.HasValue)
		{
			double valueOrDefault = o.GetValueOrDefault();
			if (double.IsFinite(valueOrDefault))
			{
				return Math.Round(Math.Clamp(valueOrDefault, 0.0, 100.0), 1);
			}
		}
		return null;
	}

	public static int AlphaOf(double opacity)
	{
		return (int)Math.Round(Math.Clamp(opacity, 0.0, 100.0) / 100.0 * 255.0);
	}

	public static double OpacityOf(int alpha)
	{
		return Math.Round((double)alpha / 255.0 * 1000.0) / 10.0;
	}

	public static (string Colour, int Alpha, float Glow) Resolve(CaptZoneInfo zone, CaptZonesLook? look)
	{
		CaptZonesLook captZonesLook = Normalize(look);
		CaptZoneOwnLook value = null;
		captZonesLook?.Zones?.TryGetValue(zone.Id, out value);
		string? item = value?.Colour ?? captZonesLook?.Colour ?? zone.ModColour;
		double? num = value?.Opacity ?? captZonesLook?.Opacity;
		int num2;
		if (num.HasValue)
		{
			double valueOrDefault = num.GetValueOrDefault();
			num2 = AlphaOf(valueOrDefault);
		}
		else
		{
			num2 = zone.ModAlpha;
		}
		int item2 = num2;
		double? num3 = captZonesLook?.Glow;
		float num4;
		if (num3.HasValue)
		{
			double valueOrDefault2 = num3.GetValueOrDefault();
			num4 = (float)valueOrDefault2;
		}
		else
		{
			num4 = zone.ModGlow;
		}
		float item3 = num4;
		return (Colour: item, Alpha: item2, Glow: item3);
	}

	public static List<(string Name, byte[] Bytes)> ReadPack(byte[] heixNg)
	{
		ArgumentNullException.ThrowIfNull(heixNg, "heixNg");
		string text = Path.Combine(Path.GetTempPath(), "mg_capt_read_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "heix.rpf");
			File.WriteAllBytes(text2, heixNg);
			List<string> list;
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text2))
			{
				if (rageArchiveWrapper.Root.GetDirectories().Any())
				{
					throw new InvalidDataException(Loc.T("error.captZones.packHasFolders"));
				}
				list = (from f in rageArchiveWrapper.Root.GetFiles()
					select f.Name).ToList();
			}
			Dictionary<string, byte[]> bytes = PatchCustomizationSupport.ExtractManyFromArchive(text2, list);
			List<string> list2 = list.Where((string n) => !bytes.ContainsKey(n)).ToList();
			if (list2.Count > 0)
			{
				throw new InvalidDataException(Loc.T("error.captZones.packUnreadFiles", ("files", string.Join(", ", list2))));
			}
			return list.Select((string n) => (n: n, bytes[n])).ToList();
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

	public static List<CaptZoneInfo> ReadZones(IReadOnlyList<(string Name, byte[] Bytes)> files)
	{
		Dictionary<uint, string> byHash = new Dictionary<uint, string>();
		foreach (var file in files)
		{
			string item = file.Name;
			byHash[JenkHash.GenHash(Path.GetFileNameWithoutExtension(item).ToLowerInvariant())] = Path.GetFileNameWithoutExtension(item).ToLowerInvariant();
		}
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (var item8 in files.Where(((string Name, byte[] Bytes) f) => f.Name.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			byte[] item2 = item8.Bytes;
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(item2);
			Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
			foreach (Archetype archetype in array)
			{
				string text = NameOf(archetype._BaseArchetypeDef.name.Hash);
				if (text != null)
				{
					string text2 = NameOf(archetype._BaseArchetypeDef.textureDictionary.Hash);
					if (text2 != null)
					{
						dictionary[text] = text2;
					}
				}
			}
		}
		Dictionary<string, (string, int)> dictionary2 = new Dictionary<string, (string, int)>(StringComparer.Ordinal);
		foreach (var item9 in files.Where(((string Name, byte[] Bytes) f) => f.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)))
		{
			string item3 = item9.Name;
			byte[] item4 = item9.Bytes;
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(item4);
			Texture[] array2 = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
			foreach (Texture texture in array2)
			{
				string text3 = texture?.Name;
				if (text3 != null && text3.Length > 0)
				{
					dictionary2[Path.GetFileNameWithoutExtension(item3).ToLowerInvariant() + "/" + text3.ToLowerInvariant()] = SheetLook(texture);
				}
			}
		}
		List<CaptZoneInfo> list = new List<CaptZoneInfo>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (var item10 in files.Where(((string Name, byte[] Bytes) f) => f.Name.EndsWith(".ymap", StringComparison.OrdinalIgnoreCase)))
		{
			byte[] item5 = item10.Bytes;
			YmapFile ymapFile = new YmapFile();
			ymapFile.Load(item5);
			YmapEntityDef[] array3 = ymapFile.AllEntities ?? Array.Empty<YmapEntityDef>();
			foreach (YmapEntityDef ymapEntityDef in array3)
			{
				string model = NameOf(ymapEntityDef._CEntityDef.archetypeName.Hash);
				if (model == null || !model.StartsWith("heix_", StringComparison.Ordinal) || !hashSet.Add(model))
				{
					continue;
				}
				(string, byte[]) tuple = files.FirstOrDefault(((string Name, byte[] Bytes) f) => f.Name.Equals(model + ".ydr", StringComparison.OrdinalIgnoreCase));
				if (tuple.Item2 != null && dictionary.TryGetValue(model, out var value))
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(tuple.Item2);
					Drawable drawable = ydrFile.Drawable ?? throw new InvalidDataException(Loc.T("error.captZones.ydrNoModel", ("model", model)));
					ShaderFX sh = drawable.ShaderGroup?.Shaders?.data_items?.FirstOrDefault() ?? throw new InvalidDataException(Loc.T("error.captZones.ydrNoShader", ("model", model)));
					string text4 = DiffuseName(sh) ?? throw new InvalidDataException(Loc.T("error.captZones.ydrNoTexture", ("model", model)));
					if (!dictionary2.TryGetValue(value + "/" + text4.ToLowerInvariant(), out var value2))
					{
						throw new InvalidDataException(Loc.T("error.captZones.textureMissing", ("model", model), ("texture", text4), ("txd", value)));
					}
					(float[] Verts, int[] Idx) tuple2 = Mesh(drawable);
					float[] item6 = tuple2.Verts;
					int[] item7 = tuple2.Idx;
					Vector3 position = ymapEntityDef._CEntityDef.position;
					string text5 = model;
					int length = "heix_".Length;
					string text6 = text5.Substring(length, text5.Length - length);
					list.Add(new CaptZoneInfo(text6, model, (value.StartsWith("arena", StringComparison.Ordinal) || text6 == "angar") ? "arena" : "capt", text4, value, new float[3]
					{
						R(position.X),
						R(position.Y),
						R(position.Z)
					}, ymapEntityDef._CEntityDef.lodDist, new float[3]
					{
						R(drawable.BoundingBoxMin.X),
						R(drawable.BoundingBoxMin.Y),
						R(drawable.BoundingBoxMin.Z)
					}, new float[3]
					{
						R(drawable.BoundingBoxMax.X),
						R(drawable.BoundingBoxMax.Y),
						R(drawable.BoundingBoxMax.Z)
					}, value2.Item1, value2.Item2, EmissiveOf(sh) ?? 1f, item6, item7));
				}
			}
		}
		return list.OrderBy((CaptZoneInfo z) => (z.Kind == "arena") ? 1 : 0).ThenBy((CaptZoneInfo z) => z.Id, StringComparer.Ordinal).ToList();
		string? NameOf(uint h)
		{
			if (!byHash.TryGetValue(h, out string value3))
			{
				return null;
			}
			return value3;
		}
	}

	private static float R(float v)
	{
		return MathF.Round(v * 1000f) / 1000f;
	}

	private static (string Colour, int Alpha) SheetLook(Texture t)
	{
		byte[] pixels = DDSIO.GetPixels(t, 0);
		long num = 0L;
		long num2 = 0L;
		long num3 = 0L;
		long num4 = 0L;
		int num5 = pixels.Length / 4;
		for (int i = 0; i < pixels.Length; i += 4)
		{
			num3 += pixels[i];
			num2 += pixels[i + 1];
			num += pixels[i + 2];
			num4 += pixels[i + 3];
		}
		if (num5 == 0)
		{
			return (Colour: "#ffffff", Alpha: 255);
		}
		return (Colour: $"#{num / num5:x2}{num2 / num5:x2}{num3 / num5:x2}", Alpha: (int)(num4 / num5));
	}

	private static string? DiffuseName(ShaderFX sh)
	{
		ShaderParametersBlock parametersList = sh.ParametersList;
		if (parametersList?.Parameters == null || parametersList.Hashes == null)
		{
			return null;
		}
		for (int i = 0; i < parametersList.Parameters.Length; i++)
		{
			if (parametersList.Parameters[i]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name) && parametersList.Hashes[i].ToString().Contains("diffuse", StringComparison.OrdinalIgnoreCase))
			{
				return textureBase.Name;
			}
		}
		return null;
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

	private static float? EmissiveOf(ShaderFX sh)
	{
		int num = EmissiveIndex(sh);
		if (num < 0 || !(sh.ParametersList.Parameters[num].Data is Vector4 vector))
		{
			return null;
		}
		return vector.X;
	}

	private static (float[] Verts, int[] Idx) Mesh(Drawable d)
	{
		List<float> list = new List<float>();
		List<int> list2 = new List<int>();
		DrawableModel[] array = d.DrawableModels?.High ?? Array.Empty<DrawableModel>();
		for (int i = 0; i < array.Length; i++)
		{
			DrawableGeometry[] array2 = array[i].Geometries ?? Array.Empty<DrawableGeometry>();
			foreach (DrawableGeometry obj in array2)
			{
				VertexData vertexData = obj.VertexData;
				ushort[] array3 = obj.IndexBuffer?.Indices;
				if (vertexData?.VertexBytes == null || array3 == null)
				{
					continue;
				}
				int componentOffset = vertexData.Info.GetComponentOffset(0);
				VertexComponentType componentType = vertexData.Info.GetComponentType(0);
				bool flag = componentOffset < 0;
				if (!flag)
				{
					bool flag2 = componentType - 6 <= VertexComponentType.Half2;
					flag = !flag2;
				}
				if (!flag)
				{
					int num = list.Count / 3;
					for (int k = 0; k < vertexData.VertexCount; k++)
					{
						int num2 = k * vertexData.VertexStride + componentOffset;
						list.Add(MathF.Round(BitConverter.ToSingle(vertexData.VertexBytes, num2) * 100f) / 100f);
						list.Add(MathF.Round(BitConverter.ToSingle(vertexData.VertexBytes, num2 + 4) * 100f) / 100f);
						list.Add(MathF.Round(BitConverter.ToSingle(vertexData.VertexBytes, num2 + 8) * 100f) / 100f);
					}
					ushort[] array4 = array3;
					foreach (ushort num3 in array4)
					{
						list2.Add(num + num3);
					}
				}
			}
		}
		return (Verts: list.ToArray(), Idx: list2.ToArray());
	}

	public static byte[]? InstalledPack(string updateRpfPath)
	{
		try
		{
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(updateRpfPath);
			if (!(rageArchiveWrapper.Root.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals("capt_zones", StringComparison.OrdinalIgnoreCase))?.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals("heix.rpf", StringComparison.OrdinalIgnoreCase)) is IArchiveBinaryFile archiveBinaryFile))
			{
				return null;
			}
			using Stream stream = archiveBinaryFile.GetStream();
			using MemoryStream memoryStream = new MemoryStream();
			stream.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
		catch
		{
			return null;
		}
	}

	public static (byte[] Pack, BuildReport Report) Build(byte[] heixNg, CaptZonesLook? look, Func<string, bool>? seal = null)
	{
		List<(string, byte[])> list = ReadPack(heixNg);
		List<CaptZoneInfo> list2 = ReadZones(list);
		if (list2.Count == 0)
		{
			throw new InvalidDataException(Loc.T("error.captZones.packNoZones"));
		}
		CaptZonesLook n = Normalize(look);
		List<(CaptZoneInfo, (string, int, float))> list3 = list2.Select((CaptZoneInfo z) => (Zone: z, Look: Resolve(z, n))).ToList();
		if (list3.All(((CaptZoneInfo Zone, (string Colour, int Alpha, float Glow) Look) r) => r.Look.Colour == r.Zone.ModColour && r.Look.Alpha == r.Zone.ModAlpha && MathF.Abs(r.Look.Glow - r.Zone.ModGlow) < 0.001f))
		{
			return (Pack: heixNg, Report: new BuildReport(list2.Count, 0, 0, 0, AsMod: true));
		}
		List<(string Name, byte[] Bytes)> outFiles = list.Select(((string Name, byte[] Bytes) f) => (Name: f.Name, Bytes: f.Bytes)).ToList();
		Dictionary<string, byte[]> dictionary = list.Where(((string Name, byte[] Bytes) f) => f.Name.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)).ToDictionary(((string Name, byte[] Bytes) f) => Path.GetFileNameWithoutExtension(f.Name).ToLowerInvariant(), ((string Name, byte[] Bytes) f) => f.Bytes, StringComparer.Ordinal);
		int num = 0;
		foreach (var item7 in list3)
		{
			(string, int, float) item = item7.Item2;
			CaptZoneInfo zone = item7.Item1;
			string item2 = item.Item1;
			int item3 = item.Item2;
			float item4 = item.Item3;
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(dictionary[zone.ModTxd]);
			Texture texture = ytdFile.TextureDict.Textures.data_items.First((Texture t) => string.Equals(t.Name, zone.Texture, StringComparison.OrdinalIgnoreCase));
			Paint(texture, item2, item3);
			ytdFile.TextureDict.BuildFromTextureList(new List<Texture> { texture });
			outFiles.Add(("mgcapt_" + zone.Id + ".ytd", ytdFile.Save()));
			if (!(MathF.Abs(item4 - zone.ModGlow) >= 0.001f))
			{
				continue;
			}
			string name = zone.Model + ".ydr";
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(list.First(((string Name, byte[] Bytes) f) => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Item2);
			ShaderFX[] data_items = ydrFile.Drawable.ShaderGroup.Shaders.data_items;
			foreach (ShaderFX shaderFX in data_items)
			{
				int num3 = EmissiveIndex(shaderFX);
				if (num3 >= 0)
				{
					Vector4 vector = (Vector4)shaderFX.ParametersList.Parameters[num3].Data;
					shaderFX.ParametersList.Parameters[num3].Data = new Vector4(item4, vector.Y, vector.Z, vector.W);
				}
			}
			Replace(name, ydrFile.Save());
			num++;
		}
		Dictionary<uint, uint> dictionary2 = list2.ToDictionary((CaptZoneInfo z) => JenkHash.GenHash(z.Model), (CaptZoneInfo z) => JenkHash.GenHash("mgcapt_" + z.Id));
		foreach (var item8 in list.Where(((string Name, byte[] Bytes) f) => f.Name.EndsWith(".ytyp", StringComparison.OrdinalIgnoreCase)))
		{
			string item5 = item8.Item1;
			byte[] item6 = item8.Item2;
			YtypFile ytypFile = new YtypFile();
			ytypFile.Load(item6);
			bool flag = false;
			Archetype[] array = ytypFile.AllArchetypes ?? Array.Empty<Archetype>();
			foreach (Archetype archetype in array)
			{
				if (dictionary2.TryGetValue(archetype._BaseArchetypeDef.name.Hash, out var value))
				{
					archetype._BaseArchetypeDef.textureDictionary = new MetaHash(value);
					flag = true;
				}
			}
			if (flag)
			{
				Replace(item5, ytypFile.Save());
			}
		}
		return (Pack: Pack(outFiles, seal), Report: new BuildReport(list2.Count, Enumerable.Count(list3, ((CaptZoneInfo Zone, (string Colour, int Alpha, float Glow) Look) r) => r.Look.Colour != r.Zone.ModColour || r.Look.Alpha != r.Zone.ModAlpha), Enumerable.Count(list3, ((CaptZoneInfo Zone, (string Colour, int Alpha, float Glow) Look) r) => r.Look.Alpha == 0), num, AsMod: false));
		void Replace(string text, byte[] bytes)
		{
			int num4 = outFiles.FindIndex(((string Name, byte[] Bytes) f) => f.Name.Equals(text, StringComparison.OrdinalIgnoreCase));
			if (num4 < 0)
			{
				throw new InvalidOperationException(Loc.T("error.captZones.packFileMissing", ("file", text)));
			}
			outFiles[num4] = (outFiles[num4].Name, bytes);
		}
	}

	private static void Paint(Texture tex, string colour, int alpha)
	{
		string text = colour.TrimStart('#');
		byte b = byte.Parse(text.Substring(0, 2), NumberStyles.HexNumber);
		byte b2 = byte.Parse(text.Substring(2, 2), NumberStyles.HexNumber);
		byte b3 = byte.Parse(text.Substring(4, 2), NumberStyles.HexNumber);
		byte b4 = (byte)Math.Clamp(alpha, 0, 255);
		byte[] array = new byte[64];
		for (int i = 0; i < array.Length; i += 4)
		{
			array[i] = b3;
			array[i + 1] = b2;
			array[i + 2] = b;
			array[i + 3] = b4;
		}
		tex.Width = 4;
		tex.Height = 4;
		tex.Depth = 1;
		tex.Levels = 1;
		tex.Stride = 16;
		tex.Format = TextureFormat.D3DFMT_A8R8G8B8;
		tex.Data = new TextureData
		{
			FullData = array
		};
	}

	private static byte[] Pack(List<(string Name, byte[] Bytes)> files, Func<string, bool>? seal)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_capt_build_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "heix.rpf");
			SyntheticArmorRpfBuilder.BuildRoot(text2, files.Select(((string Name, byte[] Bytes) tuple2) => new SyntheticArmorRpfBuilder.FileEntry
			{
				FileName = tuple2.Name,
				FileBytes = tuple2.Bytes,
				IsResource = (tuple2.Bytes.Length >= 4 && tuple2.Bytes[0] == 82 && tuple2.Bytes[1] == 83 && tuple2.Bytes[2] == 67 && tuple2.Bytes[3] == 55)
			}).ToList());
			if (!(seal ?? new Func<string, bool>(PatchCustomizationSupport.NormalizeArchiveEncryptionToNG))(text2))
			{
				throw new InvalidOperationException(Loc.T("error.captZones.archiveFix"));
			}
			byte[] array = File.ReadAllBytes(text2);
			List<(string, byte[])> list = ReadPack(array);
			foreach (var f in files)
			{
				(string, byte[]) tuple = list.FirstOrDefault(((string Name, byte[] Bytes) x) => x.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase));
				if (tuple.Item2 == null || !tuple.Item2.AsSpan().SequenceEqual(f.Bytes))
				{
					throw new InvalidDataException(Loc.T("error.captZones.verifyMismatch", ("file", f.Name)));
				}
			}
			if (list.Count != files.Count)
			{
				throw new InvalidDataException(Loc.T("error.captZones.verifyCount", ("got", list.Count), ("want", files.Count)));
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
