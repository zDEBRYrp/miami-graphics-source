using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using MiamiGraphics.Core.Services.Vegetation.Contract;
using MiamiGraphics.Core.Services.Vegetation.Data;
using MiamiGraphics.Core.Services.Vegetation.Formats;

namespace MiamiGraphics.Core.Services.Vegetation.Build;

public static class FileJobRunner
{
	private static readonly Regex DistantSkip = new Regex("(^(slod_prop_|slod\\d?_veg_|prop_|test_tree)|_pal$|_pal_|_lut$|mask|msk|_n$|_n_|_nm$|_nrm|normal|_s$|_spec|_h$|_height|_bump|emissive|window|night|roof|wall|build|_bld|door|fenc|fnc|rail|bridge|concrete|tarmac|asphalt|road|runway|parking|pavement|kerb|metal|wood|brick|tile|glass|sign|billb|water|river|sea_|_sea|seabed|_uw|pool|beach|prison|hangar|helipad|graffiti|decal)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex Atlas = new Regex("(slod|superlod|xref|_lod\\d*_s\\d+[a-z]?$)", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	private static readonly Regex BlockAtlas = new Regex("^(cs|ch|bh|dt|hw|id|kt|po|sc|sm|ss|sp|vb|ap)\\d+[a-z]?_(\\d+[a-z]?$|.*(ground|terrain|land|grnd))", RegexOptions.Compiled | RegexOptions.CultureInvariant);

	public static bool IsDistantAtlas(string name)
	{
		string input = name.ToLowerInvariant();
		if (Atlas.IsMatch(input) || BlockAtlas.IsMatch(input))
		{
			return !DistantSkip.IsMatch(input);
		}
		return false;
	}

	public static VegJobOutcome Run(VegJob job, byte[] bytes, VegBuildContext ctx, CancellationToken ct = default(CancellationToken))
	{
		if (job.Kind != VegJobKind.Game)
		{
			throw new ArgumentException("Не файл игры.", "job");
		}
		ct.ThrowIfCancellationRequested();
		VegJobOutcome vegJobOutcome = new VegJobOutcome
		{
			Cancel = ct
		};
		VegLooks looks = ctx.Looks;
		ResourceTextures resourceTextures = ResourceTextures.Open(Rsc7Resource.Open(bytes), job.Name);
		VegLeafEdit leaves = job.Leaves;
		if ((object)leaves != null && RecolourLeaves(resourceTextures, leaves.Textures, (string _) => looks.LeafStyleFor(leaves.Group, job.Name, leaves.Species), card: false, leafOnly: false, vegJobOutcome))
		{
			vegJobOutcome.Kind((leaves.Group == "bush") ? "bush" : "tree");
			vegJobOutcome.Add((leaves.Group == "bush") ? "bushes" : "trees", 1L);
		}
		if (job.Cards != null && RecolourLeaves(resourceTextures, job.Cards, looks.CardStyle, card: true, leafOnly: false, vegJobOutcome))
		{
			vegJobOutcome.Kind("lod");
			vegJobOutcome.Add("lods", 1L);
		}
		if (job.Hedges != null && RecolourLeaves(resourceTextures, job.Hedges, looks.HedgeStyle, card: false, leafOnly: true, vegJobOutcome))
		{
			vegJobOutcome.Kind("hedge");
			vegJobOutcome.Add("hedges", 1L);
		}
		if (job.HedgePalettes != null && looks.HedgeStyle(job.Name) != null)
		{
			int num = Recolour(resourceTextures, job.HedgePalettes, null, (int _, byte[] rgba, int _, int _) => VegetationPaint.NeutralisePalette(rgba, all: true), vegJobOutcome);
			if (num > 0)
			{
				vegJobOutcome.Kind("hedge");
				vegJobOutcome.Add("hedgePalettes", num);
			}
		}
		if (job.TreePalettes)
		{
			List<string> names = resourceTextures.Textures.Select((TexRef t) => t.Name).Where(VegetationPaint.IsTintPalette).Distinct(StringComparer.OrdinalIgnoreCase)
				.ToList();
			int num2 = Recolour(resourceTextures, names, null, (int _, byte[] rgba, int _, int _) => VegetationPaint.NeutralisePalette(rgba, all: true), vegJobOutcome);
			if (num2 > 0)
			{
				vegJobOutcome.Kind("treePalette");
				vegJobOutcome.Add("treePalettes", num2);
			}
		}
		if (job.Green != null || job.Distant != null || job.Lawns != null || job.Palettes != null || job.Plants != null)
		{
			string key = job.GrassArea ?? "all";
			string colour = looks.FileColour(key, job.Place);
			HashSet<string> done = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			HashSet<string> hashSet = new HashSet<string>((job.Green ?? Array.Empty<VegGreenTexture>()).Select((VegGreenTexture g) => g.Texture), StringComparer.OrdinalIgnoreCase);
			if (job.Green != null)
			{
				int num3 = GreenSheets(resourceTextures, job.Green, colour, ctx, done, vegJobOutcome);
				if (num3 > 0)
				{
					vegJobOutcome.Kind("sandy");
					vegJobOutcome.Add("sandy", 1L);
					vegJobOutcome.Add("textures", num3);
				}
			}
			if (job.Distant != null)
			{
				List<VegGreenTexture> list = ((job.District != "city") ? DistantModSheets(resourceTextures, ctx, hashSet) : new List<VegGreenTexture>());
				int num4 = ((list.Count > 0) ? GreenSheets(resourceTextures, list, colour, ctx, done, vegJobOutcome) : 0);
				HashSet<string> skip = new HashSet<string>(hashSet.Concat(list.Select((VegGreenTexture s) => s.Texture)), StringComparer.OrdinalIgnoreCase);
				int num5 = DistantAtlases(resourceTextures, job, ctx, skip, done, vegJobOutcome);
				if (num4 + num5 > 0)
				{
					vegJobOutcome.Kind("distant");
					vegJobOutcome.Add("distant", 1L);
					vegJobOutcome.Add("textures", num4);
					vegJobOutcome.Add("distantSheets", num4);
					vegJobOutcome.Add("atlases", num5);
				}
			}
			if (job.Lawns != null && colour != null)
			{
				HashSet<string> skip2 = new HashSet<string>(hashSet.Concat(done), StringComparer.OrdinalIgnoreCase);
				byte[] rgb = VegetationColour.HexBytes(colour);
				int num6 = Recolour(resourceTextures, job.Lawns.Where((string t) => !skip2.Contains(t)).ToList(), (TexRef t, byte[] level, int w, int h) => GrassColour.RecolourDistantBlocks(level, t.Format.ToString(), w, h, (int _, int _) => rgb, new DistantOptions
				{
					Greens = true,
					Sand = false
				}), (int _, byte[] rgba, int _, int _) => GrassColour.RecolourGrass(rgba, colour), vegJobOutcome, done);
				if (num6 > 0)
				{
					vegJobOutcome.Kind("lawn");
					vegJobOutcome.Add("lawns", 1L);
					vegJobOutcome.Add("lawnTextures", num6);
				}
				else
				{
					vegJobOutcome.NotGreen++;
				}
			}
			if (job.Palettes != null && colour != null)
			{
				int num7 = Recolour(resourceTextures, job.Palettes.Where((string t) => !done.Contains(t)).ToList(), null, (int _, byte[] rgba, int _, int _) => VegetationPaint.NeutralisePalette(rgba), vegJobOutcome, done);
				if (num7 > 0)
				{
					vegJobOutcome.Kind("palette");
					vegJobOutcome.Add("palettes", num7);
				}
			}
			string plantColour = ((job.Plants != null) ? looks.FileColour(job.PlantArea ?? "all", job.Place) : null);
			if (plantColour != null)
			{
				int num8 = 0;
				foreach (string item in job.Plants.Where((string t) => !done.Contains(t)).Distinct(StringComparer.OrdinalIgnoreCase))
				{
					bool flower = VegetationPaint.PlantSpriteIsFlower(item);
					num8 += Recolour(resourceTextures, new string[1] { item }, null, (int _, byte[] rgba, int _, int _) => VegetationPaint.RecolourPlantSprite(rgba, plantColour, flower), vegJobOutcome, done);
				}
				if (num8 > 0)
				{
					vegJobOutcome.Kind("plants");
					vegJobOutcome.Add("plants", 1L);
					vegJobOutcome.Add("plantSprites", num8);
				}
			}
		}
		ct.ThrowIfCancellationRequested();
		vegJobOutcome.Bytes = (resourceTextures.Changed ? resourceTextures.Finish() : null);
		return vegJobOutcome;
	}

	private static bool NoCutout(byte[] rgba)
	{
		for (int i = 3; i < rgba.Length; i += 4)
		{
			if (rgba[i] < 128)
			{
				return false;
			}
		}
		return true;
	}

	private static bool RecolourLeaves(ResourceTextures rt, IReadOnlyList<string> leaves, Func<string, LeafStyle?> styleOf, bool card, bool leafOnly, VegJobOutcome outcome)
	{
		HashSet<string> hashSet = new HashSet<string>(leaves, StringComparer.OrdinalIgnoreCase);
		bool result = false;
		foreach (TexRef t in rt.Textures)
		{
			string name = t.Name.ToLowerInvariant();
			if (!hashSet.Contains(name) || !Usable(t, outcome))
			{
				continue;
			}
			LeafStyle style = styleOf(name);
			if (!(style == null))
			{
				int salt = VegetationColour.LeafSalt(name);
				bool? opaque = null;
				if (TryPatch(rt, t, outcome, () => TextureCodec.RecolourInPlace(t, rt.Payload(t), (int level, byte[] rgba, int w, int h) =>
				{
					bool valueOrDefault = opaque == true;
					if (!opaque.HasValue)
					{
						valueOrDefault = VegetationPaint.IsOpaqueLeaf(name) || NoCutout(rgba);
						opaque = valueOrDefault;
					}
					byte[] array = VegetationColour.RecolourLeafLevel(rgba, w, h, new LeafOptions
					{
						Compiled = style.Compiled,
						Foliage = style.Foliage,
						Species = style.Species,
						Card = card,
						LeafOnly = leafOnly,
						Level = level,
						Salt = salt,
						Opaque = opaque.Value
					});
					return (array != rgba) ? array : null;
				})))
				{
					result = true;
				}
			}
		}
		return result;
	}

	private static int Recolour(ResourceTextures rt, IReadOnlyList<string> names, Func<TexRef, byte[], int, int, byte[]?>? blocks, Func<int, byte[], int, int, byte[]> pixels, VegJobOutcome outcome, HashSet<string>? done = null)
	{
		HashSet<string> hashSet = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
		int num = 0;
		foreach (TexRef t in rt.Textures)
		{
			if (hashSet.Contains(t.Name) && Usable(t, outcome))
			{
				bool flag = blocks != null;
				if (flag)
				{
					TexFormat format = t.Format;
					bool flag2 = (uint)(format - 1) <= 2u;
					flag = flag2;
				}
				bool isBlock = flag;
				if (TryPatch(rt, t, outcome, () => (!isBlock) ? TextureCodec.RecolourInPlace(t, rt.Payload(t), (int level, byte[] rgba, int w, int h) =>
				{
					byte[] array = pixels(level, rgba, w, h);
					return (array != rgba) ? array : null;
				}) : RecolourBlocks(t, rt.Payload(t), (byte[] level, int w, int h) => blocks(t, level, w, h))))
				{
					num++;
					done?.Add(t.Name);
				}
			}
		}
		return num;
	}

	internal static byte[]? RecolourBlocks(TexRef t, ReadOnlySpan<byte> payload, Func<byte[], int, int, byte[]?> recolour)
	{
		byte[] array = payload.ToArray();
		int num = Math.Min(array.Length, t.Writable);
		bool flag = false;
		foreach (LevelSpan span in t.Spans)
		{
			if (span.Offset + span.Bytes > num)
			{
				break;
			}
			byte[] arg = array.AsSpan(span.Offset, span.Bytes).ToArray();
			byte[] array2 = recolour(arg, span.Width, span.Height);
			if (array2 != null)
			{
				if (array2.Length != span.Bytes)
				{
					throw new InvalidOperationException($"{t.Name}: уровень {span.Level} {array2.Length} байт вместо {span.Bytes}.");
				}
				Buffer.BlockCopy(array2, 0, array, span.Offset, span.Bytes);
				flag = true;
			}
		}
		if (!flag)
		{
			return null;
		}
		return array;
	}

	private static bool Usable(TexRef t, VegJobOutcome outcome)
	{
		if (t.Writable < t.Spans[0].Bytes)
		{
			outcome.SharedTail++;
			outcome.Skipped.Add(t.Name + ": общий с соседней уже первый уровень");
			return false;
		}
		if (!TextureCodec.CanEncode(t.Format))
		{
			outcome.Skipped.Add($"{t.Name}: формат {t.Format} не пишется");
			return false;
		}
		if (t.Writable < t.Bytes)
		{
			outcome.SharedTail++;
		}
		return true;
	}

	private static bool TryPatch(ResourceTextures rt, TexRef t, VegJobOutcome outcome, Func<byte[]?> make)
	{
		outcome.Cancel.ThrowIfCancellationRequested();
		try
		{
			byte[] array = make();
			if (array == null)
			{
				return false;
			}
			rt.Patch(t, array);
			return true;
		}
		catch (Exception ex) when ((ex is InvalidOperationException || ex is NotSupportedException || ex is ArgumentException) ? true : false)
		{
			outcome.Skipped.Add(t.Name + ": " + ex.Message);
			return false;
		}
	}

	private static int GreenSheets(ResourceTextures rt, IReadOnlyList<VegGreenTexture> sheets, string? colour, VegBuildContext ctx, HashSet<string> done, VegJobOutcome outcome)
	{
		if (ctx.Green == null)
		{
			throw new InvalidOperationException("Склад зелени не открыт.");
		}
		int num = 0;
		foreach (VegGreenTexture sheet in sheets)
		{
			if (sheet.Image < 0 || sheet.Image >= ctx.Green.Count)
			{
				continue;
			}
			foreach (TexRef t in rt.FindAll(sheet.Texture).ToList())
			{
				if (Usable(t, outcome))
				{
					string own = ((sheet.Tint && colour != null) ? colour : null);
					if (TryPatch(rt, t, outcome, () =>
					{
						byte[] array = ctx.GreenPayload(sheet.Image, t, own);
						if (array == null)
						{
							return (byte[]?)null;
						}
						if (t.Writable >= t.Bytes)
						{
							return array;
						}
						byte[] array2 = (byte[])array.Clone();
						int num2 = 0;
						foreach (LevelSpan span in t.Spans)
						{
							if (num2 + span.Bytes > t.Writable)
							{
								break;
							}
							num2 += span.Bytes;
						}
						ReadOnlySpan<byte> readOnlySpan = rt.Payload(t);
						int num3 = num2;
						readOnlySpan.Slice(num3, readOnlySpan.Length - num3).CopyTo(array2.AsSpan(num2));
						return array2;
					}))
					{
						num++;
						done.Add(t.Name);
					}
				}
			}
		}
		return num;
	}

	private static List<VegGreenTexture> DistantModSheets(ResourceTextures rt, VegBuildContext ctx, HashSet<string> own)
	{
		List<VegGreenTexture> list = new List<VegGreenTexture>();
		HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		foreach (TexRef texture in rt.Textures)
		{
			string text = texture.Name.ToLowerInvariant();
			if (!own.Contains(text) && hashSet.Add(text))
			{
				string text2 = VegBuildContext.DistantSheetBase(text);
				if (ctx.ModExact.TryGetValue(text, out (int, bool) value) || (text2 != text && ctx.ModBase.TryGetValue(text2, out value)))
				{
					list.Add(new VegGreenTexture(text, value.Item1, value.Item2));
				}
			}
		}
		return list;
	}

	private static int DistantAtlases(ResourceTextures rt, VegJob job, VegBuildContext ctx, HashSet<string> skip, HashSet<string> done, VegJobOutcome outcome)
	{
		VegLooks looks = ctx.Looks;
		string key = job.GrassArea ?? "all";
		Func<double, double, byte[]> colourOf;
		DistantOptions options;
		if (job.Distant == "green")
		{
			byte[] green = ctx.ModGreen;
			colourOf = (double _, double _) => green;
			options = new DistantOptions
			{
				Greens = false,
				Sand = true,
				Gain = 1.0,
				Albedo = ctx.Albedo
			};
		}
		else
		{
			colourOf = looks.FieldOf(key) ?? throw new InvalidOperationException("Нет поля цвета травы.");
			options = new DistantOptions
			{
				Greens = true,
				Sand = (job.District != "city"),
				Gain = null,
				Albedo = ctx.Albedo
			};
		}
		GrassFrame grassFrame = VegLooks.FrameOfKey(key);
		VegPlace? place = job.Place;
		double arg = ((double?)place?.Cx) ?? grassFrame.CentreX;
		double arg2 = ((double?)place?.Cy) ?? grassFrame.CentreY;
		byte[] fixedColour = colourOf(arg, arg2);
		int num;
		if (place.HasValue)
		{
			VegPlace valueOrDefault = place.GetValueOrDefault();
			if (valueOrDefault.MaxX > valueOrDefault.MinX)
			{
				num = ((valueOrDefault.MaxY > valueOrDefault.MinY) ? 1 : 0);
				goto IL_01ed;
			}
		}
		num = 0;
		goto IL_01ed;
		IL_01ed:
		bool framed = (byte)num != 0;
		List<string> names = (from t in rt.Textures
			select t.Name into n
			where !skip.Contains(n) && IsDistantAtlas(n)
			select n).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
		return Recolour(rt, names, (TexRef t, byte[] level, int w, int h) => GrassColour.RecolourDistantBlocks(level, t.Format.ToString(), w, h, ColourAt(w, h), options), (int _, byte[] rgba, int w, int h) => GrassColour.RecolourDistantSand(rgba, w, h, ColourAt(w, h), options), outcome, done);
		Func<int, int, byte[]?> ColourAt(int w, int h)
		{
			if (!framed)
			{
				return (int _, int _) => fixedColour;
			}
			return (int px, int py) => colourOf((double)place.Value.MinX + ((double)px + 0.5) / (double)w * (double)(place.Value.MaxX - place.Value.MinX), (double)place.Value.MaxY - ((double)py + 0.5) / (double)h * (double)(place.Value.MaxY - place.Value.MinY));
		}
	}
}
