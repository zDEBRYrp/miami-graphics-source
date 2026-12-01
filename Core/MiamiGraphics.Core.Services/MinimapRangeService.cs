using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Parser;
using MiamiGraphics.Core.Services.CoreRedux;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;

namespace MiamiGraphics.Core.Services;

public static class MinimapRangeService
{
	public sealed record Request(double OnFoot, double InVehicle, bool Parachute = true, bool? SpeedZoom = null, double? VehicleTilt = null)
	{
		public bool IsIdentity
		{
			get
			{
				Request request = Normalized();
				if (Math.Abs(request.OnFoot - 1.0) < 1E-06 && Math.Abs(request.InVehicle - 1.0) < 1E-06 && !request.SpeedZoom.HasValue)
				{
					return !request.VehicleTilt.HasValue;
				}
				return false;
			}
		}

		public Request Normalized()
		{
			Request request = this with
			{
				OnFoot = Clamp(OnFoot),
				InVehicle = Clamp(InVehicle)
			};
			double? vehicleTilt = VehicleTilt;
			double? vehicleTilt2;
			if (vehicleTilt.HasValue)
			{
				double valueOrDefault = vehicleTilt.GetValueOrDefault();
				vehicleTilt2 = Math.Clamp(Math.Round(valueOrDefault), 0.0, 60.0);
			}
			else
			{
				vehicleTilt2 = null;
			}
			request = request with { VehicleTilt = vehicleTilt2 };
			return request;
		}

		private static double Clamp(double k)
		{
			if (!double.IsFinite(k))
			{
				return 1.0;
			}
			return Math.Clamp(Math.Round(k * 100.0) / 100.0, 0.8, 2.5);
		}
	}

	public sealed record RadarLayer(string Kind, string FileName, byte[] Bytes, bool OnlyMinimap, string? Host = null);

	public sealed record RadarTiles(IReadOnlyList<RadarLayer> Layers, IReadOnlyList<(string Name, byte[] Bytes)> Loose)
	{
		public string Source
		{
			get
			{
				if (Loose.Count <= 0 && !Layers.Any((RadarLayer l) => l.Kind == "redux"))
				{
					if (!Layers.Any((RadarLayer l) => l.Kind == "map"))
					{
						return "vanilla";
					}
					return "map";
				}
				return "redux";
			}
		}

		public string Key()
		{
			using IncrementalHash incrementalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
			foreach (RadarLayer layer in Layers)
			{
				incrementalHash.AppendData(Encoding.UTF8.GetBytes($"{layer.Kind}|{layer.FileName}|{layer.OnlyMinimap}|{layer.Bytes.Length}|"));
				incrementalHash.AppendData(layer.Bytes);
			}
			foreach (var (value, array) in Loose)
			{
				incrementalHash.AppendData(Encoding.UTF8.GetBytes($"loose|{value}|{array.Length}|"));
				incrementalHash.AppendData(array);
			}
			return Convert.ToHexString(incrementalHash.GetHashAndReset());
		}
	}

	public static readonly string[] CameraFields = new string[25]
	{
		"fPauseMenuTilt", "fBitmapRequiredZoom", "fExteriorFootZoom", "fExteriorFootZoomRunning", "fExteriorFootZoomWanted", "fExteriorFootZoomWantedRunning", "fExteriorFootTilt", "fExteriorFootOffset", "fInteriorFootZoom", "fInteriorFootTilt",
		"fInteriorFootOffset", "fParachutingZoom", "fVehicleStaticZoom", "fVehicleStaticWantedZoom", "fVehicleMovingZoom", "fVehicleMovingWantedZoom", "fVehicleSpeedZoomScalar", "fVehicleTilt", "fVehicleOffset", "fAltimeterTilt",
		"fAltimeterOffset", "fBigmapTilt", "fBigmapOffset", "fRangeZoomedScalarStandard", "fRangeZoomedScalarPlane"
	};

	public const int CameraSize = 100;

	private const int CameraInRoot = 200;

	public const int IFoot = 2;

	public const int IFootRunning = 3;

	public const int IFootWanted = 4;

	public const int IFootWantedRunning = 5;

	public const int IFootTilt = 6;

	public const int IFootOffset = 7;

	public const int IInterior = 8;

	public const int IParachute = 11;

	public const int IVehStatic = 12;

	public const int IVehStaticWanted = 13;

	public const int IVehMoving = 14;

	public const int IVehMovingWanted = 15;

	public const int ISpeedScalar = 16;

	public const int IVehTilt = 17;

	public const int IVehOffset = 18;

	public const int IBitmapZoom = 1;

	public const double MinK = 0.8;

	public const double MaxK = 2.5;

	public const double MaxVehicleTilt = 60.0;

	private const float VanillaSpeedScalar = 0.8f;

	private const string VanillaMapInX64e = "levels/gta5/minimap.rpf";

	public static (float[] Values, int Offset)? ReadCamera(byte[] ymt)
	{
		try
		{
			float[] array = ReadCameraXml(ymt);
			if (array == null)
			{
				return null;
			}
			int num = LocateCamera(ymt, array);
			if (num < 0)
			{
				return (array, -1);
			}
			float[] array2 = new float[CameraFields.Length];
			for (int i = 0; i < array2.Length; i++)
			{
				array2[i] = BinaryPrimitives.ReadSingleBigEndian(ymt.AsSpan(num + i * 4));
			}
			return (array2, num);
		}
		catch
		{
			return null;
		}
	}

	private static float[]? ReadCameraXml(byte[] ymt)
	{
		PsoFile psoFile = new PsoFile();
		psoFile.Load(ymt);
		XmlDocument xmlDocument = new XmlDocument();
		xmlDocument.LoadXml(PsoXml.GetXml(psoFile));
		if (!(xmlDocument.SelectSingleNode("//Camera") is XmlElement xmlElement))
		{
			return null;
		}
		float[] array = new float[CameraFields.Length];
		for (int i = 0; i < CameraFields.Length; i++)
		{
			if (!(xmlElement.SelectSingleNode(CameraFields[i]) is XmlElement xmlElement2))
			{
				return null;
			}
			if (!float.TryParse(xmlElement2.GetAttribute("value"), NumberStyles.Float, CultureInfo.InvariantCulture, out array[i]))
			{
				return null;
			}
		}
		return array;
	}

	private static int LocateCamera(byte[] ymt, float[] expect)
	{
		int num = FindSection(ymt, 1347635534u);
		if (num >= 0)
		{
			try
			{
				PsoFile psoFile = new PsoFile();
				psoFile.Load(ymt);
				PsoDataMappingEntry psoDataMappingEntry = psoFile.DataMapSection.Entries[psoFile.DataMapSection.RootId - 1];
				int num2 = num + psoDataMappingEntry.Offset + 200;
				if (Matches(ymt, num2, expect))
				{
					return num2;
				}
			}
			catch
			{
			}
		}
		for (int i = 0; i + 100 <= ymt.Length; i += 4)
		{
			if (Matches(ymt, i, expect))
			{
				return i;
			}
		}
		return -1;
	}

	private static bool Matches(byte[] ymt, int at, float[] expect)
	{
		if (at < 0 || at + 100 > ymt.Length)
		{
			return false;
		}
		for (int i = 0; i < expect.Length; i++)
		{
			if (!Close(BinaryPrimitives.ReadSingleBigEndian(ymt.AsSpan(at + i * 4)), expect[i]))
			{
				return false;
			}
		}
		return true;
	}

	private static bool Close(float a, float b)
	{
		return Math.Abs(a - b) <= 0.0001f * Math.Max(1f, Math.Abs(b));
	}

	private static int FindSection(byte[] data, uint ident)
	{
		int num2;
		for (int i = 0; i + 8 <= data.Length; i += num2)
		{
			uint num = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(i));
			num2 = BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(i + 4));
			if (num == ident)
			{
				return i;
			}
			if (num2 <= 0)
			{
				return -1;
			}
		}
		return -1;
	}

	public static float[] Compute(float[] baseCam, Request request)
	{
		Request request2 = request.Normalized();
		float[] array = (float[])baseCam.Clone();
		float num = (float)request2.OnFoot;
		float num2 = (float)request2.InVehicle;
		int[] array2 = new int[4] { 2, 3, 4, 5 };
		foreach (int num3 in array2)
		{
			array[num3] = Round2(baseCam[num3] / num);
		}
		if (request2.Parachute)
		{
			array[11] = Round2(baseCam[11] / num);
		}
		array2 = new int[4] { 12, 13, 14, 15 };
		foreach (int num4 in array2)
		{
			array[num4] = Round2(baseCam[num4] / num2);
		}
		if (request2.SpeedZoom == false)
		{
			array[16] = 0f;
		}
		else if (request2.SpeedZoom == true && baseCam[16] <= 0f)
		{
			array[16] = 0.8f;
		}
		double? vehicleTilt = request2.VehicleTilt;
		if (vehicleTilt.HasValue)
		{
			double valueOrDefault = vehicleTilt.GetValueOrDefault();
			array[17] = (float)valueOrDefault;
		}
		return array;
	}

	private static float Round2(float v)
	{
		return MathF.Round(v * 100f) / 100f;
	}

	public static byte[] Apply(byte[] baseYmt, Request request)
	{
		if (request.IsIdentity)
		{
			return baseYmt;
		}
		MinimapPartsCore.Call call = MinimapPartsCore.Run("range", MinimapPartsCore.Input.Ymt, baseYmt, new Dictionary<string, object>
		{
			["on_foot"] = request.OnFoot,
			["in_vehicle"] = request.InVehicle,
			["parachute"] = request.Parachute,
			["speed_zoom"] = request.SpeedZoom,
			["vehicle_tilt"] = request.VehicleTilt
		});
		if (call.Done)
		{
			return call.Bytes;
		}
		try
		{
			byte[] array = ApplyCs(baseYmt, request);
			call.Finish(array);
			return array;
		}
		catch (Exception ex)
		{
			call.Finish(null, ex.Message);
			throw;
		}
	}

	private static byte[] ApplyCs(byte[] baseYmt, Request request)
	{
		(float[], int) tuple = ReadCamera(baseYmt) ?? throw new InvalidDataException(Loc.T("error.minimapRange.noCamera"));
		float[] array = Compute(tuple.Item1, request);
		byte[] array2;
		if (tuple.Item2 >= 0)
		{
			array2 = (byte[])baseYmt.Clone();
			for (int i = 0; i < array.Length; i++)
			{
				if (array[i] != tuple.Item1[i])
				{
					BinaryPrimitives.WriteSingleBigEndian(array2.AsSpan(tuple.Item2 + i * 4), array[i]);
				}
			}
		}
		else
		{
			PsoFile psoFile = new PsoFile();
			psoFile.Load(baseYmt);
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.LoadXml(PsoXml.GetXml(psoFile));
			XmlElement xmlElement = (XmlElement)xmlDocument.SelectSingleNode("//Camera");
			for (int j = 0; j < array.Length; j++)
			{
				((XmlElement)xmlElement.SelectSingleNode(CameraFields[j])).SetAttribute("value", array[j].ToString("R", CultureInfo.InvariantCulture));
			}
			array2 = XmlPso.GetPso(xmlDocument).Save();
		}
		float[] array3 = ReadCameraXml(array2) ?? throw new InvalidDataException(Loc.T("error.minimapRange.unreadableAfterWrite"));
		for (int k = 0; k < array.Length; k++)
		{
			if (!Close(array3[k], array[k]))
			{
				throw new InvalidDataException(Loc.T("error.minimapRange.valueMismatch", ("field", CameraFields[k]), ("got", array3[k]), ("want", array[k])));
			}
		}
		return array2;
	}

	public static (byte[] Bytes, bool FromUpdate)? ReadLiveYmt(string gtaRoot)
	{
		byte[] array = ReadUpdateYmt(Path.Combine(gtaRoot, "update", "update.rpf"));
		if (array != null)
		{
			return (array, true);
		}
		byte[] array2 = ReadVanillaYmt(gtaRoot);
		if (array2 != null)
		{
			return (array2, false);
		}
		return null;
	}

	public static byte[]? ReadUpdateYmt(string updateRpf)
	{
		if (!File.Exists(updateRpf))
		{
			return null;
		}
		return ReadFromArchive(updateRpf, "update.rpf", "x64/data/tune/minimap.ymt");
	}

	public static byte[]? ReadVanillaYmt(string gtaRoot)
	{
		string text = Path.Combine(gtaRoot, "x64a.rpf");
		if (!File.Exists(text))
		{
			return null;
		}
		return ReadFromArchive(text, "x64a.rpf", "data/tune/minimap.ymt");
	}

	public static RadarTiles? ReadLiveRadarTiles(string gtaRoot)
	{
		List<RadarLayer> list = new List<RadarLayer>();
		string path = Path.Combine(gtaRoot, "update", "update.rpf");
		byte[] array = null;
		byte[] spexRpf = null;
		string imagesMeta = null;
		string text = null;
		List<RadarLayer> list2 = new List<RadarLayer>();
		if (File.Exists(path))
		{
			try
			{
				RageArchiveWrapper7 arc;
				Dictionary<string, byte[]?> cache;
				using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
				{
					arc = RageArchiveWrapper7.Open(stream, "update.rpf", leaveOpen: true);
					try
					{
						array = ReadRaw(arc.Root, "x64/levels/gta5/minimap.rpf", preferStream: false);
						imagesMeta = ReadText(arc.Root, "common/data/levels/gta5/images.meta");
						if (SpexRegistered(imagesMeta))
						{
							spexRpf = ReadRaw(arc.Root, "x64/levels/gta5/spexvector.rpf", preferStream: false);
						}
						text = ReadText(arc.Root, "content.xml");
						if (text != null)
						{
							cache = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
							foreach (string item in BigMapService.FindStreamedRpfsWithMinimap(text, (string real) =>
							{
								byte[] array3 = HostBytes(real);
								return (array3 == null) ? Array.Empty<string>() : ListRootNames(array3, Path.GetFileName(real));
							}))
							{
								if (HostEnabled(text, item))
								{
									string text2 = ResolvePlatform(item);
									byte[] array2 = HostBytes(text2);
									if (array2 != null)
									{
										list2.Add(new RadarLayer("redux", Path.GetFileName(text2), array2, OnlyMinimap: true, item));
									}
								}
							}
						}
					}
					finally
					{
						if (arc != null)
						{
							((IDisposable)arc).Dispose();
						}
					}
				}
				byte[]? HostBytes(string real)
				{
					if (!cache.TryGetValue(real, out byte[] value))
					{
						value = (cache[real] = ReadRaw(arc.Root, real, preferStream: true));
					}
					return value;
				}
			}
			catch
			{
			}
		}
		AddBase(list, gtaRoot, (array == null) ? null : new RadarLayer("map", "minimap.rpf", array, OnlyMinimap: false), spexRpf, imagesMeta, "map");
		list.AddRange(list2);
		if (list.Count != 0)
		{
			return new RadarTiles(list, Array.Empty<(string, byte[])>());
		}
		return null;
	}

	public static RadarTiles? ReadVanillaRadarTiles(string gtaRoot)
	{
		List<RadarLayer> list = new List<RadarLayer>();
		AddBase(list, gtaRoot, null, null, null, "map");
		if (list.Count != 0)
		{
			return new RadarTiles(list, Array.Empty<(string, byte[])>());
		}
		return null;
	}

	public static RadarTiles? ReadReduxRadarTiles(string gtaRoot, string patchZip)
	{
		try
		{
			Dictionary<string, ZipArchiveEntry> entries;
			using (ZipArchive zip = ZipFile.OpenRead(patchZip))
			{
				entries = ZipIndex(zip);
				List<RadarLayer> list = new List<RadarLayer>();
				List<(string, byte[])> list2 = new List<(string, byte[])>();
				byte[] array = Get("x64/levels/gta5/minimap.rpf");
				byte[] array2 = Get("common/data/levels/gta5/images.meta");
				string imagesMeta = ((array2 != null) ? Encoding.UTF8.GetString(array2) : null);
				byte[] spexRpf = (SpexRegistered(imagesMeta) ? Get("x64/levels/gta5/spexvector.rpf") : null);
				AddBase(list, gtaRoot, (array == null) ? null : new RadarLayer("redux", "minimap.rpf", array, OnlyMinimap: false), spexRpf, imagesMeta, "redux");
				list2.AddRange(LooseYdds(entries, "x64/levels/gta5/minimap.rpf/", onlyMinimap: false));
				byte[] array3 = Get("content.xml");
				if (array3 != null)
				{
					string contentXml = Encoding.UTF8.GetString(array3);
					foreach (string item in BigMapService.FindStreamedRpfsWithMinimap(contentXml, (string real) =>
					{
						byte[] array5 = Get(real);
						if (array5 != null)
						{
							return ListRootNames(array5, Path.GetFileName(real));
						}
						string prefix = real.TrimEnd('/') + "/";
						return (from k in entries.Keys.Where((string k) => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).Select((string k) =>
							{
								int length = prefix.Length;
								return k.Substring(length, k.Length - length);
							})
							where !k.Contains('/')
							select k).ToList();
					}))
					{
						if (HostEnabled(contentXml, item))
						{
							string text = ResolvePlatform(item);
							byte[] array4 = Get(text);
							if (array4 != null)
							{
								list.Add(new RadarLayer("redux", Path.GetFileName(text), array4, OnlyMinimap: true, item));
							}
							else
							{
								list2.AddRange(LooseYdds(entries, text.TrimEnd('/') + "/", onlyMinimap: true));
							}
						}
					}
				}
				return (list.Count == 0 && list2.Count == 0) ? null : new RadarTiles(list, list2);
			}
			byte[]? Get(string target)
			{
				if (!entries.TryGetValue(target, out ZipArchiveEntry value))
				{
					return null;
				}
				return ReadZip(value);
			}
		}
		catch
		{
			return null;
		}
	}

	public static byte[]? ReadReduxYmt(string patchZip, out bool zipOk)
	{
		zipOk = false;
		try
		{
			using ZipArchive zip = ZipFile.OpenRead(patchZip);
			zipOk = true;
			ZipArchiveEntry value;
			return ZipIndex(zip).TryGetValue("x64/data/tune/minimap.ymt", out value) ? ReadZip(value) : null;
		}
		catch
		{
			zipOk = false;
			return null;
		}
	}

	private static void AddBase(List<RadarLayer> layers, string gtaRoot, RadarLayer? map, byte[]? spexRpf, string? imagesMeta, string spexKind)
	{
		bool flag = spexRpf != null;
		if (!flag || imagesMeta == null || imagesMeta.Contains("minimap.rpf", StringComparison.OrdinalIgnoreCase))
		{
			if ((object)map != null)
			{
				layers.Add(map);
			}
			else
			{
				string text = Path.Combine(gtaRoot, "x64e.rpf");
				if (File.Exists(text))
				{
					byte[] array = ReadFromArchive(text, "x64e.rpf", "levels/gta5/minimap.rpf", raw: true);
					if (array != null)
					{
						layers.Add(new RadarLayer("vanilla", "minimap.rpf", array, OnlyMinimap: false));
					}
				}
			}
		}
		if (flag)
		{
			layers.Add(new RadarLayer(spexKind, "spexvector.rpf", spexRpf, OnlyMinimap: false));
		}
	}

	private static bool SpexRegistered(string? imagesMeta)
	{
		return imagesMeta?.Contains("spexvector", StringComparison.OrdinalIgnoreCase) ?? false;
	}

	private static bool HostEnabled(string contentXml, string host)
	{
		string needle = "update:/" + host;
		return contentXml.Split('\n').Any((string line) => line.Contains("<Item>", StringComparison.OrdinalIgnoreCase) && line.Contains(needle, StringComparison.OrdinalIgnoreCase));
	}

	private static string ResolvePlatform(string p)
	{
		return p.Replace("%PLATFORM%", "x64", StringComparison.OrdinalIgnoreCase);
	}

	private static IReadOnlyCollection<string>? ListRootNames(byte[] rpf, string name)
	{
		try
		{
			using MemoryStream stream = new MemoryStream(rpf, writable: false);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
			return (from f in rageArchiveWrapper.Root.GetFiles()
				select f.Name).ToList();
		}
		catch
		{
			return null;
		}
	}

	private static Dictionary<string, ZipArchiveEntry> ZipIndex(ZipArchive zip)
	{
		Dictionary<string, ZipArchiveEntry> dictionary = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
		foreach (ZipArchiveEntry entry in zip.Entries)
		{
			if (!entry.FullName.EndsWith('/'))
			{
				string text = entry.FullName.Replace('\\', '/');
				if (text.StartsWith("patch_files/", StringComparison.OrdinalIgnoreCase))
				{
					string text2 = text;
					int length = "patch_files/".Length;
					text = text2.Substring(length, text2.Length - length);
				}
				dictionary[Uri.UnescapeDataString(text)] = entry;
			}
		}
		return dictionary;
	}

	private static byte[] ReadZip(ZipArchiveEntry e)
	{
		using Stream stream = e.Open();
		using MemoryStream memoryStream = new MemoryStream();
		stream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	private static IEnumerable<(string, byte[])> LooseYdds(Dictionary<string, ZipArchiveEntry> entries, string prefix, bool onlyMinimap)
	{
		foreach (KeyValuePair<string, ZipArchiveEntry> entry in entries)
		{
			entry.Deconstruct(out var key, out var value);
			string text = key;
			ZipArchiveEntry e = value;
			if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
			{
				key = text;
				int length = prefix.Length;
				string text2 = key.Substring(length, key.Length - length);
				if (!text2.Contains('/') && text2.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase) && (!onlyMinimap || text2.StartsWith("minimap", StringComparison.OrdinalIgnoreCase)))
				{
					yield return (text2, ReadZip(e));
				}
			}
		}
	}

	public static bool ExportRadarGlb(RadarTiles tiles, string outputGlb)
	{
		string text = Path.Combine(Path.GetTempPath(), "MiamiGraphics", "radar_tiles_" + Guid.NewGuid().ToString("N"));
		try
		{
			Dictionary<string, YddFile> dictionary = new Dictionary<string, YddFile>(StringComparer.OrdinalIgnoreCase);
			int num = 0;
			foreach (RadarLayer layer in tiles.Layers)
			{
				string text2 = Path.Combine(text, num++.ToString(CultureInfo.InvariantCulture));
				Directory.CreateDirectory(text2);
				string text3 = Path.Combine(text2, layer.FileName);
				File.WriteAllBytes(text3, layer.Bytes);
				foreach (var (text4, value) in MinimapGlbExporter.LoadMapYdds(text3))
				{
					if (!layer.OnlyMinimap || text4.StartsWith("minimap", StringComparison.OrdinalIgnoreCase))
					{
						dictionary[text4] = value;
					}
				}
			}
			foreach (var (key, data) in tiles.Loose)
			{
				try
				{
					YddFile yddFile = new YddFile();
					yddFile.Load(data);
					dictionary[key] = yddFile;
				}
				catch
				{
				}
			}
			return dictionary.Count > 0 && MinimapGlbExporter.ExportLoadedYdds(dictionary.Select((KeyValuePair<string, YddFile> kv) => (Key: kv.Key, Value: kv.Value)), outputGlb);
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

	private static byte[]? ReadRaw(IArchiveDirectory root, string path, bool preferStream)
	{
		IArchiveFile archiveFile = FindFile(root, path);
		if (archiveFile == null)
		{
			return null;
		}
		using MemoryStream memoryStream = new MemoryStream();
		if (preferStream && archiveFile is IArchiveBinaryFile archiveBinaryFile)
		{
			using Stream stream = archiveBinaryFile.GetStream();
			stream.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
		try
		{
			archiveFile.Export(memoryStream);
			return memoryStream.ToArray();
		}
		catch when (archiveFile is IArchiveBinaryFile)
		{
			memoryStream.SetLength(0L);
			using Stream stream2 = ((IArchiveBinaryFile)archiveFile).GetStream();
			stream2.CopyTo(memoryStream);
			return memoryStream.ToArray();
		}
	}

	private static string? ReadText(IArchiveDirectory root, string path)
	{
		try
		{
			IArchiveFile archiveFile = FindFile(root, path);
			return (archiveFile == null) ? null : Encoding.UTF8.GetString(ContentXmlAnalyzer.GetRealFileBytes(archiveFile));
		}
		catch
		{
			return null;
		}
	}

	private static byte[]? ReadFromArchive(string rpfPath, string name, string internalPath, bool raw = false)
	{
		try
		{
			using FileStream stream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
			IArchiveFile archiveFile = FindFile(rageArchiveWrapper.Root, internalPath);
			if (archiveFile == null)
			{
				return null;
			}
			if (raw)
			{
				using (MemoryStream memoryStream = new MemoryStream())
				{
					archiveFile.Export(memoryStream);
					return memoryStream.ToArray();
				}
			}
			return ContentXmlAnalyzer.GetRealFileBytes(archiveFile);
		}
		catch
		{
			return null;
		}
	}

	private static IArchiveFile? FindFile(IArchiveDirectory root, string path)
	{
		string[] parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
		IArchiveDirectory archiveDirectory = root;
		int i;
		for (i = 0; i < parts.Length - 1; i++)
		{
			archiveDirectory = archiveDirectory.GetDirectories().FirstOrDefault((IArchiveDirectory d) => d.Name.Equals(parts[i], StringComparison.OrdinalIgnoreCase));
			if (archiveDirectory == null)
			{
				return null;
			}
		}
		return archiveDirectory.GetFiles().FirstOrDefault((IArchiveFile f) => f.Name.Equals(parts[^1], StringComparison.OrdinalIgnoreCase));
	}

	public static string Sha(byte[] bytes)
	{
		return Convert.ToHexString(SHA256.HashData(bytes));
	}
}
