using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services;

namespace MiamiGraphics.Core.Gunsmith;

public sealed class TextureStudio
{
	private readonly string _extractRoot;

	private readonly string _glbCache;

	private readonly string _workRoot;

	private readonly object _gate = new object();

	internal static readonly JsonSerializerOptions AnimReqJson = new JsonSerializerOptions
	{
		IncludeFields = true
	};

	private static readonly JsonSerializerOptions GlassJson = new JsonSerializerOptions
	{
		WriteIndented = false
	};

	public const string PaletteBakedMarker = "_vanilla_palette.json";

	public const string GlowFileName = "_glow.json";

	public TextureStudio(string extractRoot, string glbCache, string workRoot)
	{
		_extractRoot = extractRoot;
		_glbCache = glbCache;
		_workRoot = workRoot;
		Directory.CreateDirectory(_workRoot);
	}

	public List<PackInfo> ListPacks()
	{
		List<PackInfo> list = new List<PackInfo>();
		if (!Directory.Exists(_extractRoot))
		{
			return list;
		}
		foreach (string item in from x in Directory.GetDirectories(_extractRoot)
			orderby x
			select x)
		{
			PackInfo packInfo = new PackInfo
			{
				Name = Path.GetFileName(item)
			};
			foreach (string item2 in from x in Directory.GetDirectories(item)
				orderby x
				select x)
			{
				string fileName = Path.GetFileName(item2);
				if (Directory.GetFiles(item2, "*.ydr").Length != 0)
				{
					packInfo.Guns.Add(new GunBrief
					{
						Name = fileName,
						Edited = Directory.Exists(WorkDir(packInfo.Name, fileName))
					});
				}
			}
			if (packInfo.Guns.Count > 0)
			{
				list.Add(packInfo);
			}
		}
		return list;
	}

	public GunDetail GetGunDetail(string pack, string gun)
	{
		lock (_gate)
		{
			string text = ActiveDir(pack, gun);
			string path = PickSourceYdr(text) ?? throw new FileNotFoundException(Loc.T("error.noYdrIn", ("dir", text)));
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(File.ReadAllBytes(path));
			Drawable drawable = ydrFile.Drawable;
			GunDetail gunDetail = new GunDetail
			{
				Pack = pack,
				Gun = gun,
				SourceYdr = Path.GetFileName(path),
				Edited = Directory.Exists(WorkDir(pack, gun)),
				Files = (from n in Directory.GetFiles(text).Select(Path.GetFileName)
					where n.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
					orderby n
					select n).ToList(),
				Bones = (drawable?.Skeleton?.Bones?.Items?.Length).GetValueOrDefault()
			};
			Bone[] array = drawable?.Skeleton?.Bones?.Items;
			if (array != null)
			{
				Bone[] array2 = array;
				foreach (Bone bone in array2)
				{
					if (!string.IsNullOrEmpty(bone?.Name))
					{
						gunDetail.BoneNames.Add(bone.Name);
					}
				}
			}
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in EnumerateResourceFiles(text))
			{
				Texture[] array3 = LoadDict(item)?.Textures?.data_items;
				if (array3 == null)
				{
					continue;
				}
				Texture[] array4 = array3;
				foreach (Texture texture in array4)
				{
					if (texture != null && texture.Name != null && hashSet.Add(texture.Name))
					{
						gunDetail.Textures.Add(new TexInfo
						{
							Name = texture.Name,
							Width = texture.Width,
							Height = texture.Height,
							Format = texture.Format.ToString(),
							Mips = texture.Levels,
							Source = Path.GetFileName(item)
						});
					}
				}
			}
			ShaderFX[] array5 = drawable?.ShaderGroup?.Shaders?.data_items;
			if (array5 != null)
			{
				for (int num2 = 0; num2 < array5.Length; num2++)
				{
					ShaderFX shaderFX = array5[num2];
					ShaderInfo shaderInfo = new ShaderInfo
					{
						Index = num2,
						Bucket = shaderFX.RenderBucket
					};
					ShaderParametersBlock parametersList = shaderFX.ParametersList;
					if (parametersList?.Parameters != null && parametersList.Hashes != null)
					{
						for (int num3 = 0; num3 < parametersList.Parameters.Length; num3++)
						{
							if (parametersList.Parameters[num3]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
							{
								string text2 = parametersList.Hashes[num3].ToString().ToLowerInvariant();
								if (shaderInfo.Diffuse == null && text2.Contains("diffuse"))
								{
									shaderInfo.Diffuse = textureBase.Name;
								}
								else if (shaderInfo.Normal == null && (text2.Contains("bump") || text2.Contains("normal")))
								{
									shaderInfo.Normal = textureBase.Name;
								}
								else if (shaderInfo.Spec == null && text2.Contains("spec"))
								{
									shaderInfo.Spec = textureBase.Name;
								}
								ShaderInfo shaderInfo2 = shaderInfo;
								if (shaderInfo2.Diffuse == null)
								{
									string text3 = (shaderInfo2.Diffuse = textureBase.Name);
								}
							}
						}
					}
					gunDetail.Shaders.Add(shaderInfo);
				}
			}
			DrawableModel[] array6 = drawable?.DrawableModels?.High;
			if (array6 != null)
			{
				DrawableModel[] array7 = array6;
				foreach (DrawableModel drawableModel in array7)
				{
					if (drawableModel?.Geometries != null)
					{
						DrawableGeometry[] geometries = drawableModel.Geometries;
						foreach (DrawableGeometry drawableGeometry in geometries)
						{
							gunDetail.Geoms++;
							gunDetail.Verts += drawableGeometry.VertexData?.VertexCount ?? 0;
						}
					}
				}
			}
			gunDetail.Glass = ReadGlass(text);
			gunDetail.Glow = ReadGlow(text);
			gunDetail.UvSplit = UvSplitService.ReadMarker(text);
			return gunDetail;
		}
	}

	public string GetGlbPath(string pack, string gun)
	{
		lock (_gate)
		{
			string text = WorkDir(pack, gun);
			if (Directory.Exists(text))
			{
				string text2 = Path.Combine(text, "_preview.glb");
				if (IsPreviewStale(text, text2))
				{
					BuildGlb(text, text2);
				}
				return text2;
			}
			string text3 = Path.Combine(_glbCache, pack, gun + ".glb");
			if (File.Exists(text3))
			{
				return text3;
			}
			Directory.CreateDirectory(Path.GetDirectoryName(text3));
			BuildGlb(OrigDir(pack, gun), text3);
			return text3;
		}
	}

	public string GetGameLikeGlbPath(string pack, string gun)
	{
		lock (_gate)
		{
			string text = WorkDir(pack, gun);
			if (!Directory.Exists(text))
			{
				return GetGlbPathNoLock(pack, gun);
			}
			string text2 = Path.Combine(text, "_preview_game.glb");
			if (IsPreviewStale(text, text2, includeGameLayers: true))
			{
				BuildWorkGlb(text, text2);
			}
			return text2;
		}
	}

	private string GetGlbPathNoLock(string pack, string gun)
	{
		string text = Path.Combine(_glbCache, pack, gun + ".glb");
		if (File.Exists(text))
		{
			return text;
		}
		Directory.CreateDirectory(Path.GetDirectoryName(text));
		BuildGlb(OrigDir(pack, gun), text);
		return text;
	}

	private static bool IsPreviewStale(string workDir, string glbPath)
	{
		return IsPreviewStale(workDir, glbPath, includeGameLayers: false);
	}

	private static bool IsPreviewStale(string workDir, string glbPath, bool includeGameLayers)
	{
		if (!File.Exists(glbPath))
		{
			return true;
		}
		DateTime lastWriteTimeUtc = File.GetLastWriteTimeUtc(glbPath);
		foreach (string item in EnumerateResourceFiles(workDir))
		{
			if (File.GetLastWriteTimeUtc(item) > lastWriteTimeUtc)
			{
				return true;
			}
		}
		if (!includeGameLayers)
		{
			return false;
		}
		string path = Path.Combine(workDir, "_glass.json");
		if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > lastWriteTimeUtc)
		{
			return true;
		}
		string path2 = Path.Combine(workDir, "_glow.json");
		if (File.Exists(path2) && File.GetLastWriteTimeUtc(path2) > lastWriteTimeUtc)
		{
			return true;
		}
		string path3 = Path.Combine(workDir, "_anim");
		if (Directory.Exists(path3))
		{
			string[] files = Directory.GetFiles(path3);
			for (int i = 0; i < files.Length; i++)
			{
				if (File.GetLastWriteTimeUtc(files[i]) > lastWriteTimeUtc)
				{
					return true;
				}
			}
		}
		return false;
	}

	private void BuildWorkGlb(string workDir, string outGlb)
	{
		GlassState glassState = ReadGlass(workDir);
		GlowState glowState = ReadGlow(workDir);
		string text = FindAnimDetailYdr(workDir);
		if (!glassState.Any && !glowState.Any && text == null)
		{
			BuildGlb(workDir, outGlb);
			return;
		}
		string text2 = Path.Combine(Path.GetTempPath(), "mg_glbprev_" + Guid.NewGuid().ToString("N").Substring(0, 8));
		Directory.CreateDirectory(text2);
		try
		{
			foreach (string item in EnumerateResourceFiles(workDir))
			{
				byte[] bytes = File.ReadAllBytes(item);
				if (glassState.Any)
				{
					try
					{
						byte[] array = (item.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) ? GlassService.TransformYdr(bytes, glassState) : GlassService.TransformYtd(bytes, glassState));
						if (array != null)
						{
							bytes = array;
						}
					}
					catch
					{
					}
				}
				bytes = ApplyGlow(item, bytes, glowState);
				File.WriteAllBytes(Path.Combine(text2, Path.GetFileName(item)), bytes);
			}
			BuildGlb(text2, outGlb, text, (text == null) ? null : BuildAnimTag(workDir));
		}
		finally
		{
			try
			{
				Directory.Delete(text2, recursive: true);
			}
			catch
			{
			}
		}
	}

	private static string FindAnimDetailYdr(string workDir)
	{
		string path = Path.Combine(workDir, "_anim");
		if (!Directory.Exists(path))
		{
			return null;
		}
		return Directory.GetFiles(path, "*.ydr").FirstOrDefault();
	}

	private static string BuildAnimTag(string workDir)
	{
		try
		{
			string path = Path.Combine(workDir, "_anim", "_request.json");
			if (!File.Exists(path))
			{
				return null;
			}
			AnimatedDetailService.GenRequest genRequest = JsonSerializer.Deserialize<AnimatedDetailService.GenRequest>(File.ReadAllBytes(path), AnimReqJson);
			if (genRequest == null)
			{
				return null;
			}
			string value = (string.IsNullOrWhiteSpace(genRequest.AnimMode) ? "uv" : genRequest.AnimMode.Trim().ToLowerInvariant());
			return $"MGANIM~{value}~{F(genRequest.ScrollU)}~{F(genRequest.ScrollV)}~{F(genRequest.PeriodSec)}~{F(genRequest.AxisX)}~{F(genRequest.AxisY)}~{F(genRequest.AxisZ)}~{F(genRequest.AmplitudeDeg)}";
		}
		catch
		{
			return null;
		}
		static string F(float v)
		{
			return v.ToString("0.###", CultureInfo.InvariantCulture);
		}
	}

	private static void BuildGlb(string gunDir, string outGlb, string extraYdr = null, string animTag = null)
	{
		string text = PickSourceYdr(gunDir) ?? throw new FileNotFoundException(Loc.T("error.noYdrIn", ("dir", gunDir)));
		List<string> externalYtdPaths = (from p in Directory.GetFiles(gunDir, "*.ytd")
			orderby IsHiVariant(p) ? 1 : 0
			select p).ToList();
		List<string> extraYdrPaths = (string.IsNullOrEmpty(extraYdr) ? null : new List<string> { extraYdr });
		bool skipPaletteBake = File.Exists(Path.Combine(gunDir, "_vanilla_palette.json"));
		if (!YdrToGltfConverter.ConvertAsync(text, outGlb, externalYtdPaths, extraYdrPaths, animTag, skipPaletteBake).GetAwaiter().GetResult() || !File.Exists(outGlb))
		{
			throw new InvalidOperationException(Loc.T("error.glbConvertFailed", ("file", text)));
		}
	}

	public UvSplitService.Result EnsureUvSplit(string pack, string gun, Action<string> log = null)
	{
		lock (_gate)
		{
			string text = ActiveDir(pack, gun);
			if (!Directory.Exists(text))
			{
				return null;
			}
			if (UvSplitService.HasMarker(text))
			{
				return UvSplitService.ReadMarker(text);
			}
			UvSplitService.Result result = UvSplitService.Apply(text, log);
			if (result.Changed && text == OrigDir(pack, gun))
			{
				try
				{
					File.Delete(Path.Combine(_glbCache, pack, gun + ".glb"));
				}
				catch
				{
				}
			}
			return result;
		}
	}

	public UvSplitService.Result AnalyzeUvSplit(string pack, string gun)
	{
		lock (_gate)
		{
			return UvSplitService.Analyze(ActiveDir(pack, gun));
		}
	}

	public byte[] GetTexturePng(string pack, string gun, string name, int? size = null)
	{
		lock (_gate)
		{
			foreach (string item in EnumerateResourceFiles(ActiveDir(pack, gun)))
			{
				Texture texture = FindTexture(LoadDict(item), name);
				if (texture != null)
				{
					byte[] array = TextureCodec.ToPng(texture);
					return (size.HasValue && size.GetValueOrDefault() > 0) ? TextureCodec.ResizePng(array, size.Value) : array;
				}
			}
			throw new FileNotFoundException(Loc.T("error.textureNotFoundInGun", ("name", name), ("pack", pack), ("gun", gun)));
		}
	}

	public static int BakeVanillaPalettes(string gunDir)
	{
		Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
		string[] files = Directory.GetFiles(gunDir, "*.ydr");
		foreach (string path in files)
		{
			Drawable drawable;
			try
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(File.ReadAllBytes(path));
				drawable = ydrFile.Drawable;
			}
			catch
			{
				continue;
			}
			ShaderFX[] array = drawable?.ShaderGroup?.Shaders?.data_items;
			if (array == null)
			{
				continue;
			}
			ShaderFX[] array2 = array;
			for (int j = 0; j < array2.Length; j++)
			{
				ShaderParametersBlock shaderParametersBlock = array2[j]?.ParametersList;
				if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
				{
					continue;
				}
				string text = null;
				string text2 = null;
				for (int k = 0; k < shaderParametersBlock.Parameters.Length; k++)
				{
					if (!(shaderParametersBlock.Parameters[k]?.Data is TextureBase textureBase) || string.IsNullOrEmpty(textureBase.Name))
					{
						continue;
					}
					string text3 = shaderParametersBlock.Hashes[k].ToString().ToLowerInvariant();
					if (textureBase.Name.EndsWith("pal", StringComparison.OrdinalIgnoreCase))
					{
						if (text2 == null)
						{
							text2 = textureBase.Name;
						}
					}
					else if (text3.Contains("diffuse") && text == null)
					{
						text = textureBase.Name;
					}
				}
				if (text != null && text2 != null && !dictionary.ContainsKey(text))
				{
					dictionary[text] = text2;
				}
			}
		}
		if (dictionary.Count == 0)
		{
			return 0;
		}
		int num = 0;
		Dictionary<string, byte[]> dictionary2 = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		string key2;
		foreach (KeyValuePair<string, string> item10 in dictionary)
		{
			item10.Deconstruct(out var key, out key2);
			string text4 = key;
			string name = key2;
			byte[] array3 = ReadPng(text4);
			byte[] array4 = ReadPng(name);
			if (array3 != null && array4 != null)
			{
				try
				{
					dictionary2[text4] = YdrToGltfConverter.BakePaletteTint(array3, array4, 0);
					num++;
				}
				catch
				{
				}
			}
		}
		if (num == 0)
		{
			return 0;
		}
		foreach (string item11 in dictionary.Values.Distinct(StringComparer.OrdinalIgnoreCase))
		{
			byte[] array5 = ReadPng(item11);
			if (array5 == null)
			{
				continue;
			}
			(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(array5);
			byte[] item = tuple.Bgra;
			int item2 = tuple.Width;
			int item3 = tuple.Height;
			for (int l = 0; l < item.Length; l++)
			{
				item[l] = byte.MaxValue;
			}
			using MemoryStream memoryStream = new MemoryStream();
			using (Bitmap bitmap = new Bitmap(item2, item3, PixelFormat.Format32bppArgb))
			{
				Rectangle rect = new Rectangle(0, 0, item2, item3);
				BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
				Marshal.Copy(item, 0, bitmapData.Scan0, item.Length);
				bitmap.UnlockBits(bitmapData);
				bitmap.Save(memoryStream, ImageFormat.Png);
			}
			dictionary2[item11] = memoryStream.ToArray();
		}
		List<(string, byte[])> list = new List<(string, byte[])>();
		foreach (string item12 in EnumerateResourceFiles(gunDir))
		{
			bool flag = false;
			byte[] value;
			if (item12.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				YdrFile ydrFile2 = new YdrFile();
				ydrFile2.Load(File.ReadAllBytes(item12));
				foreach (KeyValuePair<string, byte[]> item13 in dictionary2)
				{
					item13.Deconstruct(out key2, out value);
					string name2 = key2;
					(byte[] Bgra, int Width, int Height) tuple2 = TextureCodec.PngToBgra(value);
					byte[] item4 = tuple2.Bgra;
					int item5 = tuple2.Width;
					int item6 = tuple2.Height;
					flag |= MutateTexture(ydrFile2.Drawable?.ShaderGroup?.TextureDictionary, name2, item4, item5, item6);
				}
				if (flag)
				{
					list.Add((item12, ydrFile2.Save()));
				}
				continue;
			}
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(File.ReadAllBytes(item12));
			foreach (KeyValuePair<string, byte[]> item14 in dictionary2)
			{
				item14.Deconstruct(out key2, out value);
				string name3 = key2;
				(byte[] Bgra, int Width, int Height) tuple3 = TextureCodec.PngToBgra(value);
				byte[] item7 = tuple3.Bgra;
				int item8 = tuple3.Width;
				int item9 = tuple3.Height;
				flag |= MutateTexture(ytdFile.TextureDict, name3, item7, item8, item9);
			}
			if (flag)
			{
				list.Add((item12, ytdFile.Save()));
			}
		}
		foreach (var (path2, bytes) in list)
		{
			File.WriteAllBytes(path2, bytes);
		}
		File.WriteAllText(Path.Combine(gunDir, "_vanilla_palette.json"), JsonSerializer.Serialize(new
		{
			baked = dictionary.Keys.ToArray(),
			palettes = dictionary.Values.Distinct().ToArray()
		}));
		return num;
		byte[] ReadPng(string name4)
		{
			foreach (string item15 in EnumerateResourceFiles(gunDir))
			{
				Texture texture = FindTexture(LoadDict(item15), name4);
				if (texture != null)
				{
					return TextureCodec.ToPng(texture);
				}
			}
			return null;
		}
	}

	public ReplaceResult ReplaceTexture(string pack, string gun, string name, byte[] pngBytes)
	{
		ReplaceResult replaceResult;
		lock (_gate)
		{
			(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(pngBytes);
			byte[] item = tuple.Bgra;
			int item2 = tuple.Width;
			int item3 = tuple.Height;
			string text = EnsureWorkCopy(pack, gun);
			List<(string, byte[])> list = new List<(string, byte[])>();
			foreach (string item4 in EnumerateResourceFiles(text))
			{
				if (item4.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
				{
					YdrFile ydrFile = new YdrFile();
					ydrFile.Load(File.ReadAllBytes(item4));
					if (MutateTexture(ydrFile.Drawable?.ShaderGroup?.TextureDictionary, name, item, item2, item3))
					{
						list.Add((item4, ydrFile.Save()));
					}
				}
				else
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(File.ReadAllBytes(item4));
					if (MutateTexture(ytdFile.TextureDict, name, item, item2, item3))
					{
						list.Add((item4, ytdFile.Save()));
					}
				}
			}
			if (list.Count == 0)
			{
				replaceResult = new ReplaceResult();
				replaceResult.Ok = false;
				replaceResult.Error = Loc.T("error.textureNotFoundAnywhere", ("name", name));
				replaceResult = replaceResult;
			}
			else
			{
				List<string> list2 = new List<string>();
				foreach (var (path, bytes) in list)
				{
					File.WriteAllBytes(path, bytes);
					list2.Add(Path.GetFileName(path));
				}
				string outGlb = Path.Combine(text, "_preview.glb");
				BuildGlb(text, outGlb);
				replaceResult = new ReplaceResult
				{
					Ok = true,
					Patched = list2,
					Width = item2,
					Height = item3
				};
			}
		}
		return replaceResult;
	}

	public ReplaceResult Attach(string pack, string gun, byte[] png, string kind, float px, float py, float pz, float nx, float ny, float nz, float size, float depthFrac, string name, bool glbSpace = true, bool stand = false, float rotDeg = 0f)
	{
		lock (_gate)
		{
			string text = EnsureWorkCopy(pack, gun);
			List<string> list = (string.Equals(kind, "pendant", StringComparison.OrdinalIgnoreCase) ? AccessoryService.AttachPendant(text, png, px, py, pz, nx, ny, nz, size, depthFrac, name, glbSpace, stand, rotDeg) : AccessoryService.AttachQuad(text, png, px, py, pz, nx, ny, nz, size, name, glbSpace));
			if (list.Count == 0)
			{
				return new ReplaceResult
				{
					Ok = false,
					Error = Loc.T("error.noSuitableYdr")
				};
			}
			string outGlb = Path.Combine(text, "_preview.glb");
			BuildGlb(text, outGlb);
			return new ReplaceResult
			{
				Ok = true,
				Patched = list
			};
		}
	}

	public ReplaceResult AttachRawMesh(string pack, string gun, byte[] png, float[] pos, float[] nrm, float[] uv, int[] idx, string name)
	{
		lock (_gate)
		{
			string text = EnsureWorkCopy(pack, gun);
			List<string> list = AccessoryService.AttachRawMesh(text, png, pos, nrm, uv, idx, name);
			if (list.Count == 0)
			{
				return new ReplaceResult
				{
					Ok = false,
					Error = Loc.T("error.noSuitableYdr")
				};
			}
			BuildGlb(text, Path.Combine(text, "_preview.glb"));
			return new ReplaceResult
			{
				Ok = true,
				Patched = list
			};
		}
	}

	public List<string> ListAccessories(string pack, string gun)
	{
		lock (_gate)
		{
			return AccessoryService.ListAccessories(ActiveDir(pack, gun));
		}
	}

	public ReplaceResult RemoveAccessory(string pack, string gun, string name)
	{
		ReplaceResult replaceResult;
		lock (_gate)
		{
			string text = EnsureWorkCopy(pack, gun);
			List<string> list = AccessoryService.RemoveAccessory(text, name);
			if (list.Count == 0)
			{
				replaceResult = new ReplaceResult();
				replaceResult.Ok = false;
				replaceResult.Error = Loc.T("error.model3dNotFound", ("name", name));
				replaceResult = replaceResult;
			}
			else
			{
				BuildGlb(text, Path.Combine(text, "_preview.glb"));
				replaceResult = new ReplaceResult
				{
					Ok = true,
					Patched = list
				};
			}
		}
		return replaceResult;
	}

	public ReplaceResult RemoveParts(string pack, string gun, IReadOnlyCollection<int> meshIdx)
	{
		lock (_gate)
		{
			string text = EnsureWorkCopy(pack, gun);
			string sourceYdr = PickSourceYdr(text) ?? throw new FileNotFoundException(Loc.T("error.noYdrIn", ("dir", text)));
			List<string> list = AccessoryService.RemoveParts(text, sourceYdr, meshIdx);
			if (list.Count == 0)
			{
				return new ReplaceResult
				{
					Ok = false,
					Error = Loc.T("error.gunPartNotFound")
				};
			}
			BuildGlb(text, Path.Combine(text, "_preview.glb"));
			return new ReplaceResult
			{
				Ok = true,
				Patched = list
			};
		}
	}

	public AnimatedDetailService.GenResult GenerateAnimatedDetail(string pack, string gun, AnimatedDetailService.GenRequest req)
	{
		lock (_gate)
		{
			string text = EnsureWorkCopy(pack, gun);
			if (string.IsNullOrWhiteSpace(req.WeaponModel))
			{
				string text2 = PickSourceYdr(text);
				if (text2 != null)
				{
					string text3 = Path.GetFileNameWithoutExtension(text2);
					if (text3.EndsWith("_hi", StringComparison.OrdinalIgnoreCase))
					{
						string text4 = text3;
						text3 = text4.Substring(0, text4.Length - 3);
					}
					req.WeaponModel = text3;
				}
			}
			string text5 = Path.Combine(text, "_anim");
			AnimatedDetailService.GenResult result = AnimatedDetailService.Generate(text5, req);
			try
			{
				File.WriteAllText(Path.Combine(text5, "_request.json"), JsonSerializer.Serialize(req, AnimReqJson), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			}
			catch
			{
			}
			return result;
		}
	}

	public string GetAnimFilePath(string pack, string gun, string file)
	{
		lock (_gate)
		{
			string fileName = Path.GetFileName(Sanitize(file));
			string text = Path.Combine(WorkDir(pack, gun), "_anim", fileName);
			if (!File.Exists(text))
			{
				throw new FileNotFoundException(Loc.T("error.animFileMissing", ("file", fileName)));
			}
			return text;
		}
	}

	public object Reset(string pack, string gun)
	{
		lock (_gate)
		{
			string path = WorkDir(pack, gun);
			if (Directory.Exists(path))
			{
				Directory.Delete(path, recursive: true);
			}
			return new
			{
				ok = true
			};
		}
	}

	public object ExportInfo(string pack, string gun)
	{
		lock (_gate)
		{
			string text = WorkDir(pack, gun);
			if (!Directory.Exists(text))
			{
				return new
				{
					ok = false,
					error = Loc.T("error.noEdits")
				};
			}
			List<string> files = (from f in Directory.GetFiles(text)
				where !f.EndsWith(".glb", StringComparison.OrdinalIgnoreCase)
				select f).Select(Path.GetFileName).ToList();
			return new
			{
				ok = true,
				dir = text,
				files = files
			};
		}
	}

	public GlassState SetGlass(string pack, string gun, string[] texNames, bool on, float opacity, string color)
	{
		lock (_gate)
		{
			string dir = EnsureWorkCopy(pack, gun);
			GlassState glassState = ReadGlass(dir);
			string[] array = texNames ?? Array.Empty<string>();
			foreach (string text in array)
			{
				if (!string.IsNullOrWhiteSpace(text))
				{
					if (on)
					{
						glassState.Textures[text] = new GlassTex
						{
							Opacity = opacity,
							Color = (color ?? "#7fdfff")
						};
					}
					else
					{
						glassState.Textures.Remove(text);
					}
				}
			}
			WriteGlass(dir, glassState);
			return glassState;
		}
	}

	public GlassState GetGlassState(string pack, string gun)
	{
		lock (_gate)
		{
			return ReadGlass(ActiveDir(pack, gun));
		}
	}

	public Dictionary<string, byte[]> BuildInstallFiles(string pack, string gun)
	{
		lock (_gate)
		{
			string dir = ActiveDir(pack, gun);
			GlassState glassState = ReadGlass(dir);
			GlowState glow = ReadGlow(dir);
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
			foreach (string item in EnumerateResourceFiles(dir))
			{
				byte[] bytes = File.ReadAllBytes(item);
				if (glassState.Any)
				{
					try
					{
						byte[] array = (item.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) ? GlassService.TransformYdr(bytes, glassState) : GlassService.TransformYtd(bytes, glassState));
						if (array != null)
						{
							bytes = array;
						}
					}
					catch
					{
					}
				}
				bytes = ApplyGlow(item, bytes, glow);
				dictionary[Path.GetFileName(item)] = bytes;
			}
			return dictionary;
		}
	}

	public void SaveLayers(string pack, string gun, string name, byte[] json)
	{
		lock (_gate)
		{
			string text = WorkDir(pack, gun);
			var (path, path2) = LayerFiles(text, name);
			if (json == null || json.Length == 0 || !Directory.Exists(text))
			{
				try
				{
					File.Delete(path);
					File.Delete(path2);
					return;
				}
				catch
				{
					return;
				}
			}
			string contents = TextureFingerprint(text, name) ?? throw new FileNotFoundException(Loc.T("error.textureNotFoundInGun", ("name", name), ("pack", pack), ("gun", gun)));
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, json);
			File.WriteAllText(path2, contents);
		}
	}

	public byte[] GetLayers(string pack, string gun, string name)
	{
		lock (_gate)
		{
			string text = WorkDir(pack, gun);
			var (path, path2) = LayerFiles(text, name);
			if (!File.Exists(path) || !File.Exists(path2))
			{
				return null;
			}
			if (!string.Equals(File.ReadAllText(path2).Trim(), TextureFingerprint(text, name), StringComparison.Ordinal))
			{
				return null;
			}
			return File.ReadAllBytes(path);
		}
	}

	private static (string Json, string Fp) LayerFiles(string work, string name)
	{
		string text = ((!string.IsNullOrEmpty(name) && name.Length <= 120 && name.All((char c) =>
		{
			bool flag = char.IsAsciiLetterOrDigit(c);
			if (!flag)
			{
				bool flag2 = ((c == '-' || c == '.' || c == '_') ? true : false);
				flag = flag2;
			}
			return flag;
		}) && !name.Contains("..")) ? name.ToLowerInvariant() : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name ?? ""))).ToLowerInvariant());
		string path = Path.Combine(work, "_layers");
		return (Json: Path.Combine(path, text + ".json"), Fp: Path.Combine(path, text + ".fp"));
	}

	private static string TextureFingerprint(string dir, string name)
	{
		if (!Directory.Exists(dir))
		{
			return null;
		}
		foreach (string item in EnumerateResourceFiles(dir))
		{
			Texture texture = FindTexture(LoadDict(item), name);
			if (texture != null)
			{
				byte[] source = texture.Data?.FullData ?? Array.Empty<byte>();
				return $"{texture.Width}x{texture.Height}:{texture.Format}:{Convert.ToHexString(SHA256.HashData(source))}";
			}
		}
		return null;
	}

	private static GlassState ReadGlass(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "_glass.json");
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<GlassState>(File.ReadAllText(path)) ?? new GlassState();
			}
		}
		catch
		{
		}
		return new GlassState();
	}

	private static void WriteGlass(string dir, GlassState st)
	{
		string path = Path.Combine(dir, "_glass.json");
		if (st == null || !st.Any)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				return;
			}
			catch
			{
				return;
			}
		}
		File.WriteAllText(path, JsonSerializer.Serialize(st, GlassJson));
	}

	private string OrigDir(string pack, string gun)
	{
		return Path.Combine(_extractRoot, Sanitize(pack), Sanitize(gun));
	}

	private string WorkDir(string pack, string gun)
	{
		return Path.Combine(_workRoot, Sanitize(pack), Sanitize(gun));
	}

	private string ActiveDir(string pack, string gun)
	{
		string text = WorkDir(pack, gun);
		if (!Directory.Exists(text))
		{
			return OrigDir(pack, gun);
		}
		return text;
	}

	private string EnsureWorkCopy(string pack, string gun)
	{
		string text = WorkDir(pack, gun);
		if (!Directory.Exists(text))
		{
			string text2 = OrigDir(pack, gun);
			Directory.CreateDirectory(text);
			string[] files = Directory.GetFiles(text2);
			foreach (string text3 in files)
			{
				if (!text3.EndsWith("_summary.json", StringComparison.OrdinalIgnoreCase))
				{
					File.Copy(text3, Path.Combine(text, Path.GetFileName(text3)), overwrite: true);
				}
			}
			string path = Path.Combine(text2, "_anim");
			if (Directory.Exists(path))
			{
				string text4 = Path.Combine(text, "_anim");
				Directory.CreateDirectory(text4);
				files = Directory.GetFiles(path);
				foreach (string text5 in files)
				{
					File.Copy(text5, Path.Combine(text4, Path.GetFileName(text5)), overwrite: true);
				}
			}
		}
		return text;
	}

	private static string Sanitize(string part)
	{
		if (string.IsNullOrWhiteSpace(part) || part.Contains("..") || part.Contains('/') || part.Contains('\\') || part.Contains(':'))
		{
			throw new ArgumentException(Loc.T("error.invalidName", ("name", part)));
		}
		return part;
	}

	private static bool IsHiVariant(string path)
	{
		string fileNameWithoutExtension = Path.GetFileNameWithoutExtension(path);
		if (!fileNameWithoutExtension.EndsWith("_hi", StringComparison.OrdinalIgnoreCase))
		{
			return fileNameWithoutExtension.EndsWith("+hi", StringComparison.OrdinalIgnoreCase);
		}
		return true;
	}

	private static IEnumerable<string> EnumerateResourceFiles(string dir)
	{
		return from f in Directory.GetFiles(dir)
			where f.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase)
			orderby (!IsHiVariant(f)) ? 1 : 0, f
			select f;
	}

	public static string PickSourceYdr(string dir)
	{
		string[] files = Directory.GetFiles(dir, "*.ydr");
		return files.FirstOrDefault((string f) =>
		{
			string text = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
			return text.EndsWith("_hi") && !text.Contains("_mag") && !text.Contains("_sight");
		}) ?? files.FirstOrDefault((string f) =>
		{
			string text = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
			return !text.EndsWith("_hi") && !text.Contains("_mag") && !text.Contains("_sight");
		}) ?? files.FirstOrDefault();
	}

	private static TextureDictionary LoadDict(string file)
	{
		try
		{
			if (file.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
			{
				YdrFile ydrFile = new YdrFile();
				ydrFile.Load(File.ReadAllBytes(file));
				return ydrFile.Drawable?.ShaderGroup?.TextureDictionary;
			}
			YtdFile ytdFile = new YtdFile();
			ytdFile.Load(File.ReadAllBytes(file));
			return ytdFile.TextureDict;
		}
		catch
		{
			return null;
		}
	}

	private static Texture FindTexture(TextureDictionary td, string name)
	{
		return td?.Textures?.data_items?.FirstOrDefault((Texture t) => string.Equals(t?.Name, name, StringComparison.OrdinalIgnoreCase));
	}

	private static bool MutateTexture(TextureDictionary td, string name, byte[] bgra, int w, int h)
	{
		Texture texture = FindTexture(td, name);
		if (texture == null)
		{
			return false;
		}
		texture.Width = (ushort)w;
		texture.Height = (ushort)h;
		texture.Depth = 1;
		texture.Stride = (ushort)(w * 4);
		texture.Format = TextureFormat.D3DFMT_A8R8G8B8;
		texture.Levels = 1;
		texture.Data = new TextureData
		{
			FullData = bgra
		};
		return true;
	}

	public GlowState SetGlow(string pack, string gun, string[] texNames, GlowMode mode, float intensity)
	{
		lock (_gate)
		{
			string dir = EnsureWorkCopy(pack, gun);
			GlowState glowState = ReadGlow(dir);
			string[] array = texNames ?? Array.Empty<string>();
			foreach (string text in array)
			{
				if (!string.IsNullOrWhiteSpace(text) && text.Length <= 128)
				{
					if (mode == GlowMode.Off)
					{
						glowState.Textures.Remove(text);
					}
					else if (glowState.Textures.ContainsKey(text) || glowState.Textures.Count < 32)
					{
						glowState.Textures[text] = new GlowTex
						{
							Mode = mode,
							Intensity = GlowService.ClampIntensity(intensity)
						};
					}
				}
			}
			WriteGlow(dir, glowState);
			return glowState;
		}
	}

	public GlowState GetGlowState(string pack, string gun)
	{
		lock (_gate)
		{
			return ReadGlow(ActiveDir(pack, gun));
		}
	}

	public static byte[] ApplyGlow(string file, byte[] bytes, GlowState glow)
	{
		if (glow == null || !glow.Any || !file.EndsWith(".ydr", StringComparison.OrdinalIgnoreCase))
		{
			return bytes;
		}
		try
		{
			return GlowService.TransformYdr(bytes, glow) ?? bytes;
		}
		catch
		{
			return bytes;
		}
	}

	public static GlowState ReadGlow(string dir)
	{
		try
		{
			string path = Path.Combine(dir, "_glow.json");
			if (File.Exists(path))
			{
				return JsonSerializer.Deserialize<GlowState>(File.ReadAllText(path)) ?? new GlowState();
			}
		}
		catch
		{
		}
		return new GlowState();
	}

	private static void WriteGlow(string dir, GlowState st)
	{
		string path = Path.Combine(dir, "_glow.json");
		if (st == null || !st.Any)
		{
			try
			{
				if (File.Exists(path))
				{
					File.Delete(path);
				}
				return;
			}
			catch
			{
				return;
			}
		}
		File.WriteAllText(path, JsonSerializer.Serialize(st));
	}
}
