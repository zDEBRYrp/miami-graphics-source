using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using RageLib.Archives;
using RageLib.GTA5.ArchiveWrappers;
using RageLib.GTA5.Cryptography;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;
using SharpGLTF.Schema2;

namespace MiamiGraphics.Core.Services;

public static class MinimapGlbExporter
{
	private static readonly string[] MapRpfNames = new string[2] { "minimap.rpf", "spexvector.rpf" };

	private static void Log(string s)
	{
		Console.WriteLine("[MAP→GLB] " + s);
	}

	public static Task<bool> ExportFromPackageAsync(string packageDir, string outputGlb)
	{
		return Task.Run(() => ExportFromPackage(packageDir, outputGlb));
	}

	public static bool ExportFromPackage(string packageDir, string outputGlb)
	{
		try
		{
			List<(string, YddFile)> list = new List<(string, YddFile)>();
			foreach (string item in Directory.EnumerateFiles(packageDir, "*.rpf", SearchOption.AllDirectories))
			{
				if (IsMapRpfName(Path.GetFileName(item)))
				{
					list.AddRange(LoadMapYdds(item));
				}
			}
			if (list.Count == 0)
			{
				foreach (string item2 in Directory.EnumerateFiles(packageDir, "*.ydd", SearchOption.AllDirectories))
				{
					YddFile yddFile = TryLoadYdd(Path.GetFileName(item2), File.ReadAllBytes(item2));
					if (yddFile != null)
					{
						list.Add((Path.GetFileName(item2), yddFile));
					}
				}
			}
			Log($"Найдено ydd: {list.Count}");
			if (list.Count == 0)
			{
				Log("ERROR: в пакете нет векторных тайлов (.ydd)");
				return false;
			}
			return ExportLoaded(list, outputGlb);
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("MAP→GLB EXCEPTION:");
			Console.WriteLine(ex.ToString());
			Console.ResetColor();
			return false;
		}
	}

	public static bool IsMapRpfName(string fileName)
	{
		return MapRpfNames.Contains(fileName, StringComparer.OrdinalIgnoreCase);
	}

	public static List<(string Name, YddFile Ydd)> LoadMapYdds(string rpfPath)
	{
		List<(string, YddFile)> list = new List<(string, YddFile)>();
		string fileName = Path.GetFileName(rpfPath);
		Log($"Читаю {fileName} ({new FileInfo(rpfPath).Length / 1024} KB)");
		try
		{
			using FileStream stream = new FileStream(rpfPath, FileMode.Open, FileAccess.Read, FileShare.Read);
			using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, fileName, leaveOpen: true);
			CollectYdds(rageArchiveWrapper.Root, list);
		}
		catch (Exception ex)
		{
			Log($"  RageLib не открыл {fileName}: {ex.GetType().Name}: {ex.Message} - пробую CodeWalker");
		}
		if (list.Count == 0)
		{
			CollectYddsSanitized(rpfPath, fileName, list);
		}
		if (list.Count == 0)
		{
			CollectYddsViaCodeWalker(rpfPath, list);
		}
		return list;
	}

	private static YddFile TryLoadYdd(string name, byte[] fullResourceBytes)
	{
		try
		{
			YddFile yddFile = new YddFile();
			yddFile.Load(fullResourceBytes);
			return yddFile;
		}
		catch (Exception ex)
		{
			Log($"  WARN: {name} не распарсился: {ex.GetType().Name}: {ex.Message}");
			return null;
		}
	}

	private static void CollectYddsSanitized(string rpfPath, string name, List<(string, YddFile)> ydds)
	{
		byte[] array;
		try
		{
			array = File.ReadAllBytes(rpfPath);
		}
		catch (Exception ex)
		{
			Log("  sanitize: не прочитался файл: " + ex.Message);
			return;
		}
		if (array.Length < 16)
		{
			return;
		}
		uint num = BitConverter.ToUInt32(array, 4);
		uint num2 = BitConverter.ToUInt32(array, 8);
		uint[] array2 = new uint[3] { 65535u, 1048575u, 16777215u };
		foreach (uint num3 in array2)
		{
			uint num4 = num2 & num3;
			if (num4 == num2 || 16 + 16L * (long)num + num4 > array.Length)
			{
				continue;
			}
			byte[] array3 = (byte[])array.Clone();
			BitConverter.GetBytes(num4).CopyTo(array3, 8);
			try
			{
				using MemoryStream stream = new MemoryStream(array3);
				using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, name, leaveOpen: true);
				int count = ydds.Count;
				CollectYdds(rageArchiveWrapper.Root, ydds);
				if (ydds.Count > count)
				{
					Log($"  sanitize: NamesLength 0x{num2:X8} → 0x{num4:X} - извлечено {ydds.Count - count} ydd");
					break;
				}
			}
			catch (Exception ex2)
			{
				Log($"  sanitize mask 0x{num3:X}: {ex2.GetType().Name}: {ex2.Message}");
			}
		}
	}

	private static void CollectYddsViaCodeWalker(string rpfPath, List<(string, YddFile)> ydds)
	{
		try
		{
			if (GTA5Keys.PC_NG_KEYS == null || GTA5Keys.PC_NG_KEYS.Length == 0)
			{
				GTA5Keys.PC_AES_KEY = GTA5Constants.PC_AES_KEY;
				GTA5Keys.PC_NG_KEYS = GTA5Constants.PC_NG_KEYS;
				GTA5Keys.PC_NG_DECRYPT_TABLES = GTA5Constants.PC_NG_DECRYPT_TABLES;
				GTA5Keys.PC_LUT = GTA5Constants.PC_LUT;
			}
			if (GTA5Keys.PC_AES_KEY == null)
			{
				Log("  CodeWalker fallback: ключи не загружены (GTA5Constants пуст) - пропуск");
				return;
			}
			RpfFile rpfFile = new RpfFile(rpfPath, Path.GetFileName(rpfPath));
			rpfFile.ScanStructure((string _) =>
			{
			}, (string e) =>
			{
				Log("  [cw scan] " + e);
			});
			Walk(rpfFile);
			Log($"  CodeWalker fallback: извлечено {ydds.Count} ydd");
		}
		catch (Exception ex)
		{
			Log("  CodeWalker fallback fail: " + ex.GetType().Name + ": " + ex.Message);
		}
		void Walk(RpfFile f)
		{
			if (f.AllEntries != null)
			{
				foreach (RpfEntry allEntry in f.AllEntries)
				{
					if (allEntry is RpfFileEntry { NameLower: { } nameLower } rpfFileEntry && nameLower.EndsWith(".ydd"))
					{
						try
						{
							YddFile file = RpfFile.GetFile<YddFile>(rpfFileEntry);
							Drawable[] array = file?.Drawables;
							if (array != null && array.Length > 0)
							{
								ydds.Add((rpfFileEntry.Name, file));
							}
						}
						catch (Exception ex2)
						{
							Log("  WARN: cw " + rpfFileEntry.Name + ": " + ex2.Message);
						}
					}
				}
			}
			if (f.Children != null)
			{
				foreach (RpfFile child in f.Children)
				{
					Walk(child);
				}
			}
		}
	}

	private static void CollectYdds(IArchiveDirectory dir, List<(string, YddFile)> ydds)
	{
		IArchiveFile[] files = dir.GetFiles();
		foreach (IArchiveFile archiveFile in files)
		{
			if (archiveFile.Name.EndsWith(".ydd", StringComparison.OrdinalIgnoreCase))
			{
				try
				{
					using MemoryStream memoryStream = new MemoryStream();
					archiveFile.Export(memoryStream);
					YddFile yddFile = TryLoadYdd(archiveFile.Name, memoryStream.ToArray());
					if (yddFile != null)
					{
						ydds.Add((archiveFile.Name, yddFile));
					}
				}
				catch (Exception ex)
				{
					Log("  WARN: export " + archiveFile.Name + " fail: " + ex.Message);
				}
			}
			else
			{
				if (!archiveFile.Name.EndsWith(".rpf", StringComparison.OrdinalIgnoreCase) || !(archiveFile is IArchiveBinaryFile archiveBinaryFile))
				{
					continue;
				}
				try
				{
					using Stream stream = archiveBinaryFile.GetStream();
					using RageArchiveWrapper7 rageArchiveWrapper = RageArchiveWrapper7.Open(stream, archiveBinaryFile.Name, leaveOpen: true);
					CollectYdds(rageArchiveWrapper.Root, ydds);
				}
				catch (Exception ex2)
				{
					Log("  WARN: nested " + archiveFile.Name + " не открылся: " + ex2.Message);
				}
			}
		}
		IArchiveDirectory[] directories = dir.GetDirectories();
		for (int i = 0; i < directories.Length; i++)
		{
			CollectYdds(directories[i], ydds);
		}
	}

	public static bool ExportFromYdds(IEnumerable<(string Name, byte[] Bytes)> ydds, string outputGlb)
	{
		List<(string, YddFile)> list = new List<(string, YddFile)>();
		foreach (var ydd in ydds)
		{
			string item = ydd.Name;
			byte[] item2 = ydd.Bytes;
			YddFile yddFile = TryLoadYdd(item, item2);
			if (yddFile != null)
			{
				list.Add((item, yddFile));
			}
		}
		return ExportLoaded(list, outputGlb);
	}

	public static bool ExportLoadedYdds(IEnumerable<(string Name, YddFile Ydd)> ydds, string outputGlb)
	{
		return ExportLoaded(ydds.ToList(), outputGlb);
	}

	private static bool ExportLoaded(List<(string Name, YddFile Ydd)> ydds, string outputGlb)
	{
		MaterialBuilder material = new MaterialBuilder("map").WithDoubleSide(enabled: true).WithUnlitShader().WithBaseColor(new Vector4(1f, 1f, 1f, 1f));
		MeshBuilder<VertexPosition, VertexColor1> meshBuilder = new MeshBuilder<VertexPosition, VertexColor1>("map");
		PrimitiveBuilder<MaterialBuilder, VertexPosition, VertexColor1, VertexEmpty> prim = meshBuilder.UsePrimitive(material);
		long verts = 0L;
		long tris = 0L;
		int num = 0;
		int num2 = 0;
		foreach (var ydd in ydds)
		{
			Drawable[] drawables = ydd.Ydd.Drawables;
			if (drawables == null || drawables.Length == 0)
			{
				continue;
			}
			num++;
			Drawable[] array = drawables;
			for (int i = 0; i < array.Length; i++)
			{
				DrawableModel[] array2 = array[i]?.DrawableModels?.High;
				if (array2 == null || array2.Length == 0)
				{
					continue;
				}
				num2++;
				DrawableModel[] array3 = array2;
				foreach (DrawableModel drawableModel in array3)
				{
					if (drawableModel?.Geometries == null)
					{
						continue;
					}
					DrawableGeometry[] geometries = drawableModel.Geometries;
					foreach (DrawableGeometry drawableGeometry in geometries)
					{
						VertexData vertexData = drawableGeometry?.VertexData;
						if (vertexData?.VertexBytes != null && drawableGeometry.IndexBuffer?.Indices != null)
						{
							AppendGeometry(prim, vertexData, drawableGeometry.IndexBuffer.Indices, ref verts, ref tris);
						}
					}
				}
			}
		}
		Log($"словарей={num} drawables={num2} вершин={verts} треугольников={tris}");
		if (tris == 0L)
		{
			Log("ERROR: нет геометрии");
			return false;
		}
		SceneBuilder sceneBuilder = new SceneBuilder();
		sceneBuilder.AddRigidMesh(meshBuilder, Matrix4x4.Identity);
		ModelRoot modelRoot = sceneBuilder.ToGltf2();
		Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outputGlb)) ?? ".");
		modelRoot.SaveGLB(outputGlb);
		Log($"✓ {outputGlb} ({(double)new FileInfo(outputGlb).Length / 1024.0 / 1024.0:F1} MB)");
		return true;
	}

	private static float SrgbToLinear(byte b)
	{
		float num = (float)(int)b / 255f;
		if (!(num <= 0.04045f))
		{
			return MathF.Pow((num + 0.055f) / 1.055f, 2.4f);
		}
		return num / 12.92f;
	}

	private static void AppendGeometry(PrimitiveBuilder<MaterialBuilder, VertexPosition, VertexColor1, VertexEmpty> prim, VertexData vd, ushort[] indices, ref long verts, ref long tris)
	{
		int vertexCount = vd.VertexCount;
		int vertexStride = vd.VertexStride;
		byte[] vertexBytes = vd.VertexBytes;
		VertexDeclaration info = vd.Info;
		int componentOffset = info.GetComponentOffset(0);
		VertexComponentType componentType = info.GetComponentType(0);
		if (componentOffset < 0)
		{
			return;
		}
		int num = -1;
		try
		{
			if (info.GetComponentType(4) != VertexComponentType.Nothing)
			{
				num = info.GetComponentOffset(4);
			}
		}
		catch
		{
		}
		Vector3[] array = new Vector3[vertexCount];
		Vector4[] array2 = new Vector4[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			int num2 = i * vertexStride + componentOffset;
			Vector3 vector;
			switch (componentType)
			{
			case VertexComponentType.Float3:
			case VertexComponentType.Float4:
				vector = new Vector3(BitConverter.ToSingle(vertexBytes, num2), BitConverter.ToSingle(vertexBytes, num2 + 4), BitConverter.ToSingle(vertexBytes, num2 + 8));
				break;
			case VertexComponentType.Half4:
				vector = new Vector3((float)BitConverter.ToHalf(vertexBytes, num2), (float)BitConverter.ToHalf(vertexBytes, num2 + 2), (float)BitConverter.ToHalf(vertexBytes, num2 + 4));
				break;
			default:
				vector = Vector3.Zero;
				break;
			}
			Vector3 vector2 = vector;
			array[i] = new Vector3(vector2.X, vector2.Z, 0f - vector2.Y);
			if (num >= 0)
			{
				int num3 = i * vertexStride + num;
				array2[i] = new Vector4(SrgbToLinear(vertexBytes[num3]), SrgbToLinear(vertexBytes[num3 + 1]), SrgbToLinear(vertexBytes[num3 + 2]), (float)(int)vertexBytes[num3 + 3] / 255f);
			}
			else
			{
				array2[i] = Vector4.One;
			}
		}
		for (int j = 0; j + 2 < indices.Length; j += 3)
		{
			int num4 = indices[j];
			int num5 = indices[j + 1];
			int num6 = indices[j + 2];
			if (num4 < vertexCount && num5 < vertexCount && num6 < vertexCount)
			{
				prim.AddTriangle((new VertexPosition(in array[num4]), new VertexColor1(array2[num4])), (new VertexPosition(in array[num5]), new VertexColor1(array2[num5])), (new VertexPosition(in array[num6]), new VertexColor1(array2[num6])));
			}
		}
		verts += vertexCount;
		tris += indices.Length / 3;
	}
}
