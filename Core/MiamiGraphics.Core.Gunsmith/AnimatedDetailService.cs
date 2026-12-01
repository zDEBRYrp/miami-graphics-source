using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using CodeWalker;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.I18n;
using MiamiGraphics.Core.Services;
using SharpDX;

namespace MiamiGraphics.Core.Gunsmith;

public static class AnimatedDetailService
{
	public sealed class GenRequest
	{
		public string SourceKind;

		public byte[] Png;

		public float[] Pos;

		public float[] Nrm;

		public float[] Uv;

		public int[] Idx;

		public float Size = 0.12f;

		public float DepthFrac = 0.15f;

		public string AnimMode = "uv";

		public float ScrollU = 1f;

		public float ScrollV;

		public float AxisX = 1f;

		public float AxisY;

		public float AxisZ;

		public float AmplitudeDeg = 20f;

		public float PeriodSec = 2f;

		public string AttachBone = "gun_root";

		public float RotX;

		public float RotY;

		public float RotZ;

		public float OffX;

		public float OffY;

		public float OffZ;

		public bool Mirror;

		public string Name = "anim";

		public string WeaponModel;
	}

	public sealed class GenResult
	{
		[JsonPropertyName("ok")]
		public bool Ok { get; set; }

		[JsonPropertyName("error")]
		public string Error { get; set; }

		[JsonPropertyName("files")]
		public List<string> Files { get; set; } = new List<string>();

		[JsonPropertyName("detailModel")]
		public string DetailModel { get; set; }

		[JsonPropertyName("clipDict")]
		public string ClipDict { get; set; }

		[JsonPropertyName("componentName")]
		public string ComponentName { get; set; }

		[JsonPropertyName("previewGlb")]
		public string PreviewGlb { get; set; }

		[JsonPropertyName("anim")]
		public AnimMeta Anim { get; set; }
	}

	public sealed class AnimMeta
	{
		[JsonPropertyName("mode")]
		public string Mode { get; set; }

		[JsonPropertyName("periodSec")]
		public float PeriodSec { get; set; }

		[JsonPropertyName("scrollU")]
		public float ScrollU { get; set; }

		[JsonPropertyName("scrollV")]
		public float ScrollV { get; set; }

		[JsonPropertyName("axis")]
		public float[] Axis { get; set; }

		[JsonPropertyName("amplitudeDeg")]
		public float AmplitudeDeg { get; set; }

		[JsonPropertyName("attachBone")]
		public string AttachBone { get; set; }
	}

	public sealed class GameLooseEntry
	{
		public string RelPath { get; set; }

		public byte[] Bytes { get; set; }

		public string FileType { get; set; }

		public string Contents { get; set; }
	}

	public sealed class UpdateRpfPatchFile
	{
		public string DlcName { get; set; }

		public string RelPath { get; set; }

		public byte[] Bytes { get; set; }
	}

	public sealed class GameInstallSet
	{
		public Dictionary<string, byte[]> StreamedFiles { get; } = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

		public List<GameLooseEntry> LooseFiles { get; } = new List<GameLooseEntry>();

		public UpdateRpfPatchFile UpdateRpfMeta { get; set; }

		public string ComponentName { get; set; }

		public string ModelName { get; set; }

		public string WeaponKey { get; set; }

		public string PreviewGlb { get; set; }

		public AnimMeta Anim { get; set; }
	}

	private sealed record WeaponRecipe(string Key, string ComponentName, string ModelName, string MetaResource, string MetaFileName, string HomeDlc);

	private const uint SkelVFT = 1080114336u;

	private const uint GeomVFT = 1080133528u;

	private const uint VBufVFT = 1080153080u;

	private const uint IBufVFT = 1080152408u;

	private const uint JointsVFT = 1080130656u;

	private const ushort MovableBoneTag = 417;

	private const uint ArchetypeFlags = 525824u;

	private static readonly WeaponRecipe[] Recipes = new WeaponRecipe[10]
	{
		new WeaponRecipe("specialcarbinemk2", "SPECIALMK2", "speshik", "weapons_specialcarbine_mk2.meta", "weapons_specialcarbine_mk2.meta", "mpchristmas2017"),
		new WeaponRecipe("carbineriflemk2", "CARBMK2ANIM", "mgd_carbmk2", "weapons_carbinerifle_mk2.meta", "weapons_carbinerifle_mk2.meta", "mpgunrunning"),
		new WeaponRecipe("marksmanriflemk2", "MARKSMK2ANIM", "mgd_marksmk2", "weapons_marksmanrifle_mk2.meta", "weapons_marksmanrifle_mk2.meta", "mpchristmas2017"),
		new WeaponRecipe("heavysnipermk2", "HSNIPMK2ANIM", "mgd_hsnipmk2", "weapons_heavysniper_mk2.meta", "weapons_heavysniper_mk2.meta", "mpgunrunning"),
		new WeaponRecipe("combatmgmk2", "CMGMK2ANIM", "mgd_cmgmk2", "weapons_combatmg_mk2.meta", "weapons_combatmg_mk2.meta", "mpgunrunning"),
		new WeaponRecipe("smgmk2", "SMGMK2ANIM", "mgd_smgmk2", "weapons_smg_mk2.meta", "weapons_smg_mk2.meta", "mpgunrunning"),
		new WeaponRecipe("heavyrifle", "HEAVYRIFLEANIM", "mgd_heavyrifle", "weapons_heavyrifle.meta", "weapons_heavyrifle.meta", "mpsecurity"),
		new WeaponRecipe("precisionrifle", "PRECISIONANIM", "mgd_precision", "weapon_precisionrifle.meta", "weapon_precisionrifle.meta", "mpsum2"),
		new WeaponRecipe("revolver", "REVOLVERANIM", "mgd_revolver", "weaponrevolver.meta", "weaponrevolver.meta", "mpapartment"),
		new WeaponRecipe("minismg", "MINISMGANIM", "mgd_minismg", "weaponminismg.meta", "weaponminismg.meta", "mpbiker")
	};

	public static string SupportedListText => Loc.T("misc.animDetailSupportedGuns");

	private static WeaponRecipe FindRecipe(string gunKey)
	{
		string k = (gunKey ?? "").ToLowerInvariant().Replace("_", "").Replace(" ", "");
		return Recipes.FirstOrDefault((WeaponRecipe r) => k.Contains(r.Key));
	}

	public static bool IsInstallSupported(string gunKey)
	{
		return FindRecipe(gunKey) != null;
	}

	private static byte[] ReadEmbeddedMeta(string fileName)
	{
		Assembly assembly = typeof(AnimatedDetailService).Assembly;
		string text = assembly.GetManifestResourceNames().FirstOrDefault((string n) => n.EndsWith("." + fileName, StringComparison.OrdinalIgnoreCase) || n.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));
		if (text == null)
		{
			throw new InvalidOperationException(Loc.T("error.embeddedMetaMissing", ("file", fileName)));
		}
		using Stream stream = assembly.GetManifestResourceStream(text);
		using MemoryStream memoryStream = new MemoryStream();
		stream.CopyTo(memoryStream);
		return memoryStream.ToArray();
	}

	public static GameInstallSet BuildGameInstall(GenRequest req, string gunKey, string previewGlbDir = null)
	{
		WeaponRecipe weaponRecipe = FindRecipe(gunKey) ?? throw new ArgumentException(Loc.T("error.gunNotSupportedForInstall", ("gun", gunKey), ("supported", SupportedListText)));
		string modelName = weaponRecipe.ModelName;
		string text = modelName + "_anim";
		string animMode = req.AnimMode;
		bool flag = ((animMode == "swing" || animMode == "spin") ? true : false);
		byte skinBone = (flag ? ((byte)1) : ((byte)0));
		(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(req.Png);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		List<AccessoryService.MeshVert> list = new List<AccessoryService.MeshVert>();
		List<ushort> idx = new List<ushort>();
		BuildGeometry(req, item, item2, item3, list, idx);
		if (list.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.emptyDetailGeometry"));
		}
		byte[] array = BuildDetailYdr(modelName, item, item2, item3, list, idx, skinBone, out var bbMin, out var bbMax, out var bsCentre, out var bsRadius);
		int frames = Math.Clamp((int)Math.Round(req.PeriodSec * 30f) + 1, 8, 600);
		string animMode2 = req.AnimMode;
		if (animMode2 == "swing")
		{
			animMode = BuildBoneRotYcdXml(modelName, 417, req.PeriodSec, frames, new Vector3(req.AxisX, req.AxisY, req.AxisZ), req.AmplitudeDeg, spin: false, 1f);
		}
		else
		{
			animMode = ((!(animMode2 == "spin")) ? BuildUvScrollYcdXml(modelName, req.PeriodSec, frames, req.ScrollU, req.ScrollV, 1f) : BuildBoneRotYcdXml(modelName, 417, req.PeriodSec, frames, new Vector3(req.AxisX, req.AxisY, req.AxisZ), 0f, spin: true, 1f));
		}
		byte[] value = XmlYcd.GetYcd(animMode).Save();
		byte[] value2 = BuildYtyp(modelName, text, bbMin, bbMax, bsCentre, bsRadius);
		byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(BuildComponentMeta(weaponRecipe.ComponentName, modelName, "AAPCover"));
		byte[] bytes2 = ReadEmbeddedMeta(weaponRecipe.MetaResource);
		string text2 = (string.IsNullOrWhiteSpace(req.AttachBone) ? "gun_root" : req.AttachBone);
		string text3 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetString(bytes2);
		if (text3.Contains("MG_ANIM_BONE"))
		{
			text3 = text3.Replace("<AttachBone>MG_ANIM_BONE</AttachBone>", "<AttachBone>" + text2 + "</AttachBone>");
		}
		else if (!text2.Equals("gun_root", StringComparison.OrdinalIgnoreCase))
		{
			text3 = text3.Replace("<AttachBone>gun_root</AttachBone>", "<AttachBone>" + text2 + "</AttachBone>");
		}
		bytes2 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text3);
		GameInstallSet gameInstallSet = new GameInstallSet();
		gameInstallSet.ComponentName = weaponRecipe.ComponentName;
		gameInstallSet.ModelName = modelName;
		gameInstallSet.WeaponKey = weaponRecipe.Key;
		gameInstallSet.Anim = new AnimMeta
		{
			Mode = req.AnimMode,
			PeriodSec = req.PeriodSec,
			ScrollU = req.ScrollU,
			ScrollV = req.ScrollV,
			Axis = new float[3] { req.AxisX, req.AxisY, req.AxisZ },
			AmplitudeDeg = req.AmplitudeDeg,
			AttachBone = "gun_root"
		};
		GameInstallSet gameInstallSet2 = gameInstallSet;
		gameInstallSet2.StreamedFiles[modelName + ".ydr"] = array;
		gameInstallSet2.StreamedFiles[text + ".ycd"] = value;
		gameInstallSet2.StreamedFiles[text + ".ytyp"] = value2;
		gameInstallSet2.LooseFiles.Add(new GameLooseEntry
		{
			RelPath = "%PLATFORM%/levels/gta5/" + text + ".ityp",
			Bytes = null,
			FileType = "DLC_ITYP_REQUEST",
			Contents = "CONTENTS_PROPS"
		});
		gameInstallSet2.LooseFiles.Add(new GameLooseEntry
		{
			RelPath = "setcomps_" + modelName + ".meta",
			Bytes = bytes,
			FileType = "WEAPONCOMPONENTSINFO_FILE"
		});
		gameInstallSet2.UpdateRpfMeta = new UpdateRpfPatchFile
		{
			DlcName = weaponRecipe.HomeDlc,
			RelPath = "common/data/ai/" + weaponRecipe.MetaFileName,
			Bytes = bytes2
		};
		if (!string.IsNullOrEmpty(previewGlbDir))
		{
			try
			{
				Directory.CreateDirectory(previewGlbDir);
				string text4 = Path.Combine(previewGlbDir, modelName + ".ydr");
				File.WriteAllBytes(text4, array);
				string outputPath = Path.Combine(previewGlbDir, modelName + ".glb");
				if (YdrToGltfConverter.ConvertAsync(text4, outputPath, new List<string>()).GetAwaiter().GetResult())
				{
					gameInstallSet2.PreviewGlb = modelName + ".glb";
				}
			}
			catch
			{
			}
		}
		return gameInstallSet2;
	}

	private static string San(string s)
	{
		StringBuilder stringBuilder = new StringBuilder();
		string text = (s ?? "").ToLowerInvariant();
		foreach (char c in text)
		{
			if (char.IsLetterOrDigit(c) || c == '_')
			{
				stringBuilder.Append(c);
			}
		}
		string text2 = stringBuilder.ToString().Trim('_');
		if (!string.IsNullOrEmpty(text2))
		{
			return text2;
		}
		return "anim";
	}

	public static GenResult Generate(string animDir, GenRequest req)
	{
		Directory.CreateDirectory(animDir);
		string text = San(req.Name);
		string text2 = text + "_anim";
		string text3 = "COMPONENT_" + text.ToUpperInvariant();
		string animMode = req.AnimMode;
		bool flag = ((animMode == "swing" || animMode == "spin") ? true : false);
		byte skinBone = (flag ? ((byte)1) : ((byte)0));
		(byte[] Bgra, int Width, int Height) tuple = TextureCodec.PngToBgra(req.Png);
		byte[] item = tuple.Bgra;
		int item2 = tuple.Width;
		int item3 = tuple.Height;
		List<AccessoryService.MeshVert> list = new List<AccessoryService.MeshVert>();
		List<ushort> idx = new List<ushort>();
		BuildGeometry(req, item, item2, item3, list, idx);
		if (list.Count == 0)
		{
			throw new InvalidOperationException(Loc.T("error.emptyDetailGeometry"));
		}
		byte[] bytes = BuildDetailYdr(text, item, item2, item3, list, idx, skinBone, out var bbMin, out var bbMax, out var bsCentre, out var bsRadius);
		string text4 = Path.Combine(animDir, text + ".ydr");
		File.WriteAllBytes(text4, bytes);
		int frames = Math.Clamp((int)Math.Round(req.PeriodSec * 30f) + 1, 8, 600);
		float rate = 1f;
		string animMode2 = req.AnimMode;
		if (animMode2 == "swing")
		{
			animMode = BuildBoneRotYcdXml(text, 417, req.PeriodSec, frames, new Vector3(req.AxisX, req.AxisY, req.AxisZ), req.AmplitudeDeg, spin: false, rate);
		}
		else
		{
			animMode = ((!(animMode2 == "spin")) ? BuildUvScrollYcdXml(text, req.PeriodSec, frames, req.ScrollU, req.ScrollV, rate) : BuildBoneRotYcdXml(text, 417, req.PeriodSec, frames, new Vector3(req.AxisX, req.AxisY, req.AxisZ), 0f, spin: true, rate));
		}
		byte[] bytes2 = XmlYcd.GetYcd(animMode).Save();
		string path = Path.Combine(animDir, text2 + ".ycd");
		File.WriteAllBytes(path, bytes2);
		byte[] bytes3 = BuildYtyp(text, text2, bbMin, bbMax, bsCentre, bsRadius);
		string path2 = Path.Combine(animDir, text2 + ".ytyp");
		File.WriteAllBytes(path2, bytes3);
		string text5 = text + "_comp.meta";
		File.WriteAllText(Path.Combine(animDir, text5), BuildComponentMeta(text3, text, req.AttachBone), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		List<string> list2 = new List<string>
		{
			Path.GetFileName(text4),
			Path.GetFileName(path),
			Path.GetFileName(path2),
			text5
		};
		if (!string.IsNullOrWhiteSpace(req.WeaponModel))
		{
			string text6 = "weapons_" + San(req.WeaponModel) + ".attachpoint.xml";
			File.WriteAllText(Path.Combine(animDir, text6), BuildWeaponsAttachSnippet(req.AttachBone, text3), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			list2.Add(text6);
		}
		File.WriteAllText(Path.Combine(animDir, "_content_snippet.xml"), BuildContentXmlSnippet(text, text2), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		list2.Add("_content_snippet.xml");
		string contents = BuildManifest(text, text2, text3, req);
		File.WriteAllText(Path.Combine(animDir, "_anim_manifest.json"), contents, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		list2.Add("_anim_manifest.json");
		string text7 = Path.Combine(animDir, text + ".glb");
		try
		{
			if (!YdrToGltfConverter.ConvertAsync(text4, text7, new List<string>()).GetAwaiter().GetResult())
			{
				text7 = null;
			}
		}
		catch
		{
			text7 = null;
		}
		GenResult genResult = new GenResult();
		genResult.Ok = true;
		genResult.Files = list2;
		genResult.DetailModel = text;
		genResult.ClipDict = text2;
		genResult.ComponentName = text3;
		genResult.PreviewGlb = ((text7 != null) ? (text + ".glb") : null);
		genResult.Anim = new AnimMeta
		{
			Mode = req.AnimMode,
			PeriodSec = req.PeriodSec,
			ScrollU = req.ScrollU,
			ScrollV = req.ScrollV,
			Axis = new float[3] { req.AxisX, req.AxisY, req.AxisZ },
			AmplitudeDeg = req.AmplitudeDeg,
			AttachBone = req.AttachBone
		};
		return genResult;
	}

	private static void BuildGeometry(GenRequest req, byte[] bgra, int tw, int th, List<AccessoryService.MeshVert> verts, List<ushort> idx)
	{
		if (string.Equals(req.SourceKind, "mesh", StringComparison.OrdinalIgnoreCase) && req.Pos != null && req.Pos.Length >= 9)
		{
			int num = req.Pos.Length / 3;
			if (num > 65000)
			{
				throw new InvalidOperationException(Loc.T("error.modelTooDetailed", ("verts", num)));
			}
			for (int i = 0; i < num; i++)
			{
				Vector3 n = ((req.Nrm != null && i * 3 + 2 < req.Nrm.Length) ? new Vector3(req.Nrm[i * 3], req.Nrm[i * 3 + 1], req.Nrm[i * 3 + 2]) : new Vector3(0f, 0f, 1f));
				if (n.LengthSquared() < 1E-08f)
				{
					n = new Vector3(0f, 0f, 1f);
				}
				else
				{
					n.Normalize();
				}
				verts.Add(new AccessoryService.MeshVert(new Vector3(req.Pos[i * 3], req.Pos[i * 3 + 1], req.Pos[i * 3 + 2]), n, (req.Uv != null && i * 2 + 1 < req.Uv.Length) ? req.Uv[i * 2] : 0f, (req.Uv != null && i * 2 + 1 < req.Uv.Length) ? req.Uv[i * 2 + 1] : 0f));
			}
			int[] idx2 = req.Idx;
			foreach (int num2 in idx2)
			{
				idx.Add((ushort)num2);
			}
			ApplyPlacement(req, verts);
			if (req.Mirror)
			{
				AppendMirror(verts, idx);
			}
		}
		else
		{
			ExtrudeService.Mesh mesh = ExtrudeService.Build(bgra, tw, th, req.Size, req.Size * Math.Clamp(req.DepthFrac, 0.03f, 0.6f));
			if (mesh == null)
			{
				throw new InvalidOperationException(Loc.T("error.outlineFromPngFailed"));
			}
			for (int k = 0; k < mesh.Positions.Count; k++)
			{
				verts.Add(new AccessoryService.MeshVert(mesh.Positions[k], mesh.Normals[k], mesh.UVs[k].X, mesh.UVs[k].Y));
			}
			idx.AddRange(mesh.Indices);
			ApplyPlacement(req, verts);
			if (req.Mirror)
			{
				AppendMirror(verts, idx);
			}
		}
	}

	private static void AppendMirror(List<AccessoryService.MeshVert> verts, List<ushort> idx)
	{
		int count = verts.Count;
		int count2 = idx.Count;
		if (count != 0 && count * 2 <= 65000)
		{
			for (int i = 0; i < count; i++)
			{
				AccessoryService.MeshVert meshVert = verts[i];
				Vector3 p = new Vector3(0f - meshVert.P.X, meshVert.P.Y, meshVert.P.Z);
				Vector3 n = new Vector3(0f - meshVert.N.X, meshVert.N.Y, meshVert.N.Z);
				verts.Add(new AccessoryService.MeshVert(p, n, meshVert.U, meshVert.V));
			}
			for (int j = 0; j + 2 < count2; j += 3)
			{
				ushort num = idx[j];
				ushort num2 = idx[j + 1];
				ushort num3 = idx[j + 2];
				idx.Add((ushort)(count + num));
				idx.Add((ushort)(count + num3));
				idx.Add((ushort)(count + num2));
			}
		}
	}

	private static void ApplyPlacement(GenRequest req, List<AccessoryService.MeshVert> verts)
	{
		bool num = req.RotX != 0f || req.RotY != 0f || req.RotZ != 0f;
		bool flag = req.OffX != 0f || req.OffY != 0f || req.OffZ != 0f;
		if (!num && !flag)
		{
			return;
		}
		Matrix transform = Matrix.RotationYawPitchRoll(req.RotY * ((float)Math.PI / 180f), req.RotX * ((float)Math.PI / 180f), req.RotZ * ((float)Math.PI / 180f));
		Vector3 vector = new Vector3(req.OffX, req.OffY, req.OffZ);
		for (int i = 0; i < verts.Count; i++)
		{
			AccessoryService.MeshVert meshVert = verts[i];
			Vector3 p = Vector3.TransformCoordinate(meshVert.P, transform) + vector;
			Vector3 n = Vector3.TransformNormal(meshVert.N, transform);
			if (n.LengthSquared() > 1E-08f)
			{
				n.Normalize();
			}
			verts[i] = new AccessoryService.MeshVert(p, n, meshVert.U, meshVert.V);
		}
	}

	private static byte[] BuildDetailYdr(string modelName, byte[] bgra, int tw, int th, List<AccessoryService.MeshVert> verts, List<ushort> idx, byte skinBone, out Vector3 bbMin, out Vector3 bbMax, out Vector3 bsCentre, out float bsRadius)
	{
		Skeleton skeleton = BuildSkeleton2();
		Texture texture = BuildTexture(modelName + "_diff", bgra, tw, th);
		ShaderFX shaderFX = BuildEmissiveAnimShader(texture);
		DrawableGeometry drawableGeometry = BuildGeometryBlock(verts, idx, shaderFX, skinBone, out var aabb);
		DrawableModel drawableModel = new DrawableModel();
		drawableModel.SkeletonBinding = 258u;
		drawableModel.RenderMaskFlags = 511;
		drawableModel.Geometries = new DrawableGeometry[1] { drawableGeometry };
		drawableModel.GeometriesCount1 = 1;
		drawableModel.GeometriesCount2 = 1;
		drawableModel.GeometriesCount3 = 1;
		drawableModel.ShaderMapping = new ushort[1];
		drawableModel.BoundsData = new AABB_s[1] { aabb };
		DrawableModel drawableModel2 = drawableModel;
		TextureDictionary textureDictionary = new TextureDictionary();
		textureDictionary.BuildFromTextureList(new List<Texture> { texture });
		Drawable drawable = new Drawable();
		drawable.Name = modelName;
		drawable.LightAttributes = new ResourceSimpleList64<LightAttributes>();
		drawable.ShaderGroup = new ShaderGroup
		{
			TextureDictionary = textureDictionary,
			Shaders = new ResourcePointerArray64<ShaderFX>
			{
				data_items = new ShaderFX[1] { shaderFX }
			},
			ShadersCount1 = 1,
			ShadersCount2 = 1
		};
		drawable.Skeleton = skeleton;
		drawable.Joints = new Joints
		{
			VFT = 1080130656u
		};
		drawable.DrawableModels = new DrawableModelsBlock
		{
			High = new DrawableModel[1] { drawableModel2 }
		};
		drawable.LodDistHigh = 9998f;
		drawable.LodDistMed = 9998f;
		drawable.LodDistLow = 9998f;
		drawable.LodDistVlow = 9998f;
		drawable.BoundingBoxMin = new Vector3(aabb.Min.X, aabb.Min.Y, aabb.Min.Z);
		drawable.BoundingBoxMax = new Vector3(aabb.Max.X, aabb.Max.Y, aabb.Max.Z);
		Drawable drawable2 = drawable;
		drawable2.BoundingCenter = (drawable2.BoundingBoxMin + drawable2.BoundingBoxMax) * 0.5f;
		drawable2.BoundingSphereRadius = (drawable2.BoundingBoxMax - drawable2.BoundingCenter).Length();
		drawable2.FlagsHigh = 1;
		drawable2.BuildRenderMasks();
		drawable2.BuildAllModels();
		drawable2.BuildVertexDecls();
		bbMin = drawable2.BoundingBoxMin;
		bbMax = drawable2.BoundingBoxMax;
		bsCentre = drawable2.BoundingCenter;
		bsRadius = drawable2.BoundingSphereRadius;
		return new YdrFile
		{
			Drawable = drawable2
		}.Save();
	}

	private static Skeleton BuildSkeleton2()
	{
		Bone bone = new Bone
		{
			Name = "base",
			Tag = 0,
			Index = 0,
			Index2 = 0,
			ParentIndex = -1,
			NextSiblingIndex = -1,
			Flags = (EBoneFlags.RotX | EBoneFlags.RotY | EBoneFlags.RotZ | EBoneFlags.TransX | EBoneFlags.TransY | EBoneFlags.TransZ | EBoneFlags.Unk0),
			Translation = Vector3.Zero,
			Rotation = Quaternion.Identity,
			Scale = Vector3.One,
			TransformUnk = new Vector4(0f, 4f, -3f, 0f)
		};
		Bone bone2 = new Bone
		{
			Name = "1",
			Tag = 417,
			Index = 1,
			Index2 = 1,
			ParentIndex = 0,
			NextSiblingIndex = -1,
			Flags = (EBoneFlags.RotX | EBoneFlags.RotY | EBoneFlags.RotZ | EBoneFlags.TransX | EBoneFlags.TransY | EBoneFlags.TransZ),
			Translation = Vector3.Zero,
			Rotation = Quaternion.Identity,
			Scale = Vector3.One,
			TransformUnk = new Vector4(0f, 4f, -3f, 0f)
		};
		Skeleton skeleton = new Skeleton();
		skeleton.Bones = new SkeletonBonesBlock
		{
			Items = new Bone[2] { bone, bone2 }
		};
		skeleton.Unknown_1Ch = 16777216u;
		skeleton.Unknown_50h = 2316291118u;
		skeleton.Unknown_54h = 3886560186u;
		skeleton.Unknown_58h = 299065484u;
		skeleton.BuildIndices();
		skeleton.BuildBoneTags();
		skeleton.AssignBoneParents();
		skeleton.BuildTransformations();
		skeleton.BuildBonesMap();
		return skeleton;
	}

	private static ShaderFX BuildEmissiveAnimShader(Texture tex)
	{
		ShaderFX shaderFX = new ShaderFX
		{
			Name = JenkHash.GenHash("default"),
			FileName = JenkHash.GenHash("default.sps"),
			RenderBucket = 0,
			Unknown_Ch = 0u,
			Unknown_12h = 32768,
			Unknown_1Ch = 0u,
			Unknown_24h = 0,
			Unknown_26h = 0,
			Unknown_28h = 0uL,
			ParametersList = new ShaderParametersBlock()
		};
		ShaderParamNames[] source = new ShaderParamNames[7]
		{
			ShaderParamNames.DiffuseSampler,
			ShaderParamNames.matMaterialColorScale,
			ShaderParamNames.HardAlphaBlend,
			ShaderParamNames.useTessellation,
			ShaderParamNames.wetnessMultiplier,
			ShaderParamNames.globalAnimUV1,
			ShaderParamNames.globalAnimUV0
		};
		ShaderParameter[] array = new ShaderParameter[7]
		{
			new ShaderParameter
			{
				DataType = 0,
				Unknown_1h = 2,
				Data = tex
			},
			new ShaderParameter
			{
				DataType = 1,
				Unknown_1h = 165,
				Data = new Vector4(1f, 0f, 0f, 1f)
			},
			new ShaderParameter
			{
				DataType = 1,
				Unknown_1h = 164,
				Data = new Vector4(1f, 0f, 0f, 0f)
			},
			new ShaderParameter
			{
				DataType = 1,
				Unknown_1h = 163,
				Data = Vector4.Zero
			},
			new ShaderParameter
			{
				DataType = 1,
				Unknown_1h = 162,
				Data = new Vector4(1f, 0f, 0f, 0f)
			},
			new ShaderParameter
			{
				DataType = 1,
				Unknown_1h = 161,
				Data = new Vector4(0f, 1f, 0f, 0f)
			},
			new ShaderParameter
			{
				DataType = 1,
				Unknown_1h = 160,
				Data = new Vector4(1f, 0f, 0f, 0f)
			}
		};
		ShaderParametersBlock parametersList = shaderFX.ParametersList;
		parametersList.Hashes = source.Select((ShaderParamNames x) => (MetaName)x).ToArray();
		parametersList.Parameters = array;
		parametersList.Count = array.Length;
		shaderFX.ParameterSize = parametersList.ParametersSize;
		shaderFX.ParameterDataSize = parametersList.ParametersDataSize;
		shaderFX.ParameterCount = (byte)array.Length;
		shaderFX.TextureParametersCount = parametersList.TextureParamsCount;
		shaderFX.RenderBucketMask = (uint)((1 << (int)shaderFX.RenderBucket) | 0xFF00);
		return shaderFX;
	}

	private static Texture BuildTexture(string name, byte[] bgra, int w, int h)
	{
		return new Texture
		{
			Name = name,
			NameHash = JenkHash.GenHash(name.ToLowerInvariant()),
			Width = (ushort)w,
			Height = (ushort)h,
			Depth = 1,
			Levels = 1,
			Format = TextureFormat.D3DFMT_A8R8G8B8,
			Stride = (ushort)(w * 4),
			Data = new TextureData
			{
				FullData = bgra
			},
			VFT = 0u,
			Unknown_4h = 1u,
			Unknown_30h = 1,
			Unknown_32h = 0,
			UsageData = 538269056u
		};
	}

	private static DrawableGeometry BuildGeometryBlock(List<AccessoryService.MeshVert> verts, List<ushort> indices, ShaderFX shader, byte skinBone, out AABB_s aabb)
	{
		VertexDeclaration vertexDeclaration = new VertexDeclaration
		{
			Types = VertexDeclarationTypes.GTAV1,
			Unknown_6h = 0,
			Flags = 95u,
			Stride = 44,
			Count = 6
		};
		byte[] array = new byte[verts.Count * 44];
		using (MemoryStream output = new MemoryStream(array))
		{
			using BinaryWriter binaryWriter = new BinaryWriter(output);
			foreach (AccessoryService.MeshVert vert in verts)
			{
				binaryWriter.Write(vert.P.X);
				binaryWriter.Write(vert.P.Y);
				binaryWriter.Write(vert.P.Z);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write((byte)0);
				binaryWriter.Write((byte)0);
				binaryWriter.Write((byte)0);
				binaryWriter.Write(skinBone);
				binaryWriter.Write((byte)0);
				binaryWriter.Write((byte)0);
				binaryWriter.Write((byte)0);
				binaryWriter.Write(vert.N.X);
				binaryWriter.Write(vert.N.Y);
				binaryWriter.Write(vert.N.Z);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(byte.MaxValue);
				binaryWriter.Write(vert.U);
				binaryWriter.Write(vert.V);
			}
		}
		aabb = new AABB_s
		{
			Min = new Vector4(float.MaxValue),
			Max = new Vector4(float.MinValue)
		};
		foreach (AccessoryService.MeshVert vert2 in verts)
		{
			aabb.Min = Vector4.Min(aabb.Min, new Vector4(vert2.P, 0f));
			aabb.Max = Vector4.Max(aabb.Max, new Vector4(vert2.P, 0f));
		}
		VertexData vertexData = new VertexData
		{
			Info = vertexDeclaration,
			VertexType = (VertexType)vertexDeclaration.Flags,
			VertexStride = 44,
			VertexCount = verts.Count,
			VertexBytes = array
		};
		VertexBuffer vertexBuffer = new VertexBuffer
		{
			Data1 = vertexData,
			Data2 = vertexData,
			Info = vertexDeclaration,
			VertexCount = (uint)verts.Count,
			VertexStride = 44,
			VFT = 1080153080u,
			Unknown_4h = 1u
		};
		IndexBuffer indexBuffer = new IndexBuffer
		{
			IndicesCount = (uint)indices.Count,
			Indices = indices.ToArray(),
			VFT = 1080152408u,
			Unknown_4h = 1u
		};
		DrawableGeometry drawableGeometry = new DrawableGeometry();
		drawableGeometry.Shader = shader;
		drawableGeometry.VertexData = vertexData;
		drawableGeometry.VertexBuffer = vertexBuffer;
		drawableGeometry.IndexBuffer = indexBuffer;
		drawableGeometry.VFT = 1080133528u;
		drawableGeometry.Unknown_4h = 1u;
		drawableGeometry.IndicesCount = (uint)indices.Count;
		drawableGeometry.TrianglesCount = (uint)indices.Count / 3u;
		drawableGeometry.VerticesCount = (ushort)verts.Count;
		drawableGeometry.Unknown_62h = 3;
		drawableGeometry.VertexStride = 44;
		drawableGeometry.BoneIds = new ushort[2] { 0, 1 };
		drawableGeometry.BoneIdsCount = 2;
		return drawableGeometry;
	}

	private static string F(float v)
	{
		return FloatUtil.ToString(v);
	}

	private static string WrapClipDictXml(string animName, float durationSec, int frames, float rate, string boneIdsXml, string seqDataXml)
	{
		uint num = JenkHash.GenHash(animName.ToLowerInvariant());
		uint value = num + 1;
		int value2 = frames + 30;
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
		stringBuilder.AppendLine("<ClipDictionary>");
		stringBuilder.AppendLine(" <Clips>");
		stringBuilder.AppendLine("  <Item>");
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
		handler.AppendLiteral("   <Hash>hash_");
		handler.AppendFormatted(value, "X8");
		handler.AppendLiteral("</Hash>");
		stringBuilder3.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(27, 1, stringBuilder2);
		handler.AppendLiteral("   <Name>pack:/");
		handler.AppendFormatted(animName);
		handler.AppendLiteral(".clip</Name>");
		stringBuilder4.AppendLine(ref handler);
		stringBuilder.AppendLine("   <Type value=\"Animation\" />");
		stringBuilder.AppendLine("   <Unknown30 value=\"0\" />");
		stringBuilder.AppendLine("   <Tags />");
		stringBuilder.AppendLine("   <Properties />");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(39, 1, stringBuilder2);
		handler.AppendLiteral("   <AnimationHash>hash_");
		handler.AppendFormatted(num, "X8");
		handler.AppendLiteral("</AnimationHash>");
		stringBuilder5.AppendLine(ref handler);
		stringBuilder.AppendLine("   <StartTime value=\"0\" />");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(23, 1, stringBuilder2);
		handler.AppendLiteral("   <EndTime value=\"");
		handler.AppendFormatted(F(durationSec));
		handler.AppendLiteral("\" />");
		stringBuilder6.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder7 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(20, 1, stringBuilder2);
		handler.AppendLiteral("   <Rate value=\"");
		handler.AppendFormatted(F(rate));
		handler.AppendLiteral("\" />");
		stringBuilder7.AppendLine(ref handler);
		stringBuilder.AppendLine("  </Item>");
		stringBuilder.AppendLine(" </Clips>");
		stringBuilder.AppendLine(" <Animations>");
		stringBuilder.AppendLine("  <Item>");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder8 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(21, 1, stringBuilder2);
		handler.AppendLiteral("   <Hash>hash_");
		handler.AppendFormatted(num, "X8");
		handler.AppendLiteral("</Hash>");
		stringBuilder8.AppendLine(ref handler);
		stringBuilder.AppendLine("   <Unknown10 value=\"0\" />");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder9 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(26, 1, stringBuilder2);
		handler.AppendLiteral("   <FrameCount value=\"");
		handler.AppendFormatted(frames);
		handler.AppendLiteral("\" />");
		stringBuilder9.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder10 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(34, 1, stringBuilder2);
		handler.AppendLiteral("   <SequenceFrameLimit value=\"");
		handler.AppendFormatted(value2);
		handler.AppendLiteral("\" />");
		stringBuilder10.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder11 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(24, 1, stringBuilder2);
		handler.AppendLiteral("   <Duration value=\"");
		handler.AppendFormatted(F(durationSec));
		handler.AppendLiteral("\" />");
		stringBuilder11.AppendLine(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder12 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(31, 1, stringBuilder2);
		handler.AppendLiteral("   <Unknown1C>hash_");
		handler.AppendFormatted(value, "X8");
		handler.AppendLiteral("</Unknown1C>");
		stringBuilder12.AppendLine(ref handler);
		stringBuilder.AppendLine("   <BoneIds>");
		stringBuilder.Append(boneIdsXml);
		stringBuilder.AppendLine("   </BoneIds>");
		stringBuilder.AppendLine("   <Sequences>");
		stringBuilder.AppendLine("    <Item>");
		stringBuilder.AppendLine("     <Hash />");
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder13 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(28, 1, stringBuilder2);
		handler.AppendLiteral("     <FrameCount value=\"");
		handler.AppendFormatted(frames);
		handler.AppendLiteral("\" />");
		stringBuilder13.AppendLine(ref handler);
		stringBuilder.AppendLine("     <SequenceData>");
		stringBuilder.Append(seqDataXml);
		stringBuilder.AppendLine("     </SequenceData>");
		stringBuilder.AppendLine("    </Item>");
		stringBuilder.AppendLine("   </Sequences>");
		stringBuilder.AppendLine("  </Item>");
		stringBuilder.AppendLine(" </Animations>");
		stringBuilder.AppendLine("</ClipDictionary>");
		return stringBuilder.ToString();
	}

	private static string StaticFloatXml(float v, int ind)
	{
		string value = new string(' ', ind);
		return $"{value}<Item>\n{value} <Type value=\"StaticFloat\" />\n{value} <Value value=\"{F(v)}\" />\n{value}</Item>\n";
	}

	private static string QuantizeFloatXml(float[] values, int ind)
	{
		string text = new string(' ', ind);
		float num = values.Min();
		float v = Math.Max((values.Max() - num) / 65535f, 1E-09f);
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder3 = stringBuilder2;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(39, 2, stringBuilder2);
		handler.AppendFormatted(text);
		handler.AppendLiteral("<Item>\n");
		handler.AppendFormatted(text);
		handler.AppendLiteral(" <Type value=\"QuantizeFloat\" />\n");
		stringBuilder3.Append(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder4 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(43, 4, stringBuilder2);
		handler.AppendFormatted(text);
		handler.AppendLiteral(" <Quantum value=\"");
		handler.AppendFormatted(F(v));
		handler.AppendLiteral("\" />\n");
		handler.AppendFormatted(text);
		handler.AppendLiteral(" <Offset value=\"");
		handler.AppendFormatted(F(num));
		handler.AppendLiteral("\" />\n");
		stringBuilder4.Append(ref handler);
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder5 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(12, 2, stringBuilder2);
		handler.AppendFormatted(text);
		handler.AppendLiteral(" <Values>\n");
		handler.AppendFormatted(text);
		handler.AppendLiteral("  ");
		stringBuilder5.Append(ref handler);
		for (int i = 0; i < values.Length; i++)
		{
			stringBuilder.Append(F(values[i]));
			stringBuilder.Append(((i + 1) % 10 == 0 && i + 1 < values.Length) ? ("\n" + text + "  ") : " ");
		}
		stringBuilder2 = stringBuilder;
		StringBuilder stringBuilder6 = stringBuilder2;
		handler = new StringBuilder.AppendInterpolatedStringHandler(20, 2, stringBuilder2);
		handler.AppendLiteral("\n");
		handler.AppendFormatted(text);
		handler.AppendLiteral(" </Values>\n");
		handler.AppendFormatted(text);
		handler.AppendLiteral("</Item>\n");
		stringBuilder6.Append(ref handler);
		return stringBuilder.ToString();
	}

	private static string FloatChannelXml(float[] values, int ind)
	{
		if (!values.All((float v) => v == values[0]))
		{
			return QuantizeFloatXml(values, ind);
		}
		return StaticFloatXml(values[0], ind);
	}

	private static string BuildUvScrollYcdXml(string animName, float durationSec, int frames, float scrollU, float scrollV, float rate)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("    <Item>\n     <BoneId value=\"0\" />\n     <Track value=\"17\" />\n     <Unk0 value=\"0\" />\n    </Item>\n");
		stringBuilder.Append("    <Item>\n     <BoneId value=\"0\" />\n     <Track value=\"18\" />\n     <Unk0 value=\"0\" />\n    </Item>\n");
		StringBuilder stringBuilder2 = new StringBuilder();
		stringBuilder2.Append("      <Item>\n       <Channels>\n");
		if (scrollU == 0f)
		{
			stringBuilder2.Append("        <Item>\n         <Type value=\"StaticVector3\" />\n         <Value x=\"1\" y=\"0\" z=\"0\" />\n        </Item>\n");
		}
		else
		{
			stringBuilder2.Append(StaticFloatXml(1f, 8));
			stringBuilder2.Append(StaticFloatXml(0f, 8));
			stringBuilder2.Append(QuantizeFloatXml(Ramp(scrollU), 8));
		}
		stringBuilder2.Append("       </Channels>\n      </Item>\n");
		stringBuilder2.Append("      <Item>\n       <Channels>\n");
		if (scrollV == 0f)
		{
			stringBuilder2.Append("        <Item>\n         <Type value=\"StaticVector3\" />\n         <Value x=\"0\" y=\"1\" z=\"0\" />\n        </Item>\n");
		}
		else
		{
			stringBuilder2.Append(StaticFloatXml(0f, 8));
			stringBuilder2.Append(StaticFloatXml(1f, 8));
			stringBuilder2.Append(QuantizeFloatXml(Ramp(scrollV), 8));
		}
		stringBuilder2.Append("       </Channels>\n      </Item>\n");
		return WrapClipDictXml(animName, durationSec, frames, rate, stringBuilder.ToString(), stringBuilder2.ToString());
		float[] Ramp(float total)
		{
			float[] array = new float[frames];
			for (int i = 0; i < frames; i++)
			{
				array[i] = total * (float)i / (float)(frames - 1);
			}
			return array;
		}
	}

	private static string BuildBoneRotYcdXml(string animName, ushort boneTag, float durationSec, int frames, Vector3 axis, float amplitudeDeg, bool spin, float rate)
	{
		if (axis.LengthSquared() < 1E-08f)
		{
			axis = new Vector3(1f, 0f, 0f);
		}
		axis.Normalize();
		float[] array = new float[frames];
		float[] array2 = new float[frames];
		float[] array3 = new float[frames];
		float[] array4 = new float[frames];
		for (int i = 0; i < frames; i++)
		{
			float num = (float)i / (float)(frames - 1);
			double num2 = (double)(spin ? (360f * num) : (amplitudeDeg * (float)Math.Sin(Math.PI * 2.0 * (double)num))) * (Math.PI / 180.0) * 0.5;
			float num3 = (float)Math.Sin(num2);
			array[i] = axis.X * num3;
			array2[i] = axis.Y * num3;
			array3[i] = axis.Z * num3;
			array4[i] = (float)Math.Cos(num2);
		}
		string boneIdsXml = $"    <Item>\n     <BoneId value=\"{boneTag}\" />\n     <Track value=\"1\" />\n     <Unk0 value=\"0\" />\n    </Item>\n";
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("      <Item>\n       <Channels>\n");
		stringBuilder.Append(FloatChannelXml(array, 8));
		stringBuilder.Append(FloatChannelXml(array2, 8));
		stringBuilder.Append(FloatChannelXml(array3, 8));
		if (spin)
		{
			stringBuilder.Append(FloatChannelXml(array4, 8));
		}
		else
		{
			stringBuilder.Append("        <Item>\n         <Type value=\"CachedQuaternion1\" />\n         <QuatIndex value=\"3\" />\n        </Item>\n");
		}
		stringBuilder.Append("       </Channels>\n      </Item>\n");
		return WrapClipDictXml(animName, durationSec, frames, rate, boneIdsXml, stringBuilder.ToString());
	}

	private static byte[] BuildYtyp(string modelName, string dictName, Vector3 bbMin, Vector3 bbMax, Vector3 bsCentre, float bsRadius)
	{
		JenkIndex.Ensure(modelName);
		JenkIndex.Ensure(dictName);
		MetaHash metaHash = new MetaHash(JenkHash.GenHash(modelName));
		MetaHash metaHash2 = new MetaHash(JenkHash.GenHash(dictName));
		YtypFile ytypFile = new YtypFile
		{
			NameHash = metaHash2
		};
		CBaseArchetypeDef arch = new CBaseArchetypeDef
		{
			name = metaHash,
			assetName = metaHash,
			textureDictionary = metaHash,
			clipDictionary = metaHash2,
			drawableDictionary = new MetaHash(0u),
			physicsDictionary = new MetaHash(0u),
			assetType = rage__fwArchetypeDef__eAssetType.ASSET_TYPE_DRAWABLE,
			bbMin = bbMin,
			bbMax = bbMax,
			bsCentre = bsCentre,
			bsRadius = bsRadius,
			lodDist = 200f,
			hdTextureDist = 100f,
			flags = 525824u,
			specialAttribute = 0u,
			extensions = default
		};
		Archetype archetype = new Archetype();
		archetype.Init(ytypFile, ref arch);
		ytypFile.AddArchetype(archetype);
		return ytypFile.Save();
	}

	private static string BuildComponentMeta(string compName, string modelName, string attachBone)
	{
		return $"<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<CWeaponComponentInfoBlob>\r\n  <Data>\r\n  </Data>\r\n  <Infos>\r\n    <Item type=\"CWeaponComponentInfo\">\r\n      <Name>{compName}</Name>\r\n      <Model>{modelName}</Model>\r\n      <LocName>WCT_RAIL</LocName>\r\n      <LocDesc>WCD_AT_RAIL</LocDesc>\r\n      <AttachBone>{attachBone}</AttachBone>\r\n      <AccuracyModifier type=\"NULL\" />\r\n      <DamageModifier type=\"NULL\" />\r\n      <bShownOnWheel value=\"false\" />\r\n      <CreateObject value=\"true\" />\r\n      <HudDamage value=\"0\" />\r\n      <HudSpeed value=\"0\" />\r\n      <HudCapacity value=\"0\" />\r\n      <HudAccuracy value=\"0\" />\r\n      <HudRange value=\"0\" />\r\n    </Item>\r\n  </Infos>\r\n  <InfoBlobName>MiamiGraphics - {modelName}</InfoBlobName>\r\n</CWeaponComponentInfoBlob>\r\n";
	}

	private static string BuildWeaponsAttachSnippet(string attachBone, string compName)
	{
		return $"<!-- Вставить внутрь <AttachPoints> нужного CWeaponInfo (WEAPONINFO_FILE_PATCH). -->\r\n<Item>\r\n  <AttachBone>{attachBone}</AttachBone>\r\n  <Components>\r\n    <Item>\r\n      <Name>{compName}</Name>\r\n      <Default value=\"true\" />\r\n    </Item>\r\n  </Components>\r\n</Item>\r\n";
	}

	private static string BuildContentXmlSnippet(string modelName, string dictName)
	{
		return $"<!-- content.xml: dataFiles + filesToEnable (changeset CCS_PATCHDAY18_NG_STREAMING) -->\r\n<!-- Модель/txt: {modelName}.ydr - в замонтированный rpf (RPF_FILE). -->\r\n<!-- Клип: {dictName}.ycd - в замонтированный rpf (RPF_FILE). -->\r\n<Item>\r\n  <filename>dlc_PATCHDAY18ng:/%PLATFORM%/levels/gta5/{dictName}.ityp</filename>\r\n  <fileType>DLC_ITYP_REQUEST</fileType>\r\n  <overlay value=\"false\" />\r\n  <disabled value=\"true\" />\r\n  <persistent value=\"false\" />\r\n  <contents>CONTENTS_PROPS</contents>\r\n</Item>\r\n";
	}

	private static string BuildManifest(string modelName, string dictName, string compName, GenRequest req)
	{
		uint value = JenkHash.GenHash(modelName.ToLowerInvariant());
		return $"{{\r\n  \"kind\": \"animated_detail\",\r\n  \"model\": \"{modelName}\",\r\n  \"modelHash\": \"0x{value:X8}\",\r\n  \"clipDict\": \"{dictName}\",\r\n  \"clipDictHash\": \"0x{JenkHash.GenHash(dictName.ToLowerInvariant()):X8}\",\r\n  \"component\": \"{compName}\",\r\n  \"attachBone\": \"{req.AttachBone}\",\r\n  \"animMode\": \"{req.AnimMode}\",\r\n  \"periodSec\": {F(req.PeriodSec)},\r\n  \"files\": {{\r\n    \"ydr\": \"{modelName}.ydr\",\r\n    \"ycd\": \"{dictName}.ycd\",\r\n    \"ytyp\": \"{dictName}.ytyp\",\r\n    \"componentMeta\": \"{modelName}_comp.meta\"\r\n  }},\r\n  \"register\": {{\r\n    \"ydr\": \"RPF_FILE в замонтированный rpf\",\r\n    \"ycd\": \"RPF_FILE в замонтированный rpf\",\r\n    \"ytyp\": \"DLC_ITYP_REQUEST (CONTENTS_PROPS) в content.xml\",\r\n    \"componentMeta\": \"WEAPONCOMPONENTSINFO_FILE в content.xml\",\r\n    \"weaponsPatch\": \"WEAPONINFO_FILE_PATCH - добавить AttachPoint компонента\"\r\n  }}\r\n}}\r\n";
	}
}
