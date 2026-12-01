using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services.Arena;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using SharpDX;

namespace MiamiGraphics.Core.Services;

public static class ScheduleBoards
{
	public sealed record BuildReport(int Boards, bool OwnSheet, int SheetSide);

	public const string FolderName = "schedule_boards";

	public const string FileName = "mg_schedule.rpf";

	public const string ModelName = "mg_schedule";

	public const string TypesName = "mg_schedule";

	public const string MapName = "mg_schedule";

	public const string TemplateModel = "yoopiyo_schedule";

	public const string SheetTexture = "raspisanie";

	public const float DefaultScale = 4.7459f;

	public const float MinScale = 1f;

	public const float MaxScale = 12f;

	public const float FrontOffset = 0.025f;

	public const float LodDist = 200f;

	public const int MaxPlaces = 200;

	public const int SheetSide = 2048;

	public const float BoardWidth = 0.6963f;

	public static readonly IReadOnlyList<SchedulePreset> Presets = new SchedulePreset[20]
	{
		P("p01", "OCEANA", allegri: true, -3059.49f, 125.582f, 12.414f, 0f, 0f, -0.6896195f, 0.7241719f, 4.7459f, 32u),
		P("p02", "TONGVAH", allegri: true, -1926.01f, 2048.252f, 142.253f, 0f, 0f, -0.619094f, 0.7853169f, 4.7459f, 32u),
		P("p03", "DESRT", allegri: true, 1988.679f, 3022.53f, 48.247f, 0f, 0f, -0.9631625f, 0.2689198f, 4.7459f, 32u),
		P("p04", "CHIL", allegri: true, 1411.473f, 1120.194f, 113.848f, 0.5f, -0.5f, 0.5f, 0.5f, 4.7459f, 33u),
		P("p05", "DTVINE", allegri: true, 393.693f, 7.35f, 91.768f, 0f, 0f, 0.8660254f, 0.5f, 4.7459f, 32u),
		P("p06", "EAST_V", allegri: true, 951.302f, -134.701f, 74.628f, 0f, 0f, -0.9615019f, 0.2747984f, 4.7459f, 32u),
		P("p07", "RICHM", allegri: true, -1517.057f, 102.061f, 57.581f, 0f, 0f, 0.3665012f, 0.9304176f, 5.9911f, 32u),
		P("p08", "RGLEN", allegri: true, -1494.707f, 863.771f, 182.612f, 0f, 0f, 0.976296f, 0.2164396f, 4.7459f, 32u),
		P("p09", "CHAMH", allegri: true, -239.274f, -1519.42f, 34.28f, 0f, 0f, -0.4226182f, 0.9063078f, 6.4312f, 32u),
		P("p10", "DAVIS", allegri: true, -54.763f, -1822.365f, 27.63f, 0f, 0f, 0.3420201f, 0.9396926f, 4.7459f, 32u),
		P("p11", "CYPRE", allegri: true, 1002.993f, -2531.135f, 29.269f, 0f, 0f, -0.9990482f, 0.0436195f, 4.7459f, 32u),
		P("p12", "LMESA", allegri: true, 990.757f, -1826.099f, 31.925f, 0f, 0f, 0.7372773f, 0.6755902f, 4.7459f, 32u),
		P("p13", "STRAW", allegri: true, 498.794f, -1317.642f, 30.119f, 0f, 0f, -0.8788171f, 0.4771588f, 4.7459f, 32u),
		P("p14", "SKID", allegri: false, 449.695f, -1000.884f, 31.707f, 0f, 0f, 0.7071068f, 0.7071067f, 4.7459f, 48u),
		P("p15", "ARMYB", allegri: false, -2348.38f, 3252.601f, 33.923f, 0f, 0f, 0.7071067f, -0.7071068f, 4.7459f, 49u),
		P("p16", "ARMYB", allegri: false, -2268.46f, 3273.53f, 34.11f, 0f, 0f, 0.4999999f, -0.8660255f, 4.7459f, 49u),
		P("p17", "NOOSE", allegri: false, 2516.557f, -357.726f, 97.255f, 0f, 0f, 0.3826833f, -0.9238796f, 4.7459f, 49u),
		P("p18", "PALFOR", allegri: false, -479.306f, 6005.05f, 32.184f, 0f, 0f, 0.3826835f, 0.9238795f, 4.7459f, 49u),
		P("p19", "SANDY", allegri: false, 1868.724f, 3691.793f, 34.519f, 0f, 0f, 0.8660254f, -0.5f, 4.7459f, 49u),
		P("p20", "VCANA", allegri: false, -1107.979f, -855.361f, 15.418f, 0f, 0f, 0.4383712f, 0.8987941f, 6.4312f, 32u)
	};

	private static SchedulePreset P(string id, string zone, bool allegri, float x, float y, float z, float qx, float qy, float qz, float qw, float scale, uint flags)
	{
		return new SchedulePreset(id, zone, allegri, new SchedulePlace
		{
			Id = id,
			X = x,
			Y = y,
			Z = z,
			Rot = new float[4] { qx, qy, qz, qw },
			Scale = scale,
			Flags = flags
		});
	}

	public static void Apply(string updateRpfPath, byte[] pack)
	{
		if (pack == null || pack.Length == 0)
		{
			throw new ArgumentException("schedule rpf bytes empty", "pack");
		}
		OverlayPackService.Set(updateRpfPath, "schedule_boards", "mg_schedule.rpf", pack, "mg_schedule.ytyp");
	}

	public static void Remove(string updateRpfPath)
	{
		OverlayPackService.Set(updateRpfPath, "schedule_boards", "mg_schedule.rpf", null);
	}

	public static bool IsApplied(string updateRpfPath)
	{
		return OverlayPackService.IsApplied(updateRpfPath, "schedule_boards", "mg_schedule.rpf");
	}

	public static SchedulePlace FromPlayer(string id, float x, float y, float z, float headingDeg, float ahead, float lift, float scale)
	{
		double num = (double)headingDeg * Math.PI / 180.0;
		float num2 = (float)(0.0 - Math.Sin(num));
		float num3 = (float)Math.Cos(num);
		Quaternion quaternion = Quaternion.Normalize(Quaternion.Invert(Quaternion.RotationAxis(Vector3.UnitZ, (float)num)));
		SchedulePlace schedulePlace = new SchedulePlace();
		schedulePlace.Id = id;
		schedulePlace.X = x + num2 * ahead;
		schedulePlace.Y = y + num3 * ahead;
		schedulePlace.Z = z + lift;
		schedulePlace.Rot = new float[4]
		{
			R5(quaternion.X),
			R5(quaternion.Y),
			R5(quaternion.Z),
			R5(quaternion.W)
		};
		schedulePlace.Scale = Math.Clamp(scale, 1f, 12f);
		schedulePlace.Flags = 32u;
		return schedulePlace;
	}

	private static float R5(float v)
	{
		return MathF.Round(v * 100000f) / 100000f;
	}

	public static List<SchedulePlace> Normalize(IEnumerable<SchedulePlace>? places)
	{
		List<SchedulePlace> list = new List<SchedulePlace>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
		foreach (SchedulePlace item in places ?? Array.Empty<SchedulePlace>())
		{
			if (item == null || list.Count >= 200)
			{
				continue;
			}
			string text = (item.Id ?? "").Trim().ToLowerInvariant();
			int length = text.Length;
			bool flag = ((length > 40 || length == 0) ? true : false);
			if (!flag && text.All((char c) =>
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
			}) && hashSet.Add(text) && Ok(item.X, 9000f) && Ok(item.Y, 9000f) && Ok(item.Z, 3000f))
			{
				float[] rot = item.Rot;
				float[] array = ((rot != null && rot.Length == 4 && item.Rot.All(float.IsFinite)) ? item.Rot : new float[4] { 0f, 0f, 0f, 1f });
				Quaternion value = new Quaternion(array[0], array[1], array[2], array[3]);
				if (value.Length() < 0.5f)
				{
					value = Quaternion.Identity;
				}
				value = Quaternion.Normalize(value);
				list.Add(new SchedulePlace
				{
					Id = text,
					X = item.X,
					Y = item.Y,
					Z = item.Z,
					Name = (string.IsNullOrWhiteSpace(item.Name) ? null : new string((from c in item.Name.Trim()
						where !char.IsControl(c)
						select c).Take(40).ToArray())),
					Rot = new float[4] { value.X, value.Y, value.Z, value.W },
					Scale = (float.IsFinite(item.Scale) ? Math.Clamp(item.Scale, 1f, 12f) : 4.7459f),
					Flags = (item.Flags & 0xFFFF)
				});
			}
		}
		return list;
		static bool Ok(float v, float lim)
		{
			if (float.IsFinite(v))
			{
				return MathF.Abs(v) <= lim;
			}
			return false;
		}
	}

	private static byte[] Resource(string name)
	{
		Assembly assembly = typeof(ScheduleBoards).Assembly;
		string name2 = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith(".schedule." + name, StringComparison.Ordinal)) ?? throw new FileNotFoundException(Loc.T("error.schedule.templateMissing", ("file", name)));
		using Stream stream = assembly.GetManifestResourceStream(name2);
		using MemoryStream memoryStream = new MemoryStream();
		stream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public static byte[] TemplateYdr()
	{
		return Resource("yoopiyo_schedule.ydr");
	}

	public static byte[] TemplateTypes()
	{
		return Resource("yoopiyo_mapping.ytyp");
	}

	public static (byte[] Pack, BuildReport Report) Build(byte[]? sheetImage, IEnumerable<SchedulePlace> places, Func<string, bool>? seal = null)
	{
		List<SchedulePlace> list = Normalize(places);
		if (list.Count == 0)
		{
			throw new InvalidDataException(Loc.T("error.schedule.noPlaces"));
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(TemplateYdr());
		Drawable drawable = ydrFile.Drawable ?? throw new InvalidDataException(Loc.T("error.schedule.templateBroken"));
		Texture texture = drawable.ShaderGroup?.TextureDictionary?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t.Name, "raspisanie", StringComparison.OrdinalIgnoreCase)) ?? throw new InvalidDataException(Loc.T("error.schedule.templateBroken"));
		int width = texture.Width;
		if (sheetImage != null && sheetImage.Length > 0)
		{
			ApplySheet(texture, sheetImage);
			drawable.ShaderGroup.TextureDictionary.BuildFromTextureList(drawable.ShaderGroup.TextureDictionary.Textures.data_items.ToList());
			width = texture.Width;
		}
		drawable.Name = "mg_schedule";
		ydrFile.Name = "mg_schedule.ydr";
		byte[] array = ydrFile.Save();
		YdrFile ydrFile2 = new YdrFile();
		ydrFile2.Load(array);
		Drawable drawable2 = ydrFile2.Drawable;
		if (drawable2 == null || drawable2.ShaderGroup?.TextureDictionary?.Textures?.data_items?.Any((Texture t) => t.Name == "raspisanie") != true)
		{
			throw new InvalidDataException(Loc.T("error.schedule.modelReopen"));
		}
		YtypFile ytypFile = new YtypFile();
		ytypFile.Load(Resource("yoopiyo_mapping.ytyp"));
		Archetype? obj = ytypFile.AllArchetypes?.FirstOrDefault((Archetype a) => a._BaseArchetypeDef.name.Hash == JenkHash.GenHash("yoopiyo_schedule")) ?? throw new InvalidDataException(Loc.T("error.schedule.templateBroken"));
		YtypFile ytypFile2 = new YtypFile
		{
			Name = "mg_schedule.ytyp",
			NameHash = JenkHash.GenHash("mg_schedule"),
			CMapTypes = default
		};
		CBaseArchetypeDef arch = obj._BaseArchetypeDef;
		MetaHash archetypeName = (arch.textureDictionary = (arch.assetName = (arch.name = new MetaHash(JenkHash.GenHash("mg_schedule")))));
		arch.lodDist = Math.Max(arch.lodDist, 200f);
		Archetype archetype = new Archetype();
		archetype.Init(ytypFile2, ref arch);
		ytypFile2.AllArchetypes = new Archetype[1] { archetype };
		byte[] item = ytypFile2.Save();
		List<YmapEntityDef> list2 = new List<YmapEntityDef>();
		foreach (SchedulePlace item2 in list)
		{
			Vector4 vector = new Vector4(item2.Rot[0], item2.Rot[1], item2.Rot[2], item2.Rot[3]);
			Quaternion rotation = Quaternion.Normalize(Quaternion.Invert(new Quaternion(vector)));
			Vector3 vector2 = Vector3.Transform(new Vector3(0f, -1f, 0f), rotation) * 0.025f;
			CEntityDef def = new CEntityDef
			{
				archetypeName = archetypeName,
				flags = item2.Flags,
				guid = JenkHash.GenHash("mg_schedule/" + item2.Id),
				position = new Vector3(item2.X, item2.Y, item2.Z) + vector2,
				rotation = vector,
				scaleXY = item2.Scale,
				scaleZ = item2.Scale,
				parentIndex = -1,
				lodDist = 200f,
				childLodDist = 0f,
				lodLevel = rage__eLodType.LODTYPES_DEPTH_ORPHANHD,
				numChildren = 0u,
				priorityLevel = rage__ePriorityLevel.PRI_REQUIRED,
				ambientOcclusionMultiplier = 255,
				artificialAmbientOcclusion = 255,
				tintValue = 0u
			};
			YmapEntityDef ymapEntityDef = new YmapEntityDef(null, list2.Count, ref def);
			ymapEntityDef.SetArchetype(archetype);
			list2.Add(ymapEntityDef);
		}
		YmapFile ymapFile = new YmapFile();
		ymapFile.Name = "mg_schedule.ymap";
		ymapFile.CMapData = new CMapData
		{
			name = new MetaHash(JenkHash.GenHash("mg_schedule")),
			parent = new MetaHash(0u)
		};
		ymapFile.AllEntities = list2.ToArray();
		ymapFile.CalcFlags();
		ymapFile.CalcExtents();
		byte[] array2 = ymapFile.Save();
		YmapFile ymapFile2 = new YmapFile();
		ymapFile2.Load(array2);
		if ((ymapFile2.AllEntities?.Length ?? 0) != list.Count)
		{
			throw new InvalidDataException(Loc.T("error.schedule.mapReopen"));
		}
		return (Pack: Pack(new List<(string, byte[])>
		{
			("mg_schedule.ydr", array),
			("mg_schedule.ytyp", item),
			("mg_schedule.ymap", array2),
			("_manifest.ymf", Manifest())
		}, seal), Report: new BuildReport(list.Count, sheetImage != null && sheetImage.Length > 0, width));
	}

	private static void ApplySheet(Texture tex, byte[] image)
	{
		using MagickImage magickImage = new MagickImage(image);
		if (magickImage.Width < 64 || magickImage.Height < 64 || magickImage.Width > 8192 || magickImage.Height > 8192)
		{
			throw new InvalidDataException(Loc.T("error.schedule.badSheet"));
		}
		if (magickImage.Width != 2048 || magickImage.Height != 2048)
		{
			magickImage.Resize(new MagickGeometry(2048u, 2048u)
			{
				IgnoreAspectRatio = true
			});
		}
		bool flag = false;
		if (magickImage.HasAlpha)
		{
			byte[] array = magickImage.GetPixels().ToByteArray(PixelMapping.RGBA) ?? Array.Empty<byte>();
			for (int i = 3; i < array.Length; i += 4)
			{
				if (array[i] < 250)
				{
					flag = true;
					break;
				}
			}
		}
		if (!flag)
		{
			magickImage.Alpha(AlphaOption.Off);
		}
		int num = 1;
		int num2 = 2048;
		while (num2 > 4)
		{
			num2 >>= 1;
			num++;
		}
		magickImage.Settings.SetDefine(MagickFormat.Dds, "compression", flag ? "dxt5" : "dxt1");
		magickImage.Settings.SetDefine(MagickFormat.Dds, "mipmaps", (num - 1).ToString(CultureInfo.InvariantCulture));
		byte[] array2 = MagickDdsStrips.TryEncode(magickImage, !flag, clusterFit: false, num - 1);
		if (array2 == null)
		{
			magickImage.Format = MagickFormat.Dds;
			array2 = magickImage.ToByteArray();
		}
		Texture texture = DDSIO.GetTexture(array2);
		byte[] array3 = texture?.Data?.FullData;
		if (array3 == null || array3.Length <= 0)
		{
			throw new InvalidDataException(Loc.T("error.schedule.badSheet"));
		}
		tex.Width = texture.Width;
		tex.Height = texture.Height;
		tex.Depth = texture.Depth;
		tex.Stride = texture.Stride;
		tex.Format = texture.Format;
		tex.Levels = texture.Levels;
		tex.Data = texture.Data;
	}

	private static byte[] Manifest()
	{
		XmlDocument xmlDocument = new XmlDocument();
		xmlDocument.LoadXml("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<CPackFileMetaData>\n <MapDataGroups />\n <HDTxdBindingArray />\n <imapDependencies />\n <imapDependencies_2>\n  <Item>\n   <imapName>mg_schedule</imapName>\n   <manifestFlags />\n   <itypDepArray>\n    <Item>mg_schedule</Item>\n   </itypDepArray>\n  </Item>\n </imapDependencies_2>\n <itypDependencies_2 />\n <Interiors />\n</CPackFileMetaData>\n");
		return (XmlPso.GetPso(xmlDocument) ?? throw new InvalidDataException(Loc.T("error.schedule.manifest"))).Save();
	}

	private static byte[] Pack(List<(string Name, byte[] Bytes)> files, Func<string, bool>? seal)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_schedule_build_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "mg_schedule.rpf");
			SyntheticArmorRpfBuilder.BuildRoot(text2, files.Select(((string Name, byte[] Bytes) tuple2) => new SyntheticArmorRpfBuilder.FileEntry
			{
				FileName = tuple2.Name,
				FileBytes = tuple2.Bytes,
				IsResource = (tuple2.Bytes.Length >= 4 && tuple2.Bytes[0] == 82 && tuple2.Bytes[1] == 83 && tuple2.Bytes[2] == 67 && tuple2.Bytes[3] == 55)
			}).ToList());
			if (!(seal ?? new Func<string, bool>(PatchCustomizationSupport.NormalizeArchiveEncryptionToNG))(text2))
			{
				throw new InvalidOperationException(Loc.T("error.schedule.archiveFix"));
			}
			byte[] array = File.ReadAllBytes(text2);
			List<(string, byte[])> source = ReadPack(array);
			foreach (var f in files)
			{
				(string, byte[]) tuple = source.FirstOrDefault(((string Name, byte[] Bytes) x) => x.Name.Equals(f.Name, StringComparison.OrdinalIgnoreCase));
				if (tuple.Item2 == null || !tuple.Item2.AsSpan().SequenceEqual(f.Bytes))
				{
					throw new InvalidDataException(Loc.T("error.schedule.verify", ("file", f.Name)));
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

	public static List<(string Name, byte[] Bytes)> ReadPack(byte[] packNg)
	{
		string text = Path.Combine(Path.GetTempPath(), "mg_schedule_read_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(text);
		try
		{
			string text2 = Path.Combine(text, "mg_schedule.rpf");
			File.WriteAllBytes(text2, packNg);
			List<string> list;
			using (RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.OpenRead(text2))
			{
				list = (from f in rageArchiveWrapper.Root.GetFiles()
					select f.Name).ToList();
			}
			Dictionary<string, byte[]> bytes = PatchCustomizationSupport.ExtractManyFromArchive(text2, list);
			return (from n in list.Where(bytes.ContainsKey)
				select (n: n, bytes[n])).ToList();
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
