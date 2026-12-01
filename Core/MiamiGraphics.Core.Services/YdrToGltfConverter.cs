using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using CodeWalker.Utils;
using ImageMagick;
using MiamiGraphics.Core.Services.CoreRedux;
using SharpDX;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Memory;
using SharpGLTF.Scenes;
using SharpGLTF.Schema2;

namespace MiamiGraphics.Core.Services;

public static class YdrToGltfConverter
{
	public sealed class ConvertReport
	{
		public List<string> Warnings { get; } = new List<string>();

		public int EmbeddedTextures { get; set; }

		public int ExternalAdded { get; set; }

		public int ExternalShadowed { get; set; }

		public int SalvagedDiffuse { get; set; }

		public int MissingDiffuse { get; set; }
	}

	private const bool LogVerbose = true;

	private static readonly Dictionary<uint, string> RageHashDict = new Dictionary<uint, string>
	{
		{ 3839837909u, "default" },
		{ 3383412017u, "default_um" },
		{ 356542852u, "default_tnt" },
		{ 793475536u, "default_spec" },
		{ 1138615121u, "default_spec_um" },
		{ 2326230949u, "default_alpha" },
		{ 3558173830u, "default_detail" },
		{ 1496638825u, "default_detail_um" },
		{ 830045315u, "default_spec_detail" },
		{ 3937123418u, "default_terrain_wet" },
		{ 767087018u, "alpha" },
		{ 1330140418u, "normal" },
		{ 2894858246u, "normal_um" },
		{ 454324273u, "normal_tnt" },
		{ 928491618u, "normal_alpha" },
		{ 3565001264u, "normal_cutout" },
		{ 353430503u, "normal_decal" },
		{ 2201003u, "normal_decal_pxm" },
		{ 2475575793u, "normal_decal_tnt" },
		{ 1874823887u, "normal_um_tnt" },
		{ 4163455306u, "normal_reflect" },
		{ 1681740382u, "normal_reflect_alpha" },
		{ 2223979604u, "normal_reflect_decal" },
		{ 2297472419u, "normal_screendooralpha" },
		{ 954007775u, "normal_spec" },
		{ 2243735549u, "normal_spec_alpha" },
		{ 2021887493u, "normal_spec_alpha.sps" },
		{ 1378977045u, "normal_spec_cutout" },
		{ 1825862491u, "normal_spec_tnt" },
		{ 2858749359u, "normal_spec_emissive" },
		{ 309164450u, "normal_spec_um" },
		{ 471606640u, "normal_spec_decal" },
		{ 1685310865u, "normal_spec_decal_pxm" },
		{ 1908067341u, "normal_spec_decal_tnt" },
		{ 3620052489u, "normal_spec_detail" },
		{ 2744903412u, "normal_spec_detail_um" },
		{ 558091605u, "normal_spec_reflect" },
		{ 1306617655u, "normal_spec_reflect_alpha" },
		{ 4124550951u, "normal_spec_reflect_decal" },
		{ 1179264518u, "normal_spec_reflect_emissivenight" },
		{ 2876967440u, "normal_spec_reflect_emissivenight_alpha" },
		{ 1912906641u, "spec" },
		{ 212923074u, "spec_alpha" },
		{ 2767358585u, "spec_decal" },
		{ 1351415345u, "spec_decal_pxm" },
		{ 3985016362u, "spec_reflect" },
		{ 942369980u, "spec_reflect_alpha" },
		{ 2401522793u, "emissive" },
		{ 3025131022u, "emissive_additive_alpha" },
		{ 787470569u, "emissive_alpha" },
		{ 3905461487u, "emissive_alpha_tnt" },
		{ 3819347700u, "emissive_speclum" },
		{ 365505589u, "emissive_tnt" },
		{ 2961990709u, "emissivenight" },
		{ 299227460u, "emissivenight_alpha" },
		{ 205143670u, "emissivestrong" },
		{ 3713990737u, "emissivestrong_alpha" },
		{ 3656960447u, "glass" },
		{ 3947411861u, "glass_normal_spec" },
		{ 2777112714u, "glass_normal_spec_reflect" },
		{ 1886009122u, "glass_pv" },
		{ 3305737954u, "glass_pv_env" },
		{ 2846288772u, "glass_spec" },
		{ 445713287u, "glass_emissive" },
		{ 2109635618u, "glass_emissive_alpha" },
		{ 1159135461u, "glass_emissivenight" },
		{ 2003529381u, "glass_emissivenight_alpha" },
		{ 3100082587u, "glass_breakable" },
		{ 2672585416u, "glass_breakable_screendooralpha" },
		{ 2133268634u, "cutout" },
		{ 919607430u, "cutout_um" },
		{ 4035389908u, "decal" },
		{ 448337796u, "decal_diff_only_um" },
		{ 3645727493u, "decal_dirt" },
		{ 530103687u, "decal_emissive_only" },
		{ 3581119515u, "decal_emissivenight_only" },
		{ 3369308108u, "decal_normal_only" },
		{ 1453723429u, "decal_shadow_only" },
		{ 3908047251u, "decal_spec_only" },
		{ 350527346u, "decal_tnt" },
		{ 3751162760u, "weapon_normal_spec" },
		{ 1036342559u, "weapon_normal_spec_alpha" },
		{ 198855409u, "weapon_normal_spec_cutout" },
		{ 2255922757u, "weapon_normal_spec_tnt" },
		{ 2567283181u, "weapon_normal_spec_palette" },
		{ 1833959780u, "weapon_normal_spec_detail" },
		{ 1609575459u, "weapon_normal_spec_detail_palette" },
		{ 2681745265u, "weapon_normal_spec_palette_detail_2" },
		{ 297988016u, "default.sps" },
		{ 297990512u, "alpha.sps" },
		{ 140344363u, "emissivestrong.sps" },
		{ 1297270271u, "DiffuseSampler" },
		{ 2628929067u, "BumpSampler" },
		{ 3888953966u, "SpecSampler" },
		{ 3920942840u, "EmissiveMultiplier" },
		{ 281504696u, "HardAlphaBlend" },
		{ 1723396910u, "matMaterialColorScale" }
	};

	private static readonly HashSet<uint> EmissiveShaders = BuildHashSet("emissive", "emissive_additive_alpha", "emissive_alpha", "emissive_alpha_tnt", "emissive_speclum", "emissive_tnt", "emissivenight", "emissivenight_alpha", "emissivestrong", "emissivestrong_alpha", "glass_emissive", "glass_emissive_alpha", "glass_emissivenight", "glass_emissivenight_alpha", "decal_emissive_only", "decal_emissivenight_only", "normal_spec_emissive", "normal_spec_reflect_emissivenight", "normal_spec_reflect_emissivenight_alpha", "vehicle_emissive_alpha", "vehicle_emissive_opaque", "vehicle_lightsemissive", "emissive.sps", "emissive_alpha.sps", "emissivestrong.sps", "emissivestrong_alpha.sps", "emissivenight.sps", "emissivenight_alpha.sps", "glass_emissive.sps", "glass_emissive_alpha.sps", "normal_spec_emissive.sps", "vehicle_emissive_alpha.sps", "vehicle_emissive_opaque.sps", "vehicle_lightsemissive.sps");

	private static readonly HashSet<uint> AlphaBlendShaders = BuildHashSet("alpha", "default_alpha", "normal_alpha", "normal_spec_alpha", "spec_alpha", "spec_reflect_alpha", "emissive_alpha", "emissive_additive_alpha", "emissive_alpha_tnt", "emissivenight_alpha", "emissivestrong", "emissivestrong_alpha", "glass", "glass_normal_spec", "glass_normal_spec_reflect", "glass_pv", "glass_pv_env", "glass_spec", "glass_emissive_alpha", "glass_emissivenight_alpha", "vehicle_emissive_alpha", "vehicle_vehglass", "vehicle_vehglass_inner", "alpha.sps", "default_alpha.sps", "normal_alpha.sps", "normal_spec_alpha.sps", "spec_alpha.sps", "emissivestrong.sps", "emissivestrong_alpha.sps", "emissive_alpha.sps", "glass.sps", "glass_normal_spec.sps", "glass_pv.sps", "glass_emissive_alpha.sps", "vehicle_vehglass.sps", "vehicle_vehglass_inner.sps", "vehicle_emissive_alpha.sps");

	private static readonly HashSet<uint> AlphaCutoutShaders = BuildHashSet("cutout", "cutout_um", "normal_cutout", "normal_spec_cutout", "weapon_normal_spec_cutout", "cutout.sps", "cutout_um.sps", "normal_cutout.sps", "normal_spec_cutout.sps", "weapon_normal_spec_cutout.sps");

	private static readonly HashSet<uint> DiffuseSamplers = BuildHashSet("DiffuseSampler", "DiffuseSampler2", "DiffuseSamplerPhase2", "DiffuseSamplerPoint", "DiffuseTexSampler", "DiffuseTexSampler01", "DiffuseTexSampler02", "DiffuseTexSampler03", "DiffuseTexSampler04", "gDiffuse", "TextureGrassSampler", "TextureNoWrapSampler", "textureSamp", "TextureSampler", "TextureSampler_layer0", "TextureSampler2", "BaseSampler", "baseTextureSampler");

	private static readonly HashSet<uint> SpecSamplers = BuildHashSet("SpecSampler", "SpecSampler2", "SpecularSampler", "SpecularTexSampler", "SpecMapSampler", "specSamp");

	private static readonly HashSet<uint> NormalSamplers = BuildHashSet("NormalMapSampler", "NormalMapSampler1", "NormalMapSampler2", "NormalMapTexSampler", "NormalSampler", "NormalTextureSampler", "BumpSampler", "BumpSampler_layer0", "BumpSampler2");

	private static readonly uint EMISSIVE_MULTIPLIER_HASH = JenkinsHash("emissiveMultiplier");

	private static readonly uint MATERIAL_COLOR_SCALE_HASH = JenkinsHash("matMaterialColorScale");

	private static readonly string[] AuxTextureSuffixes = new string[18]
	{
		"_n", "_norm", "_normal", "_nrm", "_nm", "_s", "_spec", "_specular", "_b", "_bump",
		"_bumpmap", "_g", "_glow", "_em", "_emis", "_emissive", "_alpha", "_a8"
	};

	private static readonly string[] AuxTextureKeywords = new string[7] { "normal", "_norm", "spec", "bump", "glow", "emis", "checker" };

	private static readonly string[] NormalTextureKeywords = new string[5] { "normal", "_norm", "_nrm", "_nm", "bump" };

	private static void Log(string s)
	{
		Console.WriteLine("[YDR→GLB] " + s);
	}

	private static string ResolveHash(uint hash)
	{
		if (RageHashDict.TryGetValue(hash, out var value))
		{
			return value;
		}
		return "<unknown:" + hash + ">";
	}

	private static string ResolveHash(string nameAsString)
	{
		if (string.IsNullOrEmpty(nameAsString))
		{
			return "";
		}
		if (uint.TryParse(nameAsString, out var result))
		{
			return ResolveHash(result);
		}
		return nameAsString.ToLowerInvariant();
	}

	private static uint JenkinsHash(string s)
	{
		uint num = 0u;
		string text = s.ToLowerInvariant();
		foreach (char c in text)
		{
			num += (byte)c;
			num += num << 10;
			num ^= num >> 6;
		}
		num += num << 3;
		num ^= num >> 11;
		return num + (num << 15);
	}

	private static HashSet<uint> BuildHashSet(params string[] names)
	{
		HashSet<uint> hashSet = new HashSet<uint>();
		foreach (string s in names)
		{
			hashSet.Add(JenkinsHash(s));
		}
		return hashSet;
	}

	private static bool LooksLikeDiffuseTextureName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string text = name.ToLowerInvariant();
		if (text.Contains("diff"))
		{
			return true;
		}
		if (text.Contains("color") || text.Contains("albedo") || text.Contains("basecolor"))
		{
			return true;
		}
		return false;
	}

	private static bool LooksLikeAuxTextureName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string text = name.ToLowerInvariant();
		string[] auxTextureSuffixes = AuxTextureSuffixes;
		foreach (string value in auxTextureSuffixes)
		{
			if (text.EndsWith(value, StringComparison.Ordinal))
			{
				return true;
			}
		}
		auxTextureSuffixes = AuxTextureKeywords;
		foreach (string value2 in auxTextureSuffixes)
		{
			if (text.Contains(value2))
			{
				return true;
			}
		}
		return false;
	}

	private static bool LooksLikeNormalTextureName(string name)
	{
		if (string.IsNullOrEmpty(name))
		{
			return false;
		}
		string text = name.ToLowerInvariant();
		string[] normalTextureKeywords = NormalTextureKeywords;
		foreach (string value in normalTextureKeywords)
		{
			if (text.Contains(value))
			{
				return true;
			}
		}
		if (text.EndsWith("_n", StringComparison.Ordinal))
		{
			return true;
		}
		return false;
	}

	private static KeyValuePair<string, byte[]> PickSalvageDiffuse(Dictionary<string, byte[]> pngByName, string expected)
	{
		if (pngByName == null || pngByName.Count == 0)
		{
			return default;
		}
		string b = (expected ?? string.Empty).ToLowerInvariant();
		int num = 0;
		KeyValuePair<string, byte[]> result = default;
		foreach (KeyValuePair<string, byte[]> item in pngByName)
		{
			if (item.Value != null && item.Value.Length != 0 && !LooksLikeAuxTextureName(item.Key))
			{
				int num2 = CommonPrefixLength(item.Key.ToLowerInvariant(), b);
				if (num2 > num)
				{
					num = num2;
					result = item;
				}
			}
		}
		if (num >= 6 && result.Value != null)
		{
			return result;
		}
		foreach (KeyValuePair<string, byte[]> item2 in pngByName)
		{
			if (item2.Value != null && item2.Value.Length != 0 && LooksLikeDiffuseTextureName(item2.Key))
			{
				return item2;
			}
		}
		foreach (KeyValuePair<string, byte[]> item3 in pngByName)
		{
			if (item3.Value != null && item3.Value.Length != 0 && !LooksLikeAuxTextureName(item3.Key))
			{
				return item3;
			}
		}
		return default;
	}

	private static KeyValuePair<string, byte[]> PickSalvageDiffuse(Dictionary<string, byte[]> pngByName, string expected, ISet<string> otherShaders)
	{
		if (otherShaders != null && otherShaders.Count > 0 && pngByName != null)
		{
			Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(pngByName.Comparer);
			foreach (KeyValuePair<string, byte[]> item in pngByName)
			{
				if (!otherShaders.Contains(item.Key))
				{
					dictionary[item.Key] = item.Value;
				}
			}
			KeyValuePair<string, byte[]> result = PickSalvageDiffuse(dictionary, expected);
			if (result.Value != null)
			{
				return result;
			}
		}
		return PickSalvageDiffuse(pngByName, expected);
	}

	private static HashSet<string> TexturesOfOtherShaders(ShaderFX[] shaders, int self)
	{
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		for (int i = 0; i < shaders.Length; i++)
		{
			if (i == self || shaders[i]?.ParametersList?.Parameters == null)
			{
				continue;
			}
			ShaderParameter[] parameters = shaders[i].ParametersList.Parameters;
			for (int j = 0; j < parameters.Length; j++)
			{
				if (parameters[j]?.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
				{
					hashSet.Add(textureBase.Name);
				}
			}
		}
		return hashSet;
	}

	private static int CommonPrefixLength(string a, string b)
	{
		if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
		{
			return 0;
		}
		int num = Math.Min(a.Length, b.Length);
		for (int i = 0; i < num; i++)
		{
			if (a[i] != b[i])
			{
				return i;
			}
		}
		return num;
	}

	public static Task<bool> ConvertAsync(string ydrPath, string outputPath)
	{
		return Task.Run(() => ConvertCore(ydrPath, outputPath, null, null));
	}

	public static Task<bool> ConvertAsync(string ydrPath, string outputPath, IEnumerable<string> externalYtdPaths)
	{
		return Task.Run(() => ConvertCore(ydrPath, outputPath, externalYtdPaths, null));
	}

	public static Task<bool> ConvertAsync(string ydrPath, string outputPath, IEnumerable<string> externalYtdPaths, ConvertReport report)
	{
		return Task.Run(() => ConvertCore(ydrPath, outputPath, externalYtdPaths, report));
	}

	public static Task<bool> ConvertAsync(string ydrPath, string outputPath, IEnumerable<string> externalYtdPaths, IEnumerable<string> extraYdrPaths, string extraMeshTag = null, bool skipPaletteBake = false)
	{
		return Task.Run(() => ConvertCore(ydrPath, outputPath, externalYtdPaths, null, extraYdrPaths, extraMeshTag, skipPaletteBake));
	}

	public static Task<bool> ConvertDrawableAsync(Drawable drawable, string outputPath)
	{
		return Task.Run(() => ConvertDrawableCore(drawable, outputPath));
	}

	internal static bool ConvertDrawableCore(Drawable drawable, string outputPath)
	{
		return ConvertDrawableCore(drawable, outputPath, null, null);
	}

	internal static bool ConvertDrawableCore(Drawable drawable, string outputPath, Dictionary<string, byte[]> externalPngs)
	{
		return ConvertDrawableCore(drawable, outputPath, externalPngs, null);
	}

	internal static bool ConvertDrawableCore(Drawable drawable, string outputPath, Dictionary<string, byte[]> externalPngs, ConvertReport report)
	{
		return ConvertDrawableCore(drawable, outputPath, externalPngs, report, null);
	}

	internal static bool ConvertDrawableCore(Drawable drawable, string outputPath, Dictionary<string, byte[]> externalPngs, ConvertReport report, List<Drawable> extraDrawables, string extraMeshTag = null, bool skipPaletteBake = false)
	{
		try
		{
			if (drawable == null)
			{
				Log("ERROR: Drawable == null");
				return false;
			}
			Dictionary<string, byte[]> dictionary = ExtractEmbeddedTextures(drawable);
			Log("Извлечено embedded текстур: " + dictionary.Count);
			if (report != null)
			{
				report.EmbeddedTextures = dictionary.Count;
			}
			if (externalPngs != null && externalPngs.Count > 0)
			{
				int num = 0;
				int num2 = 0;
				foreach (KeyValuePair<string, byte[]> externalPng in externalPngs)
				{
					if (dictionary.ContainsKey(externalPng.Key))
					{
						num2++;
						continue;
					}
					dictionary[externalPng.Key] = externalPng.Value;
					num++;
				}
				Log($"Внешние текстуры: добавлено {num}, пропущено (есть embedded) {num2}");
				if (report != null)
				{
					report.ExternalAdded = num;
					report.ExternalShadowed = num2;
				}
			}
			if (dictionary.Count == 0)
			{
				Log("WARN: НИ ОДНОЙ текстуры - ни embedded, ни из .ytd. Превью будет белым/серым.");
				report?.Warnings.Add("в модели не нашлось ни одной текстуры (ни embedded, ни в .ytd) - превью будет ровно-серым и не совпадёт с игрой");
			}
			string text = null;
			if (externalPngs != null)
			{
				text = externalPngs.Keys.FirstOrDefault(LooksLikeDiffuseTextureName) ?? externalPngs.Keys.FirstOrDefault((string k) => !LooksLikeAuxTextureName(k));
				if (text != null && (dictionary.TryGetValue(text, out var value) ? value : null) != externalPngs[text])
				{
					text = null;
				}
			}
			Dictionary<ushort, MaterialBuilder> dictionary2 = BuildMaterials(drawable, dictionary, report, skipPaletteBake, text);
			Log("Материалов создано: " + dictionary2.Count);
			NodeBuilder nodeBuilder = new NodeBuilder("Armature");
			NodeBuilder[] array = BuildSkeleton(drawable, nodeBuilder);
			bool flag = array != null && array.Length != 0;
			Log("Скелет: " + (flag ? (array.Length + " костей") : "нет"));
			SceneBuilder sceneBuilder = new SceneBuilder();
			if (flag)
			{
				sceneBuilder.AddNode(nodeBuilder);
			}
			DrawableModel[] array2 = drawable.DrawableModels?.High;
			if (array2 == null || array2.Length == 0)
			{
				Log("ERROR: нет High LOD");
				return false;
			}
			int num3 = 0;
			DrawableModel[] array3 = array2;
			foreach (DrawableModel drawableModel in array3)
			{
				if (drawableModel?.Geometries == null)
				{
					continue;
				}
				bool useSkinning = flag && drawableModel.HasSkin != 0;
				DrawableGeometry[] geometries = drawableModel.Geometries;
				foreach (DrawableGeometry drawableGeometry in geometries)
				{
					if (drawableGeometry?.VertexData?.VertexBytes != null && drawableGeometry.IndexBuffer?.Indices != null)
					{
						MaterialBuilder mat = (dictionary2.TryGetValue(drawableGeometry.ShaderID, out var value2) ? value2 : DefaultMaterial());
						BuildAndAddMesh(drawableGeometry, mat, useSkinning, array, nodeBuilder, sceneBuilder, num3++);
					}
				}
			}
			if (extraDrawables != null)
			{
				foreach (Drawable extraDrawable in extraDrawables)
				{
					if (extraDrawable == null)
					{
						continue;
					}
					Dictionary<string, byte[]> pngByName = ExtractEmbeddedTextures(extraDrawable);
					Dictionary<ushort, MaterialBuilder> dictionary3 = BuildMaterials(extraDrawable, pngByName, null);
					DrawableModel[] array4 = extraDrawable.DrawableModels?.High;
					if (array4 == null)
					{
						continue;
					}
					array3 = array4;
					foreach (DrawableModel drawableModel2 in array3)
					{
						if (drawableModel2?.Geometries == null)
						{
							continue;
						}
						DrawableGeometry[] geometries = drawableModel2.Geometries;
						foreach (DrawableGeometry drawableGeometry2 in geometries)
						{
							if (drawableGeometry2?.VertexData?.VertexBytes != null && drawableGeometry2.IndexBuffer?.Indices != null)
							{
								MaterialBuilder mat2 = (dictionary3.TryGetValue(drawableGeometry2.ShaderID, out var value3) ? value3 : DefaultMaterial());
								string meshName = (string.IsNullOrEmpty(extraMeshTag) ? null : (extraMeshTag + "~" + num3));
								BuildAndAddMesh(drawableGeometry2, mat2, useSkinning: false, null, nodeBuilder, sceneBuilder, num3++, meshName);
							}
						}
					}
				}
			}
			ModelRoot modelRoot = sceneBuilder.ToGltf2();
			if (Path.GetExtension(outputPath).ToLowerInvariant() == ".glb")
			{
				modelRoot.SaveGLB(outputPath);
			}
			else
			{
				modelRoot.SaveGLTF(outputPath);
			}
			Log("✓ Сохранено: " + outputPath);
			return true;
		}
		catch (Exception ex)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("Drawable→GLB EXCEPTION:");
			Console.WriteLine(ex.ToString());
			Console.ResetColor();
			return false;
		}
	}

	private static bool ConvertCore(string ydrPath, string outputPath, IEnumerable<string> externalYtdPaths, ConvertReport report)
	{
		return ConvertCore(ydrPath, outputPath, externalYtdPaths, report, null);
	}

	private static bool ConvertCore(string ydrPath, string outputPath, IEnumerable<string> externalYtdPaths, ConvertReport report, IEnumerable<string> extraYdrPaths, string extraMeshTag = null, bool skipPaletteBake = false)
	{
		List<string> list = extraYdrPaths?.Where((string p) => !string.IsNullOrEmpty(p)).ToList();
		bool flag = (list == null || list.Count == 0) && extraMeshTag == null;
		List<string> list2 = externalYtdPaths?.ToList();
		ConvertReport report2 = report ?? (flag ? new ConvertReport() : null);
		Stopwatch stopwatch = Stopwatch.StartNew();
		bool mgOk = false;
		try
		{
			return mgOk = ConvertCoreInner(ydrPath, outputPath, list2, report2, list, extraMeshTag, skipPaletteBake);
		}
		finally
		{
			if (flag)
			{
				ModelCoreShadow.GlbFromFiles(ydrPath, list2, outputPath, mgOk, null, report2, stopwatch.ElapsedMilliseconds);
			}
		}
	}

	private static bool ConvertCoreInner(string ydrPath, string outputPath, IEnumerable<string> externalYtdPaths, ConvertReport report, IEnumerable<string> extraYdrPaths, string extraMeshTag, bool skipPaletteBake)
	{
		try
		{
			Log("Чтение: " + ydrPath);
			byte[] data = File.ReadAllBytes(ydrPath);
			YdrFile ydrFile = new YdrFile();
			ydrFile.Load(data);
			Dictionary<string, byte[]> externalPngs = null;
			if (externalYtdPaths != null)
			{
				externalPngs = LoadExternalYtdTextures(externalYtdPaths);
			}
			List<Drawable> list = null;
			if (extraYdrPaths != null)
			{
				foreach (string extraYdrPath in extraYdrPaths)
				{
					if (string.IsNullOrEmpty(extraYdrPath) || !File.Exists(extraYdrPath))
					{
						continue;
					}
					try
					{
						YdrFile ydrFile2 = new YdrFile();
						ydrFile2.Load(File.ReadAllBytes(extraYdrPath));
						if (ydrFile2.Drawable != null)
						{
							(list ?? (list = new List<Drawable>())).Add(ydrFile2.Drawable);
						}
						Log("Доп. модель в сцену: " + Path.GetFileName(extraYdrPath));
					}
					catch (Exception ex)
					{
						Log("WARN: доп. модель '" + extraYdrPath + "' не прочиталась: " + ex.Message);
					}
				}
			}
			return ConvertDrawableCore(ydrFile.Drawable, outputPath, externalPngs, report, list, extraMeshTag, skipPaletteBake);
		}
		catch (Exception ex2)
		{
			Console.ForegroundColor = ConsoleColor.Red;
			Console.WriteLine("YDR→GLB EXCEPTION:");
			Console.WriteLine(ex2.ToString());
			Console.ResetColor();
			return false;
		}
	}

	private static Bitmap LoadBitmap32(byte[] png)
	{
		using MemoryStream stream = new MemoryStream(png);
		using Bitmap bitmap = new Bitmap(stream);
		Bitmap bitmap2 = new Bitmap(bitmap.Width, bitmap.Height, PixelFormat.Format32bppArgb);
		using Graphics graphics = Graphics.FromImage(bitmap2);
		graphics.DrawImage(bitmap, 0, 0, bitmap.Width, bitmap.Height);
		return bitmap2;
	}

	internal static byte[] BakePaletteTint(byte[] diffusePng, byte[] palettePng, int row)
	{
		using Bitmap bitmap = LoadBitmap32(palettePng);
		int width = bitmap.Width;
		string text = Environment.GetEnvironmentVariable("YDR_PAL_MODE") ?? "mul";
		if (int.TryParse(Environment.GetEnvironmentVariable("YDR_PAL_ROW"), out var result))
		{
			row = result;
		}
		if (row < 0 || row >= bitmap.Height)
		{
			row = 0;
		}
		int? num = (int.TryParse(Environment.GetEnvironmentVariable("YDR_PAL_COL"), out var result2) ? new int?(result2) : ((int?)null));
		float num2 = 1f;
		if (float.TryParse(Environment.GetEnvironmentVariable("YDR_PAL_MAXCOL"), NumberStyles.Float, CultureInfo.InvariantCulture, out var result3))
		{
			num2 = result3;
		}
		byte[] array = new byte[width];
		byte[] array2 = new byte[width];
		byte[] array3 = new byte[width];
		global::System.Drawing.Rectangle rect = new global::System.Drawing.Rectangle(0, 0, width, bitmap.Height);
		BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			byte[] array4 = new byte[bitmapData.Stride * bitmap.Height];
			Marshal.Copy(bitmapData.Scan0, array4, 0, array4.Length);
			for (int i = 0; i < width; i++)
			{
				int num3 = row * bitmapData.Stride + i * 4;
				array3[i] = array4[num3];
				array2[i] = array4[num3 + 1];
				array[i] = array4[num3 + 2];
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		int num4;
		if (num.HasValue)
		{
			num4 = Math.Clamp(num.Value, 0, width - 1);
		}
		else
		{
			num4 = 0;
			int num5 = int.MaxValue;
			for (int j = 0; j < width; j++)
			{
				int num6 = array[j] + array2[j] + array3[j];
				if (num6 >= 24 && num6 < num5)
				{
					num5 = num6;
					num4 = j;
				}
			}
		}
		float num7 = (int)array[num4];
		float num8 = (int)array2[num4];
		float num9 = (int)array3[num4];
		using Bitmap bitmap2 = LoadBitmap32(diffusePng);
		int width2 = bitmap2.Width;
		int height = bitmap2.Height;
		global::System.Drawing.Rectangle rect2 = new global::System.Drawing.Rectangle(0, 0, width2, height);
		BitmapData bitmapData2 = bitmap2.LockBits(rect2, ImageLockMode.ReadWrite, PixelFormat.Format32bppArgb);
		try
		{
			int stride = bitmapData2.Stride;
			byte[] array5 = new byte[stride * height];
			Marshal.Copy(bitmapData2.Scan0, array5, 0, array5.Length);
			bool flag = text.Equals("mul", StringComparison.OrdinalIgnoreCase);
			for (int k = 0; k < height; k++)
			{
				int num10 = k * stride;
				for (int l = 0; l < width2; l++)
				{
					int num11 = num10 + l * 4;
					int num12 = array5[num11 + 2];
					float value;
					float value2;
					float value3;
					if (flag)
					{
						float num13 = (float)num12 / 255f;
						value = num7 * num13;
						value2 = num8 * num13;
						value3 = num9 * num13;
					}
					else
					{
						float num14 = (float)num12 / 255f * (float)(width - 1) * num2;
						int num15 = (int)num14;
						int num16 = Math.Min(num15 + 1, width - 1);
						float num17 = num14 - (float)num15;
						value3 = (float)(int)array3[num15] + (float)(array3[num16] - array3[num15]) * num17;
						value2 = (float)(int)array2[num15] + (float)(array2[num16] - array2[num15]) * num17;
						value = (float)(int)array[num15] + (float)(array[num16] - array[num15]) * num17;
					}
					array5[num11] = (byte)Math.Clamp(value3, 0f, 255f);
					array5[num11 + 1] = (byte)Math.Clamp(value2, 0f, 255f);
					array5[num11 + 2] = (byte)Math.Clamp(value, 0f, 255f);
					array5[num11 + 3] = byte.MaxValue;
				}
			}
			Marshal.Copy(array5, 0, bitmapData2.Scan0, array5.Length);
		}
		finally
		{
			bitmap2.UnlockBits(bitmapData2);
		}
		using MemoryStream memoryStream = new MemoryStream();
		bitmap2.Save(memoryStream, ImageFormat.Png);
		return memoryStream.ToArray();
	}

	private static Dictionary<string, byte[]> LoadExternalYtdTextures(IEnumerable<string> ytdPaths)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		foreach (string ytdPath in ytdPaths)
		{
			if (string.IsNullOrEmpty(ytdPath) || !File.Exists(ytdPath))
			{
				continue;
			}
			try
			{
				byte[] data = File.ReadAllBytes(ytdPath);
				YtdFile ytdFile = new YtdFile();
				ytdFile.Load(data);
				Dictionary<string, byte[]> dictionary2 = ExtractTexturesFromDict(ytdFile.TextureDict);
				foreach (KeyValuePair<string, byte[]> item in dictionary2)
				{
					dictionary[item.Key] = item.Value;
				}
				Log($"  YTD '{Path.GetFileName(ytdPath)}': +{dictionary2.Count} текстур");
			}
			catch (Exception ex)
			{
				Log($"  WARN YTD '{Path.GetFileName(ytdPath)}': {ex.GetType().Name}: {ex.Message}");
			}
		}
		return dictionary;
	}

	private static Dictionary<string, byte[]> ExtractEmbeddedTextures(Drawable drawable)
	{
		return ExtractTexturesFromDict(drawable?.ShaderGroup?.TextureDictionary);
	}

	internal static Dictionary<string, byte[]> ExtractTexturesFromDict(TextureDictionary td)
	{
		Dictionary<string, byte[]> dictionary = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
		CodeWalker.GameFiles.Texture[] array = td?.Textures?.data_items;
		if (array == null)
		{
			return dictionary;
		}
		CodeWalker.GameFiles.Texture[] array2 = array;
		foreach (CodeWalker.GameFiles.Texture texture in array2)
		{
			if (texture == null || string.IsNullOrEmpty(texture.Name))
			{
				continue;
			}
			try
			{
				byte[] array3 = TryDecodeTexture(texture);
				if (array3 != null && array3.Length != 0)
				{
					dictionary[texture.Name] = array3;
				}
			}
			catch (Exception ex)
			{
				Log("  WARN '" + texture.Name + "': " + ex.Message);
			}
		}
		return dictionary;
	}

	public static byte[] DecodeTexturePng(CodeWalker.GameFiles.Texture tex)
	{
		return TryDecodeTexture(tex);
	}

	private static byte[] TryDecodeTexture(CodeWalker.GameFiles.Texture tex)
	{
		byte[] array = null;
		try
		{
			array = DDSIO.GetPixels(tex, 0);
		}
		catch (Exception ex)
		{
			Log("  DDSIO threw on '" + tex.Name + "': " + ex.Message);
		}
		int width = tex.Width;
		int height = tex.Height;
		long num = (long)width * (long)height * 4;
		if (array != null && array.Length >= num && width > 0 && height > 0)
		{
			using (Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb))
			{
				global::System.Drawing.Rectangle rect = new global::System.Drawing.Rectangle(0, 0, width, height);
				BitmapData bitmapData = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
				try
				{
					nint scan = bitmapData.Scan0;
					int num2 = width * 4;
					for (int i = 0; i < height; i++)
					{
						Marshal.Copy(array, i * num2, scan + i * bitmapData.Stride, num2);
					}
				}
				finally
				{
					bitmap.UnlockBits(bitmapData);
				}
				using MemoryStream memoryStream = new MemoryStream();
				bitmap.Save(memoryStream, ImageFormat.Png);
				long num3 = 0L;
				for (int j = 3; j < array.Length; j += 4)
				{
					num3 += array[j];
				}
				double num4 = (double)num3 / (double)(width * height) / 255.0;
				Log($"  texture: {tex.Name} ({width}x{height}) fmt={tex.Format} avgAlpha={num4:F2} [DDSIO]");
				return memoryStream.ToArray();
			}
		}
		Log("  WARN '" + tex.Name + "': DDSIO returned empty - пробую Magick fallback");
		try
		{
			byte[] dDSFile = DDSIO.GetDDSFile(tex);
			if (dDSFile == null || dDSFile.Length == 0)
			{
				Log("  WARN '" + tex.Name + "': GetDDSFile also returned empty - texture data missing");
				return null;
			}
			using MagickImage magickImage = new MagickImage(dDSFile);
			magickImage.Format = MagickFormat.Png32;
			using MemoryStream memoryStream2 = new MemoryStream();
			magickImage.Write(memoryStream2, MagickFormat.Png);
			Log($"  texture: {tex.Name} ({width}x{height}) fmt={tex.Format} [Magick fallback]");
			return memoryStream2.ToArray();
		}
		catch (Exception ex2)
		{
			Log("  WARN '" + tex.Name + "': Magick fallback also failed: " + ex2.Message);
			return null;
		}
	}

	private static Dictionary<ushort, MaterialBuilder> BuildMaterials(Drawable drawable, Dictionary<string, byte[]> pngByName)
	{
		return BuildMaterials(drawable, pngByName, null);
	}

	private static Dictionary<ushort, MaterialBuilder> BuildMaterials(Drawable drawable, Dictionary<string, byte[]> pngByName, ConvertReport report, bool skipPaletteBake = false, string pedDiffuse = null)
	{
		Dictionary<ushort, MaterialBuilder> dictionary = new Dictionary<ushort, MaterialBuilder>();
		ShaderFX[] array = drawable.ShaderGroup?.Shaders?.data_items;
		if (array == null)
		{
			return dictionary;
		}
		for (ushort num = 0; num < array.Length; num++)
		{
			ShaderFX shaderFX = array[num];
			if (shaderFX != null)
			{
				uint item = ParseShaderHash(shaderFX.Name);
				uint num2 = ParseShaderHash(shaderFX.FileName);
				string text = null;
				string text2 = null;
				string text3 = null;
				bool flag = false;
				float num3 = 0f;
				global::System.Numerics.Vector4 vector = new global::System.Numerics.Vector4(1f, 1f, 1f, 1f);
				bool flag2 = false;
				ShaderParametersBlock parametersList = shaderFX.ParametersList;
				if (parametersList?.Parameters != null && parametersList.Hashes != null)
				{
					for (int i = 0; i < parametersList.Parameters.Length; i++)
					{
						ShaderParameter shaderParameter = parametersList.Parameters[i];
						if (shaderParameter == null)
						{
							continue;
						}
						uint num4 = (uint)parametersList.Hashes[i];
						if (shaderParameter.Data is TextureBase textureBase && !string.IsNullOrEmpty(textureBase.Name))
						{
							if (text == null && DiffuseSamplers.Contains(num4))
							{
								text = textureBase.Name;
							}
							else if (text2 == null && NormalSamplers.Contains(num4))
							{
								text2 = textureBase.Name;
							}
							if (SpecSamplers.Contains(num4))
							{
								flag = true;
							}
							if (text3 == null && textureBase.Name.EndsWith("pal", StringComparison.OrdinalIgnoreCase))
							{
								text3 = textureBase.Name;
							}
						}
						else if (shaderParameter.Data is global::System.Numerics.Vector4[] array2 && array2.Length != 0 && num4 == EMISSIVE_MULTIPLIER_HASH)
						{
							num3 = array2[0].X;
						}
						else if (shaderParameter.Data is global::System.Numerics.Vector4 vector2 && num4 == EMISSIVE_MULTIPLIER_HASH)
						{
							num3 = vector2.X;
						}
						else if (shaderParameter.Data is global::System.Numerics.Vector4[] array3 && array3.Length != 0 && num4 == MATERIAL_COLOR_SCALE_HASH)
						{
							vector = array3[0];
							flag2 = true;
						}
						else if (shaderParameter.Data is global::System.Numerics.Vector4 vector3 && num4 == MATERIAL_COLOR_SCALE_HASH)
						{
							vector = vector3;
							flag2 = true;
						}
					}
				}
				if (text == null && parametersList?.Parameters != null)
				{
					string text4 = null;
					string text5 = null;
					string text6 = null;
					ShaderParameter[] parameters = parametersList.Parameters;
					for (int j = 0; j < parameters.Length; j++)
					{
						if (parameters[j]?.Data is TextureBase textureBase2 && !string.IsNullOrEmpty(textureBase2.Name))
						{
							if (text6 == null)
							{
								text6 = textureBase2.Name;
							}
							if (LooksLikeDiffuseTextureName(textureBase2.Name))
							{
								text4 = textureBase2.Name;
								break;
							}
							if (text5 == null && !LooksLikeAuxTextureName(textureBase2.Name))
							{
								text5 = textureBase2.Name;
							}
						}
					}
					text = text4 ?? text5;
					if (text == null && text6 != null)
					{
						KeyValuePair<string, byte[]> keyValuePair = PickSalvageDiffuse(pngByName, "", TexturesOfOtherShaders(array, num));
						text = ((keyValuePair.Value != null) ? keyValuePair.Key : text6);
					}
				}
				if (pedDiffuse != null && pngByName.ContainsKey(pedDiffuse) && ResolveHash(shaderFX.Name.ToString()).StartsWith("ped", StringComparison.OrdinalIgnoreCase) && (text == null || !pngByName.ContainsKey(text) || LooksLikeAuxTextureName(text) || LooksLikeNormalTextureName(text)))
				{
					text = pedDiffuse;
				}
				if (text2 == null && parametersList?.Parameters != null)
				{
					ShaderParameter[] parameters = parametersList.Parameters;
					for (int j = 0; j < parameters.Length; j++)
					{
						if (parameters[j]?.Data is TextureBase textureBase3 && !string.IsNullOrEmpty(textureBase3.Name) && LooksLikeNormalTextureName(textureBase3.Name))
						{
							text2 = textureBase3.Name;
							break;
						}
					}
				}
				string text7 = ResolveHash(shaderFX.Name.ToString());
				string text8 = ResolveHash(shaderFX.FileName.ToString());
				string text9 = (text7 + " " + text8).ToLowerInvariant();
				bool flag3 = text9.Contains("emissive");
				bool flag4 = text9.Contains("alpha") || text9.Contains("glass") || shaderFX.RenderBucket >= 1;
				bool flag5 = text9.Contains("cutout") || text9.Contains("decal");
				bool flag6 = text9.Contains("weapon");
				bool flag7 = text9.Contains("glass") || num2 == 2021887493;
				bool flag8 = flag6 || text9.Contains("vehicle_paint") || text9.Contains("vehicle_mesh") || text9.Contains("vehicle_chrome");
				if (text9.Contains("emissivestrong"))
				{
					flag4 = true;
					flag3 = true;
				}
				flag3 = flag3 || EmissiveShaders.Contains(item) || EmissiveShaders.Contains(num2);
				flag4 = flag4 || AlphaBlendShaders.Contains(item) || AlphaBlendShaders.Contains(num2);
				flag5 = flag5 || AlphaCutoutShaders.Contains(item) || AlphaCutoutShaders.Contains(num2);
				SharpGLTF.Materials.AlphaMode alphaMode = (flag4 ? SharpGLTF.Materials.AlphaMode.BLEND : (flag5 ? SharpGLTF.Materials.AlphaMode.MASK : SharpGLTF.Materials.AlphaMode.OPAQUE));
				bool flag9 = flag4 | flag5;
				Log($"  shader[{num}] Name={shaderFX.Name} ({text7}) FileName={shaderFX.FileName} ({text8}) bucket={shaderFX.RenderBucket} -> emissive={flag3} alpha={alphaMode} doubleSided={flag9} weapon={flag6}");
				Log(string.Format("    diffuse={0} normal={1} emissiveStrength={2}", text ?? "<none>", text2 ?? "<none>", num3));
				if (flag2)
				{
					Log($"    matMaterialColorScale={vector.X:F3},{vector.Y:F3},{vector.Z:F3},{vector.W:F3}");
				}
				float value;
				float value2;
				if (flag8)
				{
					value = 0.4f;
					value2 = 0.5f;
				}
				else if (flag7)
				{
					value = 0f;
					value2 = 0.1f;
				}
				else
				{
					value = 0f;
					value2 = 0.6f;
				}
				if (!flag7 && !flag3 && text2 == null && !flag)
				{
					value = 0f;
					value2 = 0.92f;
				}
				MaterialBuilder materialBuilder = new MaterialBuilder("Mat_" + num).WithDoubleSide(flag9).WithMetallicRoughnessShader().WithMetallicRoughness(value, value2);
				if (alphaMode == SharpGLTF.Materials.AlphaMode.MASK)
				{
					materialBuilder.WithAlpha(alphaMode);
				}
				else
				{
					materialBuilder.WithAlpha(alphaMode);
				}
				byte[] array4 = null;
				string text10 = text;
				if (text != null && pngByName.TryGetValue(text, out var value3))
				{
					array4 = value3;
				}
				else if (text != null)
				{
					Log("    WARN: diffuse '" + text + "' не в pngByName - пробую salvage");
					KeyValuePair<string, byte[]> keyValuePair2 = PickSalvageDiffuse(pngByName, text, TexturesOfOtherShaders(array, num));
					if (keyValuePair2.Value != null)
					{
						array4 = keyValuePair2.Value;
						text10 = keyValuePair2.Key;
						Log("    → salvage chose: " + keyValuePair2.Key);
						if (report != null)
						{
							report.SalvagedDiffuse++;
							report.Warnings.Add($"шейдер #{num}: текстура '{text}' не найдена, подставлена '{keyValuePair2.Key}' " + "- цвет в превью не совпадёт с игрой");
						}
					}
					else if (report != null)
					{
						report.MissingDiffuse++;
						report.Warnings.Add($"шейдер #{num}: текстура '{text}' не найдена и заменить нечем - деталь будет белой");
					}
				}
				if (!skipPaletteBake && array4 != null && text3 != null && pngByName.TryGetValue(text3, out var value4))
				{
					try
					{
						array4 = BakePaletteTint(array4, value4, 0);
						Log("    → palette baked: " + text3 + " (row 0)");
					}
					catch (Exception ex)
					{
						Log("    palette bake fail: " + ex.Message);
					}
				}
				if (array4 != null)
				{
					materialBuilder.WithChannelImage(KnownChannel.BaseColor, new MemoryImage(array4));
					Log("    → BaseColor: " + text10);
				}
				if (flag2 && (!(Math.Abs(vector.X - 1f) < 0.001f) || !(Math.Abs(vector.Y - 1f) < 0.001f) || !(Math.Abs(vector.Z - 1f) < 0.001f) || !(Math.Abs(vector.W - 1f) < 0.001f)))
				{
					global::System.Numerics.Vector4 vector4 = new global::System.Numerics.Vector4(Math.Clamp(vector.X, 0f, 1f), Math.Clamp(vector.Y, 0f, 1f), Math.Clamp(vector.Z, 0f, 1f), Math.Clamp(vector.W, 0f, 1f));
					materialBuilder.WithChannelParam(KnownChannel.BaseColor, KnownProperty.RGBA, vector4);
					Log($"    → baseColorFactor: ({vector4.X:F3}, {vector4.Y:F3}, {vector4.Z:F3}, {vector4.W:F3})");
				}
				if (text2 != null && pngByName.TryGetValue(text2, out var value5))
				{
					materialBuilder.WithChannelImage(KnownChannel.Normal, new MemoryImage(value5));
					Log("    → Normal: " + text2);
				}
				if (flag3 && array4 != null)
				{
					materialBuilder.WithChannelImage(KnownChannel.Emissive, new MemoryImage(array4));
					materialBuilder.WithChannelParam(KnownChannel.Emissive, KnownProperty.RGB, new global::System.Numerics.Vector3(1f, 1f, 1f));
					if (num3 > 1f)
					{
						try
						{
							materialBuilder.WithEmissive(new MemoryImage(array4), global::System.Numerics.Vector3.One, num3);
						}
						catch
						{
						}
					}
					Log("    → Emissive подключён (strength=" + num3 + ")");
				}
				dictionary[num] = materialBuilder;
			}
		}
		return dictionary;
	}

	private static uint ParseShaderHash(object name)
	{
		if (name == null)
		{
			return 0u;
		}
		string text = name.ToString();
		if (string.IsNullOrEmpty(text))
		{
			return 0u;
		}
		if (uint.TryParse(text, out var result))
		{
			return result;
		}
		return JenkinsHash(text);
	}

	private static MaterialBuilder DefaultMaterial()
	{
		return new MaterialBuilder("Mat_default").WithDoubleSide(enabled: false).WithMetallicRoughnessShader().WithMetallicRoughness(0f, 0.7f)
			.WithBaseColor(new global::System.Numerics.Vector4(0.7f, 0.7f, 0.7f, 1f));
	}

	private static NodeBuilder[] BuildSkeleton(Drawable drawable, NodeBuilder root)
	{
		Bone[] array = drawable.Skeleton?.Bones?.Items;
		if (array == null || array.Length == 0)
		{
			return null;
		}
		NodeBuilder[] array2 = new NodeBuilder[array.Length];
		for (int i = 0; i < array.Length; i++)
		{
			Bone bone = array[i];
			array2[i] = new NodeBuilder(string.IsNullOrEmpty(bone.Name) ? ("bone_" + i) : bone.Name);
			SharpDX.Vector3 translation = bone.Translation;
			SharpDX.Quaternion rotation = bone.Rotation;
			SharpDX.Vector3 scale = bone.Scale;
			if (bone.ParentIndex < 0)
			{
				array2[i].WithLocalTranslation(new global::System.Numerics.Vector3(translation.X, translation.Z, 0f - translation.Y));
				array2[i].WithLocalRotation(new global::System.Numerics.Quaternion(rotation.X, rotation.Z, 0f - rotation.Y, rotation.W));
			}
			else
			{
				array2[i].WithLocalTranslation(new global::System.Numerics.Vector3(translation.X, translation.Y, translation.Z));
				array2[i].WithLocalRotation(new global::System.Numerics.Quaternion(rotation.X, rotation.Y, rotation.Z, rotation.W));
			}
			array2[i].WithLocalScale(new global::System.Numerics.Vector3((scale.X == 0f) ? 1f : scale.X, (scale.Y == 0f) ? 1f : scale.Y, (scale.Z == 0f) ? 1f : scale.Z));
		}
		int num = array.Length;
		int[] array3 = new int[num];
		for (int j = 0; j < num; j++)
		{
			short parentIndex = array[j].ParentIndex;
			array3[j] = ((parentIndex >= 0 && parentIndex < num) ? parentIndex : (-1));
		}
		byte[] array4 = new byte[num];
		List<int> list = new List<int>();
		for (int k = 0; k < num; k++)
		{
			if (array4[k] != 0)
			{
				continue;
			}
			list.Clear();
			int num2 = k;
			while (num2 >= 0 && array4[num2] == 0)
			{
				array4[num2] = 1;
				list.Add(num2);
				num2 = array3[num2];
			}
			if (num2 >= 0 && array4[num2] == 1)
			{
				array3[list[list.Count - 1]] = -1;
			}
			foreach (int item in list)
			{
				array4[item] = 2;
			}
		}
		for (int l = 0; l < num; l++)
		{
			if (array3[l] >= 0)
			{
				array2[array3[l]].AddNode(array2[l]);
			}
			else
			{
				root.AddNode(array2[l]);
			}
		}
		return array2;
	}

	private static int SizeOf(VertexComponentType ct)
	{
		return ct switch
		{
			VertexComponentType.Half2 => 4, 
			VertexComponentType.Float => 4, 
			VertexComponentType.Half4 => 8, 
			VertexComponentType.FloatUnk => 4, 
			VertexComponentType.Float2 => 8, 
			VertexComponentType.Float3 => 12, 
			VertexComponentType.Float4 => 16, 
			VertexComponentType.UByte4 => 4, 
			VertexComponentType.Colour => 4, 
			VertexComponentType.RGBA8SNorm => 4, 
			_ => 0, 
		};
	}

	private static void BuildAndAddMesh(DrawableGeometry geom, MaterialBuilder mat, bool useSkinning, NodeBuilder[] boneNodes, NodeBuilder armature, SceneBuilder scene, int meshIdx)
	{
		BuildAndAddMesh(geom, mat, useSkinning, boneNodes, armature, scene, meshIdx, null);
	}

	private static void BuildAndAddMesh(DrawableGeometry geom, MaterialBuilder mat, bool useSkinning, NodeBuilder[] boneNodes, NodeBuilder armature, SceneBuilder scene, int meshIdx, string meshName)
	{
		VertexData vertexData = geom.VertexData;
		int vertexCount = vertexData.VertexCount;
		int stride = vertexData.VertexStride;
		byte[] vertexBytes = vertexData.VertexBytes;
		VertexDeclaration info = vertexData.Info;
		ushort[] indices = geom.IndexBuffer.Indices;
		Log($"  Mesh[{meshIdx}] vertices={vertexCount} stride={stride} indices={indices?.Length ?? 0}");
		Log($"  VertexDeclaration Flags=0x{info.Flags:X8} Types=0x{(ulong)info.Types:X16}");
		if (stride <= 0 || vertexBytes == null || (long)vertexCount * (long)stride > vertexBytes.Length)
		{
			Log($"  WARN Mesh[{meshIdx}]: буфер вершин {vertexBytes?.Length ?? 0} б не вмещает {vertexCount}×{stride} - деталь пропущена");
			return;
		}
		for (int i = 0; i < 16; i++)
		{
			if (((info.Flags >> i) & 1) == 1)
			{
				VertexSemantics value = (VertexSemantics)i;
				VertexComponentType componentType = info.GetComponentType(i);
				int componentOffset = info.GetComponentOffset(i);
				Log($"    sem[{i,2}]={value,-15} type={componentType} offset={componentOffset}");
			}
		}
		if (vertexCount > 0 && HasUsable(VertexSemantics.TexCoord0))
		{
			int num = Math.Min(5, vertexCount);
			VertexComponentType componentType2 = info.GetComponentType(6);
			Log($"    TexCoord0 type={componentType2}, first {num} raw UVs:");
			for (int j = 0; j < num; j++)
			{
				global::System.Numerics.Vector2 vector = ReadUV(info, vertexBytes, j * stride);
				Log($"      v[{j}]=({vector.X:F4}, {vector.Y:F4})");
			}
		}
		if (vertexCount > 0 && HasUsable(VertexSemantics.TexCoord1))
		{
			int num2 = Math.Min(3, vertexCount);
			VertexComponentType componentType3 = info.GetComponentType(7);
			int componentOffset2 = info.GetComponentOffset(7);
			Log($"    TexCoord1 type={componentType3} offset={componentOffset2}, first {num2} raw UVs:");
			for (int k = 0; k < num2; k++)
			{
				int num3 = k * stride + componentOffset2;
				global::System.Numerics.Vector2 vector2 = componentType3 switch
				{
					VertexComponentType.Half2 => new global::System.Numerics.Vector2(HalfToFloat(BitConverter.ToUInt16(vertexBytes, num3)), HalfToFloat(BitConverter.ToUInt16(vertexBytes, num3 + 2))), 
					VertexComponentType.Float2 => new global::System.Numerics.Vector2(BitConverter.ToSingle(vertexBytes, num3), BitConverter.ToSingle(vertexBytes, num3 + 4)), 
					_ => global::System.Numerics.Vector2.Zero, 
				};
				Log($"      v[{k}]=({vector2.X:F4}, {vector2.Y:F4})");
			}
		}
		ushort[] mapping = TryGetBoneMapping(geom);
		bool flag = useSkinning && boneNodes != null && HasUsable(VertexSemantics.BlendWeights) && HasUsable(VertexSemantics.BlendIndices);
		global::System.Numerics.Vector3[] array = new global::System.Numerics.Vector3[vertexCount];
		global::System.Numerics.Vector3[] array2 = new global::System.Numerics.Vector3[vertexCount];
		global::System.Numerics.Vector2[] array3 = new global::System.Numerics.Vector2[vertexCount];
		(int, float)[][] array4 = (flag ? new (int, float)[vertexCount][] : null);
		for (int l = 0; l < vertexCount; l++)
		{
			int num4 = l * stride;
			global::System.Numerics.Vector3 vector3 = ReadComp3(info, vertexBytes, num4, VertexSemantics.Position);
			global::System.Numerics.Vector3 vector4 = (HasUsable(VertexSemantics.Normal) ? ReadNormal(info, vertexBytes, num4) : global::System.Numerics.Vector3.UnitZ);
			global::System.Numerics.Vector2 vector5 = (HasUsable(VertexSemantics.TexCoord0) ? ReadUV(info, vertexBytes, num4) : global::System.Numerics.Vector2.Zero);
			array[l] = new global::System.Numerics.Vector3(vector3.X, vector3.Z, 0f - vector3.Y);
			array2[l] = new global::System.Numerics.Vector3(vector4.X, vector4.Z, 0f - vector4.Y);
			array3[l] = vector5;
			if (!flag)
			{
				continue;
			}
			int componentOffset3 = info.GetComponentOffset(2);
			int componentOffset4 = info.GetComponentOffset(1);
			if (componentOffset3 < 0 || componentOffset4 < 0)
			{
				array4[l] = OneJoint(0);
				continue;
			}
			byte localIdx = vertexBytes[num4 + componentOffset3];
			byte localIdx2 = vertexBytes[num4 + componentOffset3 + 1];
			byte localIdx3 = vertexBytes[num4 + componentOffset3 + 2];
			byte localIdx4 = vertexBytes[num4 + componentOffset3 + 3];
			byte b = vertexBytes[num4 + componentOffset4];
			byte b2 = vertexBytes[num4 + componentOffset4 + 1];
			byte b3 = vertexBytes[num4 + componentOffset4 + 2];
			byte b4 = vertexBytes[num4 + componentOffset4 + 3];
			int item = MapBone(mapping, localIdx, boneNodes.Length);
			int item2 = MapBone(mapping, localIdx2, boneNodes.Length);
			int item3 = MapBone(mapping, localIdx3, boneNodes.Length);
			int item4 = MapBone(mapping, localIdx4, boneNodes.Length);
			float num5 = (float)(int)b / 255f;
			float num6 = (float)(int)b2 / 255f;
			float num7 = (float)(int)b3 / 255f;
			float num8 = (float)(int)b4 / 255f;
			float num9 = num5 + num6 + num7 + num8;
			if (num9 > 0.001f)
			{
				num5 /= num9;
				num6 /= num9;
				num7 /= num9;
				num8 /= num9;
			}
			else
			{
				num5 = 1f;
				num6 = (num7 = (num8 = 0f));
			}
			array4[l] = new (int, float)[4]
			{
				(item, num5),
				(item2, num6),
				(item3, num7),
				(item4, num8)
			};
		}
		if (flag)
		{
			MeshBuilder<VertexPositionNormal, VertexTexture1, VertexJoints4> meshBuilder = new MeshBuilder<VertexPositionNormal, VertexTexture1, VertexJoints4>("Mesh_" + meshIdx);
			PrimitiveBuilder<MaterialBuilder, VertexPositionNormal, VertexTexture1, VertexJoints4> primitiveBuilder = meshBuilder.UsePrimitive(mat);
			for (int m = 0; m + 2 < indices.Length; m += 3)
			{
				int num10 = indices[m];
				int num11 = indices[m + 1];
				int num12 = indices[m + 2];
				if (num10 < vertexCount && num11 < vertexCount && num12 < vertexCount)
				{
					(VertexPositionNormal, VertexTexture1, VertexJoints4) tuple = MakeSkinned(array[num10], array2[num10], array3[num10], array4[num10]);
					(VertexPositionNormal, VertexTexture1, VertexJoints4) tuple2 = MakeSkinned(array[num11], array2[num11], array3[num11], array4[num11]);
					(VertexPositionNormal, VertexTexture1, VertexJoints4) tuple3 = MakeSkinned(array[num12], array2[num12], array3[num12], array4[num12]);
					(VertexPositionNormal, VertexTexture1, VertexJoints4) tuple4 = tuple;
					VertexBuilder<VertexPositionNormal, VertexTexture1, VertexJoints4> a = tuple4;
					(VertexPositionNormal, VertexTexture1, VertexJoints4) tuple5 = tuple2;
					VertexBuilder<VertexPositionNormal, VertexTexture1, VertexJoints4> b5 = tuple5;
					(VertexPositionNormal, VertexTexture1, VertexJoints4) tuple6 = tuple3;
					primitiveBuilder.AddTriangle(a, b5, tuple6);
				}
			}
			scene.AddSkinnedMesh(meshBuilder, armature.WorldMatrix, boneNodes);
			return;
		}
		MeshBuilder<VertexPositionNormal, VertexTexture1> meshBuilder2 = new MeshBuilder<VertexPositionNormal, VertexTexture1>(meshName ?? ("Mesh_" + meshIdx));
		PrimitiveBuilder<MaterialBuilder, VertexPositionNormal, VertexTexture1, VertexEmpty> primitiveBuilder2 = meshBuilder2.UsePrimitive(mat);
		for (int n = 0; n + 2 < indices.Length; n += 3)
		{
			int num13 = indices[n];
			int num14 = indices[n + 1];
			int num15 = indices[n + 2];
			if (num13 < vertexCount && num14 < vertexCount && num15 < vertexCount)
			{
				(VertexPositionNormal, VertexTexture1) tuple7 = (new VertexPositionNormal(in array[num13], in array2[num13]), new VertexTexture1(array3[num13]));
				(VertexPositionNormal, VertexTexture1) tuple8 = (new VertexPositionNormal(in array[num14], in array2[num14]), new VertexTexture1(array3[num14]));
				(VertexPositionNormal, VertexTexture1) tuple9 = (new VertexPositionNormal(in array[num15], in array2[num15]), new VertexTexture1(array3[num15]));
				(VertexPositionNormal, VertexTexture1) tuple10 = tuple7;
				VertexBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty> a2 = tuple10;
				(VertexPositionNormal, VertexTexture1) tuple11 = tuple8;
				VertexBuilder<VertexPositionNormal, VertexTexture1, VertexEmpty> b6 = tuple11;
				(VertexPositionNormal, VertexTexture1) tuple12 = tuple9;
				primitiveBuilder2.AddTriangle(a2, b6, tuple12);
			}
		}
		scene.AddRigidMesh(meshBuilder2, Matrix4x4.Identity);
		bool HasUsable(VertexSemantics sem)
		{
			if (!info.HasSemantic(sem))
			{
				return false;
			}
			int componentOffset5 = info.GetComponentOffset((int)sem);
			if (componentOffset5 < 0)
			{
				return false;
			}
			int num16 = SizeOf(info.GetComponentType((int)sem));
			if (num16 > 0)
			{
				return componentOffset5 + num16 <= stride;
			}
			return false;
		}
	}

	private static (int, float)[] OneJoint(int idx)
	{
		return new (int, float)[4]
		{
			(idx, 1f),
			(0, 0f),
			(0, 0f),
			(0, 0f)
		};
	}

	private static int MapBone(ushort[] mapping, byte localIdx, int boneCount)
	{
		int num = ((mapping != null && localIdx < mapping.Length) ? mapping[localIdx] : localIdx);
		if (num < 0 || num >= boneCount)
		{
			num = 0;
		}
		return num;
	}

	private static ushort[] TryGetBoneMapping(DrawableGeometry geom)
	{
		try
		{
			return geom.BoneIds;
		}
		catch
		{
			return null;
		}
	}

	private static (VertexPositionNormal, VertexTexture1, VertexJoints4) MakeSkinned(global::System.Numerics.Vector3 p, global::System.Numerics.Vector3 n, global::System.Numerics.Vector2 uv, (int, float)[] jw)
	{
		return (new VertexPositionNormal(in p, in n), new VertexTexture1(uv), new VertexJoints4(jw[0], jw[1], jw[2], jw[3]));
	}

	private static global::System.Numerics.Vector3 ReadComp3(VertexDeclaration info, byte[] b, int basePos, VertexSemantics sem)
	{
		int componentOffset = info.GetComponentOffset((int)sem);
		VertexComponentType componentType = info.GetComponentType((int)sem);
		if (componentOffset < 0)
		{
			return global::System.Numerics.Vector3.Zero;
		}
		int num = basePos + componentOffset;
		switch (componentType)
		{
		case VertexComponentType.Float3:
		case VertexComponentType.Float4:
			return new global::System.Numerics.Vector3(BitConverter.ToSingle(b, num), BitConverter.ToSingle(b, num + 4), BitConverter.ToSingle(b, num + 8));
		case VertexComponentType.Half4:
			return new global::System.Numerics.Vector3(HalfToFloat(BitConverter.ToUInt16(b, num)), HalfToFloat(BitConverter.ToUInt16(b, num + 2)), HalfToFloat(BitConverter.ToUInt16(b, num + 4)));
		default:
			return global::System.Numerics.Vector3.Zero;
		}
	}

	private static global::System.Numerics.Vector2 ReadUV(VertexDeclaration info, byte[] b, int basePos)
	{
		int index = 6;
		int componentOffset = info.GetComponentOffset(index);
		VertexComponentType componentType = info.GetComponentType(index);
		if (componentOffset < 0)
		{
			return global::System.Numerics.Vector2.Zero;
		}
		int num = basePos + componentOffset;
		return componentType switch
		{
			VertexComponentType.Float2 => new global::System.Numerics.Vector2(BitConverter.ToSingle(b, num), BitConverter.ToSingle(b, num + 4)), 
			VertexComponentType.Half2 => new global::System.Numerics.Vector2(HalfToFloat(BitConverter.ToUInt16(b, num)), HalfToFloat(BitConverter.ToUInt16(b, num + 2))), 
			_ => global::System.Numerics.Vector2.Zero, 
		};
	}

	private static global::System.Numerics.Vector3 ReadNormal(VertexDeclaration info, byte[] b, int basePos)
	{
		int index = 3;
		int componentOffset = info.GetComponentOffset(index);
		VertexComponentType componentType = info.GetComponentType(index);
		if (componentOffset < 0)
		{
			return global::System.Numerics.Vector3.UnitZ;
		}
		int num = basePos + componentOffset;
		global::System.Numerics.Vector3 value;
		switch (componentType)
		{
		case VertexComponentType.Float3:
		case VertexComponentType.Float4:
			value = new global::System.Numerics.Vector3(BitConverter.ToSingle(b, num), BitConverter.ToSingle(b, num + 4), BitConverter.ToSingle(b, num + 8));
			break;
		case VertexComponentType.RGBA8SNorm:
			value = new global::System.Numerics.Vector3((float)(sbyte)b[num] / 127f, (float)(sbyte)b[num + 1] / 127f, (float)(sbyte)b[num + 2] / 127f);
			break;
		case VertexComponentType.Half4:
			value = new global::System.Numerics.Vector3(HalfToFloat(BitConverter.ToUInt16(b, num)), HalfToFloat(BitConverter.ToUInt16(b, num + 2)), HalfToFloat(BitConverter.ToUInt16(b, num + 4)));
			break;
		default:
			return global::System.Numerics.Vector3.UnitZ;
		}
		if (!(value.LengthSquared() < 1E-08f))
		{
			return global::System.Numerics.Vector3.Normalize(value);
		}
		return global::System.Numerics.Vector3.UnitZ;
	}

	private static float HalfToFloat(ushort h)
	{
		uint num = (uint)((h >> 15) & 1);
		uint num2 = (uint)((h >> 10) & 0x1F);
		uint num3 = (uint)(h & 0x3FF);
		uint value;
		switch (num2)
		{
		case 0u:
			if (num3 == 0)
			{
				value = num << 31;
				break;
			}
			while ((num3 & 0x400) == 0)
			{
				num3 <<= 1;
				num2--;
			}
			num2++;
			num3 &= 0xFFFFFBFFu;
			value = (num << 31) | (num2 + 112 << 23) | (num3 << 13);
			break;
		case 31u:
			value = (num << 31) | 0x7F800000 | (num3 << 13);
			break;
		default:
			value = (num << 31) | (num2 + 112 << 23) | (num3 << 13);
			break;
		}
		return BitConverter.Int32BitsToSingle((int)value);
	}
}
