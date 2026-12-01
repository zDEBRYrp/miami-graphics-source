using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using CodeWalker.GameFiles;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public static class PedIdleAnimExporter
{
	private sealed class Manifest
	{
		public int Version { get; set; }

		public string Gender { get; set; } = "";

		public string Game { get; set; } = "";

		public string File { get; set; } = "";

		public string Dict { get; set; } = "";

		public string Clip { get; set; } = "";

		public string Source { get; set; } = "";

		public float Duration { get; set; }

		public int Keys { get; set; }

		public int RotationChannels { get; set; }

		public int TranslationChannels { get; set; }

		public int MissingBones { get; set; }
	}

	private readonly record struct Layer(Animation Anim, float Start, float End, float Rate);

	public const int Version = 1;

	public const string ClipFolder = "clip_move_.rpf";

	public const string FileName = "idle.glb";

	public const int KeysPerSecond = 30;

	private const string AnimArchive = "x64c.rpf";

	private const string SkeletonArchive = "x64v.rpf";

	private static readonly object[] Locks = new object[2]
	{
		new object(),
		new object()
	};

	private static readonly JsonSerializerOptions Json = new JsonSerializerOptions
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		WriteIndented = true
	};

	private static readonly ConcurrentDictionary<(char, string), PedAnimClip> Stances = new ConcurrentDictionary<(char, string), PedAnimClip>();

	public static IReadOnlyList<(string Dict, string Clip)> Candidates(char gender)
	{
		if (ArmorWorksPaths.CheckGender(gender) == 'm')
		{
			return new (string, string)[2]
			{
				("move_m@multiplayer", "idle"),
				("move_m@generic", "idle")
			};
		}
		return new (string, string)[2]
		{
			("move_f@multiplayer", "idle"),
			("move_f@generic", "idle")
		};
	}

	public static PedIdleAnimResult Export(string gtaRoot, char gender, string? worksRoot = null, IProgress<ArmorPreviewProgress>? progress = null, CancellationToken ct = default(CancellationToken), bool force = false)
	{
		gender = ArmorWorksPaths.CheckGender(gender);
		string root = worksRoot ?? ArmorWorksPaths.DefaultRoot;
		string text = ArmorWorksPaths.AnimDir(root, gender);
		string text2 = Path.Combine(text, "manifest.json");
		lock (Locks[(gender != 'm') ? 1u : 0u])
		{
			string game = PedGameFiles.Fingerprint(gtaRoot, new string[2] { "x64c.rpf", "x64v.rpf" });
			if (!force)
			{
				PedIdleAnimResult pedIdleAnimResult = TryCached(root, text, text2, gender, game);
				if (pedIdleAnimResult != null)
				{
					return pedIdleAnimResult;
				}
			}
			progress?.Report(new ArmorPreviewProgress("anim", 5, "Читаю анимацию из игры"));
			var (clip, text3, text4, source) = FindIdleClip(gtaRoot, gender, ct);
			progress?.Report(new ArmorPreviewProgress("anim", 40, "Пересчитываю " + text3 + "/" + text4));
			PedSkeleton sk = PedSkeleton.Cached(gtaRoot, gender);
			PedAnimClip pedAnimClip = Sample(sk, clip, text4, out var missing);
			byte[] data = PedPreviewGlbWriter.WriteAnimation(sk, pedAnimClip);
			Directory.CreateDirectory(text);
			if (File.Exists(text2))
			{
				File.Delete(text2);
			}
			PedBodyExporter.WriteAtomic(Path.Combine(text, "idle.glb"), data);
			Manifest manifest = new Manifest
			{
				Version = 1,
				Gender = gender.ToString(),
				Game = game,
				File = "idle.glb",
				Dict = text3,
				Clip = text4,
				Source = source,
				Duration = pedAnimClip.Duration,
				Keys = pedAnimClip.Times.Length,
				RotationChannels = pedAnimClip.Rotations.Count,
				TranslationChannels = pedAnimClip.Translations.Count,
				MissingBones = missing
			};
			PedBodyExporter.WriteAtomic(text2, JsonSerializer.SerializeToUtf8Bytes(manifest, Json));
			progress?.Report(new ArmorPreviewProgress("anim", 100, "Анимация готова"));
			return Result(root, text, gender, manifest, cacheHit: false);
		}
	}

	private static (ClipBase Clip, string Dict, string Name, string Source) FindIdleClip(string gtaRoot, char gender, CancellationToken ct)
	{
		PedGameFiles pedGameFiles = PedGameFiles.Open(gtaRoot, new string[1] { "clip_move_.rpf" }, new string[1] { "x64c.rpf" }, ct);
		ct.ThrowIfCancellationRequested();
		foreach (var item2 in Candidates(gender))
		{
			string item = item2.Dict;
			string c = item2.Clip;
			PedGameFiles.Hit hit = pedGameFiles.Find("clip_move_.rpf", item + ".ycd");
			if (hit != null)
			{
				YcdFile ycdFile = RpfFile.GetFile<YcdFile>(hit.Entry) ?? throw new IOException("Не удалось прочитать " + hit.Source);
				ycdFile.InitDictionaries();
				ClipBase clipBase = ycdFile.ClipMapEntries?.Select((ClipMapEntry e) => e?.Clip).FirstOrDefault((ClipBase x) => string.Equals(x?.ShortName, c, StringComparison.OrdinalIgnoreCase));
				if (clipBase != null)
				{
					return (Clip: clipBase, Dict: item, Name: c, Source: hit.Source);
				}
			}
		}
		throw new FileNotFoundException("В игре нет клипа покоя: " + string.Join(", ", from x in Candidates(gender)
			select x.Dict + "/" + x.Clip));
	}

	public static PedAnimClip Stance(string gtaRoot, char gender)
	{
		gender = ArmorWorksPaths.CheckGender(gender);
		string item = PedGameFiles.Fingerprint(gtaRoot, new string[2] { "x64c.rpf", "x64v.rpf" });
		return Stances.GetOrAdd((gender, item), ((char, string) key) =>
		{
			var (clip, _, name, _) = FindIdleClip(gtaRoot, key.Item1, default);
			int missing;
			return Sample(PedSkeleton.Cached(gtaRoot, key.Item1), clip, name, out missing);
		});
	}

	public static void FillFrom(PedAnimClip clip, PedAnimClip stance)
	{
		int keys = clip.Times.Length;
		int key;
		float[] value;
		foreach (KeyValuePair<int, float[]> rotation in stance.Rotations)
		{
			rotation.Deconstruct(out key, out value);
			int key2 = key;
			float[] src = value;
			if (!clip.Rotations.ContainsKey(key2))
			{
				clip.Rotations[key2] = Repeat(src, 4, keys);
			}
		}
		foreach (KeyValuePair<int, float[]> translation in stance.Translations)
		{
			translation.Deconstruct(out key, out value);
			int key3 = key;
			float[] src2 = value;
			if (!clip.Translations.ContainsKey(key3))
			{
				clip.Translations[key3] = Repeat(src2, 3, keys);
			}
		}
	}

	private static float[] Repeat(float[] src, int width, int keys)
	{
		float[] array = new float[keys * width];
		for (int i = 0; i < keys; i++)
		{
			Array.Copy(src, 0, array, i * width, width);
		}
		return array;
	}

	private static PedIdleAnimResult? TryCached(string root, string dir, string manifestPath, char gender, string game)
	{
		if (!File.Exists(manifestPath))
		{
			return null;
		}
		try
		{
			Manifest manifest = JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(manifestPath), Json);
			if (manifest == null || manifest.Version != 1 || manifest.Game != game || manifest.Gender != gender.ToString() || string.IsNullOrEmpty(manifest.File))
			{
				return null;
			}
			if (!File.Exists(Path.Combine(dir, manifest.File)))
			{
				return null;
			}
			return Result(root, dir, gender, manifest, cacheHit: true);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	private static PedIdleAnimResult Result(string root, string dir, char gender, Manifest m, bool cacheHit)
	{
		return new PedIdleAnimResult
		{
			Gender = gender,
			Dir = dir,
			CacheHit = cacheHit,
			RelPath = ArmorWorksPaths.Rel(root, Path.Combine(dir, m.File)),
			Dict = m.Dict,
			Clip = m.Clip,
			Source = m.Source,
			Duration = m.Duration,
			Keys = m.Keys,
			RotationChannels = m.RotationChannels,
			TranslationChannels = m.TranslationChannels
		};
	}

	private static (List<Layer> Layers, float Duration) LayersOf(ClipBase clip)
	{
		List<Layer> list = new List<Layer>();
		float num;
		if (!(clip is ClipAnimation clipAnimation))
		{
			if (!(clip is ClipAnimationList { Animations: var animations } clipAnimationList))
			{
				goto IL_012f;
			}
			foreach (ClipAnimationsEntry item in animations?.Data ?? new List<ClipAnimationsEntry>())
			{
				if (item?.Animation != null)
				{
					list.Add(new Layer(item.Animation, item.StartTime, item.EndTime, (item.Rate > 0f) ? item.Rate : 1f));
				}
			}
			num = clipAnimationList.Duration;
		}
		else
		{
			if (clipAnimation.Animation == null)
			{
				goto IL_012f;
			}
			list.Add(new Layer(clipAnimation.Animation, clipAnimation.StartTime, clipAnimation.EndTime, (clipAnimation.Rate > 0f) ? clipAnimation.Rate : 1f));
			num = (clipAnimation.EndTime - clipAnimation.StartTime) / ((clipAnimation.Rate > 0f) ? clipAnimation.Rate : 1f);
		}
		if (list.Count == 0 || !(num > 0f))
		{
			throw new InvalidDataException("Клип " + clip.ShortName + ": нет анимации или нулевая длительность");
		}
		return (Layers: list, Duration: num);
		IL_012f:
		throw new InvalidDataException($"Клип {clip.ShortName}: тип {clip.GetType().Name} без анимации");
	}

	public static PedAnimClip Sample(PedSkeleton sk, ClipBase clip, string name, out int missing, bool rootTranslation = true)
	{
		(List<Layer> Layers, float Duration) tuple = LayersOf(clip);
		List<Layer> item = tuple.Layers;
		float item2 = tuple.Duration;
		int num = Math.Max(2, (int)Math.Round(item2 * 30f));
		float[] array = new float[num + 1];
		for (int i = 0; i <= num; i++)
		{
			array[i] = item2 * (float)i / (float)num;
		}
		array[num] = item2;
		Dictionary<ushort, int> dictionary = new Dictionary<ushort, int>();
		foreach (PedBone bone in sk.Bones)
		{
			dictionary.TryAdd(bone.Tag, bone.Index);
		}
		missing = 0;
		HashSet<(int, byte)> hashSet = new HashSet<(int, byte)>();
		foreach (Layer item3 in item)
		{
			AnimationBoneId[] array2 = item3.Anim.BoneIds?.data_items ?? Array.Empty<AnimationBoneId>();
			for (int j = 0; j < array2.Length; j++)
			{
				AnimationBoneId animationBoneId = array2[j];
				if (animationBoneId.Track <= 1 && !dictionary.ContainsKey(animationBoneId.BoneId) && hashSet.Add((animationBoneId.BoneId, animationBoneId.Track)))
				{
					missing++;
				}
			}
		}
		Quaternion localRotation = sk.Bones[0].LocalRotation;
		localRotation.Normalize();
		PedAnimClip pedAnimClip = new PedAnimClip
		{
			Name = name,
			Times = array
		};
		foreach (PedBone bone2 in sk.Bones)
		{
			(Layer, int)? tuple2 = Find(item, bone2.Tag, 1);
			if (tuple2.HasValue)
			{
				(Layer, int) valueOrDefault = tuple2.GetValueOrDefault();
				float[] array3 = new float[(num + 1) * 4];
				Quaternion right = default;
				for (int k = 0; k <= num; k++)
				{
					Quaternion quaternion = ((k < num) ? EvalRotation(valueOrDefault.Item1, valueOrDefault.Item2, array[k]) : new Quaternion(array3[0], array3[1], array3[2], array3[3]));
					if (k < num && bone2.Index == 0)
					{
						quaternion = Mul(localRotation, quaternion);
					}
					quaternion.Normalize();
					if (k > 0 && Quaternion.Dot(quaternion, right) < 0f)
					{
						quaternion = -quaternion;
					}
					array3[k * 4] = quaternion.X;
					array3[k * 4 + 1] = quaternion.Y;
					array3[k * 4 + 2] = quaternion.Z;
					array3[k * 4 + 3] = quaternion.W;
					right = quaternion;
				}
				pedAnimClip.Rotations[bone2.Index] = array3;
			}
			(Layer, int)? tuple3 = (((bone2.Index != 0) | rootTranslation) ? Find(item, bone2.Tag, 0) : (((Layer, int)?)null));
			if (!tuple3.HasValue)
			{
				continue;
			}
			(Layer, int) valueOrDefault2 = tuple3.GetValueOrDefault();
			float[] array4 = new float[(num + 1) * 3];
			for (int l = 0; l <= num; l++)
			{
				Vector3 vector;
				if (l < num)
				{
					vector = EvalTranslation(valueOrDefault2.Item1, valueOrDefault2.Item2, array[l]);
					if (bone2.Index == 0)
					{
						vector = Vector3.Transform(vector, localRotation);
					}
				}
				else
				{
					vector = new Vector3(array4[0], array4[1], array4[2]);
				}
				array4[l * 3] = vector.X;
				array4[l * 3 + 1] = vector.Y;
				array4[l * 3 + 2] = vector.Z;
			}
			pedAnimClip.Translations[bone2.Index] = array4;
		}
		if (pedAnimClip.Rotations.Count == 0)
		{
			throw new InvalidDataException("Клип " + clip.ShortName + ": ни одного трека поворота на кости freemode");
		}
		return pedAnimClip;
	}

	public static PedAnimClip SampleOn(IReadOnlyList<ushort> tags, ClipBase clip, string name, float[] times)
	{
		List<Layer> item = LayersOf(clip).Layers;
		PedAnimClip pedAnimClip = new PedAnimClip
		{
			Name = name,
			Times = times
		};
		int num = times.Length;
		for (int i = 0; i < tags.Count; i++)
		{
			(Layer, int)? tuple = Find(item, tags[i], 1);
			if (tuple.HasValue)
			{
				(Layer, int) valueOrDefault = tuple.GetValueOrDefault();
				float[] array = new float[num * 4];
				Quaternion right = default;
				for (int j = 0; j < num; j++)
				{
					Quaternion quaternion = EvalRotation(valueOrDefault.Item1, valueOrDefault.Item2, times[j]);
					if (j > 0 && Quaternion.Dot(quaternion, right) < 0f)
					{
						quaternion = -quaternion;
					}
					array[j * 4] = quaternion.X;
					array[j * 4 + 1] = quaternion.Y;
					array[j * 4 + 2] = quaternion.Z;
					array[j * 4 + 3] = quaternion.W;
					right = quaternion;
				}
				pedAnimClip.Rotations[i] = array;
			}
			tuple = Find(item, tags[i], 0);
			if (tuple.HasValue)
			{
				(Layer, int) valueOrDefault2 = tuple.GetValueOrDefault();
				float[] array2 = new float[num * 3];
				for (int k = 0; k < num; k++)
				{
					Vector3 vector = EvalTranslation(valueOrDefault2.Item1, valueOrDefault2.Item2, times[k]);
					array2[k * 3] = vector.X;
					array2[k * 3 + 1] = vector.Y;
					array2[k * 3 + 2] = vector.Z;
				}
				pedAnimClip.Translations[i] = array2;
			}
		}
		return pedAnimClip;
	}

	private static (Layer L, int Track)? Find(List<Layer> layers, ushort tag, byte track)
	{
		foreach (Layer layer in layers)
		{
			int num = layer.Anim.FindBoneIndex(tag, track);
			if (num >= 0)
			{
				return (layer, num);
			}
		}
		return null;
	}

	private static (int F0, int F1, float Alpha) Frame(Layer l, float t)
	{
		float num = l.End - l.Start;
		double num2 = ((num > 0f) ? (l.Start + t * l.Rate % num) : l.Start);
		Animation anim = l.Anim;
		int num3 = Math.Max(0, anim.Frames - 1);
		double value = ((anim.Duration > 0f) ? (num2 / (double)anim.Duration * (double)num3) : 0.0);
		value = Math.Clamp(value, 0.0, num3);
		int num4 = (int)Math.Floor(value);
		int item = Math.Min(num4 + 1, num3);
		return (F0: num4, F1: item, Alpha: (float)(value - (double)num4));
	}

	private static Animation.FramePosition At(int f)
	{
		return new Animation.FramePosition
		{
			Frame0 = f,
			Frame1 = f + 1,
			Alpha0 = 1f,
			Alpha1 = 0f
		};
	}

	private static Quaternion EvalRotation(Layer l, int track, float t)
	{
		(int F0, int F1, float Alpha) tuple = Frame(l, t);
		int item = tuple.F0;
		int item2 = tuple.F1;
		float item3 = tuple.Alpha;
		Quaternion left = l.Anim.EvaluateQuaternion(At(item), track, interpolate: false);
		Quaternion quaternion = l.Anim.EvaluateQuaternion(At(item2), track, interpolate: false);
		left.Normalize();
		quaternion.Normalize();
		if (Quaternion.Dot(left, quaternion) < 0f)
		{
			quaternion = -quaternion;
		}
		Quaternion result = new Quaternion(left.X + (quaternion.X - left.X) * item3, left.Y + (quaternion.Y - left.Y) * item3, left.Z + (quaternion.Z - left.Z) * item3, left.W + (quaternion.W - left.W) * item3);
		result.Normalize();
		return result;
	}

	private static Vector3 EvalTranslation(Layer l, int track, float t)
	{
		(int F0, int F1, float Alpha) tuple = Frame(l, t);
		int item = tuple.F0;
		int item2 = tuple.F1;
		float item3 = tuple.Alpha;
		Vector4 vector = l.Anim.EvaluateVector4(At(item), track, interpolate: false);
		Vector4 vector2 = l.Anim.EvaluateVector4(At(item2), track, interpolate: false);
		return new Vector3(vector.X + (vector2.X - vector.X) * item3, vector.Y + (vector2.Y - vector.Y) * item3, vector.Z + (vector2.Z - vector.Z) * item3);
	}

	internal static Quaternion Mul(Quaternion a, Quaternion b)
	{
		return new Quaternion(a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y, a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X, a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W, a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);
	}
}
