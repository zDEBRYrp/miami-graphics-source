using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using MiamiGraphics.Core.Injector;

namespace MiamiGraphics.Core.Services.OptLayers;

public sealed class OptLayerBuilder
{
	public const long MaxTextureContainerBytes = 1610612736L;

	private readonly IOptLayerGameFiles _files;

	private readonly Func<IReadOnlyList<(string Name, byte[] Data, int Before, int After)>>? _shelves;

	private readonly Action<string, string> _seal;

	public OptLayerBuilder(IOptLayerGameFiles files, Func<IReadOnlyList<(string Name, byte[] Data, int Before, int After)>>? shelves = null, Action<string, string>? seal = null)
	{
		_files = files;
		_shelves = shelves;
		_seal = seal ?? ((Action<string, string>)((string path, string name) =>
		{
			ArchiveFixer.FixOrThrow(path, name);
		}));
	}

	public OptLayerBuild Build(string layerId, Action<int, string>? progress = null, CancellationToken ct = default(CancellationToken))
	{
		OptLayerDef optLayerDef = OptLayerCatalog.Get(layerId);
		OptLayerBuild optLayerBuild;
		switch (optLayerDef.Id)
		{
		case "grass":
			optLayerBuild = Grass(optLayerDef, progress, ct);
			break;
		case "shelves":
			optLayerBuild = Shelves(optLayerDef);
			break;
		case "particles-region":
			optLayerBuild = Entry(optLayerDef, (byte[] live) =>
			{
				(byte[], int, int) tuple = PsoFieldPatcher.Patch(live, "CVfxRegionInfo", new Dictionary<string, double> { ["windDebrisPtFxEnabled"] = 0.0 });
				(byte[], int, int) tuple2 = PsoFieldPatcher.Patch(tuple.Item1, "CVfxRegionGpuPtFxInfo", new Dictionary<string, double> { ["gpuPtFxEnabled"] = 0.0 });
				return (Bytes: tuple2.Item1, Changed: tuple.Item2 + tuple2.Item2, Kept: 0, Instances: tuple.Item3 + tuple2.Item3);
			});
			break;
		case "litter":
			optLayerBuild = Entry(optLayerDef, Text(OptLayerTextPatches.ProceduralLitter));
			break;
		case "particles-ambient":
			optLayerBuild = Entry(optLayerDef, Text(OptLayerTextPatches.AmbientEntityFx));
			break;
		case "particles-impacts":
			optLayerBuild = Entry(optLayerDef, Text(OptLayerTextPatches.BulletImpacts));
			break;
		case "particles-collisions":
			optLayerBuild = Entry(optLayerDef, Text(OptLayerTextPatches.CollisionParticles));
			break;
		case "wheel-smoke":
			optLayerBuild = Entry(optLayerDef, Text(OptLayerTextPatches.WheelSmoke));
			break;
		default:
		{
			int cap = optLayerDef.TextureCap ?? throw new OptLayerException(OptLayerError.UnknownLayer, optLayerDef.Id);
			optLayerBuild = Textures(optLayerDef, cap, progress, ct);
			break;
		}
		}
		OptLayerBuild optLayerBuild2 = optLayerBuild;
		IReadOnlyList<string> readOnlyList = OptLayerManifest.Validate(optLayerBuild2);
		if (readOnlyList.Count > 0)
		{
			optLayerBuild2.Dispose();
			throw new OptLayerException(OptLayerError.ManifestRejected, optLayerDef.Id, string.Join("; ", readOnlyList));
		}
		return optLayerBuild2;
	}

	private static Func<byte[], (byte[], int, int, int)> Text(Func<byte[], OptLayerTextPatches.Result> patch)
	{
		return (byte[] live) =>
		{
			OptLayerTextPatches.Result result = patch(live);
			return (result.Bytes, result.Changed, result.Kept, 0);
		};
	}

	private OptLayerBuild Entry(OptLayerDef def, Func<byte[], (byte[] Bytes, int Changed, int Kept, int Instances)> patch)
	{
		byte[] array = _files.ReadUpdate(def.EntryPath);
		bool entryFromBase = false;
		if (array == null && def.BaseArchive != null)
		{
			array = _files.ReadBase(def.BaseArchive, def.BasePath);
			entryFromBase = true;
		}
		if (array == null || array.Length == 0)
		{
			throw new OptLayerException(OptLayerError.SourceMissing, def.EntryPath);
		}
		var (array2, changed, kept, instances) = patch(array);
		return new OptLayerBuild
		{
			Def = def,
			Entry = array2,
			Live = array,
			EntryFromBase = entryFromBase,
			Stats = new OptLayerStats(1, changed, kept, 0, instances, array.Length, array2.Length)
		};
	}

	private OptLayerBuild Grass(OptLayerDef def, Action<int, string>? progress, CancellationToken ct)
	{
		progress?.Invoke(5, "census");
		IReadOnlyList<GameFileRef> all = _files.Census((string n) => OptLayerGrass.GrassYmap.IsMatch(n), ct);
		List<GameFileRef> winners = OptLayerGameFiles.Winners(all).Values.ToList();
		if (winners.Count == 0)
		{
			throw new OptLayerException(OptLayerError.SourceMissing, "*_grass_*.ymap");
		}
		int batches = 0;
		int instances = 0;
		int skipped = 0;
		int done = 0;
		long before = 0L;
		return Container(def, (OptLayerContainerWriter w) =>
		{
			_files.ReadEach(winners, (GameFileRef r, byte[] bytes) =>
			{
				ct.ThrowIfCancellationRequested();
				OptLayerGrass.Result result = OptLayerGrass.Empty(bytes);
				int num;
				if (result.Bytes == null || !w.Add(r.Name, result.Bytes))
				{
					num = skipped;
					skipped = num + 1;
				}
				else
				{
					batches += result.Batches;
					instances += result.Instances;
					before += bytes.Length;
				}
				num = done + 1;
				done = num;
				if (num % 25 == 0)
				{
					progress?.Invoke(5 + done * 80 / winners.Count, r.Name);
				}
			}, ct);
			if (w.Files.Count == 0)
			{
				throw new OptLayerException(OptLayerError.NothingMatched, "*_grass_*.ymap");
			}
			return new OptLayerStats(w.Files.Count, batches, 0, skipped, instances, before, w.Bytes);
		});
	}

	private OptLayerBuild Shelves(OptLayerDef def)
	{
		IReadOnlyList<(string Name, byte[] Data, int Before, int After)> cleaned = _shelves?.Invoke() ?? Array.Empty<(string, byte[], int, int)>();
		if (cleaned.Count == 0)
		{
			throw new OptLayerException(OptLayerError.SourceMissing, "v_int_*.ytyp");
		}
		int removed = cleaned.Sum(((string Name, byte[] Data, int Before, int After) c) => Math.Max(0, c.Before - c.After));
		int kept = cleaned.Sum(((string Name, byte[] Data, int Before, int After) c) => c.After);
		return Container(def, (OptLayerContainerWriter w) =>
		{
			foreach (var item in cleaned)
			{
				w.Add(item.Name.ToLowerInvariant(), item.Data);
			}
			return new OptLayerStats(w.Files.Count, removed, kept, 0, removed, 0L, w.Bytes);
		});
	}

	private OptLayerBuild Textures(OptLayerDef def, int cap, Action<int, string>? progress, CancellationToken ct)
	{
		progress?.Invoke(2, "census");
		IReadOnlyList<GameFileRef> source = _files.Census((string n) => n.EndsWith(".ytd", StringComparison.OrdinalIgnoreCase), ct);
		HashSet<string> inLater = (from r in source
			where r.Source >= GameFileSource.Dlc
			select r.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
		List<GameFileRef> winners = OptLayerGameFiles.Winners(source.Where((GameFileRef r) => r.Source < GameFileSource.Dlc)).Values.Where((GameFileRef r) => OptLayerCatalog.IsMapTexturePath(r.Where) && OptLayerCatalog.TextureName.IsMatch(r.Name)).ToList();
		int num = winners.RemoveAll((GameFileRef r) => inLater.Contains(r.Name));
		if (winners.Count == 0)
		{
			throw new OptLayerException(OptLayerError.SourceMissing, "levels/*.ytd");
		}
		long before = 0L;
		int shrunk = 0;
		int skipped = num;
		int done = 0;
		int overflow = 0;
		return Container(def, (OptLayerContainerWriter w) =>
		{
			_files.ReadEach(winners, (GameFileRef r, byte[] bytes) =>
			{
				ct.ThrowIfCancellationRequested();
				int num2 = done;
				done = num2 + 1;
				OptLayerTextures.Result result = OptLayerTextures.ShrinkTo(bytes, cap);
				skipped += result.Skipped;
				if (result.Bytes != null)
				{
					if (w.Bytes + result.Bytes.Length > 1610612736 || result.Bytes.Length > def.MaxFileBytes)
					{
						num2 = overflow;
						overflow = num2 + 1;
					}
					else if (w.Add(r.Name, result.Bytes))
					{
						shrunk += result.Shrunk;
						before += bytes.Length;
					}
				}
				if (done % 200 == 0)
				{
					progress?.Invoke(2 + done * 88 / winners.Count, r.Name);
				}
			}, ct);
			if (w.Files.Count == 0)
			{
				throw new OptLayerException(OptLayerError.NothingMatched, "levels/*.ytd");
			}
			progress?.Invoke(92, "pack");
			return new OptLayerStats(w.Files.Count, shrunk, 0, skipped + overflow, 0, before, w.Bytes);
		});
	}

	private OptLayerBuild Container(OptLayerDef def, Func<OptLayerContainerWriter, OptLayerStats> fill)
	{
		OptLayerContainerWriter optLayerContainerWriter = new OptLayerContainerWriter(def.ContainerFile);
		try
		{
			OptLayerStats stats = fill(optLayerContainerWriter);
			optLayerContainerWriter.Close();
			_seal(optLayerContainerWriter.FilePath, def.ContainerFile);
			return new OptLayerBuild
			{
				Def = def,
				ContainerPath = optLayerContainerWriter.FilePath,
				TempDir = optLayerContainerWriter.Dir,
				Files = optLayerContainerWriter.Files,
				Stats = stats
			};
		}
		catch
		{
			optLayerContainerWriter.Dispose();
			try
			{
				Directory.Delete(optLayerContainerWriter.Dir, recursive: true);
			}
			catch
			{
			}
			throw;
		}
	}
}
