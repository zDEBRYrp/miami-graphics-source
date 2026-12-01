using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Armor;
using SharpDX;

namespace MiamiGraphics.Core.Services.Animations;

public static class AnimPreview
{
	public sealed record PropFiles(AnimProp Prop, string? Model, IReadOnlyList<string> Txds, string? AnimYcd)
	{
		public bool Complete
		{
			get
			{
				if (Model != null && (Prop.AnimKey == null || AnimYcd != null))
				{
					return Txds.Count == (AnimProps.Model(Prop.Model)?.Txd?.Count).GetValueOrDefault();
				}
				return false;
			}
		}
	}

	public const int Version = 3;

	private static readonly object Gate = new object();

	private static readonly List<(string Path, DateTime Stamp, YcdFile Ycd)> Recent = new List<(string, DateTime, YcdFile)>();

	public static string Dir(string worksRoot, char gender)
	{
		return Path.Combine(ArmorWorksPaths.AnimDir(worksRoot, gender), "menu");
	}

	public static string Export(string gtaRoot, char gender, AnimItem item, string ycdPath, string? worksRoot = null, IReadOnlyList<PropFiles>? props = null, List<string>? notes = null)
	{
		gender = ArmorWorksPaths.CheckGender(gender);
		string text = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string text2 = item.Key.ToLowerInvariant();
		if (props == null)
		{
			props = Array.Empty<PropFiles>();
		}
		if (notes == null)
		{
			notes = new List<string>();
		}
		int num = item.Props?.Count ?? 0;
		int num2 = 0;
		for (int i = 0; i < props.Count && i < 31; i++)
		{
			if (props[i].Complete)
			{
				num2 |= 1 << i;
			}
		}
		string value = ((props.Count == num && num2 == (1 << Math.Min(num, 31)) - 1) ? "" : $"_p{num2:x}");
		string text3 = Path.Combine(Dir(text, gender), $"{ArmorWorksPaths.SafeKey(text2)}_{JenkHash.GenHash(text2):x8}_v{3}{value}.glb");
		if (File.Exists(text3))
		{
			return ArmorWorksPaths.Rel(text, text3);
		}
		lock (Gate)
		{
			if (File.Exists(text3))
			{
				return ArmorWorksPaths.Rel(text, text3);
			}
			ClipBase clip = AnimClipSwap.FindClip(LoadYcd(ycdPath), item.Clip)?.Clip ?? throw new InvalidDataException("В " + Path.GetFileName(ycdPath) + " нет клипа " + item.Clip);
			PedSkeleton sk = PedSkeleton.Cached(gtaRoot, gender);
			PedAnimClip pedAnimClip = PedIdleAnimExporter.Sample(sk, clip, item.Clip, out var _);
			PedIdleAnimExporter.FillFrom(pedAnimClip, PedIdleAnimExporter.Stance(gtaRoot, gender));
			List<PedAnimProp> list = BuildProps(sk, pedAnimClip, props, notes);
			byte[] data = ((list.Count > 0) ? PedPreviewGlbWriter.WriteAnimation(sk, pedAnimClip, list, notes) : PedPreviewGlbWriter.WriteAnimation(sk, pedAnimClip));
			Directory.CreateDirectory(Path.GetDirectoryName(text3));
			PedBodyExporter.WriteAtomic(text3, data);
			return ArmorWorksPaths.Rel(text, text3);
		}
	}

	private static YcdFile LoadYcd(string path)
	{
		DateTime stamp = File.GetLastWriteTimeUtc(path);
		int num = Recent.FindIndex(((string Path, DateTime Stamp, YcdFile Ycd) r) => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase) && r.Stamp == stamp);
		if (num >= 0)
		{
			return Recent[num].Ycd;
		}
		YcdFile ycdFile = AnimClipSwap.Load(File.ReadAllBytes(path));
		Recent.Insert(0, (path, stamp, ycdFile));
		if (Recent.Count > 2)
		{
			Recent.RemoveAt(Recent.Count - 1);
		}
		return ycdFile;
	}

	private static List<PedAnimProp> BuildProps(PedSkeleton sk, PedAnimClip anim, IReadOnlyList<PropFiles> props, List<string> notes)
	{
		List<PedAnimProp> list = new List<PedAnimProp>();
		foreach (PropFiles prop in props)
		{
			AnimProp p = prop.Prop;
			if (prop.Model == null)
			{
				notes.Add(p.Model + ": модель не досталась");
				continue;
			}
			try
			{
				PedBone pedBone = sk.Bones.FirstOrDefault((PedBone b) => b.Tag == p.Bone);
				if (pedBone == null)
				{
					notes.Add($"{p.Model}: в скелете нет кости с тегом {p.Bone}");
					continue;
				}
				DrawableBase drawableBase = LoadDrawable(prop.Model);
				float[] offset = p.Offset;
				float[] array = ((offset != null && offset.Length >= 6) ? offset : new float[6]);
				PedAnimProp pedAnimProp = new PedAnimProp
				{
					Name = p.Model,
					Drawable = drawableBase,
					Bone = pedBone.Index,
					Position = new Vector3(array[0], array[1], array[2]),
					Rotation = AttachRotation(array[3], array[4], array[5]),
					Anim = PropAnim(drawableBase, prop, anim, notes)
				};
				foreach (string txd in prop.Txds)
				{
					YtdFile ytdFile = new YtdFile();
					ytdFile.Load(File.ReadAllBytes(txd));
					pedAnimProp.Textures.AddRange(PedPreviewGlbWriter.TexturesOf(ytdFile));
				}
				list.Add(pedAnimProp);
			}
			catch (Exception ex)
			{
				notes.Add($"{p.Model}: {ex.GetType().Name}: {ex.Message}");
			}
		}
		return list;
	}

	private static DrawableBase LoadDrawable(string path)
	{
		byte[] data = File.ReadAllBytes(path);
		if (path.EndsWith(".yft", StringComparison.OrdinalIgnoreCase))
		{
			YftFile yftFile = new YftFile();
			yftFile.Load(data);
			return yftFile.Fragment?.Drawable ?? throw new InvalidDataException("В " + Path.GetFileName(path) + " нет модели");
		}
		YdrFile ydrFile = new YdrFile();
		ydrFile.Load(data);
		return ydrFile.Drawable ?? throw new InvalidDataException("В " + Path.GetFileName(path) + " нет модели");
	}

	private static PedAnimClip? PropAnim(DrawableBase d, PropFiles pf, PedAnimClip anim, List<string> notes)
	{
		AnimItem anim2 = pf.Prop.Anim;
		if (anim2 == null || pf.AnimYcd == null)
		{
			return null;
		}
		Bone[] array = d.Skeleton?.Bones?.Items;
		if (array == null || array.Length == 0)
		{
			notes.Add(pf.Prop.Model + ": клип " + anim2.Clip + " есть, а скелета у модели нет");
			return null;
		}
		ClipBase clipBase = AnimClipSwap.FindClip(LoadYcd(pf.AnimYcd), anim2.Clip)?.Clip;
		if (clipBase == null)
		{
			notes.Add($"{pf.Prop.Model}: в {anim2.File} нет клипа {anim2.Clip}");
			return null;
		}
		return PedIdleAnimExporter.SampleOn(array.Select((Bone b) => b.Tag).ToArray(), clipBase, anim2.Clip, anim.Times);
	}

	private static Quaternion AttachRotation(float x, float y, float z)
	{
		if (x == 0f && y == 0f && z == 0f)
		{
			return Quaternion.Identity;
		}
		Quaternion a = Quaternion.RotationAxis(Vector3.UnitX, x * ((float)Math.PI / 180f));
		Quaternion b = Quaternion.RotationAxis(Vector3.UnitY, y * ((float)Math.PI / 180f));
		return PedIdleAnimExporter.Mul(Quaternion.RotationAxis(Vector3.UnitZ, z * ((float)Math.PI / 180f)), PedIdleAnimExporter.Mul(a, b));
	}
}
