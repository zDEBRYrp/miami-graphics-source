using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using System.Xml;
using MiamiGraphics.Core.Services.Arena;

namespace MiamiGraphics.Core.Services.Billboards;

public static class BillboardBuilder
{
	private sealed record Job(BbPlannedFile File, string Key, BillboardSource Source);

	private sealed record Result(BbPlannedFile File, byte[] Bytes, string Origin, int Sheets, int Glow, int Frames = 0);

	private sealed class CacheMeta
	{
		public string O { get; set; } = "game";

		public int S { get; set; }

		public int G { get; set; }

		public int F { get; set; }
	}

	public const long FileLimit = 16777215L;

	public static bool UseDlcPatch = true;

	public const string CacheVersion = "bb-file-v2";

	private const string EmissiveParam = "emissiveMultiplier";

	private const int QueueLength = 6;

	private const int ArchivesAtOnce = 3;

	public static BillboardBuild Build(BbProject p, BillboardInventory inv, Func<string, BbRgba?> image, BillboardGameReader reader, string cacheDir, IProgress<BillboardProgress>? progress, CancellationToken ct)
	{
		ArgumentNullException.ThrowIfNull(p, "p");
		ArgumentNullException.ThrowIfNull(inv, "inv");
		ArgumentNullException.ThrowIfNull(reader, "reader");
		BillboardBuild billboardBuild = new BillboardBuild();
		BillboardReport report = billboardBuild.Report;
		Dictionary<string, BbRgba> dictionary = new Dictionary<string, BbRgba>(StringComparer.Ordinal);
		foreach (string item in BillboardLooks.ImageAssets(p, inv))
		{
			dictionary[item] = image?.Invoke(item) ?? throw new BillboardImageMissingException(item);
		}
		BillboardPlan billboardPlan = BillboardPlanner.Plan(p, inv);
		report.Boards = billboardPlan.Boards;
		string text = (string.IsNullOrEmpty(cacheDir) ? null : Path.Combine(cacheDir, "build"));
		if (text != null)
		{
			Directory.CreateDirectory(text);
		}
		Dictionary<string, CacheMeta> dictionary2 = ReadKeys(text);
		ConcurrentDictionary<string, CacheMeta> concurrentDictionary = new ConcurrentDictionary<string, CacheMeta>(StringComparer.Ordinal);
		object gate = new object();
		List<BbPlannedFile> list = new List<BbPlannedFile>();
		foreach (BbPlannedFile file in billboardPlan.Files)
		{
			if (file.Route == BillboardRoute.DlcPatch && !UseDlcPatch)
			{
				foreach (string board in file.Boards)
				{
					report.Skipped.Add(board + ": " + file.Name + " (dlc_patch выключен)");
				}
			}
			else
			{
				list.Add(file);
			}
		}
		ConcurrentDictionary<string, Result> concurrentDictionary2 = new ConcurrentDictionary<string, Result>(StringComparer.OrdinalIgnoreCase);
		int total = list.Count;
		int readDone = 0;
		int paintDone = 0;
		List<(BbPlannedFile, string)> list2 = new List<(BbPlannedFile, string)>();
		foreach (BbPlannedFile item2 in list)
		{
			ct.ThrowIfCancellationRequested();
			string text2;
			try
			{
				text2 = reader.IdentityOf(item2.SourceFile, item2.At);
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				Problem(report.Skipped, item2.Name + ": " + ex.Message);
				Tick("read", ref readDone, item2.Name);
				Tick("paint", ref paintDone, item2.Name);
				continue;
			}
			if (text2.StartsWith("missing:", StringComparison.Ordinal))
			{
				Problem(report.Missing, item2.Name);
				Tick("read", ref readDone, item2.Name);
				Tick("paint", ref paintDone, item2.Name);
				continue;
			}
			string text3 = FileKey(item2, text2);
			string text4 = ((text == null) ? null : Path.Combine(text, text3 + ".rsc"));
			if (text4 != null && File.Exists(text4))
			{
				try
				{
					byte[] bytes = File.ReadAllBytes(text4);
					CacheMeta cacheMeta = (dictionary2.TryGetValue(text3, out var value) ? value : new CacheMeta());
					concurrentDictionary2[item2.Name] = new Result(item2, bytes, cacheMeta.O, cacheMeta.S, cacheMeta.G, cacheMeta.F);
					concurrentDictionary[text3] = cacheMeta;
					Tick("read", ref readDone, item2.Name);
					Tick("paint", ref paintDone, item2.Name);
				}
				catch (IOException)
				{
					goto IL_03a3;
				}
				continue;
			}
			goto IL_03a3;
			IL_03a3:
			list2.Add((item2, text3));
		}
		if (list2.Count > 0)
		{
			RunPipeline(list2, reader, dictionary, ct, report, gate, concurrentDictionary2, concurrentDictionary, text, (string f) =>
			{
				Tick("read", ref readDone, f);
			}, (string f) =>
			{
				Tick("paint", ref paintDone, f);
			});
		}
		ct.ThrowIfCancellationRequested();
		Dictionary<string, BbBuiltFile> dictionary3 = new Dictionary<string, BbBuiltFile>(StringComparer.OrdinalIgnoreCase);
		foreach (BbPlannedFile item3 in list)
		{
			if (concurrentDictionary2.TryGetValue(item3.Name, out var value2))
			{
				if (value2.Bytes.LongLength > 16777215)
				{
					report.Oversize.Add(item3.Name);
					continue;
				}
				dictionary3[item3.Name] = new BbBuiltFile(item3.Name, value2.Bytes, item3.Route, item3.Dlc, item3.ContainerRel, item3.InnerPath);
				report.Sheets += value2.Sheets;
				report.Glow += value2.Glow;
				report.Frames += value2.Frames;
				report.Bases[item3.Name] = value2.Origin;
			}
		}
		RebindTypes(billboardPlan, list, dictionary3, reader, report, ct);
		foreach (BbBuiltFile item4 in dictionary3.Values.OrderBy((BbBuiltFile o) => o.Name, StringComparer.Ordinal))
		{
			billboardBuild.Files.Add(item4);
		}
		report.Files = billboardBuild.Files.Count;
		report.Copies = Enumerable.Count(billboardBuild.Files, (BbBuiltFile x) => x.Route == BillboardRoute.Txds);
		foreach (string item5 in report.Bases.Keys.ToList())
		{
			if (!dictionary3.ContainsKey(item5))
			{
				report.Bases.Remove(item5);
			}
		}
		WriteKeys(text, concurrentDictionary, dictionary2);
		return billboardBuild;
		void Problem(List<string> list3, string item)
		{
			lock (gate)
			{
				list3.Add(item);
			}
		}
		void Tick(string stage, ref int counter, string? file)
		{
			int done = Interlocked.Increment(ref counter);
			progress?.Report(new BillboardProgress(stage, done, total, file));
		}
	}

	internal static string FileKey(BbPlannedFile f, string identity)
	{
		StringBuilder stringBuilder = new StringBuilder();
		stringBuilder.Append("bb-file-v2").Append('\n').Append(f.Name.ToLowerInvariant())
			.Append('\n')
			.Append(identity)
			.Append('\n');
		int key;
		foreach (BbPlannedSheet sheet in f.Sheets)
		{
			stringBuilder.Append("sheet ").Append(sheet.Sheet.Id).Append('|')
				.Append(sheet.Hd ? "hd" : "base")
				.Append('|')
				.Append(sheet.Sheet.Name)
				.Append('\n');
			foreach (BbPlanItem item in sheet.Items)
			{
				StringBuilder stringBuilder2 = stringBuilder.Append("  ").Append(item.Board.Id).Append('|')
					.Append(item.IsFar ? "far" : "face")
					.Append('|');
				key = item.Index;
				stringBuilder2.Append(key.ToString(CultureInfo.InvariantCulture)).Append('|').Append(BillboardLooks.PaintKey(item.Look))
					.Append('\n');
			}
		}
		foreach (BbPlanQuad quad in f.Quads)
		{
			StringBuilder stringBuilder3 = stringBuilder.Append("quad ").Append(quad.Board.Id).Append('|');
			key = quad.Index;
			StringBuilder stringBuilder4 = stringBuilder3.Append(key.ToString(CultureInfo.InvariantCulture)).Append('|').Append(BillboardLooks.PaintKey(quad.Look))
				.Append('|');
			key = 64;
			stringBuilder4.Append(key.ToString(CultureInfo.InvariantCulture)).Append('\n');
		}
		foreach (KeyValuePair<int, float> item2 in f.Glow.OrderBy((KeyValuePair<int, float> g) => g.Key))
		{
			item2.Deconstruct(out key, out var value);
			int num = key;
			float num2 = value;
			stringBuilder.Append("glow ").Append(num.ToString(CultureInfo.InvariantCulture)).Append(':')
				.Append(num2.ToString("R", CultureInfo.InvariantCulture))
				.Append('\n');
		}
		uint? copyArch = f.CopyArch;
		if (copyArch.HasValue)
		{
			uint valueOrDefault = copyArch.GetValueOrDefault();
			stringBuilder.Append("copy ").Append(valueOrDefault.ToString("x8")).Append('\n');
		}
		foreach (BbFrameTexture item3 in f.Derust)
		{
			StringBuilder stringBuilder5 = stringBuilder.Append("derust ").Append("frames-v1").Append('|')
				.Append(item3.Tex.ToLowerInvariant())
				.Append('|');
			double[] rect = item3.Rect;
			stringBuilder5.Append((rect != null) ? string.Join(",", rect.Select((double v) => v.ToString("R", CultureInfo.InvariantCulture))) : "all").Append('\n');
		}
		return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stringBuilder.ToString()))).ToLowerInvariant();
	}

	private static string OuterOf(string at)
	{
		if (!BillboardGameReader.TryParseAt(at, out string archivePath, out string[] _))
		{
			return at.ToLowerInvariant();
		}
		return archivePath;
	}

	private static void RunPipeline(List<(BbPlannedFile File, string Key)> toBuild, BillboardGameReader reader, IReadOnlyDictionary<string, BbRgba> images, CancellationToken ct, BillboardReport report, object gate, ConcurrentDictionary<string, Result> results, ConcurrentDictionary<string, CacheMeta> currentKeys, string? buildDir, Action<string> readTick, Action<string> paintTick)
	{
		Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(6)
		{
			SingleReader = false,
			SingleWriter = false,
			FullMode = BoundedChannelFullMode.Wait
		});
		List<IGrouping<string, (BbPlannedFile File, string Key)>> groups = toBuild.GroupBy(((BbPlannedFile File, string Key) x) => OuterOf(x.File.At), StringComparer.OrdinalIgnoreCase).ToList();
		int count = Math.Clamp(Environment.ProcessorCount - 2, 1, 4);
		Task element = Task.Run(async () =>
		{
			try
			{
				await Parallel.ForEachAsync(groups, new ParallelOptions
				{
					MaxDegreeOfParallelism = 3,
					CancellationToken = ct
				}, async (IGrouping<string, (BbPlannedFile File, string Key)> group, CancellationToken token) =>
				{
					foreach (var (bbPlannedFile, key) in group)
					{
						token.ThrowIfCancellationRequested();
						BillboardSource billboardSource = null;
						bool flag = false;
						try
						{
							billboardSource = reader.ReadEffective(bbPlannedFile.SourceFile, bbPlannedFile.At);
						}
						catch (Exception ex3) when (!(ex3 is OperationCanceledException))
						{
							flag = true;
							lock (gate)
							{
								report.Skipped.Add(bbPlannedFile.Name + ": " + ex3.Message);
							}
						}
						readTick(bbPlannedFile.Name);
						if ((object)billboardSource == null)
						{
							if (!flag)
							{
								lock (gate)
								{
									report.Missing.Add(bbPlannedFile.Name);
								}
							}
							paintTick(bbPlannedFile.Name);
						}
						else
						{
							await queue.Writer.WriteAsync(new Job(bbPlannedFile, key, billboardSource), token);
						}
					}
				});
			}
			finally
			{
				queue.Writer.TryComplete();
			}
		}, ct);
		Task[] source = (from _ in Enumerable.Range(0, count)
			select Task.Run(async () =>
			{
				await foreach (Job item in queue.Reader.ReadAllAsync(ct))
				{
					try
					{
						List<string> list = new List<string>();
						Result result = PaintFile(item.File, item.Source, images, report, gate, list);
						if ((object)result != null)
						{
							results[item.File.Name] = result;
							if (list.Count == 0)
							{
								CacheMeta value = new CacheMeta
								{
									O = result.Origin,
									S = result.Sheets,
									G = result.Glow,
									F = result.Frames
								};
								if (buildDir != null && TryWriteCache(Path.Combine(buildDir, item.Key + ".rsc"), result.Bytes))
								{
									currentKeys[item.Key] = value;
								}
							}
						}
					}
					catch (Exception ex3) when (!(ex3 is OperationCanceledException))
					{
						lock (gate)
						{
							report.Skipped.Add(item.File.Name + ": " + ex3.Message);
						}
					}
					finally
					{
						paintTick(item.File.Name);
					}
				}
			}, ct)).ToArray();
		try
		{
			Task.WaitAll(source.Append(element).ToArray());
		}
		catch (AggregateException ex) when (ex.InnerExceptions.All((Exception e) => e is OperationCanceledException))
		{
			throw new OperationCanceledException(ct);
		}
		catch (AggregateException ex2) when (ex2.InnerExceptions.Count == 1)
		{
			throw ex2.InnerExceptions[0];
		}
	}

	private static Result? PaintFile(BbPlannedFile f, BillboardSource src, IReadOnlyDictionary<string, BbRgba> images, BillboardReport report, object gate, List<string> problems)
	{
		ResourceEditor resourceEditor;
		try
		{
			resourceEditor = ResourceEditor.Open(src.Bytes, f.SourceFile);
		}
		catch (Exception ex) when ((ex is InvalidDataException || ex is NotSupportedException) ? true : false)
		{
			Note(report.Skipped, f.Name + ": " + ex.Message);
			return null;
		}
		int num = 0;
		foreach (BbPlannedSheet sheet in f.Sheets)
		{
			List<ResTexture> list = (from t in resourceEditor.FindAll(sheet.Sheet.Name)
				where t.Format != ResTexFormat.Other
				select t).ToList();
			if (list.Count == 0)
			{
				Note(report.Missing, f.Name + ": " + sheet.Sheet.Name);
				continue;
			}
			bool flag = true;
			foreach (ResTexture item7 in list)
			{
				try
				{
					(byte[], int, int) tuple = resourceEditor.DecodeLevel(item7, 0);
					byte[] item = tuple.Item1;
					int w = tuple.Item2;
					int h = tuple.Item3;
					byte[] array = (byte[])item.Clone();
					Dictionary<string, BbRgba?> pictures = new Dictionary<string, BbRgba>(StringComparer.Ordinal);
					foreach (BbPlanItem item8 in sheet.Items)
					{
						BbBoard board = item8.Board;
						BbLook look = item8.Look;
						double aspect = BillboardInventory.Aspect(board);
						BillboardRaster.PaintOnSheet(item, w, h, item8.Entry, look, (BbEntry e) =>
						{
							(int W, int H) tuple3 = BillboardRaster.Pixels(e, w, h);
							int item5 = tuple3.W;
							int item6 = tuple3.H;
							string key = $"{board.Id}|{item5}x{item6}";
							if (!pictures.TryGetValue(key, out BbRgba value))
							{
								BbRgba image = ((look.Mode == "image" && !string.IsNullOrEmpty(look.Image.Asset) && images.TryGetValue(look.Image.Asset, out BbRgba value2)) ? value2 : null);
								value = (pictures[key] = BillboardRaster.Picture(look, image, item5, item6, aspect));
							}
							return value;
						});
					}
					if (!item.AsSpan().SequenceEqual(array))
					{
						byte[] payload = TexturePayload.Build(item7, item, array, resourceEditor.ReadPayload(item7));
						resourceEditor.PatchTexture(item7, payload);
					}
				}
				catch (Exception ex2) when ((ex2 is InvalidOperationException || ex2 is NotSupportedException || ex2 is ArgumentException || ex2 is InvalidDataException) ? true : false)
				{
					Note(report.Skipped, $"{f.Name}: {sheet.Sheet.Name}: {ex2.Message}");
					flag = false;
				}
			}
			if (flag)
			{
				num++;
			}
		}
		int num2 = 0;
		foreach (BbFrameTexture item9 in f.Derust)
		{
			List<ResTexture> list2 = (from t in resourceEditor.FindAll(item9.Tex)
				where t.Format != ResTexFormat.Other
				select t).ToList();
			if (list2.Count == 0)
			{
				Note(report.Warnings, f.Name + ": нет текстуры рамы " + item9.Tex);
				continue;
			}
			foreach (ResTexture item10 in list2)
			{
				try
				{
					(byte[] Rgba, int Width, int Height) tuple2 = resourceEditor.DecodeLevel(item10, 0);
					byte[] item2 = tuple2.Rgba;
					int item3 = tuple2.Width;
					int item4 = tuple2.Height;
					byte[] array2 = (byte[])item2.Clone();
					DerustRgba(item2, item3, item4, item9.Rect);
					if (!item2.AsSpan().SequenceEqual(array2))
					{
						resourceEditor.PatchTexture(item10, TexturePayload.Build(item10, item2, array2, resourceEditor.ReadPayload(item10)));
						num2++;
					}
				}
				catch (Exception ex3) when ((ex3 is InvalidOperationException || ex3 is NotSupportedException || ex3 is ArgumentException || ex3 is InvalidDataException) ? true : false)
				{
					Note(report.Warnings, $"{f.Name}: рама {item9.Tex}: {ex3.Message}");
				}
			}
		}
		int num3 = 0;
		foreach (var (num6, x) in f.Glow.OrderBy((KeyValuePair<int, float> g) => g.Key))
		{
			if (resourceEditor.SetShaderVectorX(num6, "emissiveMultiplier", x))
			{
				num3++;
				continue;
			}
			Note(report.Warnings, $"{f.Name}: у шейдера {num6} нет {"emissiveMultiplier"}, свечение не легло");
		}
		if (f.Quads.Count > 0)
		{
			byte[] array3 = (resourceEditor.Changed ? resourceEditor.Finish() : src.Bytes);
			List<string> list3 = new List<string>();
			byte[] array4;
			try
			{
				array4 = BillboardFarSplit.Apply(array3, f.SourceFile, f.Quads, (BbPlanQuad pq) =>
				{
					(int W, int H) tuple3 = BillboardFarSplit.Size(pq.Board);
					int item5 = tuple3.W;
					int item6 = tuple3.H;
					BbRgba image = ((pq.Look.Mode == "image" && !string.IsNullOrEmpty(pq.Look.Image.Asset) && images.TryGetValue(pq.Look.Image.Asset, out BbRgba value)) ? value : null);
					return BillboardRaster.Picture(pq.Look, image, item5, item6, BillboardInventory.Aspect(pq.Board));
				}, list3);
			}
			catch (Exception ex4) when ((ex4 is InvalidDataException || ex4 is InvalidOperationException || ex4 is XmlException || ex4 is FormatException || ex4 is IndexOutOfRangeException) ? true : false)
			{
				list3.Add(f.Name + ": дальние квады: " + ex4.Message);
				array4 = array3;
			}
			foreach (string item11 in list3)
			{
				Note(report.Warnings, item11);
			}
			if (array4 == src.Bytes)
			{
				if (!f.CopyArch.HasValue)
				{
					return null;
				}
				return new Result(f, src.Bytes, src.Origin, num, num3, num2);
			}
			return new Result(f, array4, src.Origin, num, num3, num2);
		}
		if (!resourceEditor.Changed)
		{
			if (!f.CopyArch.HasValue)
			{
				return null;
			}
			return new Result(f, src.Bytes, src.Origin, num, num3, num2);
		}
		return new Result(f, resourceEditor.Finish(), src.Origin, num, num3, num2);
		void Note(List<string> list4, string text)
		{
			problems.Add(text);
			lock (gate)
			{
				list4.Add(text);
			}
		}
	}

	internal static void DerustRgba(byte[] rgba, int w, int h, double[]? rect)
	{
		int num = 0;
		int num2 = 0;
		int num3 = w;
		int num4 = h;
		if (rect != null && rect.Length == 4)
		{
			num = Math.Clamp((int)Math.Round(rect[0] * (double)w), 0, w - 1);
			num2 = Math.Clamp((int)Math.Round(rect[1] * (double)h), 0, h - 1);
			num3 = Math.Clamp((int)Math.Round(rect[2] * (double)w), num + 1, w);
			num4 = Math.Clamp((int)Math.Round(rect[3] * (double)h), num2 + 1, h);
		}
		int num5 = num3 - num;
		int num6 = num4 - num2;
		byte[] array = new byte[num5 * num6 * 4];
		for (int i = 0; i < num6; i++)
		{
			for (int j = 0; j < num5; j++)
			{
				int num7 = ((num2 + i) * w + num + j) * 4;
				int num8 = (i * num5 + j) * 4;
				array[num8] = rgba[num7 + 2];
				array[num8 + 1] = rgba[num7 + 1];
				array[num8 + 2] = rgba[num7];
				array[num8 + 3] = rgba[num7 + 3];
			}
		}
		ArenaBuilder.Derust(array, num5);
		for (int k = 0; k < num6; k++)
		{
			for (int l = 0; l < num5; l++)
			{
				int num9 = ((num2 + k) * w + num + l) * 4;
				int num10 = (k * num5 + l) * 4;
				rgba[num9] = array[num10 + 2];
				rgba[num9 + 1] = array[num10 + 1];
				rgba[num9 + 2] = array[num10];
			}
		}
	}

	private static void RebindTypes(BillboardPlan plan, List<BbPlannedFile> files, Dictionary<string, BbBuiltFile> outputs, BillboardGameReader reader, BillboardReport report, CancellationToken ct)
	{
		Dictionary<uint, BbPlannedFile> copyFiles = files.Where((BbPlannedFile f) => f.CopyArch.HasValue).ToDictionary((BbPlannedFile f) => f.CopyArch.Value);
		foreach (var (num2, bbCopy2) in plan.Copies)
		{
			string key = bbCopy2.Name + ".ytd";
			if ((copyFiles.ContainsKey(num2) || outputs.ContainsKey(key)) && !outputs.ContainsKey(key))
			{
				Drop(num2, "копия словаря не собралась");
			}
		}
		foreach (var (text2, source) in plan.Types)
		{
			ct.ThrowIfCancellationRequested();
			List<(uint, uint, uint)> list2 = source.Where(((uint Arch, uint OldTxd, uint NewTxd) x) => outputs.ContainsKey(BillboardPlanner.CopyName(x.Arch) + ".ytd")).ToList();
			if (list2.Count == 0)
			{
				continue;
			}
			string text3 = text2.Replace('\\', '/').Split('/').Last();
			var (billboardRoute, dlc, containerRel, innerPath) = BillboardPlanner.RouteOf(text2);
			if (billboardRoute == BillboardRoute.DlcPatch && !UseDlcPatch)
			{
				foreach (var item in list2)
				{
					Drop(item.Item1, text3 + " в dlc_patch выключен");
				}
				continue;
			}
			BillboardSource billboardSource;
			try
			{
				billboardSource = reader.ReadEffective(text3, text2);
			}
			catch (Exception ex) when (!(ex is OperationCanceledException))
			{
				foreach (var item2 in list2)
				{
					Drop(item2.Item1, text3 + ": " + ex.Message);
				}
				continue;
			}
			if ((object)billboardSource == null)
			{
				report.Missing.Add(text3);
				foreach (var item3 in list2)
				{
					Drop(item3.Item1, "нет " + text3);
				}
				continue;
			}
			byte[] array;
			IReadOnlyList<uint> notFound;
			try
			{
				array = YtypRebind.Rebind(billboardSource.Bytes, list2, out notFound);
			}
			catch (Exception ex2) when ((ex2 is InvalidDataException || ex2 is InvalidOperationException) ? true : false)
			{
				foreach (var item4 in list2)
				{
					Drop(item4.Item1, text3 + ": " + ex2.Message);
				}
				continue;
			}
			foreach (uint item5 in notFound)
			{
				Drop(item5, "архетипа нет в " + text3);
			}
			if (notFound.Count == list2.Count)
			{
				continue;
			}
			if (array.LongLength > 16777215)
			{
				report.Oversize.Add(text3);
				foreach (var item6 in list2)
				{
					Drop(item6.Item1, text3 + " больше предела");
				}
			}
			else
			{
				outputs[text3] = new BbBuiltFile(text3, array, billboardRoute, dlc, containerRel, innerPath);
				report.Bases[text3] = billboardSource.Origin;
			}
		}
		void Drop(uint arch, string reason)
		{
			string text4 = BillboardPlanner.CopyName(arch) + ".ytd";
			outputs.Remove(text4);
			if (copyFiles.TryGetValue(arch, out var value))
			{
				foreach (string board in value.Boards)
				{
					report.Skipped.Add($"{board}: {text4} ({reason})");
				}
				return;
			}
			report.Skipped.Add(text4 + ": " + reason);
		}
	}

	private static bool TryWriteCache(string path, byte[] bytes)
	{
		try
		{
			string text = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
			File.WriteAllBytes(text, bytes);
			File.Move(text, path, overwrite: true);
			return true;
		}
		catch
		{
			return false;
		}
	}

	private static Dictionary<string, CacheMeta> ReadKeys(string? buildDir)
	{
		if (buildDir == null)
		{
			return new Dictionary<string, CacheMeta>(StringComparer.Ordinal);
		}
		try
		{
			string path = Path.Combine(buildDir, "keys.json");
			if (File.Exists(path))
			{
				Dictionary<string, CacheMeta> dictionary = JsonSerializer.Deserialize<Dictionary<string, CacheMeta>>(File.ReadAllText(path));
				if (dictionary != null)
				{
					return new Dictionary<string, CacheMeta>(dictionary, StringComparer.Ordinal);
				}
			}
		}
		catch
		{
		}
		return new Dictionary<string, CacheMeta>(StringComparer.Ordinal);
	}

	private static void WriteKeys(string? buildDir, ConcurrentDictionary<string, CacheMeta> current, Dictionary<string, CacheMeta> previous)
	{
		if (buildDir == null)
		{
			return;
		}
		try
		{
			HashSet<string> hashSet = new HashSet<string>(current.Keys, StringComparer.Ordinal);
			hashSet.UnionWith(previous.Keys);
			foreach (string item in Directory.EnumerateFiles(buildDir))
			{
				string fileName = Path.GetFileName(item);
				if (fileName.Equals("keys.json", StringComparison.OrdinalIgnoreCase))
				{
					continue;
				}
				object obj;
				if (!fileName.EndsWith(".rsc", StringComparison.OrdinalIgnoreCase))
				{
					obj = null;
				}
				else
				{
					string text = fileName;
					obj = text.Substring(0, text.Length - 4);
				}
				string text2 = (string)obj;
				if (text2 == null || !hashSet.Contains(text2))
				{
					try
					{
						File.Delete(item);
					}
					catch
					{
					}
				}
			}
			string text3 = Path.Combine(buildDir, "keys.json");
			File.WriteAllText(text3 + ".tmp", JsonSerializer.Serialize(new Dictionary<string, CacheMeta>(current, StringComparer.Ordinal)));
			File.Move(text3 + ".tmp", text3, overwrite: true);
		}
		catch
		{
		}
	}
}
