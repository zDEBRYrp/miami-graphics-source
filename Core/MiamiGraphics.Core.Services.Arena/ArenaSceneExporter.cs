using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using CodeWalker.GameFiles;
using ImageMagick;
using MiamiGraphics.Core.Gunsmith;
using MiamiGraphics.Core.Native;
using SharpDX;
using SharpGLTF.Animations;
using SharpGLTF.Geometry;
using SharpGLTF.Geometry.VertexTypes;
using SharpGLTF.Materials;
using SharpGLTF.Scenes;
using SharpGLTF.Transforms;

namespace MiamiGraphics.Core.Services.Arena;

public static class ArenaSceneExporter
{
	public sealed class ExternalModel
	{
		public string? Name { get; init; }

		public string? TxdName { get; init; }

		public DrawableBase Drawable { get; init; }

		public Dictionary<string, Texture> Textures { get; init; } = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
	}

	public sealed class GameTxdSource
	{
		public Func<uint, string?> NameOf { get; init; } = (uint _) => (string?)null;

		public Func<string, string?> ParentOf { get; init; } = (string _) => (string?)null;

		public Func<string, YtdFile?> Load { get; init; } = (string _) => (YtdFile?)null;
	}

	public sealed class Options
	{
		public int MaxTextureSize { get; init; } = 1024;

		public int MaxClipTextureSize { get; init; } = 4096;

		public int WebpQuality { get; init; } = 82;

		public int AnimFps { get; init; } = 24;

		public Func<uint, string, ExternalModel?>? ResolveExternal { get; init; }

		public IReadOnlyList<ArenaEntity>? ExtraEntities { get; init; }

		public bool OnlyExtra { get; init; }

		public Action<string>? Log { get; init; }

		public bool HdTextures { get; init; }

		public bool TerrainLayers { get; init; }

		public int MaxOverlayTextureSize { get; init; }

		public Func<string, int>? MaxTextureFor { get; init; }

		public Func<string, string?, bool>? SkipOutside { get; init; }

		public (global::System.Numerics.Vector2 center, float radius)? OutsideNear { get; init; }

		public Func<ArenaEntity, bool>? OutsideKeep { get; init; }

		public bool ExtraIsStreet { get; init; }

		public IReadOnlySet<string>? StreetOwn { get; init; }

		public Func<ArenaEntity, bool>? ExtraOwn { get; init; }

		public GameTxdSource? GameTxds { get; init; }

		public int Format { get; init; } = 3;

		public PlaceBaseV4.Settings V4 { get; init; } = new PlaceBaseV4.Settings();
	}

	internal sealed class SkinRig
	{
		public NodeBuilder[] Joints { get; init; } = Array.Empty<NodeBuilder>();

		public Matrix4x4[] InverseBind { get; init; } = Array.Empty<Matrix4x4>();

		public double Loop { get; init; }
	}

	internal sealed class Params
	{
		public readonly Dictionary<string, object?> Map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

		public string? Tex(string n)
		{
			if (!Map.TryGetValue(n, out object value))
			{
				return null;
			}
			return (value as TextureBase)?.Name;
		}

		public SharpDX.Vector4? Vec(string n)
		{
			if (!Map.TryGetValue(n, out object value) || !(value is SharpDX.Vector4))
			{
				return null;
			}
			return (SharpDX.Vector4)value;
		}
	}

	private static readonly string[] ShaderNames;

	public const uint OnlyInPassFlags = 713031680u;

	public const int ExporterLevel = 3;

	private static readonly Dictionary<uint, string> KnownParams;

	static ArenaSceneExporter()
	{
		ShaderNames = "albedo_alpha alpha blend_2lyr cable cloth_default cloth_normal_spec cloth_normal_spec_alpha cloth_normal_spec_cutout cloth_normal_spec_tnt cloth_spec_alpha clouds_altitude clouds_anim clouds_animsoft clouds_fast clouds_fog clouds_soft cpv_only cutout cutout_fence cutout_fence_normal cutout_hard cutout_tnt decal decal_amb_only decal_diff_only_um decal_dirt decal_emissive_only decal_emissivenight_only decal_glue decal_normal_only decal_normal_spec_um decal_shadow_only decal_spec_only decal_tnt default default_detail default_noedge default_spec default_terrain_wet default_tnt default_um distance_map emissive emissive_additive_alpha emissive_additive_uv_alpha emissive_alpha emissive_alpha_tnt emissive_clip emissive_speclum emissive_speedometer emissive_tnt emissivenight emissivenight_alpha emissivenight_geomnightonly emissivestrong emissivestrong_alpha glass glass_breakable glass_breakable_screendooralpha glass_displacement glass_emissive glass_emissive_alpha glass_emissivenight glass_emissivenight_alpha glass_env glass_normal_spec_reflect glass_pv glass_pv_env glass_reflect glass_shrink glass_spec grass grass_batch grass_fur grass_fur_mask minimap mirror_crack mirror_decal mirror_default normal normal_alpha normal_cubemap_reflect normal_cutout normal_decal normal_decal_pxm normal_decal_pxm_tnt normal_decal_tnt normal_detail normal_detail_dpm normal_diffspec normal_diffspec_detail normal_diffspec_detail_dpm normal_diffspec_detail_dpm_tnt normal_diffspec_detail_tnt normal_diffspec_tnt normal_pxm normal_pxm_tnt normal_reflect normal_reflect_decal normal_spec normal_spec_alpha normal_spec_batch normal_spec_cubemap_reflect normal_spec_cutout normal_spec_cutout_tnt normal_spec_decal normal_spec_decal_detail normal_spec_decal_nopuddle normal_spec_decal_pxm normal_spec_decal_tnt normal_spec_detail normal_spec_detail_dpm normal_spec_detail_dpm_tnt normal_spec_detail_dpm_vertdecal_tnt normal_spec_detail_tnt normal_spec_dpm normal_spec_emissive normal_spec_pxm normal_spec_pxm_tnt normal_spec_reflect normal_spec_reflect_alpha normal_spec_reflect_decal normal_spec_reflect_emissivenight normal_spec_reflect_emissivenight_alpha normal_spec_tnt normal_spec_twiddle_tnt normal_spec_um normal_spec_wrinkle normal_terrain_wet normal_tnt normal_um normal_um_tnt parallax parallax_specmap ped ped_alpha ped_cloth ped_cloth_enveff ped_decal ped_decal_decoration ped_decal_exp ped_decal_nodiff ped_default ped_default_cloth ped_default_enveff ped_default_mp ped_default_palette ped_emissive ped_enveff ped_fur ped_hair_cutout_alpha ped_hair_spiked ped_nopeddamagedecals ped_palette ped_wrinkle ped_wrinkle_cloth ped_wrinkle_cloth_enveff ped_wrinkle_cs ped_wrinkle_enveff ptfx_model radar reflect reflect_decal silhouettelayer sky_system spec spec_alpha spec_const spec_decal spec_reflect spec_reflect_alpha spec_reflect_decal spec_tnt spec_twiddle_tnt terrain_cb_4lyr terrain_cb_4lyr_2tex terrain_cb_w_4lyr terrain_cb_w_4lyr_2tex terrain_cb_w_4lyr_2tex_blend terrain_cb_w_4lyr_2tex_blend_lod terrain_cb_w_4lyr_2tex_blend_pxm terrain_cb_w_4lyr_2tex_blend_pxm_spm terrain_cb_w_4lyr_2tex_pxm terrain_cb_w_4lyr_cm terrain_cb_w_4lyr_cm_pxm terrain_cb_w_4lyr_cm_pxm_tnt terrain_cb_w_4lyr_cm_tnt terrain_cb_w_4lyr_lod terrain_cb_w_4lyr_pxm terrain_cb_w_4lyr_pxm_spm terrain_cb_w_4lyr_spec terrain_cb_w_4lyr_spec_int terrain_cb_w_4lyr_spec_int_pxm terrain_cb_w_4lyr_spec_pxm trees trees_lod trees_lod2 trees_lod_tnt trees_normal trees_normal_diffspec trees_normal_diffspec_tnt trees_normal_spec trees_normal_spec_tnt trees_shadow_proxy trees_tnt vehicle_badges vehicle_basic vehicle_blurredrotor vehicle_blurredrotor_emissive vehicle_cloth vehicle_cloth2 vehicle_cutout vehicle_dash_emissive vehicle_dash_emissive_opaque vehicle_decal vehicle_decal2 vehicle_detail vehicle_detail2 vehicle_emissive_alpha vehicle_emissive_opaque vehicle_generic vehicle_interior vehicle_interior2 vehicle_licenseplate vehicle_lightsemissive vehicle_lightsemissive_siren vehicle_mesh vehicle_mesh2_enveff vehicle_mesh_enveff vehicle_paint1 vehicle_paint1_enveff vehicle_paint2 vehicle_paint2_enveff vehicle_paint3 vehicle_paint3_enveff vehicle_paint3_lvr vehicle_paint4 vehicle_paint4_emissive vehicle_paint4_enveff vehicle_paint5_enveff vehicle_paint6 vehicle_paint6_enveff vehicle_paint7 vehicle_paint7_enveff vehicle_paint8 vehicle_paint9 vehicle_shuts vehicle_tire vehicle_tire_emissive vehicle_track vehicle_track2 vehicle_track2_emissive vehicle_track_ammo vehicle_track_emissive vehicle_track_siren vehicle_vehglass vehicle_vehglass_inner water_fountain water_poolenv water_river water_riverfoam water_riverlod water_riverocean water_rivershallow water_shallow water_terrainfoam weapon_emissive_tnt weapon_emissivestrong_alpha weapon_normal_spec_alpha weapon_normal_spec_cutout_palette weapon_normal_spec_detail_palette weapon_normal_spec_detail_tnt weapon_normal_spec_palette weapon_normal_spec_tnt ".Split(' ', StringSplitOptions.RemoveEmptyEntries);
		KnownParams = new string[17]
		{
			"DiffuseSampler", "BumpSampler", "SpecSampler", "DetailSampler", "TintPaletteSampler", "EnvironmentSampler", "tintPaletteSelector", "emissiveMultiplier", "specularIntensityMult", "bumpiness",
			"HardAlphaBlend", "globalAnimUV0", "globalAnimUV1", "TextureSampler_layer0", "TextureSampler_layer1", "TextureSampler_layer2", "TextureSampler_layer3"
		}.ToDictionary((string s) => JenkHash.GenHash(s.ToLowerInvariant()), (string s) => s);
		string[] shaderNames = ShaderNames;
		foreach (string obj in shaderNames)
		{
			JenkIndex.Ensure(obj);
			JenkIndex.Ensure(obj + ".sps");
		}
	}

	public static bool TouchesCircle(ArenaEntity e, global::System.Numerics.Vector3? bbMin, global::System.Numerics.Vector3? bbMax, global::System.Numerics.Vector2 center, float radius, float bigSide = 20f)
	{
		if (global::System.Numerics.Vector2.DistanceSquared(new global::System.Numerics.Vector2(e.Position.X, e.Position.Y), center) <= radius * radius)
		{
			return true;
		}
		if (bbMin.HasValue)
		{
			global::System.Numerics.Vector3 valueOrDefault = bbMin.GetValueOrDefault();
			if (bbMax.HasValue)
			{
				global::System.Numerics.Vector3 valueOrDefault2 = bbMax.GetValueOrDefault();
				global::System.Numerics.Vector3 vector = ((e.Scale == default(global::System.Numerics.Vector3)) ? global::System.Numerics.Vector3.One : e.Scale);
				float num = Math.Max((valueOrDefault2.X - valueOrDefault.X) * vector.X, (valueOrDefault2.Y - valueOrDefault.Y) * vector.Y);
				if (num < bigSide)
				{
					return false;
				}
				if ((valueOrDefault2.Z - valueOrDefault.Z) * vector.Z > 0.6f * num)
				{
					return false;
				}
				float num2 = float.MaxValue;
				float num3 = float.MaxValue;
				float num4 = float.MinValue;
				float num5 = float.MinValue;
				for (int i = 0; i < 8; i++)
				{
					global::System.Numerics.Vector3 vector2 = global::System.Numerics.Vector3.Transform(new global::System.Numerics.Vector3(((i & 1) == 0) ? valueOrDefault.X : valueOrDefault2.X, ((i & 2) == 0) ? valueOrDefault.Y : valueOrDefault2.Y, ((i & 4) == 0) ? valueOrDefault.Z : valueOrDefault2.Z) * vector, e.Orientation) + e.Position;
					num2 = Math.Min(num2, vector2.X);
					num3 = Math.Min(num3, vector2.Y);
					num4 = Math.Max(num4, vector2.X);
					num5 = Math.Max(num5, vector2.Y);
				}
				float num6 = Math.Max(Math.Max(num2 - center.X, 0f), center.X - num4);
				float num7 = Math.Max(Math.Max(num3 - center.Y, 0f), center.Y - num5);
				return num6 * num6 + num7 * num7 <= radius * radius;
			}
		}
		return false;
	}

	internal static object ExportTextureV3(Texture t, string key, string where, bool palette, int max, string outDir, int quality)
	{
		int width = t.Width;
		int height = t.Height;
		string text;
		if (palette)
		{
			text = "tex/" + SafeName(key) + ".png";
			File.WriteAllBytes(Path.Combine(outDir, text), TextureCodec.ToPng(t));
		}
		else
		{
			byte[] array = null;
			int num = t.Width;
			int num2 = t.Height;
			if (NativeCodecs.Textures)
			{
				BcFormat? bcFormat = NativeCodecs.FromCodeWalker(t.Format);
				if (bcFormat.HasValue)
				{
					BcFormat valueOrDefault = bcFormat.GetValueOrDefault();
					byte[] array2 = t.Data?.FullData;
					if (array2 != null)
					{
						long num3 = 0L;
						int num4 = Math.Max(1, (int)t.Levels);
						for (int i = 0; i + 1 < num4; i++)
						{
							if (num <= max && num2 <= max)
							{
								break;
							}
							num3 += DdsFile.LevelBytes(valueOrDefault, num, num2);
							num = Math.Max(1, num >> 1);
							num2 = Math.Max(1, num2 >> 1);
						}
						if (num3 + DdsFile.LevelBytes(valueOrDefault, num, num2) <= array2.Length)
						{
							array = MgNative.TryDecode(valueOrDefault, array2.AsSpan((int)num3), num, num2);
						}
					}
				}
			}
			using MagickImage magickImage = ((array != null) ? new MagickImage() : new MagickImage(TextureCodec.ToPng(t)));
			if (array != null)
			{
				magickImage.ReadPixels(array, new PixelReadSettings((uint)num, (uint)num2, StorageType.Char, PixelMapping.BGRA));
			}
			if (magickImage.Width > max || magickImage.Height > max)
			{
				magickImage.Resize(new MagickGeometry((uint)max, (uint)max)
				{
					IgnoreAspectRatio = false
				});
			}
			width = (int)magickImage.Width;
			height = (int)magickImage.Height;
			magickImage.Quality = (uint)quality;
			magickImage.Settings.SetDefine(MagickFormat.WebP, "alpha-quality", "90");
			text = "tex/" + SafeName(key) + ".webp";
			magickImage.Write(Path.Combine(outDir, text), MagickFormat.WebP);
		}
		return new
		{
			file = text,
			name = t.Name,
			w = (int)t.Width,
			h = (int)t.Height,
			pw = width,
			ph = height,
			where = where,
			fmt = t.Format.ToString()
		};
	}

	public static void Export(ArenaBase b, string outDir, Options? opt = null)
	{
		if (opt == null)
		{
			opt = new Options();
		}
		Action<string> log = opt.Log ?? ((Action<string>)((string _) =>
		{
		}));
		Stopwatch stopwatch = Stopwatch.StartNew();
		Stopwatch stopwatch2 = new Stopwatch();
		Stopwatch tTex = new Stopwatch();
		Stopwatch stopwatch3 = new Stopwatch();
		Directory.CreateDirectory(Path.Combine(outDir, "geo"));
		Directory.CreateDirectory(Path.Combine(outDir, "tex"));
		PlaceBaseV4.Writer v4 = ((opt.Format >= 4) ? new PlaceBaseV4.Writer(outDir, opt.V4, log) : null);
		Dictionary<string, object> dictionary = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, object> texOut = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
		HashSet<string> texDone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		List<(Texture t, string key, string where, bool palette, int max)> texJobs = new List<(Texture, string, string, bool, int)>();
		HashSet<string> ov = new HashSet<string>(b.OverlayNames, StringComparer.OrdinalIgnoreCase);
		List<string> list = new List<string>();
		Dictionary<string, YtdFile?> ytdCache = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<string, YtdFile?> gameYtdCache = new Dictionary<string, YtdFile>(StringComparer.OrdinalIgnoreCase);
		Dictionary<uint, string> finalName = new Dictionary<uint, string>();
		IEnumerable<ArenaEntity> enumerable;
		if (opt.SkipOutside != null)
		{
			enumerable = b.Outside.Where((ArenaEntity e) => !opt.SkipOutside(e.Archetype, b.EntityYmap(e)));
		}
		else
		{
			IEnumerable<ArenaEntity> outside = b.Outside;
			enumerable = outside;
		}
		IEnumerable<ArenaEntity> enumerable2 = enumerable;
		if (opt.OutsideKeep != null)
		{
			enumerable2 = enumerable2.Where(opt.OutsideKeep);
		}
		else
		{
			(global::System.Numerics.Vector2, float)? outsideNear = opt.OutsideNear;
			if (outsideNear.HasValue)
			{
				(global::System.Numerics.Vector2 center, float radius) near = outsideNear.GetValueOrDefault();
				enumerable2 = enumerable2.Where((ArenaEntity e) => global::System.Numerics.Vector2.DistanceSquared(new global::System.Numerics.Vector2(e.Position.X, e.Position.Y), near.center) <= near.radius * near.radius);
			}
		}
		IEnumerable<ArenaEntity> first;
		if (!opt.OnlyExtra)
		{
			first = b.Mlos.SelectMany((ArenaMlo arenaMlo) => arenaMlo.Entities).Concat(enumerable2);
		}
		else
		{
			IEnumerable<ArenaEntity> outside = Enumerable.Empty<ArenaEntity>();
			first = outside;
		}
		List<ArenaEntity> source = (from e in first.Concat(opt.ExtraEntities ?? Array.Empty<ArenaEntity>())
			where (e.Flags & 0x2A800000) == 0
			select e).ToList();
		foreach (var item7 in source.Select((ArenaEntity e) => (ArchetypeHash: e.ArchetypeHash, Archetype: e.Archetype)).Distinct().ToList())
		{
			uint item = item7.ArchetypeHash;
			string item2 = item7.Archetype;
			string text = item2;
			DrawableBase drawableBase = null;
			stopwatch2.Start();
			DrawableBase drawableBase2 = (b.HasModel(text) ? b.LoadDrawable(text) : null);
			stopwatch2.Stop();
			string src;
			Dictionary<string, Texture> embedded;
			Func<string, (Texture, string, string)?> func;
			if (drawableBase2 != null)
			{
				drawableBase = drawableBase2;
				src = "base";
				embedded = EmbeddedOf(drawableBase);
				Dictionary<string, string> embWhere = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				if (opt.HdTextures)
				{
					string[] array = new string[2]
					{
						text + "+hidr",
						text + "+hifr"
					};
					foreach (string text2 in array)
					{
						if (!b.Has(text2 + ".ytd"))
						{
							continue;
						}
						YtdFile ytdFile = Ytd(text2);
						if (ytdFile == null)
						{
							continue;
						}
						Texture[] array2 = ytdFile.TextureDict?.Textures?.data_items ?? Array.Empty<Texture>();
						foreach (Texture texture in array2)
						{
							if (texture != null && texture.Name != null)
							{
								embedded[texture.Name] = texture;
								embWhere[texture.Name] = "ytd:" + text2;
							}
						}
					}
				}
				ExternalModel vanillaArch = null;
				List<string> chain;
				if (b.Archetypes.TryGetValue(item, out Archetype value))
				{
					chain = TxdChain(TxdName(value.TextureDict.Hash));
				}
				else
				{
					vanillaArch = opt.ResolveExternal?.Invoke(item, text);
					chain = (string.IsNullOrEmpty(vanillaArch?.TxdName) ? new List<string>() : TxdChain(vanillaArch.TxdName));
				}
				string modelWhere = (b.Has(text + ".ydr") ? ("ydr:" + text) : ("yft:" + text));
				func = (string tn) =>
				{
					string value7;
					if (embedded.TryGetValue(tn, out Texture value6))
					{
						return (value6, KeyOf(value6), embWhere.TryGetValue(tn, out value7) ? value7 : modelWhere);
					}
					foreach (string item8 in chain)
					{
						string[] array9 = ((!opt.HdTextures) ? new string[1] { item8 } : new string[2]
						{
							item8 + "+hi",
							item8
						});
						foreach (string text11 in array9)
						{
							if (!opt.HdTextures || b.Has(text11 + ".ytd"))
							{
								Texture texture2 = Ytd(text11)?.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture x) => x.Name.Equals(tn, StringComparison.OrdinalIgnoreCase));
								if (texture2 != null)
								{
									return (texture2, opt.HdTextures ? (tn.ToLowerInvariant() + "@" + item8.ToLowerInvariant()) : tn.ToLowerInvariant(), "ytd:" + text11);
								}
							}
						}
						Texture texture3 = GameYtd(item8)?.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture x) => x.Name.Equals(tn, StringComparison.OrdinalIgnoreCase));
						if (texture3 != null)
						{
							return (texture3, KeyOf(texture3), "vanilla");
						}
					}
					Texture value8;
					return (vanillaArch != null && vanillaArch.Textures.TryGetValue(tn, out value8)) ? new (Texture, string, string)?((value8, KeyOf(value8), "vanilla")) : (((Texture, string, string)?)null);
				};
			}
			else
			{
				stopwatch2.Start();
				ExternalModel ext = opt.ResolveExternal?.Invoke(item, text);
				stopwatch2.Stop();
				if (ext?.Drawable == null)
				{
					list.Add(text);
					continue;
				}
				if (!string.IsNullOrEmpty(ext.Name))
				{
					text = ext.Name.ToLowerInvariant();
				}
				drawableBase = ext.Drawable;
				src = "vanilla";
				embedded = EmbeddedOf(drawableBase);
				List<string> baseChain = ((!string.IsNullOrEmpty(ext.TxdName) && b.Has(ext.TxdName + ".ytd")) ? b.TxdChain(ext.TxdName) : new List<string>());
				func = (string tn) =>
				{
					if (embedded.TryGetValue(tn, out Texture value6))
					{
						return (value6, KeyOf(value6), "vanilla");
					}
					foreach (string item9 in baseChain)
					{
						Texture texture2 = Ytd(item9)?.TextureDict?.Textures?.data_items?.FirstOrDefault((Texture x) => x.Name.Equals(tn, StringComparison.OrdinalIgnoreCase));
						if (texture2 != null)
						{
							return (texture2, tn.ToLowerInvariant(), "ytd:" + item9);
						}
					}
					Texture value7;
					return ext.Textures.TryGetValue(tn, out value7) ? new (Texture, string, string)?((value7, KeyOf(value7), "vanilla")) : (((Texture, string, string)?)null);
				};
			}
			List<object> list2 = new List<object>();
			SceneBuilder sceneBuilder = new SceneBuilder();
			ShaderFX[] array3 = drawableBase.ShaderGroup?.Shaders?.data_items ?? Array.Empty<ShaderFX>();
			Dictionary<int, object> dictionary2 = UvClipsOf(b, item, text, log);
			SkinRig skinRig = RigOf(b, item, text, drawableBase, opt.AnimFps, log);
			DrawableModel[] array4 = HighestModels(drawableBase);
			Bone[] array5 = drawableBase.Skeleton?.Bones?.Items;
			int num3 = 0;
			v4?.BeginArchetype();
			DrawableModel[] array6 = array4;
			foreach (DrawableModel drawableModel in array6)
			{
				Matrix4x4? xf = null;
				int num4 = -1;
				if (drawableModel.HasSkin == 0 && array5 != null && drawableModel.BoneIndex < array5.Length)
				{
					num4 = drawableModel.BoneIndex;
					if (drawableModel.BoneIndex > 0)
					{
						Matrix absTransform = array5[drawableModel.BoneIndex].AbsTransform;
						Matrix4x4 value2 = new Matrix4x4(absTransform.M11, absTransform.M12, absTransform.M13, 0f, absTransform.M21, absTransform.M22, absTransform.M23, 0f, absTransform.M31, absTransform.M32, absTransform.M33, 0f, absTransform.M41, absTransform.M42, absTransform.M43, 1f);
						if (!value2.IsIdentity)
						{
							xf = value2;
						}
					}
				}
				DrawableGeometry[] array7 = drawableModel.Geometries ?? Array.Empty<DrawableGeometry>();
				foreach (DrawableGeometry drawableGeometry in array7)
				{
					if (drawableGeometry?.VertexData?.VertexBytes == null || drawableGeometry.IndexBuffer?.Indices == null)
					{
						continue;
					}
					ShaderFX shaderFX = ((drawableGeometry.ShaderID < array3.Length) ? array3[drawableGeometry.ShaderID] : null);
					Params obj = ShaderParams(shaderFX);
					string text3 = shaderFX?.Name.ToString() ?? "";
					string text4 = obj.Tex("DiffuseSampler");
					if (text4 == null && (opt.HdTextures || opt.TerrainLayers))
					{
						text4 = obj.Tex("TextureSampler_layer0") ?? obj.Tex("TextureSampler_layer1") ?? obj.Tex("TextureSampler_layer2");
					}
					string text5 = obj.Tex("TintPaletteSampler");
					string key = null;
					string palKey = null;
					string text6 = null;
					if (text4 != null)
					{
						(Texture, string, string)? tuple = func(text4);
						if (tuple.HasValue)
						{
							(Texture, string, string) valueOrDefault = tuple.GetValueOrDefault();
							key = valueOrDefault.Item2;
							text6 = valueOrDefault.Item3;
							bool flag = FromOverlay(valueOrDefault.Item3);
							bool flag2 = dictionary2.ContainsKey(drawableGeometry.ShaderID) & flag;
							Texture item3 = valueOrDefault.Item1;
							string item4 = valueOrDefault.Item2;
							string item5 = valueOrDefault.Item3;
							int max;
							if (flag2)
							{
								max = opt.MaxClipTextureSize;
							}
							else
							{
								max = ((flag && opt.MaxOverlayTextureSize > 0) ? opt.MaxOverlayTextureSize : (opt.MaxTextureFor?.Invoke(text) ?? opt.MaxTextureSize));
							}
							WriteTex(item3, item4, item5, palette: false, max, text);
						}
					}
					if (text5 != null)
					{
						(Texture, string, string)? tuple = func(text5);
						if (tuple.HasValue)
						{
							(Texture, string, string) valueOrDefault2 = tuple.GetValueOrDefault();
							palKey = valueOrDefault2.Item2;
							WriteTex(valueOrDefault2.Item1, valueOrDefault2.Item2, valueOrDefault2.Item3, palette: true, opt.MaxTextureSize, text);
						}
					}
					object terr = null;
					bool flag3 = (opt.HdTextures || opt.TerrainLayers) && skinRig == null && text3.StartsWith("terrain_cb", StringComparison.OrdinalIgnoreCase);
					if (flag3)
					{
						string[] array8 = new string[4];
						for (int num5 = 0; num5 < 4; num5++)
						{
							string text7 = obj.Tex("TextureSampler_layer" + num5);
							if (text7 != null)
							{
								(Texture, string, string)? tuple = func(text7);
								if (tuple.HasValue)
								{
									(Texture, string, string) valueOrDefault3 = tuple.GetValueOrDefault();
									array8[num5] = valueOrDefault3.Item2;
									WriteTex(valueOrDefault3.Item1, valueOrDefault3.Item2, valueOrDefault3.Item3, palette: false, opt.MaxTextureFor?.Invoke(text) ?? opt.MaxTextureSize, text);
								}
							}
						}
						string text8 = null;
						string text9 = obj.Tex("lookupSampler");
						if (text9 != null)
						{
							(Texture, string, string)? tuple = func(text9);
							if (tuple.HasValue)
							{
								(Texture, string, string) valueOrDefault4 = tuple.GetValueOrDefault();
								text8 = valueOrDefault4.Item2;
								WriteTex(valueOrDefault4.Item1, valueOrDefault4.Item2, valueOrDefault4.Item3, palette: true, opt.MaxTextureSize, text);
							}
						}
						string text10 = text3.ToLowerInvariant();
						string[] l = array8;
						string m = text8;
						string mode;
						if (text10.Contains("_cm"))
						{
							mode = "cm";
						}
						else
						{
							mode = ((text10 == "terrain_cb_w_4lyr_lod") ? "lod" : "remix");
						}
						terr = new { l, m, mode };
					}
					if (!((skinRig != null) ? (!AddSkinnedMesh(sceneBuilder, drawableGeometry, "m" + num3, skinRig, xf, (skinRig.Joints.Length != 1) ? num4 : 0)) : ((v4 != null) ? (!v4.AddMesh(drawableGeometry, xf, flag3)) : (flag3 ? (!AddTerrainMesh(sceneBuilder, drawableGeometry, "m" + num3, xf)) : (!AddMesh(sceneBuilder, drawableGeometry, "m" + num3, xf))))))
					{
						list2.Add(new
						{
							sh = text3,
							tex = text4,
							key = key,
							where = text6,
							pal = text5,
							palKey = palKey,
							palRow = (int)(obj.Vec("tintPaletteSelector")?.X ?? 0f),
							palCols = ((text5 != null) ? PaletteColumns(drawableGeometry) : null),
							va = MeanVertexAlpha(drawableGeometry),
							kind = KindOf(text3),
							emis = obj.Vec("emissiveMultiplier")?.X,
							verts = drawableGeometry.VertexData.VertexCount,
							bucket = shaderFX?.RenderBucket,
							uv = (dictionary2.TryGetValue(drawableGeometry.ShaderID, out var value3) ? value3 : null),
							terr = terr
						});
						num3++;
					}
				}
			}
			if (num3 == 0)
			{
				v4?.DiscardArchetype();
				list.Add(text + " (нет геометрии)");
				continue;
			}
			int[] pk = null;
			string glb = null;
			if (v4 == null || skinRig != null)
			{
				stopwatch3.Start();
				sceneBuilder.ToGltf2().SaveGLB(Path.Combine(outDir, "geo", text + ".glb"));
				stopwatch3.Stop();
				if (v4 != null)
				{
					v4.EndArchetype(text);
					glb = "geo/" + text + ".glb";
				}
			}
			else
			{
				pk = v4.EndArchetype(text);
			}
			finalName[item] = text;
			dictionary[text] = ((v4 != null) ? ((object)new
			{
				src = src,
				meshes = list2,
				lights = ((drawableBase as Drawable)?.LightAttributes?.data_items?.Length ?? ((drawableBase as FragDrawable)?.OwnerFragment?.LightAttributes?.data_items?.Length).GetValueOrDefault()),
				ls = (opt.HdTextures ? LightsOf(drawableBase) : null),
				anim = ((skinRig != null) ? new
				{
					loop = Math.Round(skinRig.Loop, 3),
					bones = skinRig.Joints.Length
				} : null),
				pk = pk,
				glb = glb
			}) : ((object)new
			{
				src = src,
				meshes = list2,
				lights = ((drawableBase as Drawable)?.LightAttributes?.data_items?.Length ?? ((drawableBase as FragDrawable)?.OwnerFragment?.LightAttributes?.data_items?.Length).GetValueOrDefault()),
				ls = (opt.HdTextures ? LightsOf(drawableBase) : null),
				anim = ((skinRig != null) ? new
				{
					loop = Math.Round(skinRig.Loop, 3),
					bones = skinRig.Joints.Length
				} : null)
			}));
		}
		if (texJobs.Count > 0)
		{
			tTex.Start();
			object?[] done = new object[texJobs.Count];
			object logLock = new object();
			Parallel.For(0, texJobs.Count, new ParallelOptions
			{
				MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount - 1)
			}, (int i) =>
			{
				var (t, text11, text12, palette, max2) = texJobs[i];
				try
				{
					done[i] = ExportTextureV3(t, text11, text12, palette, max2, outDir, opt.WebpQuality);
				}
				catch (Exception ex)
				{
					lock (logLock)
					{
						log("текстура " + text11 + ": " + ex.Message);
					}
				}
			});
			for (int num6 = 0; num6 < texJobs.Count; num6++)
			{
				object obj2 = done[num6];
				if (obj2 != null)
				{
					texOut[texJobs[num6].key] = obj2;
				}
				else
				{
					texOut.Remove(texJobs[num6].key);
				}
			}
			tTex.Stop();
		}
		var mlos = b.Mlos.Select((ArenaMlo arenaMlo) => new
		{
			name = arenaMlo.Name,
			p = V(arenaMlo.Position),
			q = Q(arenaMlo.Orientation),
			placed = arenaMlo.Placed,
			rooms = arenaMlo.Rooms.Select((ArenaRoom r) => new
			{
				name = r.Name,
				min = V(r.Min),
				max = V(r.Max)
			})
		});
		HashSet<ArenaEntity> streetSet = (opt.ExtraIsStreet ? new HashSet<ArenaEntity>((opt.ExtraEntities ?? Array.Empty<ArenaEntity>()).Where((ArenaEntity e) =>
		{
			IReadOnlySet<string>? streetOwn = opt.StreetOwn;
			if (streetOwn == null || !streetOwn.Contains(e.Archetype))
			{
				Func<ArenaEntity, bool>? extraOwn = opt.ExtraOwn;
				if (extraOwn == null)
				{
					return true;
				}
				return !extraOwn(e);
			}
			return false;
		})) : null);
		List<ArenaEntity> list3 = source.Where((ArenaEntity e) => finalName.ContainsKey(e.ArchetypeHash)).ToList();
		List<object> list4 = list3.Select((ArenaEntity e) =>
		{
			HashSet<ArenaEntity> hashSet5 = streetSet;
			return (hashSet5 == null || !hashSet5.Contains(e)) ? ((object)new
			{
				a = finalName[e.ArchetypeHash],
				p = V(e.Position),
				q = Q(e.Orientation),
				s = V(e.Scale),
				room = e.Room,
				mlo = e.Mlo,
				set = e.EntitySet,
				tint = e.Tint
			}) : ((object)new
			{
				a = finalName[e.ArchetypeHash],
				p = V(e.Position),
				q = Q(e.Orientation),
				s = V(e.Scale),
				room = e.Room,
				mlo = e.Mlo,
				set = e.EntitySet,
				tint = e.Tint,
				street = true
			});
		}).ToList();
		object value4;
		Dictionary<string, HashSet<string>> zones;
		if (v4 == null)
		{
			value4 = new
			{
				version = 1,
				ex = 3,
				source = Path.GetFileName(b.RpfPath),
				mlos = mlos,
				entities = list4,
				archetypes = dictionary,
				textures = texOut,
				missing = list
			};
		}
		else
		{
			zones = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
			foreach (ArenaEntity item10 in list3)
			{
				string key2 = finalName[item10.ArchetypeHash];
				if (!zones.TryGetValue(key2, out HashSet<string> value5))
				{
					value5 = (zones[key2] = new HashSet<string>(StringComparer.Ordinal));
				}
				HashSet<string> hashSet2 = value5;
				HashSet<ArenaEntity> hashSet3 = streetSet;
				HashSet<string> hashSet4 = hashSet2;
				string item6;
				if (hashSet3 != null && hashSet3.Contains(item10))
				{
					item6 = "street";
				}
				else
				{
					item6 = (string.IsNullOrEmpty(item10.Mlo) ? "exterior" : item10.Mlo);
				}
				hashSet4.Add(item6);
			}
			List<string> zoneOrder = b.Mlos.Select((ArenaMlo arenaMlo) => arenaMlo.Name).Concat(new string[3] { "exterior", "street", "shared" }).ToList();
			object packs = v4.Finish(ZoneOf, zoneOrder);
			Dictionary<ArenaEntity, int> entIndex = new Dictionary<ArenaEntity, int>(ReferenceEqualityComparer.Instance);
			for (int num7 = 0; num7 < list3.Count; num7++)
			{
				entIndex[list3[num7]] = num7;
			}
			var mlos2 = b.Mlos.Select((ArenaMlo arenaMlo) => new
			{
				name = arenaMlo.Name,
				p = V(arenaMlo.Position),
				q = Q(arenaMlo.Orientation),
				placed = arenaMlo.Placed,
				rooms = arenaMlo.Rooms.Select((ArenaRoom r) => new
				{
					name = r.Name,
					min = V(r.Min),
					max = V(r.Max),
					fl = r.Flags,
					ext = r.ExteriorDepth
				}),
				portals = arenaMlo.Portals.Select((ArenaPortal pt, int i) => new
				{
					i = i,
					from = pt.RoomFrom,
					to = pt.RoomTo,
					c = pt.Corners.Select(V).ToArray(),
					fl = pt.Flags,
					tags = PlaceBaseV4.PortalTags(pt.Flags),
					mp = pt.MirrorPriority,
					op = pt.Opacity,
					au = pt.AudioOcclusion,
					att = (from e in pt.Attached.Where(entIndex.ContainsKey)
						select entIndex[e]).ToArray()
				})
			});
			value4 = new
			{
				version = 1,
				format = 4,
				ex = 3,
				source = Path.GetFileName(b.RpfPath),
				v4 = new
				{
					posBits = opt.V4.PosBits,
					meshopt = opt.V4.Meshopt
				},
				packs = packs,
				mlos = mlos2,
				entities = list4,
				archetypes = dictionary,
				textures = texOut,
				missing = list
			};
			PlaceBaseV4.Stats stats = v4.Stats;
			log($"v4: пачек геометрии {stats.GeoPacks} ({(double)stats.GeoBytes / 1048576.0:F1} МБ, без сжатия {(double)stats.GeoRaw / 1048576.0:F1} МБ), архетипов {stats.Archetypes}, мешей {stats.Meshes} (int16 {stats.MeshesQ16}, int32 {stats.MeshesQ32}, пустых {stats.MeshesEmpty}; UV half {stats.UvHalf}, float {stats.UvF32}), вершин {stats.Vertices}, треугольников {stats.Triangles}");
			log($"v4: пачек текстур {stats.TexPacks} ({(double)stats.TexBytes / 1048576.0:F1} МБ): DDS {stats.Dds} ({string.Join(", ", stats.DdsByFormat.Select((KeyValuePair<string, int> kv) => kv.Key + " " + kv.Value))}; мипы урезаны у {stats.DdsMipsCut}, запасной WebP {stats.DdsFallback}), PNG {stats.Png}, WebP {stats.Webp}; видеопамять текстур {(double)stats.VramV4 / 1048576.0:F0} МБ против {(double)stats.VramV3 / 1048576.0:F0} МБ в RGBA8; порталов {string.Join(", ", b.Mlos.Select((ArenaMlo arenaMlo) => arenaMlo.Name + " " + arenaMlo.Portals.Count))}");
		}
		File.WriteAllText(Path.Combine(outDir, "scene.json"), JsonSerializer.Serialize(value4, new JsonSerializerOptions
		{
			WriteIndented = false
		}));
		log($"архетипов {dictionary.Count}, текстур {texOut.Count}, сущностей {list4.Count}, нет моделей {list.Count}; выгрузка {stopwatch.Elapsed.TotalSeconds:F1} с (модели {stopwatch2.Elapsed.TotalSeconds:F1}, текстуры {tTex.Elapsed.TotalSeconds:F1}, glb {stopwatch3.Elapsed.TotalSeconds:F1})");
		bool FromOverlay(string where)
		{
			if (ov.Count == 0)
			{
				return false;
			}
			if (where.StartsWith("ydr:", StringComparison.Ordinal))
			{
				HashSet<string> hashSet5 = ov;
				string text11 = where;
				return hashSet5.Contains(text11.Substring(4, text11.Length - 4) + ".ydr");
			}
			if (where.StartsWith("yft:", StringComparison.Ordinal))
			{
				HashSet<string> hashSet6 = ov;
				string text11 = where;
				return hashSet6.Contains(text11.Substring(4, text11.Length - 4) + ".yft");
			}
			if (where.StartsWith("ytd:", StringComparison.Ordinal))
			{
				HashSet<string> hashSet7 = ov;
				string text11 = where;
				return hashSet7.Contains(text11.Substring(4, text11.Length - 4) + ".ytd");
			}
			return false;
		}
		YtdFile? GameYtd(string name)
		{
			if (opt.GameTxds == null || b.Has(name + ".ytd"))
			{
				return null;
			}
			if (!gameYtdCache.TryGetValue(name, out YtdFile value6))
			{
				value6 = (gameYtdCache[name] = opt.GameTxds.Load(name));
			}
			return value6;
		}
		List<string> TxdChain(string? txd)
		{
			List<string> list5 = b.TxdChain(txd);
			if (opt.GameTxds == null)
			{
				return list5;
			}
			while (list5.Count > 0)
			{
				string text11 = opt.GameTxds.ParentOf(list5[list5.Count - 1]);
				if (text11 == null || text11.Length <= 0 || list5.Contains(text11, StringComparer.OrdinalIgnoreCase))
				{
					break;
				}
				int count = list5.Count;
				foreach (string item11 in b.TxdChain(text11))
				{
					if (!list5.Contains(item11, StringComparer.OrdinalIgnoreCase))
					{
						list5.Add(item11);
					}
				}
				if (list5.Count == count)
				{
					break;
				}
			}
			return list5;
		}
		string TxdName(uint h)
		{
			string text11 = b.NameOf(h);
			if (text11.StartsWith("0x", StringComparison.Ordinal))
			{
				string text12 = opt.GameTxds?.NameOf(h);
				if (text12 != null && text12.Length > 0)
				{
					return text12;
				}
			}
			return text11;
		}
		void WriteTex(Texture t, string text11, string where, bool palette, int num8, string arch)
		{
			v4?.UseTexture(text11, arch);
			if (texDone.Add(text11))
			{
				if (v4 != null)
				{
					tTex.Start();
					try
					{
						texOut[text11] = v4.AddTexture(t, text11, where, palette, num8);
						return;
					}
					catch (Exception ex)
					{
						log("текстура " + text11 + ": " + ex.Message);
						return;
					}
					finally
					{
						tTex.Stop();
					}
				}
				texOut[text11] = null;
				texJobs.Add((t, text11, where, palette, num8));
			}
		}
		YtdFile? Ytd(string name)
		{
			if (!ytdCache.TryGetValue(name, out YtdFile value6))
			{
				value6 = (ytdCache[name] = b.LoadYtd(name));
			}
			return value6;
		}
		string ZoneOf(string arch)
		{
			if (!zones.TryGetValue(arch, out HashSet<string> value6) || value6.Count != 1)
			{
				return "shared";
			}
			return value6.First();
		}
	}

	internal static Dictionary<int, object> UvClipsOf(ArenaBase b, uint archHash, string name, Action<string> log)
	{
		Dictionary<int, object> dictionary = new Dictionary<int, object>();
		try
		{
			if (!b.Archetypes.TryGetValue(archHash, out Archetype value))
			{
				return dictionary;
			}
			uint hash = value._BaseArchetypeDef.clipDictionary.Hash;
			if (hash == 0)
			{
				return dictionary;
			}
			byte[] array = b.Read(b.NameOf(hash) + ".ycd");
			if (array == null)
			{
				log($"клипы {name}: нет словаря {b.NameOf(hash)}.ycd");
				return dictionary;
			}
			YcdFile ycdFile = new YcdFile();
			RpfFile.LoadResourceFile(ycdFile, array, 46u);
			uint num = JenkHash.GenHash(name.ToLowerInvariant()) + 1;
			ClipMapEntry[] array2 = ycdFile.ClipMapEntries ?? Array.Empty<ClipMapEntry>();
			foreach (ClipMapEntry clipMapEntry in array2)
			{
				uint num2 = clipMapEntry.Hash.Hash - num;
				if (num2 > 64 || !(clipMapEntry.Clip is ClipAnimation { Animation: { } animation } clipAnimation))
				{
					continue;
				}
				int num3 = animation.FindBoneIndex(0, 17);
				int num4 = animation.FindBoneIndex(0, 18);
				if (num3 < 0 || num4 < 0)
				{
					continue;
				}
				double num5 = ((clipAnimation.Rate > 0f) ? ((clipAnimation.EndTime - clipAnimation.StartTime) / clipAnimation.Rate) : 0f);
				if (!(num5 <= 0.0))
				{
					int num6 = Math.Clamp((int)Math.Round(num5 * 30.0), 2, 900);
					int frames = animation.Frames;
					List<double[]> list = new List<double[]>(num6);
					for (int j = 0; j < num6; j++)
					{
						double num7 = (double)clipAnimation.StartTime + (double)j * num5 / (double)num6 * (double)clipAnimation.Rate;
						int num8 = ((!(animation.Duration <= 0f)) ? Math.Clamp((int)Math.Round(num7 / (double)animation.Duration * (double)(frames - 1)), 0, Math.Max(0, frames - 1)) : 0);
						Animation.FramePosition frame = new Animation.FramePosition
						{
							Frame0 = num8,
							Frame1 = num8 + 1,
							Alpha0 = 1f,
							Alpha1 = 0f
						};
						SharpDX.Vector4 vector = animation.EvaluateVector4(frame, num3, interpolate: false);
						SharpDX.Vector4 vector2 = animation.EvaluateVector4(frame, num4, interpolate: false);
						list.Add(new double[6]
						{
							Uv5(vector.X),
							Uv5(vector.Y),
							Uv5(vector.Z),
							Uv5(vector2.X),
							Uv5(vector2.Y),
							Uv5(vector2.Z)
						});
					}
					dictionary[(int)num2] = new
					{
						loop = Math.Round(num5, 4),
						frames = list
					};
				}
			}
		}
		catch (Exception ex)
		{
			log("клипы " + name + ": " + ex.Message);
		}
		return dictionary;
	}

	private static double Uv5(float x)
	{
		return Math.Round(x, 5);
	}

	internal static SkinRig? RigOf(ArenaBase b, uint archHash, string name, DrawableBase dr, int fps, Action<string> log)
	{
		Bone[] bones = dr.Skeleton?.Bones?.Items;
		if (bones == null || bones.Length == 0)
		{
			return RootRigOf(b, archHash, name, fps, log);
		}
		if (bones.Length > 255)
		{
			return null;
		}
		try
		{
			if (!b.Archetypes.TryGetValue(archHash, out Archetype value))
			{
				return null;
			}
			uint hash = value._BaseArchetypeDef.clipDictionary.Hash;
			if (hash == 0)
			{
				return null;
			}
			byte[] array = b.Read(b.NameOf(hash) + ".ycd");
			if (array == null)
			{
				return null;
			}
			YcdFile ycdFile = new YcdFile();
			RpfFile.LoadResourceFile(ycdFile, array, 46u);
			ClipBase clipBase = ycdFile.ClipMapEntries?.FirstOrDefault((ClipMapEntry c) => c.Hash.Hash == archHash)?.Clip;
			List<(Animation, float, float)> list = new List<(Animation, float, float)>();
			double num = 0.0;
			if (clipBase is ClipAnimation { Animation: not null } clipAnimation)
			{
				list.Add((clipAnimation.Animation, clipAnimation.StartTime, clipAnimation.Rate));
				num = ((clipAnimation.Rate > 0f) ? ((clipAnimation.EndTime - clipAnimation.StartTime) / clipAnimation.Rate) : 0f);
			}
			else if (clipBase is ClipAnimationList { Animations: var animations } clipAnimationList)
			{
				foreach (ClipAnimationsEntry item4 in animations?.Data ?? new List<ClipAnimationsEntry>())
				{
					if (item4.Animation != null)
					{
						list.Add((item4.Animation, item4.StartTime, item4.Rate));
					}
				}
				num = clipAnimationList.Duration;
			}
			if (list.Count == 0 || num <= 0.05)
			{
				return null;
			}
			NodeBuilder[] nodes = new NodeBuilder[bones.Length];
			for (int num2 = 0; num2 < bones.Length; num2++)
			{
				Make(num2, 0);
			}
			Matrix4x4[] array2 = new Matrix4x4[bones.Length];
			Matrix[] transformationsInverted = dr.Skeleton.TransformationsInverted;
			for (int num3 = 0; num3 < bones.Length; num3++)
			{
				if (transformationsInverted != null && num3 < transformationsInverted.Length)
				{
					Matrix matrix = transformationsInverted[num3];
					array2[num3] = new Matrix4x4(matrix.M11, matrix.M12, matrix.M13, 0f, matrix.M21, matrix.M22, matrix.M23, 0f, matrix.M31, matrix.M32, matrix.M33, 0f, matrix.M41, matrix.M42, matrix.M43, 1f);
				}
				else
				{
					array2[num3] = (Matrix4x4.Invert(nodes[num3].WorldMatrix, out var result) ? result : Matrix4x4.Identity);
				}
			}
			Dictionary<ushort, int> dictionary = new Dictionary<ushort, int>();
			for (int num4 = 0; num4 < bones.Length; num4++)
			{
				dictionary.TryAdd(bones[num4].Tag, num4);
			}
			int num5 = Math.Max(2, (int)Math.Round(num * (double)fps));
			HashSet<(int, byte)> hashSet = new HashSet<(int, byte)>();
			int num6 = 0;
			foreach (var item5 in list)
			{
				Animation item = item5.Item1;
				float item2 = item5.Item2;
				float item3 = item5.Item3;
				AnimationBoneId[] array3 = item.BoneIds?.data_items;
				if (array3 == null || item.Frames == 0)
				{
					continue;
				}
				for (int num7 = 0; num7 < array3.Length; num7++)
				{
					AnimationBoneId animationBoneId = array3[num7];
					if (animationBoneId.Track > 2 || !dictionary.TryGetValue(animationBoneId.BoneId, out var value2) || !hashSet.Add((value2, animationBoneId.Track)))
					{
						continue;
					}
					_ = bones[value2];
					if (animationBoneId.Track == 1)
					{
						global::System.Numerics.Quaternion[] array4 = new global::System.Numerics.Quaternion[num5 + 1];
						bool flag = false;
						for (int num8 = 0; num8 <= num5; num8++)
						{
							global::System.Numerics.Quaternion quaternion = AnimQuat(item, num7, (double)item2 + (double)num8 * num / (double)num5 * (double)item3);
							if (num8 > 0 && global::System.Numerics.Quaternion.Dot(quaternion, array4[num8 - 1]) < 0f)
							{
								quaternion = global::System.Numerics.Quaternion.Negate(quaternion);
							}
							array4[num8] = quaternion;
							flag |= MathF.Abs(MathF.Abs(global::System.Numerics.Quaternion.Dot(quaternion, array4[0])) - 1f) > 1E-06f;
						}
						if (!flag)
						{
							nodes[value2].LocalTransform = nodes[value2].LocalTransform.WithRotation(array4[0]);
							continue;
						}
						CurveBuilder<global::System.Numerics.Quaternion> curveBuilder = nodes[value2].UseRotation("loop");
						for (int num9 = 0; num9 <= num5; num9++)
						{
							curveBuilder.SetPoint((float)((double)num9 * num / (double)num5), array4[num9]);
						}
					}
					else
					{
						global::System.Numerics.Vector3[] array5 = new global::System.Numerics.Vector3[num5 + 1];
						bool flag2 = false;
						for (int num10 = 0; num10 <= num5; num10++)
						{
							SharpDX.Vector4 vector = AnimVec(item, num7, (double)item2 + (double)num10 * num / (double)num5 * (double)item3);
							array5[num10] = new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
							flag2 |= global::System.Numerics.Vector3.DistanceSquared(array5[num10], array5[0]) > 1E-10f;
						}
						if (!flag2)
						{
							nodes[value2].LocalTransform = ((animationBoneId.Track == 0) ? nodes[value2].LocalTransform.WithTranslation(array5[0]) : nodes[value2].LocalTransform.WithScale(array5[0]));
							continue;
						}
						CurveBuilder<global::System.Numerics.Vector3> curveBuilder2 = ((animationBoneId.Track == 0) ? nodes[value2].UseTranslation("loop") : nodes[value2].UseScale("loop"));
						for (int num11 = 0; num11 <= num5; num11++)
						{
							curveBuilder2.SetPoint((float)((double)num11 * num / (double)num5), array5[num11]);
						}
					}
					num6++;
				}
			}
			if (num6 == 0)
			{
				return null;
			}
			log($"анимация {name}: костей {bones.Length}, кривых {num6}, цикл {num:F1} с");
			return new SkinRig
			{
				Joints = nodes,
				InverseBind = array2,
				Loop = num
			};
			NodeBuilder Make(int i, int depth)
			{
				if (nodes[i] != null)
				{
					return nodes[i];
				}
				Bone bone = bones[i];
				int parentIndex = bone.ParentIndex;
				NodeBuilder nodeBuilder = ((parentIndex >= 0 && parentIndex < bones.Length && parentIndex != i && depth < 256) ? Make(parentIndex, depth + 1).CreateNode(bone.Name ?? ("bone" + i)) : new NodeBuilder(bone.Name ?? ("bone" + i)));
				nodeBuilder.LocalTransform = new AffineTransform(new global::System.Numerics.Vector3(bone.Scale.X, bone.Scale.Y, bone.Scale.Z), global::System.Numerics.Quaternion.Normalize(new global::System.Numerics.Quaternion(bone.Rotation.X, bone.Rotation.Y, bone.Rotation.Z, bone.Rotation.W)), new global::System.Numerics.Vector3(bone.Translation.X, bone.Translation.Y, bone.Translation.Z));
				return nodes[i] = nodeBuilder;
			}
		}
		catch (Exception ex)
		{
			log("анимация " + name + ": " + ex.Message);
			return null;
		}
	}

	private static SkinRig? RootRigOf(ArenaBase b, uint archHash, string name, int fps, Action<string> log)
	{
		try
		{
			if (!b.Archetypes.TryGetValue(archHash, out Archetype value))
			{
				return null;
			}
			uint hash = value._BaseArchetypeDef.clipDictionary.Hash;
			if (hash == 0)
			{
				return null;
			}
			byte[] array = b.Read(b.NameOf(hash) + ".ycd");
			if (array == null)
			{
				return null;
			}
			YcdFile ycdFile = new YcdFile();
			RpfFile.LoadResourceFile(ycdFile, array, 46u);
			ClipBase clipBase = ycdFile.ClipMapEntries?.FirstOrDefault((ClipMapEntry c) => c.Hash.Hash == archHash)?.Clip;
			List<(Animation, float, float)> list = new List<(Animation, float, float)>();
			double num = 0.0;
			if (clipBase is ClipAnimation { Animation: not null } clipAnimation)
			{
				list.Add((clipAnimation.Animation, clipAnimation.StartTime, clipAnimation.Rate));
				num = ((clipAnimation.Rate > 0f) ? ((clipAnimation.EndTime - clipAnimation.StartTime) / clipAnimation.Rate) : 0f);
			}
			else if (clipBase is ClipAnimationList { Animations: var animations } clipAnimationList)
			{
				foreach (ClipAnimationsEntry item4 in animations?.Data ?? new List<ClipAnimationsEntry>())
				{
					if (item4.Animation != null)
					{
						list.Add((item4.Animation, item4.StartTime, item4.Rate));
					}
				}
				num = clipAnimationList.Duration;
			}
			if (list.Count == 0 || num <= 0.05)
			{
				return null;
			}
			NodeBuilder nodeBuilder = new NodeBuilder("root");
			int num2 = Math.Max(2, (int)Math.Round(num * (double)fps));
			int num3 = 0;
			foreach (var item5 in list)
			{
				Animation item = item5.Item1;
				float item2 = item5.Item2;
				float item3 = item5.Item3;
				AnimationBoneId[] array2 = item.BoneIds?.data_items;
				if (array2 == null || item.Frames == 0)
				{
					continue;
				}
				bool flag = array2.Any((AnimationBoneId x) => x.BoneId == 0 && x.Track <= 2);
				for (int num4 = 0; num4 < array2.Length; num4++)
				{
					AnimationBoneId animationBoneId = array2[num4];
					int num5;
					if (flag)
					{
						num5 = ((animationBoneId.BoneId == 0 && animationBoneId.Track <= 2) ? animationBoneId.Track : (-1));
					}
					else
					{
						num5 = ((animationBoneId.Track != 5) ? ((animationBoneId.Track == 6) ? 1 : (-1)) : 0);
					}
					if (num5 < 0)
					{
						continue;
					}
					if (num5 == 1)
					{
						global::System.Numerics.Quaternion[] array3 = new global::System.Numerics.Quaternion[num2 + 1];
						bool flag2 = false;
						for (int num6 = 0; num6 <= num2; num6++)
						{
							global::System.Numerics.Quaternion quaternion = AnimQuat(item, num4, (double)item2 + (double)num6 * num / (double)num2 * (double)item3);
							if (num6 > 0 && global::System.Numerics.Quaternion.Dot(quaternion, array3[num6 - 1]) < 0f)
							{
								quaternion = global::System.Numerics.Quaternion.Negate(quaternion);
							}
							array3[num6] = quaternion;
							flag2 |= MathF.Abs(MathF.Abs(global::System.Numerics.Quaternion.Dot(quaternion, array3[0])) - 1f) > 1E-06f;
						}
						if (!flag2)
						{
							continue;
						}
						CurveBuilder<global::System.Numerics.Quaternion> curveBuilder = nodeBuilder.UseRotation("loop");
						for (int num7 = 0; num7 <= num2; num7++)
						{
							curveBuilder.SetPoint((float)((double)num7 * num / (double)num2), array3[num7]);
						}
					}
					else
					{
						global::System.Numerics.Vector3[] array4 = new global::System.Numerics.Vector3[num2 + 1];
						bool flag3 = false;
						for (int num8 = 0; num8 <= num2; num8++)
						{
							SharpDX.Vector4 vector = AnimVec(item, num4, (double)item2 + (double)num8 * num / (double)num2 * (double)item3);
							array4[num8] = new global::System.Numerics.Vector3(vector.X, vector.Y, vector.Z);
							flag3 |= global::System.Numerics.Vector3.DistanceSquared(array4[num8], array4[0]) > 1E-10f;
						}
						if (!flag3)
						{
							continue;
						}
						CurveBuilder<global::System.Numerics.Vector3> curveBuilder2 = ((num5 == 0) ? nodeBuilder.UseTranslation("loop") : nodeBuilder.UseScale("loop"));
						for (int num9 = 0; num9 <= num2; num9++)
						{
							curveBuilder2.SetPoint((float)((double)num9 * num / (double)num2), array4[num9]);
						}
					}
					num3++;
				}
			}
			if (num3 == 0)
			{
				return null;
			}
			log($"анимация {name}: модель целиком, кривых {num3}, цикл {num:F1} с");
			return new SkinRig
			{
				Joints = new NodeBuilder[1] { nodeBuilder },
				InverseBind = new Matrix4x4[1] { Matrix4x4.Identity },
				Loop = num
			};
		}
		catch (Exception ex)
		{
			log("анимация " + name + ": " + ex.Message);
			return null;
		}
	}

	private static Animation.FramePosition AnimFrame(Animation a, double animTime)
	{
		double num = Math.Clamp((a.Duration > 0f) ? (animTime / (double)a.Duration * (double)(a.Frames - 1)) : 0.0, 0.0, a.Frames - 1);
		int num2 = (int)Math.Floor(num);
		float num3 = (float)(num - (double)num2);
		if (num2 >= a.Frames - 1)
		{
			num2 = a.Frames - 1;
			num3 = 0f;
		}
		return new Animation.FramePosition
		{
			Frame0 = num2,
			Frame1 = num2 + 1,
			Alpha0 = 1f - num3,
			Alpha1 = num3
		};
	}

	private static global::System.Numerics.Quaternion AnimQuat(Animation a, int k, double animTime)
	{
		Animation.FramePosition frame = AnimFrame(a, animTime);
		SharpDX.Quaternion quaternion = a.EvaluateQuaternion(frame, k, frame.Alpha1 > 0.0001f);
		global::System.Numerics.Quaternion value = new global::System.Numerics.Quaternion(quaternion.X, quaternion.Y, quaternion.Z, quaternion.W);
		if (!(value.LengthSquared() > 1E-08f))
		{
			return global::System.Numerics.Quaternion.Identity;
		}
		return global::System.Numerics.Quaternion.Normalize(value);
	}

	private static SharpDX.Vector4 AnimVec(Animation a, int k, double animTime)
	{
		Animation.FramePosition frame = AnimFrame(a, animTime);
		return a.EvaluateVector4(frame, k, frame.Alpha1 > 0.0001f);
	}

	internal static List<object>? LightsOf(DrawableBase dr)
	{
		LightAttributes[] array = (dr as Drawable)?.LightAttributes?.data_items ?? (dr as FragDrawable)?.OwnerFragment?.LightAttributes?.data_items;
		if (array == null || array.Length == 0)
		{
			return null;
		}
		Bone[] array2 = dr.Skeleton?.Bones?.Items;
		List<object> list = new List<object>();
		LightAttributes[] array3 = array;
		foreach (LightAttributes l in array3)
		{
			global::System.Numerics.Vector3 vector = new global::System.Numerics.Vector3(l.Position.X, l.Position.Y, l.Position.Z);
			global::System.Numerics.Vector3 vector2 = new global::System.Numerics.Vector3(l.Direction.X, l.Direction.Y, l.Direction.Z);
			Bone bone = array2?.FirstOrDefault((Bone b) => b.Tag == l.BoneId);
			if (bone != null)
			{
				Matrix absTransform = bone.AbsTransform;
				Matrix4x4 matrix = new Matrix4x4(absTransform.M11, absTransform.M12, absTransform.M13, absTransform.M14, absTransform.M21, absTransform.M22, absTransform.M23, absTransform.M24, absTransform.M31, absTransform.M32, absTransform.M33, absTransform.M34, absTransform.M41, absTransform.M42, absTransform.M43, absTransform.M44);
				vector = global::System.Numerics.Vector3.Transform(vector, matrix);
				vector2 = global::System.Numerics.Vector3.TransformNormal(vector2, matrix);
			}
			list.Add(new
			{
				t = l.Type.ToString().ToLowerInvariant(),
				p = V(vector),
				d = V((vector2.LengthSquared() > 1E-08f) ? global::System.Numerics.Vector3.Normalize(vector2) : (-global::System.Numerics.Vector3.UnitZ)),
				c = new int[3] { l.ColorR, l.ColorG, l.ColorB },
				i = R(l.Intensity),
				f = R(l.Falloff),
				fe = R(l.FalloffExponent),
				ci = R(l.ConeInnerAngle),
				co = R(l.ConeOuterAngle),
				cs = R(l.CoronaSize),
				cin = R(l.CoronaIntensity),
				vi = R(l.VolumeIntensity),
				vs = R(l.VolumeSizeScale),
				fl = l.Flags
			});
		}
		return list;
	}

	internal static Dictionary<string, Texture> EmbeddedOf(DrawableBase dr)
	{
		Dictionary<string, Texture> dictionary = new Dictionary<string, Texture>(StringComparer.OrdinalIgnoreCase);
		Texture[] array = dr.ShaderGroup?.TextureDictionary?.Textures?.data_items ?? Array.Empty<Texture>();
		foreach (Texture texture in array)
		{
			if (texture != null && texture.Name != null)
			{
				dictionary.TryAdd(texture.Name, texture);
			}
		}
		return dictionary;
	}

	internal static string KeyOf(Texture t)
	{
		byte[] inArray = SHA1.HashData(t.Data?.FullData ?? Array.Empty<byte>());
		return t.Name.ToLowerInvariant() + "@" + Convert.ToHexString(inArray, 0, 4).ToLowerInvariant();
	}

	internal static string SafeName(string key)
	{
		string text = new string(key.Select((char c) => ((!char.IsLetterOrDigit(c) || c >= '\u0080') && c != '_' && c != '-' && c != '.' && c != '@') ? '_' : c).ToArray());
		if (text != key)
		{
			text = text + "_" + Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key)), 0, 3).ToLowerInvariant();
		}
		return text;
	}

	internal static string KindOf(string sh)
	{
		sh = sh.ToLowerInvariant();
		if (sh.Contains("shadow_proxy") || sh.EndsWith("shadow_only"))
		{
			return "proxy";
		}
		if (sh.Contains("decal"))
		{
			return "decal";
		}
		if (sh.Contains("glass"))
		{
			return "glass";
		}
		if (sh.Contains("mirror"))
		{
			return "mirror";
		}
		if (sh.Contains("cutout"))
		{
			return "cutout";
		}
		if (sh.StartsWith("trees") || sh.StartsWith("grass"))
		{
			return "cutout";
		}
		if (sh.Contains("alpha"))
		{
			return "alpha";
		}
		if (sh.StartsWith("emissive"))
		{
			return "emissive";
		}
		return "opaque";
	}

	internal static DrawableModel[] HighestModels(DrawableBase dr)
	{
		DrawableModelsBlock drawableModels = dr.DrawableModels;
		if (drawableModels == null)
		{
			return Array.Empty<DrawableModel>();
		}
		DrawableModel[] high = drawableModels.High;
		if (high != null && high.Length != 0)
		{
			return drawableModels.High;
		}
		DrawableModel[] med = drawableModels.Med;
		if (med != null && med.Length != 0)
		{
			return drawableModels.Med;
		}
		DrawableModel[] low = drawableModels.Low;
		if (low != null && low.Length != 0)
		{
			return drawableModels.Low;
		}
		return drawableModels.VLow ?? Array.Empty<DrawableModel>();
	}

	internal static Params ShaderParams(ShaderFX? sh)
	{
		Params obj = new Params();
		ShaderParametersBlock shaderParametersBlock = sh?.ParametersList;
		if (shaderParametersBlock?.Parameters == null || shaderParametersBlock.Hashes == null)
		{
			return obj;
		}
		for (int i = 0; i < shaderParametersBlock.Parameters.Length && i < shaderParametersBlock.Hashes.Length; i++)
		{
			string key = ParamName(shaderParametersBlock.Hashes[i]);
			obj.Map[key] = shaderParametersBlock.Parameters[i].Data;
		}
		return obj;
	}

	private static string ParamName(MetaName h)
	{
		if (!KnownParams.TryGetValue((uint)h, out string value))
		{
			return h.ToString();
		}
		return value;
	}

	private static float[] V(global::System.Numerics.Vector3 v)
	{
		return new float[3]
		{
			R(v.X),
			R(v.Y),
			R(v.Z)
		};
	}

	private static float[] Q(global::System.Numerics.Quaternion q)
	{
		return new float[4]
		{
			R5(q.X),
			R5(q.Y),
			R5(q.Z),
			R5(q.W)
		};
	}

	private static float R(float x)
	{
		return MathF.Round(x, 4);
	}

	private static float R5(float x)
	{
		return MathF.Round(x, 6);
	}

	private static bool AddMesh(SceneBuilder scene, DrawableGeometry g, string name, Matrix4x4? xf = null)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		int stride = vertexData.VertexStride;
		int vertexCount = vertexData.VertexCount;
		byte[] vertexBytes = vertexData.VertexBytes;
		if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length)
		{
			return false;
		}
		int num = Off(VertexSemantics.Position);
		int num2 = Off(VertexSemantics.Normal);
		int num3 = Off(VertexSemantics.TexCoord0);
		int num4 = Off(VertexSemantics.Colour0);
		if (num < 0)
		{
			return false;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType t = ((num2 >= 0) ? info.GetComponentType(3) : VertexComponentType.Nothing);
		VertexComponentType t2 = ((num3 >= 0) ? info.GetComponentType(6) : VertexComponentType.Nothing);
		(VertexPositionNormal, VertexColor1Texture1)[] array = new (VertexPositionNormal, VertexColor1Texture1)[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			int num5 = i * stride;
			global::System.Numerics.Vector3 p = Read3(vertexBytes, num5 + num, componentType);
			global::System.Numerics.Vector3 vector = ((num2 >= 0) ? Read3(vertexBytes, num5 + num2, t) : global::System.Numerics.Vector3.UnitZ);
			if (xf.HasValue)
			{
				Matrix4x4 valueOrDefault = xf.GetValueOrDefault();
				p = global::System.Numerics.Vector3.Transform(p, valueOrDefault);
				vector = global::System.Numerics.Vector3.TransformNormal(vector, valueOrDefault);
			}
			vector = ((!(vector.LengthSquared() < 1E-08f)) ? global::System.Numerics.Vector3.Normalize(vector) : global::System.Numerics.Vector3.UnitZ);
			global::System.Numerics.Vector2 texcoord = ((num3 >= 0) ? Read2(vertexBytes, num5 + num3, t2) : global::System.Numerics.Vector2.Zero);
			global::System.Numerics.Vector4 color = ((num4 >= 0) ? new global::System.Numerics.Vector4((float)(int)vertexBytes[num5 + num4] / 255f, (float)(int)vertexBytes[num5 + num4 + 1] / 255f, (float)(int)vertexBytes[num5 + num4 + 2] / 255f, (float)(int)vertexBytes[num5 + num4 + 3] / 255f) : global::System.Numerics.Vector4.One);
			array[i] = (new VertexPositionNormal(in p, in vector), new VertexColor1Texture1(color, texcoord));
		}
		MeshBuilder<VertexPositionNormal, VertexColor1Texture1> meshBuilder = new MeshBuilder<VertexPositionNormal, VertexColor1Texture1>(name);
		PrimitiveBuilder<MaterialBuilder, VertexPositionNormal, VertexColor1Texture1, VertexEmpty> primitiveBuilder = meshBuilder.UsePrimitive(new MaterialBuilder(name));
		ushort[] indices = g.IndexBuffer.Indices;
		int num6 = 0;
		for (int j = 0; j + 2 < indices.Length; j += 3)
		{
			int num7 = indices[j];
			int num8 = indices[j + 1];
			int num9 = indices[j + 2];
			if (num7 < vertexCount && num8 < vertexCount && num9 < vertexCount && num7 != num8 && num8 != num9 && num7 != num9)
			{
				(VertexPositionNormal, VertexColor1Texture1) tuple = array[num7];
				VertexBuilder<VertexPositionNormal, VertexColor1Texture1, VertexEmpty> a = tuple;
				(VertexPositionNormal, VertexColor1Texture1) tuple2 = array[num8];
				VertexBuilder<VertexPositionNormal, VertexColor1Texture1, VertexEmpty> b = tuple2;
				(VertexPositionNormal, VertexColor1Texture1) tuple3 = array[num9];
				primitiveBuilder.AddTriangle(a, b, tuple3);
				num6++;
			}
		}
		if (num6 == 0)
		{
			return false;
		}
		scene.AddRigidMesh(meshBuilder, Matrix4x4.Identity);
		return true;
		int Off(VertexSemantics s)
		{
			if (((info.Flags >> (int)s) & 1) == 0)
			{
				return -1;
			}
			int componentOffset = info.GetComponentOffset((int)s);
			int sizeInBytes = VertexComponentTypes.GetSizeInBytes(info.GetComponentType((int)s));
			if (componentOffset < 0 || sizeInBytes <= 0 || componentOffset + sizeInBytes > stride)
			{
				return -1;
			}
			return componentOffset;
		}
	}

	private static bool AddTerrainMesh(SceneBuilder scene, DrawableGeometry g, string name, Matrix4x4? xf = null)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		int stride = vertexData.VertexStride;
		int vertexCount = vertexData.VertexCount;
		byte[] vertexBytes = vertexData.VertexBytes;
		if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length)
		{
			return false;
		}
		int num = Off(VertexSemantics.Position);
		int num2 = Off(VertexSemantics.Normal);
		int num3 = Off(VertexSemantics.TexCoord0);
		int num4 = Off(VertexSemantics.TexCoord1);
		int num5 = Off(VertexSemantics.Colour0);
		int num6 = Off(VertexSemantics.Colour1);
		if (num < 0)
		{
			return false;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType t = ((num2 >= 0) ? info.GetComponentType(3) : VertexComponentType.Nothing);
		VertexComponentType t2 = ((num3 >= 0) ? info.GetComponentType(6) : VertexComponentType.Nothing);
		VertexComponentType t3 = ((num4 >= 0) ? info.GetComponentType(7) : VertexComponentType.Nothing);
		int num7 = ((num6 >= 0) ? num6 : num5);
		(VertexPositionNormal, VertexColor1Texture2)[] array = new (VertexPositionNormal, VertexColor1Texture2)[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			int num8 = i * stride;
			global::System.Numerics.Vector3 p = Read3(vertexBytes, num8 + num, componentType);
			global::System.Numerics.Vector3 vector = ((num2 >= 0) ? Read3(vertexBytes, num8 + num2, t) : global::System.Numerics.Vector3.UnitZ);
			if (xf.HasValue)
			{
				Matrix4x4 valueOrDefault = xf.GetValueOrDefault();
				p = global::System.Numerics.Vector3.Transform(p, valueOrDefault);
				vector = global::System.Numerics.Vector3.TransformNormal(vector, valueOrDefault);
			}
			vector = ((!(vector.LengthSquared() < 1E-08f)) ? global::System.Numerics.Vector3.Normalize(vector) : global::System.Numerics.Vector3.UnitZ);
			global::System.Numerics.Vector2 vector2 = ((num3 >= 0) ? Read2(vertexBytes, num8 + num3, t2) : global::System.Numerics.Vector2.Zero);
			global::System.Numerics.Vector2 texcoord = ((num4 >= 0) ? Read2(vertexBytes, num8 + num4, t3) : vector2);
			global::System.Numerics.Vector4 color = ((num7 >= 0) ? new global::System.Numerics.Vector4((float)(int)vertexBytes[num8 + num7] / 255f, (float)(int)vertexBytes[num8 + num7 + 1] / 255f, (float)(int)vertexBytes[num8 + num7 + 2] / 255f, (num5 >= 0) ? ((float)(int)vertexBytes[num8 + num5 + 3] / 255f) : 1f) : new global::System.Numerics.Vector4(0f, 0f, 0f, 1f));
			array[i] = (new VertexPositionNormal(in p, in vector), new VertexColor1Texture2(color, vector2, texcoord));
		}
		MeshBuilder<VertexPositionNormal, VertexColor1Texture2> meshBuilder = new MeshBuilder<VertexPositionNormal, VertexColor1Texture2>(name);
		PrimitiveBuilder<MaterialBuilder, VertexPositionNormal, VertexColor1Texture2, VertexEmpty> primitiveBuilder = meshBuilder.UsePrimitive(new MaterialBuilder(name));
		ushort[] indices = g.IndexBuffer.Indices;
		int num9 = 0;
		for (int j = 0; j + 2 < indices.Length; j += 3)
		{
			int num10 = indices[j];
			int num11 = indices[j + 1];
			int num12 = indices[j + 2];
			if (num10 < vertexCount && num11 < vertexCount && num12 < vertexCount && num10 != num11 && num11 != num12 && num10 != num12)
			{
				(VertexPositionNormal, VertexColor1Texture2) tuple = array[num10];
				VertexBuilder<VertexPositionNormal, VertexColor1Texture2, VertexEmpty> a = tuple;
				(VertexPositionNormal, VertexColor1Texture2) tuple2 = array[num11];
				VertexBuilder<VertexPositionNormal, VertexColor1Texture2, VertexEmpty> b = tuple2;
				(VertexPositionNormal, VertexColor1Texture2) tuple3 = array[num12];
				primitiveBuilder.AddTriangle(a, b, tuple3);
				num9++;
			}
		}
		if (num9 == 0)
		{
			return false;
		}
		scene.AddRigidMesh(meshBuilder, Matrix4x4.Identity);
		return true;
		int Off(VertexSemantics s)
		{
			if (((info.Flags >> (int)s) & 1) == 0)
			{
				return -1;
			}
			int componentOffset = info.GetComponentOffset((int)s);
			int sizeInBytes = VertexComponentTypes.GetSizeInBytes(info.GetComponentType((int)s));
			if (componentOffset < 0 || sizeInBytes <= 0 || componentOffset + sizeInBytes > stride)
			{
				return -1;
			}
			return componentOffset;
		}
	}

	private static bool AddSkinnedMesh(SceneBuilder scene, DrawableGeometry g, string name, SkinRig rig, Matrix4x4? xf = null, int rigidJoint = -1)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		int stride = vertexData.VertexStride;
		int vertexCount = vertexData.VertexCount;
		byte[] vertexBytes = vertexData.VertexBytes;
		if (stride <= 0 || (long)vertexCount * (long)stride > vertexBytes.Length)
		{
			return false;
		}
		int num = Off(VertexSemantics.Position);
		int num2 = Off(VertexSemantics.Normal);
		int num3 = Off(VertexSemantics.TexCoord0);
		int num4 = Off(VertexSemantics.Colour0);
		int num5 = Off(VertexSemantics.BlendWeights);
		int num6 = Off(VertexSemantics.BlendIndices);
		if (num < 0)
		{
			return false;
		}
		VertexComponentType componentType = info.GetComponentType(0);
		VertexComponentType t = ((num2 >= 0) ? info.GetComponentType(3) : VertexComponentType.Nothing);
		VertexComponentType t2 = ((num3 >= 0) ? info.GetComponentType(6) : VertexComponentType.Nothing);
		ushort[] boneIds = g.BoneIds;
		int num7 = rig.Joints.Length;
		(VertexPositionNormal, VertexColor1Texture1, VertexJoints4)[] array = new (VertexPositionNormal, VertexColor1Texture1, VertexJoints4)[vertexCount];
		for (int i = 0; i < vertexCount; i++)
		{
			int num8 = i * stride;
			global::System.Numerics.Vector3 p = Read3(vertexBytes, num8 + num, componentType);
			global::System.Numerics.Vector3 vector = ((num2 >= 0) ? Read3(vertexBytes, num8 + num2, t) : global::System.Numerics.Vector3.UnitZ);
			if (xf.HasValue)
			{
				Matrix4x4 valueOrDefault = xf.GetValueOrDefault();
				p = global::System.Numerics.Vector3.Transform(p, valueOrDefault);
				vector = global::System.Numerics.Vector3.TransformNormal(vector, valueOrDefault);
			}
			vector = ((!(vector.LengthSquared() < 1E-08f)) ? global::System.Numerics.Vector3.Normalize(vector) : global::System.Numerics.Vector3.UnitZ);
			global::System.Numerics.Vector2 texcoord = ((num3 >= 0) ? Read2(vertexBytes, num8 + num3, t2) : global::System.Numerics.Vector2.Zero);
			global::System.Numerics.Vector4 color = ((num4 >= 0) ? new global::System.Numerics.Vector4((float)(int)vertexBytes[num8 + num4] / 255f, (float)(int)vertexBytes[num8 + num4 + 1] / 255f, (float)(int)vertexBytes[num8 + num4 + 2] / 255f, (float)(int)vertexBytes[num8 + num4 + 3] / 255f) : global::System.Numerics.Vector4.One);
			if (rigidJoint >= 0 && rigidJoint < num7)
			{
				array[i] = (new VertexPositionNormal(in p, in vector), new VertexColor1Texture1(color, texcoord), new VertexJoints4((rigidJoint, 1f)));
				continue;
			}
			(int, float)[] array2 = new (int, float)[4];
			float num9 = 0f;
			for (int j = 0; j < 4; j++)
			{
				float num10 = ((num5 >= 0) ? ((float)(int)vertexBytes[num8 + num5 + j] / 255f) : 0f);
				int num11 = ((num6 >= 0) ? vertexBytes[num8 + num6 + j] : 0);
				int num12 = ((boneIds != null && num11 < boneIds.Length) ? boneIds[num11] : num11);
				if (num12 < 0 || num12 >= num7)
				{
					num12 = 0;
					num10 = 0f;
				}
				array2[j] = (num12, num10);
				num9 += num10;
			}
			if (num9 <= 1E-06f)
			{
				array2 = new (int, float)[4]
				{
					(0, 1f),
					(0, 0f),
					(0, 0f),
					(0, 0f)
				};
			}
			else
			{
				for (int k = 0; k < 4; k++)
				{
					array2[k].Item2 /= num9;
				}
			}
			array[i] = (new VertexPositionNormal(in p, in vector), new VertexColor1Texture1(color, texcoord), new VertexJoints4(array2));
		}
		MeshBuilder<VertexPositionNormal, VertexColor1Texture1, VertexJoints4> meshBuilder = new MeshBuilder<VertexPositionNormal, VertexColor1Texture1, VertexJoints4>(name);
		PrimitiveBuilder<MaterialBuilder, VertexPositionNormal, VertexColor1Texture1, VertexJoints4> primitiveBuilder = meshBuilder.UsePrimitive(new MaterialBuilder(name));
		ushort[] indices = g.IndexBuffer.Indices;
		int num13 = 0;
		for (int l = 0; l + 2 < indices.Length; l += 3)
		{
			int num14 = indices[l];
			int num15 = indices[l + 1];
			int num16 = indices[l + 2];
			if (num14 < vertexCount && num15 < vertexCount && num16 < vertexCount && num14 != num15 && num15 != num16 && num14 != num16)
			{
				(VertexPositionNormal, VertexColor1Texture1, VertexJoints4) tuple = array[num14];
				VertexBuilder<VertexPositionNormal, VertexColor1Texture1, VertexJoints4> a = tuple;
				(VertexPositionNormal, VertexColor1Texture1, VertexJoints4) tuple2 = array[num15];
				VertexBuilder<VertexPositionNormal, VertexColor1Texture1, VertexJoints4> b = tuple2;
				(VertexPositionNormal, VertexColor1Texture1, VertexJoints4) tuple3 = array[num16];
				primitiveBuilder.AddTriangle(a, b, tuple3);
				num13++;
			}
		}
		if (num13 == 0)
		{
			return false;
		}
		scene.AddSkinnedMesh(meshBuilder, rig.Joints.Select((NodeBuilder item, int num17) => (j: item, rig.InverseBind[num17])).ToArray());
		return true;
		int Off(VertexSemantics s)
		{
			if (((info.Flags >> (int)s) & 1) == 0)
			{
				return -1;
			}
			int componentOffset = info.GetComponentOffset((int)s);
			int sizeInBytes = VertexComponentTypes.GetSizeInBytes(info.GetComponentType((int)s));
			if (componentOffset < 0 || sizeInBytes <= 0 || componentOffset + sizeInBytes > stride)
			{
				return -1;
			}
			return componentOffset;
		}
	}

	internal static float MeanVertexAlpha(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		if (((info.Flags >> 4) & 1) == 0 || vertexData.VertexCount == 0)
		{
			return 1f;
		}
		int componentOffset = info.GetComponentOffset(4);
		if (componentOffset < 0 || componentOffset + 4 > vertexData.VertexStride)
		{
			return 1f;
		}
		long num = 0L;
		for (int i = 0; i < vertexData.VertexCount; i++)
		{
			num += vertexData.VertexBytes[i * vertexData.VertexStride + componentOffset + 3];
		}
		return MathF.Round((float)num / (255f * (float)vertexData.VertexCount), 3);
	}

	internal static int[] PaletteColumns(DrawableGeometry g)
	{
		VertexData vertexData = g.VertexData;
		VertexDeclaration info = vertexData.Info;
		if (((info.Flags >> 4) & 1) == 0)
		{
			return Array.Empty<int>();
		}
		int componentOffset = info.GetComponentOffset(4);
		if (componentOffset < 0 || componentOffset + 4 > vertexData.VertexStride)
		{
			return Array.Empty<int>();
		}
		SortedSet<int> sortedSet = new SortedSet<int>();
		for (int i = 0; i < vertexData.VertexCount; i++)
		{
			sortedSet.Add(vertexData.VertexBytes[i * vertexData.VertexStride + componentOffset + 2]);
		}
		return sortedSet.ToArray();
	}

	internal static global::System.Numerics.Vector3 Read3(byte[] b, int o, VertexComponentType t)
	{
		switch (t)
		{
		case VertexComponentType.Float3:
		case VertexComponentType.Float4:
			return new global::System.Numerics.Vector3(BitConverter.ToSingle(b, o), BitConverter.ToSingle(b, o + 4), BitConverter.ToSingle(b, o + 8));
		case VertexComponentType.Half4:
			return new global::System.Numerics.Vector3(H(b, o), H(b, o + 2), H(b, o + 4));
		case VertexComponentType.RGBA8SNorm:
			return new global::System.Numerics.Vector3((float)(sbyte)b[o] / 127f, (float)(sbyte)b[o + 1] / 127f, (float)(sbyte)b[o + 2] / 127f);
		case VertexComponentType.UByte4:
		case VertexComponentType.Colour:
			return new global::System.Numerics.Vector3((float)(int)b[o] / 127.5f - 1f, (float)(int)b[o + 1] / 127.5f - 1f, (float)(int)b[o + 2] / 127.5f - 1f);
		default:
			return global::System.Numerics.Vector3.Zero;
		}
	}

	internal static global::System.Numerics.Vector2 Read2(byte[] b, int o, VertexComponentType t)
	{
		switch (t)
		{
		case VertexComponentType.Float2:
		case VertexComponentType.Float3:
		case VertexComponentType.Float4:
			return new global::System.Numerics.Vector2(BitConverter.ToSingle(b, o), BitConverter.ToSingle(b, o + 4));
		case VertexComponentType.Half2:
		case VertexComponentType.Half4:
			return new global::System.Numerics.Vector2(H(b, o), H(b, o + 2));
		default:
			return global::System.Numerics.Vector2.Zero;
		}
	}

	private static float H(byte[] b, int o)
	{
		return (float)BitConverter.UInt16BitsToHalf(BitConverter.ToUInt16(b, o));
	}
}
