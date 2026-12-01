using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Threading;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Formats;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public static class GrassJobRunner
{
	public static VegJobOutcome Run(VegJob job, byte[] bytes, VegBuildContext ctx, CancellationToken ct = default(CancellationToken))
	{
		Dictionary<int, VegGrassTarget> targets;
		Dictionary<uint, (IReadOnlyList<double> Sheet, VegGrassRef Ref)> blades;
		if (job.Kind == VegJobKind.Grass)
		{
			VegGrassEdit grass = job.Grass;
			if ((object)grass != null)
			{
				VegJobOutcome vegJobOutcome = new VegJobOutcome();
				VegLooks looks = ctx.Looks;
				GrassMap grassMap = GrassMap.Open(bytes);
				Func<uint, double, double, FlowerChoice> func = (grass.Flowers ? VegetationWorld.FlowerBatchChooser(looks.Project.Flowers, job.District) : null);
				Func<double, double, byte[]> func2 = (grass.Colour ? looks.FieldOf(job.GrassArea ?? "all") : null);
				targets = new Dictionary<int, VegGrassTarget>();
				blades = new Dictionary<uint, (IReadOnlyList<double>, VegGrassRef)>();
				double share = (double)grass.Density / 100.0;
				long num = 0L;
				long num2 = 0L;
				long num3 = 0L;
				long num4 = 0L;
				long num5 = 0L;
				long num6 = 0L;
				for (int i = 0; i < grassMap.Batches.Count; i++)
				{
					ct.ThrowIfCancellationRequested();
					GrassBatch grassBatch = grassMap.Batches[i];
					FlowerChoice flowerChoice = func?.Invoke(grassBatch.Archetype, grassBatch.Min.X, grassBatch.Min.Y);
					if (flowerChoice != null)
					{
						grassMap.SetArchetype(i, flowerChoice.Hash);
						grassMap.SetScaleRange(i, new Vector3(flowerChoice.Scale[0], flowerChoice.Scale[1], flowerChoice.Scale[2]));
						int count = grassBatch.Count;
						if (count > 0)
						{
							double[] array = new double[3];
							for (int j = 0; j < count; j++)
							{
								GrassInstance grassInstance = grassMap.Instance(i, j);
								array[0] += (int)grassInstance.R;
								array[1] += (int)grassInstance.G;
								array[2] += (int)grassInstance.B;
							}
							double[] array2 = GrassEdits.FlowerTintMultiplier(flowerChoice.Tint, array, count);
							for (int k = 0; k < count; k++)
							{
								GrassInstance grassInstance2 = grassMap.Instance(i, k);
								grassMap.SetColour(i, k, GrassEdits.ApplyTint(grassInstance2.R, array2[0]), GrassEdits.ApplyTint(grassInstance2.G, array2[1]), GrassEdits.ApplyTint(grassInstance2.B, array2[2]));
							}
						}
						num3++;
						if (flowerChoice.Kind != "grass")
						{
							num4++;
						}
					}
					uint archetype = grassBatch.Archetype;
					bool flag = VegetationWorld.IsNonPlantBatch(archetype);
					bool flag2 = flowerChoice != null && flowerChoice.Kind != "grass";
					if (func2 != null && !flag2 && !flag)
					{
						(IReadOnlyList<double> Sheet, VegGrassRef Ref) tuple = BladeOf(archetype);
						IReadOnlyList<double> item = tuple.Sheet;
						VegGrassRef item2 = tuple.Ref;
						byte[] array3 = new byte[3];
						for (int l = 0; l < grassBatch.Count; l++)
						{
							GrassInstance grassInstance3 = grassMap.Instance(i, l);
							double arg = (double)grassBatch.Min.X + (double)(int)grassInstance3.X / 65535.0 * (double)(grassBatch.Max.X - grassBatch.Min.X);
							double arg2 = (double)grassBatch.Min.Y + (double)(int)grassInstance3.Y / 65535.0 * (double)(grassBatch.Max.Y - grassBatch.Min.Y);
							VegGrassTarget target = TargetOf(func2(arg, arg2));
							array3[0] = grassInstance3.R;
							array3[1] = grassInstance3.G;
							array3[2] = grassInstance3.B;
							byte[] array4 = GrassColour.GrassInstanceColour(array3, target, item, item2);
							grassMap.SetColour(i, l, array4[0], array4[1], array4[2]);
							num++;
						}
					}
					if (grass.Density < 100 && !flag && grassBatch.Count > 0)
					{
						int count2 = grassBatch.Count;
						bool[] keep = new bool[count2];
						for (int m = 0; m < count2; m++)
						{
							GrassInstance grassInstance4 = grassMap.Instance(i, m);
							keep[m] = GrassEdits.KeepInstance(archetype, grassInstance4.X, grassInstance4.Y, grassInstance4.Z, share);
						}
						int num7 = grassMap.Compact(i, (int num8) => keep[num8]);
						num2 += count2 - num7;
					}
					if (grass.Height != 100 && !flag)
					{
						grassMap.SetScaleRange(i, GrassEdits.ScaleRangeFor(grassBatch.ScaleRange, grass.Height));
						num5++;
					}
					if (grass.Reach != 100)
					{
						var (lodDist, fadeStart, fadeRange) = GrassEdits.ReachFor(grassBatch.LodDist, grassBatch.LodFadeStartDist, grassBatch.LodInstFadeRange, grass.Reach);
						grassMap.SetLod(i, lodDist, fadeStart, fadeRange);
						num6++;
					}
				}
				if (num > 0)
				{
					vegJobOutcome.Kind("grass");
					vegJobOutcome.Add("instances", num);
				}
				if (num3 > 0)
				{
					vegJobOutcome.Kind("flowers");
					vegJobOutcome.Add("flowerBatches", num4);
					vegJobOutcome.Add("grassBatches", num3 - num4);
				}
				if (num2 > 0)
				{
					vegJobOutcome.Kind("density");
					vegJobOutcome.Add("removedInstances", num2);
				}
				if (num5 > 0)
				{
					vegJobOutcome.Kind("height");
					vegJobOutcome.Add("scaledBatches", num5);
				}
				if (num6 > 0)
				{
					vegJobOutcome.Kind("reach");
					vegJobOutcome.Add("reachBatches", num6);
				}
				vegJobOutcome.Add("batches", grassMap.Batches.Count);
				ct.ThrowIfCancellationRequested();
				vegJobOutcome.Bytes = (grassMap.Changed ? grassMap.Finish() : null);
				return vegJobOutcome;
			}
		}
		throw new ArgumentException("Не карта травы.", "job");
		(IReadOnlyList<double> Sheet, VegGrassRef Ref) BladeOf(uint num8)
		{
			if (blades.TryGetValue(num8, out (IReadOnlyList<double>, VegGrassRef) value))
			{
				return value;
			}
			VegBlade vegBlade = ctx.Inventory.Blade(num8);
			IReadOnlyList<double> readOnlyList;
			if (!(vegBlade != null))
			{
				readOnlyList = GrassColour.DefaultBladeSheet;
			}
			else
			{
				IReadOnlyList<double> readOnlyList2 = ((IEnumerable<float>)vegBlade.Sheet).Select((Func<float, double>)((float v) => v)).ToArray();
				readOnlyList = readOnlyList2;
			}
			IReadOnlyList<double> readOnlyList3 = readOnlyList;
			IReadOnlyList<double> readOnlyList4;
			if (!(vegBlade != null))
			{
				readOnlyList4 = GrassColour.DefaultBladeMean;
			}
			else
			{
				IReadOnlyList<double> readOnlyList2 = ((IEnumerable<float>)vegBlade.Mean).Select((Func<float, double>)((float v) => v)).ToArray();
				readOnlyList4 = readOnlyList2;
			}
			IReadOnlyList<double> mean = readOnlyList4;
			return blades[num8] = (readOnlyList3, GrassColour.BladeReference(readOnlyList3, mean));
		}
		VegGrassTarget TargetOf(byte[] colour)
		{
			int key = (colour[0] << 16) | (colour[1] << 8) | colour[2];
			if (!targets.TryGetValue(key, out var value))
			{
				value = (targets[key] = GrassColour.GrassTarget(colour));
			}
			return value;
		}
	}

	public static VegJobOutcome Stub(VegJob job, VegBuildContext ctx)
	{
		VegJobOutcome vegJobOutcome = new VegJobOutcome();
		byte[] array = ctx.Green?.Stub(job.Name);
		if (array == null || array.Length < 16)
		{
			return vegJobOutcome;
		}
		using MemoryStream memoryStream = new MemoryStream(array.Length / 2 + 64);
		memoryStream.Write(array, 0, 16);
		using (DeflateStream deflateStream = new DeflateStream(memoryStream, CompressionLevel.Optimal, leaveOpen: true))
		{
			deflateStream.Write(array, 16, array.Length - 16);
		}
		vegJobOutcome.Bytes = memoryStream.ToArray();
		vegJobOutcome.Kind("stub");
		vegJobOutcome.Add("stubs", 1L);
		return vegJobOutcome;
	}
}
