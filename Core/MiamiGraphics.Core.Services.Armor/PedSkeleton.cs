using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Mapping;
using SharpDX;

namespace MiamiGraphics.Core.Services.Armor;

public sealed class PedSkeleton
{
	public const int BoneCount = 128;

	public const int SharedBodyBones = 103;

	public const int Root = 0;

	public const int Pelvis = 1;

	public const int Spine0 = 35;

	public const int Spine1 = 36;

	public const int Spine2 = 37;

	public const int Spine3 = 38;

	public const int LeftClavicle = 39;

	public const int RightClavicle = 68;

	public const int Neck1 = 97;

	public const int Head = 98;

	public static readonly IReadOnlyDictionary<int, string> NamedBones = new Dictionary<int, string>
	{
		[0] = "SKEL_ROOT",
		[1] = "SKEL_Pelvis",
		[35] = "SKEL_Spine0",
		[36] = "SKEL_Spine1",
		[37] = "SKEL_Spine2",
		[38] = "SKEL_Spine3",
		[39] = "SKEL_L_Clavicle",
		[68] = "SKEL_R_Clavicle",
		[97] = "SKEL_Neck_1",
		[98] = "SKEL_Head"
	};

	public const string YftArchive = "x64v.rpf";

	private readonly Dictionary<string, int> _byName;

	private static readonly Dictionary<string, PedSkeleton> Memo = new Dictionary<string, PedSkeleton>(StringComparer.OrdinalIgnoreCase);

	public char Gender { get; }

	public IReadOnlyList<PedBone> Bones { get; }

	public static string YftInnerPath(char gender)
	{
		return "models/cdimages/streamedpeds_mp.rpf/" + PedName(gender) + ".yft";
	}

	public static string PedName(char gender)
	{
		return gender switch
		{
			'm' => "mp_m_freemode_01", 
			'f' => "mp_f_freemode_01", 
			_ => throw new ArgumentOutOfRangeException("gender", gender, "пол персонажа: 'm' или 'f'"), 
		};
	}

	private PedSkeleton(char gender, IReadOnlyList<PedBone> bones)
	{
		Gender = gender;
		Bones = bones;
		_byName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		foreach (PedBone bone in bones)
		{
			_byName.TryAdd(bone.Name, bone.Index);
		}
	}

	public int Index(string name)
	{
		if (!_byName.TryGetValue(name, out var value))
		{
			return -1;
		}
		return value;
	}

	public int Require(string name)
	{
		int num = Index(name);
		if (num < 0)
		{
			throw new KeyNotFoundException($"В скелете {PedName(Gender)} нет кости {name}.");
		}
		return num;
	}

	public static PedSkeleton FromYft(byte[] yftResource, char gender)
	{
		PedName(gender);
		YftFile yftFile = new YftFile();
		yftFile.Load(yftResource);
		Bone[] array = (yftFile.Fragment?.Drawable?.Skeleton ?? throw new InvalidDataException("В " + PedName(gender) + ".yft нет скелета.")).Bones?.Items ?? throw new InvalidDataException("В " + PedName(gender) + ".yft пустой список костей.");
		List<PedBone> list = new List<PedBone>(array.Length);
		for (int i = 0; i < array.Length; i++)
		{
			Bone bone = array[i];
			if (bone.Index != i)
			{
				throw new InvalidDataException($"{PedName(gender)}.yft: кость #{i} ({bone.Name}) записана с номером {bone.Index}.");
			}
			list.Add(new PedBone(i, bone.Name ?? "", bone.Tag, bone.ParentIndex, bone.AbsTransform.TranslationVector)
			{
				LocalTranslation = bone.Translation,
				LocalRotation = bone.Rotation,
				LocalScale = bone.Scale
			});
		}
		return new PedSkeleton(gender, list);
	}

	public Matrix BindLocal(int i)
	{
		PedBone pedBone = Bones[i];
		return Matrix.Scaling(pedBone.LocalScale) * Matrix.RotationQuaternion(pedBone.LocalRotation) * Matrix.Translation(pedBone.LocalTranslation);
	}

	public Matrix[] BindWorld()
	{
		Matrix[] array = new Matrix[Bones.Count];
		for (int i = 0; i < array.Length; i++)
		{
			int parent = Bones[i].Parent;
			if (parent >= i)
			{
				throw new InvalidDataException($"{PedName(Gender)}: родитель кости #{i} ({Bones[i].Name}) идёт после неё (#{parent}).");
			}
			array[i] = ((parent >= 0) ? (BindLocal(i) * array[parent]) : BindLocal(i));
		}
		return array;
	}

	public static PedSkeleton Cached(string gtaRoot, char gender)
	{
		PedName(gender);
		FileInfo fileInfo = new FileInfo(Path.Combine(gtaRoot, "x64v.rpf"));
		string key = $"{fileInfo.FullName}|{(fileInfo.Exists ? fileInfo.Length : (-1))}|{(fileInfo.Exists ? fileInfo.LastWriteTimeUtc.Ticks : 0)}|{gender}";
		lock (Memo)
		{
			if (Memo.TryGetValue(key, out PedSkeleton value))
			{
				return value;
			}
		}
		PedSkeleton pedSkeleton = Load(gtaRoot, gender);
		lock (Memo)
		{
			Memo[key] = pedSkeleton;
			return pedSkeleton;
		}
	}

	public static PedSkeleton Load(string gtaRoot, char gender)
	{
		string text = Path.Combine(gtaRoot, "x64v.rpf");
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("Не найден x64v.rpf в папке игры.", text);
		}
		return FromYft(ReadResource(text, "x64v.rpf", YftInnerPath(gender)), gender);
	}

	public IReadOnlyList<string> Verify()
	{
		List<string> list = new List<string>();
		if (Bones.Count != 128)
		{
			list.Add($"костей {Bones.Count}, ожидалось {128}");
		}
		foreach (var (num2, text2) in NamedBones)
		{
			if (num2 >= Bones.Count)
			{
				list.Add($"нет кости #{num2} ({text2})");
			}
			else if (!string.Equals(Bones[num2].Name, text2, StringComparison.OrdinalIgnoreCase))
			{
				list.Add($"#{num2}: в yft {Bones[num2].Name}, в коде {text2}");
			}
		}
		return list;
	}

	public string Dump()
	{
		StringBuilder stringBuilder = new StringBuilder();
		StringBuilder stringBuilder2 = stringBuilder;
		StringBuilder.AppendInterpolatedStringHandler handler = new StringBuilder.AppendInterpolatedStringHandler(11, 2, stringBuilder2);
		handler.AppendLiteral("# ");
		handler.AppendFormatted(PedName(Gender));
		handler.AppendLiteral(": ");
		handler.AppendFormatted(Bones.Count);
		handler.AppendLiteral(" костей");
		stringBuilder2.AppendLine(ref handler);
		foreach (PedBone bone in Bones)
		{
			Vector3 bindPosition = bone.BindPosition;
			stringBuilder.Append(bone.Index).Append('\t').Append(bone.Name)
				.Append('\t')
				.Append(bone.Tag)
				.Append('\t')
				.Append(bone.Parent)
				.Append('\t')
				.Append(FormattableString.Invariant($"{bindPosition.X:0.####} {bindPosition.Y:0.####} {bindPosition.Z:0.####}"))
				.AppendLine();
		}
		return stringBuilder.ToString();
	}

	internal static byte[] ReadResource(string archivePath, string archiveRel, string inner)
	{
		VanillaGameIndex.EnsureKeys();
		archiveRel = archiveRel.Replace('/', '\\');
		RpfFile rpfFile = new RpfFile(archivePath, archiveRel);
		List<string> errors = new List<string>();
		rpfFile.ScanStructure((string _) =>
		{
		}, (string e) =>
		{
			errors.Add(e);
		});
		string b = (archiveRel + "\\" + inner.Replace('/', '\\')).ToLowerInvariant();
		foreach (RpfFile item in AllArchives(rpfFile))
		{
			foreach (RpfFileEntry item2 in (item.AllEntries ?? new List<RpfEntry>()).OfType<RpfFileEntry>())
			{
				if (item2.File == item && string.Equals(item2.Path, b, StringComparison.OrdinalIgnoreCase))
				{
					byte[] array = item.ExtractFile(item2) ?? throw new InvalidDataException(archiveRel + ": не удалось распаковать " + inner + ".");
					return (item2 is RpfResourceFileEntry entry) ? ResourceBuilder.AddResourceHeader(entry, ResourceBuilder.Compress(array)) : array;
				}
			}
		}
		string value = ((errors.Count > 0) ? (" Ошибки чтения архива: " + string.Join("; ", errors.Take(3))) : "");
		throw new FileNotFoundException($"В {archiveRel} нет {inner}.{value}");
	}

	private static IEnumerable<RpfFile> AllArchives(RpfFile f)
	{
		return new RpfFile[1] { f }.Concat((f.Children ?? new List<RpfFile>()).SelectMany(AllArchives));
	}
}
