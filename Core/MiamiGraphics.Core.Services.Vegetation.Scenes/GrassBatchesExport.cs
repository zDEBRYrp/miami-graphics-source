using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using CodeWalker.GameFiles;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Formats;

namespace MiamiGraphics.Core.Services.Vegetation.Scenes;

public static class GrassBatchesExport
{
	public const string FileName = "grass/batches.bin";

	public const float Margin = 20f;

	public static string? ModelOf(uint hash, VegetationInventory inventory)
	{
		VegBlade vegBlade = inventory.Blade(hash);
		if ((object)vegBlade != null)
		{
			return vegBlade.Model.ToLowerInvariant();
		}
		foreach (FlowerKindInfo flowerKind in VegetationWorld.FlowerKinds)
		{
			if (flowerKind.Hash == hash)
			{
				return flowerKind.Model;
			}
		}
		foreach (string smallGrassModel in VegetationWorld.SmallGrassModels)
		{
			if (VegetationColour.Joaat(smallGrassModel) == hash)
			{
				return smallGrassModel;
			}
		}
		foreach (string nonPlantBatchModel in VegetationWorld.NonPlantBatchModels)
		{
			if (VegetationColour.Joaat(nonPlantBatchModel) == hash)
			{
				return nonPlantBatchModel;
			}
		}
		string text = JenkIndex.TryGetString(hash);
		if (!string.IsNullOrEmpty(text))
		{
			return text.ToLowerInvariant();
		}
		return null;
	}

	private static float DistToBox(Vector3 min, Vector3 max, Vector3 c)
	{
		float num = Math.Max(0f, Math.Max(min.X - c.X, c.X - max.X));
		float num2 = Math.Max(0f, Math.Max(min.Y - c.Y, c.Y - max.Y));
		return MathF.Sqrt(num * num + num2 * num2);
	}

	public static bool Touches(VegLocation loc, Vector3 min, Vector3 max)
	{
		return DistToBox(min, max, loc.CentreV) <= loc.Radius + 20f;
	}

	public static GrassCollection Collect(VegLocation loc, IEnumerable<(string Name, byte[] Rsc7, string? District)> maps, VegetationInventory inventory, CancellationToken ct = default(CancellationToken))
	{
		GrassCollection grassCollection = new GrassCollection();
		foreach (var (text, rsc, district) in maps.OrderBy(((string Name, byte[] Rsc7, string District) m) => m.Name, StringComparer.Ordinal))
		{
			ct.ThrowIfCancellationRequested();
			GrassMap grassMap;
			try
			{
				grassMap = GrassMap.Open(rsc);
			}
			catch (Exception ex)
			{
				grassCollection.Missing.Add(text + ": " + ex.Message);
				continue;
			}
			foreach (GrassBatch batch in grassMap.Batches)
			{
				if (batch.Count <= 0 || !Touches(loc, batch.Min, batch.Max))
				{
					continue;
				}
				string text2 = ModelOf(batch.Archetype, inventory);
				if (text2 == null)
				{
					grassCollection.Missing.Add($"{text}#{batch.Index}: модель 0x{batch.Archetype:X8}");
					continue;
				}
				long count = grassCollection.Count;
				for (int num = 0; num < batch.Count; num++)
				{
					grassCollection.Instances.Write(grassMap.InstanceBytesOf(batch.Index, num));
				}
				grassCollection.Models[text2] = batch.Archetype;
				grassCollection.Batches.Add(new VegGrassBatchJson
				{
					Ymap = Path.GetFileNameWithoutExtension(text),
					District = district,
					Archetype = ((VegetationColour.Joaat(text2) == batch.Archetype) ? text2 : ((object)batch.Archetype)),
					Model = text2,
					Min = V(batch.Min),
					Max = V(batch.Max),
					ScaleRange = V(batch.ScaleRange),
					LodDist = batch.LodDist,
					FadeStart = batch.LodFadeStartDist,
					FadeRange = batch.LodInstFadeRange,
					Offset = count,
					Count = batch.Count,
					Orient = batch.OrientToTerrain
				});
			}
		}
		return grassCollection;
	}

	private static float[] V(Vector3 v)
	{
		return new float[3] { v.X, v.Y, v.Z };
	}

	private static uint Mix(uint a, uint b)
	{
		int num = ((int)a * -1640531535) ^ ((int)b * -2048144777);
		int num2 = (num ^ (num >>> 16)) * -2048144789;
		int num3 = (num2 ^ (num2 >>> 13)) * -1028477387;
		return (uint)(num3 ^ (num3 >>> 16));
	}

	private static float Unit(uint h)
	{
		return (float)(h >> 8) / 16777216f;
	}

	public static GrassCollection Synthetic(VegLocation loc, VegetationInventory inventory)
	{
		VegNursery vegNursery = loc.Nursery ?? throw new InvalidOperationException(loc.Id + ": не «Питомник».");
		GrassCollection res = new GrassCollection();
		Vector3 c = loc.CentreV;
		float val = Math.Max(20f, vegNursery.Size / 2f);
		uint seed = 20973u;
		float[] scale = VegetationWorld.PlainGrass.Scale.ToArray();
		int num = 0;
		float num2 = Math.Min(val, 60f);
		for (float num3 = 0f - num2 + 4f; num3 < -24f; num3 += 16f)
		{
			for (float num4 = 0f - num2 + 4f; num4 < num2 - 4f; num4 += 16f)
			{
				if (vegNursery.Grass.Count == 0)
				{
					break;
				}
				string text = vegNursery.Grass[num++ % vegNursery.Grass.Count];
				Patch(text, VegetationColour.Joaat(text), num4, num3, Math.Min(num4 + 16f, num2 - 4f), Math.Min(num3 + 16f, -24f), 2.2f, scale, TintOf(text), 70u, 35f);
			}
		}
		IReadOnlyList<FlowerKindInfo> flowerKinds = VegetationWorld.FlowerKinds;
		float num5 = Math.Min(2f * num2 - 12f, 108f);
		float num6 = num5 / (float)flowerKinds.Count;
		for (int i = 0; i < flowerKinds.Count; i++)
		{
			FlowerKindInfo flowerKindInfo = flowerKinds[i];
			float num7 = (0f - num5) / 2f + (float)i * num6;
			Patch(flowerKindInfo.Model, flowerKindInfo.Hash, num7 + 0.5f, -22f, num7 + num6 - 0.5f, -12f, 3f, flowerKindInfo.Scale.ToArray(), flowerKindInfo.Tint.ToArray(), 70u, 35f);
		}
		return res;
		void Patch(string model, uint hash, float x0, float y0, float x1, float y1, float perM2, float[] scaleRange, byte[] tint, uint lod, float fade)
		{
			Vector3 v = new Vector3(c.X + x0, c.Y + y0, c.Z - 0.25f);
			Vector3 v2 = new Vector3(c.X + x1, c.Y + y1, c.Z + 0.25f);
			int num8 = Math.Clamp((int)((x1 - x0) * (y1 - y0) * perM2), 1, 65000);
			long count = res.Count;
			Span<byte> span = stackalloc byte[16];
			for (int j = 0; j < num8; j++)
			{
				uint num9 = Mix(seed, (uint)j);
				span.Clear();
				BinaryPrimitives.WriteUInt16LittleEndian(span, (ushort)(Unit(num9) * 65535f));
				ref Span<byte> reference = ref span;
				BinaryPrimitives.WriteUInt16LittleEndian(reference.Slice(2, reference.Length - 2), (ushort)(Unit(Mix(num9, 1u)) * 65535f));
				reference = ref span;
				BinaryPrimitives.WriteUInt16LittleEndian(reference.Slice(4, reference.Length - 4), 32767);
				span[6] = 128;
				span[7] = 128;
				int num10 = (int)(Unit(Mix(num9, 2u)) * 17f) - 8;
				span[8] = (byte)Math.Clamp(tint[0] + num10, 0, 255);
				span[9] = (byte)Math.Clamp(tint[1] + num10, 0, 255);
				span[10] = (byte)Math.Clamp(tint[2] + num10, 0, 255);
				span[11] = (byte)(150f + Unit(Mix(num9, 3u)) * 105f);
				span[12] = byte.MaxValue;
				res.Instances.Write(span);
			}
			seed = Mix(seed, (uint)num8);
			res.Models[model] = hash;
			res.Batches.Add(new VegGrassBatchJson
			{
				Ymap = "nursery_grass",
				District = loc.District,
				Archetype = model,
				Model = model,
				Min = V(v),
				Max = V(v2),
				ScaleRange = scaleRange,
				LodDist = lod,
				FadeStart = fade,
				FadeRange = 0.5f,
				Offset = count,
				Count = num8,
				Orient = 1f
			});
		}
		byte[] TintOf(string model)
		{
			return (from v in (inventory.Blade(VegetationColour.Joaat(model))?.Mean ?? GrassColour.DefaultBladeMean.Select((double v) => (float)v).ToArray()).Take(3)
				select (byte)Math.Clamp(Math.Round(v * 255f), 0.0, 255.0)).ToArray();
		}
	}

	public static void WriteBin(GrassCollection grass, string sceneDir)
	{
		string path = Path.Combine(sceneDir, "grass/batches.bin".Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		using FileStream destination = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
		grass.Instances.Position = 0L;
		grass.Instances.CopyTo(destination);
	}
}
